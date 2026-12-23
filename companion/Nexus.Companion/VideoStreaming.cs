using System.Diagnostics;
using System.Net.WebSockets;

namespace Nexus.Companion;

// A running video encoder. Output is an Annex B H.264 byte stream whose access units each start with an AUD NAL.
public interface IVideoSource : IDisposable
{
    Stream Output { get; }
}

public delegate IVideoSource VideoSourceFactory();

// Runs the user's own ffmpeg to capture the desktop and encode H.264. Arguments come only from the settings file,
// never from the phone, and ffmpeg runs unelevated with no network of its own (output goes to a pipe).
public sealed class FfmpegVideoSource : IVideoSource
{
    readonly Process _proc;
    public Stream Output => _proc.StandardOutput.BaseStream;

    public FfmpegVideoSource(CompanionConfig config, Log log)
    {
        var psi = new ProcessStartInfo(config.FfmpegPath!)
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var a in BuildArgs(config)) psi.ArgumentList.Add(a);
        _proc = Process.Start(psi) ?? throw new InvalidOperationException("ffmpeg did not start");
        _ = Task.Run(async () =>
        {
            try { string? line; while ((line = await _proc.StandardError.ReadLineAsync()) != null) log.Warn("[ffmpeg] " + line); }
            catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidOperationException) { }
        });
    }

    // With remote input on, the phone draws the pointer itself from cursor reports, so the capture leaves it out (no double pointer).
    public static List<string> BuildArgs(CompanionConfig c)
    {
        var a = new List<string>
        {
            "-hide_banner", "-loglevel", "warning",
            "-f", "gdigrab", "-framerate", c.Fps.ToString(), "-draw_mouse", c.AllowInput ? "0" : "1", "-i", "desktop",
            "-vf", $"scale={c.Width / 2 * 2}:-2,format=yuv420p", "-c:v", c.Encoder,
        };
        switch (c.Encoder)
        {
            case "libx264":
                a.AddRange(new[] { "-preset", "ultrafast", "-tune", "zerolatency", "-profile:v", "baseline", "-level", "4.0", "-x264-params", "aud=1:repeat-headers=1" });
                break;
            case "h264_nvenc":
                a.AddRange(new[] { "-preset", "p1", "-tune", "ll", "-rc", "cbr", "-zerolatency", "1", "-bsf:v", "h264_metadata=aud=insert" });
                break;
            case "libopenh264":
                a.AddRange(new[] { "-profile:v", "constrained_baseline", "-bsf:v", "h264_metadata=aud=insert" });
                break;
            default:
                a.AddRange(new[] { "-rate_control", "cbr", "-bsf:v", "h264_metadata=aud=insert" });
                break;
        }
        a.AddRange(new[]
        {
            "-b:v", $"{c.BitrateKbps}k", "-maxrate", $"{c.BitrateKbps}k", "-bufsize", $"{c.BitrateKbps / 2}k",
            "-g", (c.Fps * 2).ToString(), "-bf", "0", "-f", "h264", "pipe:1",
        });
        return a;
    }

    public void Dispose()
    {
        try { if (!_proc.HasExited) _proc.Kill(entireProcessTree: true); } catch (InvalidOperationException) { }
        _proc.Dispose();
    }
}

// Splits an Annex B stream into access units. Each emitted message is [1 if it holds an IDR slice else 0] + the unit.
// The newest unit is held back until the next AUD arrives (up to one frame of delay).
public sealed class AccessUnitSplitter
{
    const int MaxBuffered = 4 * 1024 * 1024;
    byte[] _buf = new byte[256 * 1024];
    int _len;

    public List<byte[]> Push(ReadOnlySpan<byte> data)
    {
        if (_len + data.Length > _buf.Length) Array.Resize(ref _buf, Math.Max(_buf.Length * 2, _len + data.Length));
        data.CopyTo(_buf.AsSpan(_len));
        _len += data.Length;

        var result = new List<byte[]>();
        while (true)
        {
            int first = FindAud(0);
            if (first < 0) { if (_len > MaxBuffered) _len = 0; break; }
            int second = FindAud(first + 4);
            if (second < 0)
            {
                if (first > 0) Remove(first);
                if (_len > MaxBuffered) _len = 0;
                break;
            }
            result.Add(Pack(first, second));
            Remove(second);
        }
        return result;
    }

    void Remove(int count) { Buffer.BlockCopy(_buf, count, _buf, 0, _len - count); _len -= count; }

    int FindAud(int from)
    {
        for (int i = from; i + 4 < _len; i++)
            if (_buf[i] == 0 && _buf[i + 1] == 0 && _buf[i + 2] == 0 && _buf[i + 3] == 1 && (_buf[i + 4] & 0x1f) == 9)
                return i;
        return -1;
    }

    byte[] Pack(int start, int end)
    {
        var msg = new byte[1 + end - start];
        Buffer.BlockCopy(_buf, start, msg, 1, end - start);
        for (int i = start; i + 3 < end; i++)
            if (_buf[i] == 0 && _buf[i + 1] == 0 && _buf[i + 2] == 1 && (_buf[i + 3] & 0x1f) == 5) { msg[0] = 1; break; }
        return msg;
    }
}

// Reads the encoder output and sends frames as binary WebSocket messages. If the phone cannot keep up, frames are
// dropped until the next keyframe (dropping a delta frame alone would corrupt the picture) instead of building delay.
public sealed class VideoPump
{
    const int MaxQueued = 5;
    readonly IVideoSource _source;
    readonly Func<byte[], CancellationToken, ValueTask> _send;
    readonly Queue<byte[]> _pending = new();
    readonly object _gate = new();
    bool _needKey;

    public long Frames { get; private set; }
    public long Dropped { get; private set; }

    public VideoPump(IVideoSource source, Func<byte[], CancellationToken, ValueTask> send) { _source = source; _send = send; }

    public async Task RunAsync(CancellationToken ct)
    {
        var splitter = new AccessUnitSplitter();
        var wake = new SemaphoreSlim(0);
        var readerDone = false;

        var reader = Task.Run(async () =>
        {
            try
            {
                var chunk = new byte[64 * 1024];
                int n;
                while ((n = await _source.Output.ReadAsync(chunk, ct)) > 0)
                {
                    foreach (var au in splitter.Push(chunk.AsSpan(0, n)))
                    {
                        bool key = au[0] == 1;
                        lock (_gate)
                        {
                            if (_pending.Count >= MaxQueued) { _pending.Clear(); _needKey = true; Dropped++; }
                            if (_needKey && !key) { Dropped++; continue; }
                            if (key) _needKey = false;
                            _pending.Enqueue(au);
                        }
                        wake.Release();
                    }
                }
            }
            finally { lock (_gate) readerDone = true; wake.Release(); }
        }, ct);

        while (!ct.IsCancellationRequested)
        {
            byte[]? au;
            bool done;
            lock (_gate) { au = _pending.Count > 0 ? _pending.Dequeue() : null; done = readerDone; }
            if (au != null) { await _send(au, ct); Frames++; continue; }
            if (done) break;
            await wake.WaitAsync(ct);
        }
        ct.ThrowIfCancellationRequested();
        await reader; // surfaces read errors
    }
}
