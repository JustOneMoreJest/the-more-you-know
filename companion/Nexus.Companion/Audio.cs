using System.Text.Json;
using Concentus;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using NAudio.Wave.SampleProviders;

namespace Nexus.Companion;

// One thing the phone can listen to: an output device (what the PC is playing, "loopback") or a microphone.
public sealed record AudioDevice(string Id, string Name, string Kind, bool IsDefault);

public delegate ValueTask AudioFrameSender(ReadOnlyMemory<byte> frame, CancellationToken ct);

public interface IAudioBackend
{
    IReadOnlyList<AudioDevice> List();
    // Starts capturing one source. If muteLocal is true the PC's own speakers are silenced for as long as the session lives
    // (only meaningful for output devices). deviceId null means the default output.
    IAudioSession Open(string? deviceId, bool muteLocal);
}

public interface IAudioSession : IDisposable
{
    string DeviceName { get; }
    // Sends audio frames until cancelled. Each frame is [0x02][4-byte sequence, little endian][Opus packet, 20 ms of 48 kHz stereo].
    Task RunAsync(AudioFrameSender send, CancellationToken ct);
}

// A parsed and validated audio command from the phone.
public sealed record AudioCommand(string Action, string? DeviceId, bool PcOutput)
{
    public const byte FrameMarker = 0x02;
    public const int MaxDeviceIdLength = 200;

    public static bool IsAudio(JsonElement root) => root.TryGetProperty("type", out var t) && t.ValueKind == JsonValueKind.String && t.GetString() == "audio";

    // Returns null for anything unexpected (the connection is then closed by the caller).
    public static AudioCommand? Parse(JsonElement root)
    {
        if (!root.TryGetProperty("action", out var a) || a.ValueKind != JsonValueKind.String) return null;
        switch (a.GetString())
        {
            case "list": return new AudioCommand("list", null, true);
            case "stop": return new AudioCommand("stop", null, true);
            case "start":
                string? id = null;
                if (root.TryGetProperty("device", out var d))
                {
                    if (d.ValueKind == JsonValueKind.String) { id = d.GetString(); if (id is { Length: 0 or > MaxDeviceIdLength } || id!.Any(char.IsControl)) return null; }
                    else if (d.ValueKind != JsonValueKind.Null) return null;
                }
                // "pc" says whether the PC keeps playing the sound itself. It must be stated, never assumed.
                if (!root.TryGetProperty("pc", out var pc) || pc.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return null;
                return new AudioCommand("start", id, pc.GetBoolean());
            default: return null;
        }
    }
}

// Windows audio: WASAPI loopback / microphone capture with NAudio, Opus encoding with Concentus.
public sealed class WindowsAudioBackend : IAudioBackend
{
    readonly int _bitrate;
    public WindowsAudioBackend(int bitrateKbps) { _bitrate = bitrateKbps * 1000; MuteGuard.RestoreLeftover(); }

    public IReadOnlyList<AudioDevice> List()
    {
        using var en = new MMDeviceEnumerator();
        var list = new List<AudioDevice>();
        foreach (var (flow, kind) in new[] { (DataFlow.Render, "output"), (DataFlow.Capture, "input") })
        {
            var def = en.HasDefaultAudioEndpoint(flow, Role.Multimedia) ? en.GetDefaultAudioEndpoint(flow, Role.Multimedia).ID : "";
            foreach (var d in en.EnumerateAudioEndPoints(flow, DeviceState.Active)) list.Add(new AudioDevice(d.ID, d.FriendlyName, kind, d.ID == def));
        }
        return list;
    }

    public IAudioSession Open(string? deviceId, bool muteLocal)
    {
        using var en = new MMDeviceEnumerator();
        MMDevice device;
        try { device = deviceId == null ? en.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia) : en.GetDevice(deviceId); }
        catch (System.Runtime.InteropServices.COMException) { throw new FileNotFoundException("No such audio device."); }
        if (device.State != DeviceState.Active) throw new FileNotFoundException("That audio device is not active.");
        return new WindowsAudioSession(device, muteLocal && device.DataFlow == DataFlow.Render, _bitrate);
    }
}

sealed class WindowsAudioSession : IAudioSession
{
    const int Rate = 48000, Channels = 2, FrameMs = 20, FrameSamples = Rate / 1000 * FrameMs;
    readonly MMDevice _device;
    readonly int _bitrate;
    readonly MuteGuard? _guard;
    readonly IWaveIn _capture;
    readonly BufferedWaveProvider _buffer;
    readonly ISampleProvider _source;

    public string DeviceName { get; }

