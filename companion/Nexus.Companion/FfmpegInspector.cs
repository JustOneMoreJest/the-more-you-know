using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace Nexus.Companion;

public sealed record FfmpegReport(
    string Path, string Sha256, string VersionLine, bool IsGpl, bool IsNonFree, IReadOnlySet<string> Encoders);

// Looks at an ffmpeg program before we ever use it. ffmpeg is run only with fixed arguments chosen here.
public static class FfmpegInspector
{
    static readonly Regex EncoderLine = new(@"^\s*V\S*\s+(\S+)", RegexOptions.Multiline | RegexOptions.Compiled);

    public static bool IsGplConfiguration(string versionOutput) => versionOutput.Contains("--enable-gpl", StringComparison.Ordinal);
    public static bool IsNonFreeConfiguration(string versionOutput) => versionOutput.Contains("--enable-nonfree", StringComparison.Ordinal);

    public static IReadOnlySet<string> ParseEncoders(string encodersOutput)
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        foreach (Match m in EncoderLine.Matches(encodersOutput)) set.Add(m.Groups[1].Value);
        return set;
    }

    public static async Task<FfmpegReport> InspectAsync(string path, CancellationToken ct = default)
    {
        if (!File.Exists(path)) throw new FileNotFoundException($"ffmpeg not found at '{path}'. Set FfmpegPath in the config file.");
        var version = await RunAsync(path, new[] { "-hide_banner", "-version" }, ct);
        var encoders = await RunAsync(path, new[] { "-hide_banner", "-encoders" }, ct);
        string sha;
        await using (var fs = File.OpenRead(path)) sha = Convert.ToHexString(await SHA256.HashDataAsync(fs, ct)).ToLowerInvariant();
        var firstLine = version.Split('\n', 2)[0].Trim();
        return new FfmpegReport(Path.GetFullPath(path), sha, firstLine, IsGplConfiguration(version), IsNonFreeConfiguration(version), ParseEncoders(encoders));
    }

    static async Task<string> RunAsync(string exe, string[] args, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(exe) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true };
        foreach (var a in args) psi.ArgumentList.Add(a);
        using var p = Process.Start(psi) ?? throw new InvalidOperationException("Could not start ffmpeg.");
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        var stdout = p.StandardOutput.ReadToEndAsync(timeout.Token);
        var stderr = p.StandardError.ReadToEndAsync(timeout.Token);
        try { await p.WaitForExitAsync(timeout.Token); }
        catch (OperationCanceledException) { try { p.Kill(true); } catch { } throw new TimeoutException("ffmpeg did not answer within 15 seconds."); }
        return await stdout + await stderr;
    }

    // Decides whether this ffmpeg may be used with this configuration. Returns problems; empty means OK.
    public static List<string> CheckAgainstConfig(FfmpegReport r, CompanionConfig c)
    {
        var problems = new List<string>();
        if (r.IsNonFree) problems.Add("This ffmpeg is a 'nonfree' build, which cannot be redistributed. Not allowed.");
        if (r.IsGpl && !c.AllowGplFfmpeg) problems.Add("This ffmpeg is a GPL build. Use an LGPL build, or set AllowGplFfmpeg if you installed it yourself.");
        if (!r.Encoders.Contains(c.Encoder)) problems.Add($"This ffmpeg does not list the encoder '{c.Encoder}'.");
        return problems;
    }
}