    public WindowsAudioSession(MMDevice device, bool muteLocal, int bitrate)
    {
        _device = device; _bitrate = bitrate; DeviceName = device.FriendlyName;
        _capture = device.DataFlow == DataFlow.Render ? new WasapiLoopbackCapture(device) : new WasapiCapture(device);
        _buffer = new BufferedWaveProvider(_capture.WaveFormat) { DiscardOnBufferOverflow = true, BufferDuration = TimeSpan.FromSeconds(1), ReadFully = false };
        _capture.DataAvailable += (_, e) => _buffer.AddSamples(e.Buffer, 0, e.BytesRecorded);
        ISampleProvider sp = _buffer.ToSampleProvider();
        if (sp.WaveFormat.Channels == 1) sp = new MonoToStereoSampleProvider(sp);
        else if (sp.WaveFormat.Channels > 2) sp = new MultiplexingSampleProvider(new[] { sp }, 2); // surround: only the first two channels are used
        if (sp.WaveFormat.SampleRate != Rate) sp = new WdlResamplingSampleProvider(sp, Rate);
        _source = sp;
        // Mute last, so a failure above never leaves the speakers silent.
        if (muteLocal) _guard = MuteGuard.Mute(device);
    }

    public async Task RunAsync(AudioFrameSender send, CancellationToken ct)
    {
        using var encoder = OpusCodecFactory.CreateEncoder(Rate, Channels, Concentus.Enums.OpusApplication.OPUS_APPLICATION_AUDIO);
        encoder.Bitrate = _bitrate;
        _capture.StartRecording();
        var floats = new float[FrameSamples * Channels];
        var pcm = new short[FrameSamples * Channels];
        var packet = new byte[4000];
        var frame = new byte[5 + packet.Length];
        frame[0] = AudioCommand.FrameMarker;
        uint seq = 0;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            while (!ct.IsCancellationRequested)
            {
                // Loopback delivers nothing while the PC is silent, so a short read is padded with silence to keep the timing steady.
                int got = _source.Read(floats, 0, floats.Length);
                Array.Clear(floats, got, floats.Length - got);
                for (int i = 0; i < floats.Length; i++) pcm[i] = (short)Math.Clamp((int)Math.Round(floats[i] * 32767f), short.MinValue, short.MaxValue);
                int n = encoder.Encode(pcm, FrameSamples, packet, packet.Length);
                BitConverter.TryWriteBytes(frame.AsSpan(1, 4), seq++);
                Buffer.BlockCopy(packet, 0, frame, 5, n);
                await send(frame.AsMemory(0, 5 + n), ct);
                var wait = (int)(seq * FrameMs - clock.ElapsedMilliseconds); // real-time pacing: frame number x 20 ms
                if (wait > 0) await Task.Delay(wait, ct);
            }
        }
        finally { try { _capture.StopRecording(); } catch (System.Runtime.InteropServices.COMException) { } }
    }

    public void Dispose()
    {
        _guard?.Dispose(); // speakers come back first
        _capture.Dispose();
        _device.Dispose();
    }
}

// Mutes one output device and always puts it back. The device is written to disk first, so a crash or a killed process
// is repaired the next time the companion starts. A device the user had already muted is left alone.
sealed class MuteGuard : IDisposable
{
    static readonly string RestoreFile = Path.Combine(CompanionConfig.DefaultDirectory, "audio-restore.json");
    bool _done;
    MuteGuard() { }

    public static MuteGuard? Mute(MMDevice device)
    {
        if (device.AudioEndpointVolume.Mute) return null;
        Directory.CreateDirectory(Path.GetDirectoryName(RestoreFile)!);
        File.WriteAllText(RestoreFile, JsonSerializer.Serialize(new { deviceId = device.ID }));
        device.AudioEndpointVolume.Mute = true;
        return new MuteGuard();
    }

    public static void RestoreLeftover()
    {
        try
        {
            if (!File.Exists(RestoreFile)) return;
            using var doc = JsonDocument.Parse(File.ReadAllText(RestoreFile));
            var id = doc.RootElement.GetProperty("deviceId").GetString();
            using var en = new MMDeviceEnumerator();
            en.GetDevice(id).AudioEndpointVolume.Mute = false;
            File.Delete(RestoreFile);
            Console.WriteLine("Restored the PC speakers (an earlier run left them muted).");
        }
        catch (Exception e) when (e is IOException or JsonException or System.Runtime.InteropServices.COMException or KeyNotFoundException or InvalidOperationException) { }
    }

    public void Dispose()
    {
        if (_done) return;
        _done = true;
        RestoreLeftover();
    }
}
