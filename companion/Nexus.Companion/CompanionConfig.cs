using System.Net;
using System.Text.Json;

namespace Nexus.Companion;

// Settings file for the companion. Everything has a safe default; anything invalid is reported, never silently "fixed".
public sealed class CompanionConfig
{
    public static readonly string[] AllowedEncoders = { "libopenh264", "h264_nvenc", "libx264", "h264_mf" };
    public const string PagesOrigin = "https://justonemorejest.github.io";

    // The Tailscale address of this PC (100.x.y.z). There is deliberately no default: the owner must choose it.
    public string? BindAddress { get; set; }
    public int Port { get; set; } = 8443;
    public string? CertPath { get; set; }
    public string? KeyPath { get; set; }
    public string? FfmpegPath { get; set; }
    public string Encoder { get; set; } = "libopenh264";
    public int Width { get; set; } = 1280;
    public int Fps { get; set; } = 30;
    public int BitrateKbps { get; set; } = 4000;
    public List<string> AllowedOrigins { get; set; } = new() { PagesOrigin };

    // Off by default. Turn on only if you installed a GPL ffmpeg (for libx264) yourself and accept its licence.
    public bool AllowGplFfmpeg { get; set; }
    // Lets a paired phone move the mouse and click. Turn off for a view-only companion.
    public bool AllowInput { get; set; } = true;
    // Lets a paired phone listen to PC audio (and, if it chooses, silence the PC speakers meanwhile). Turn off to disable audio entirely.
    public bool AllowAudio { get; set; } = true;
    // Opus bitrate for PC audio. 128 sounds crisp at about 58 MB per hour.
    public int AudioBitrateKbps { get; set; } = 128;
    // Off by default. Allows binding to non-Tailscale addresses (e.g. 0.0.0.0), which exposes the PC to the local network.
    public bool AllowNonTailscaleBind { get; set; }

    static readonly JsonSerializerOptions Json = new() { WriteIndented = true, PropertyNameCaseInsensitive = true };

    public static string DefaultDirectory =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NexusCompanion");
    public static string DefaultPath => Path.Combine(DefaultDirectory, "config.json");

    public static CompanionConfig Load(string path)
    {
        if (!File.Exists(path)) return new CompanionConfig();
        return JsonSerializer.Deserialize<CompanionConfig>(File.ReadAllText(path), Json)
               ?? throw new InvalidDataException("Config file is empty.");
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllText(path, JsonSerializer.Serialize(this, Json));
    }

    // Returns human-readable problems. An empty list means the settings are usable.
    public List<string> Validate()
    {
        var problems = new List<string>();

        if (string.IsNullOrWhiteSpace(BindAddress))
            problems.Add("BindAddress is not set. Set it to this PC's Tailscale address (starts with 100.).");
        else if (!IPAddress.TryParse(BindAddress, out var ip))
            problems.Add($"BindAddress '{BindAddress}' is not a valid IP address.");
        else if (!AllowNonTailscaleBind && !IsTailscale(ip) && !IPAddress.IsLoopback(ip))
            problems.Add($"BindAddress {BindAddress} is not a Tailscale (100.64.0.0/10) or loopback address. " +
                         "Binding elsewhere can expose this PC to your local network. Set AllowNonTailscaleBind only if you understand this.");

        if (Port is < 1024 or > 65535) problems.Add("Port must be between 1024 and 65535.");
        if (!AllowedEncoders.Contains(Encoder)) problems.Add($"Encoder must be one of: {string.Join(", ", AllowedEncoders)}.");
        if (Encoder == "libx264" && !AllowGplFfmpeg)
            problems.Add("libx264 needs a GPL ffmpeg. Set AllowGplFfmpeg only if you installed that ffmpeg yourself.");
        if (Width is < 160 or > 3840) problems.Add("Width must be between 160 and 3840.");
        if (Fps is < 1 or > 30) problems.Add("Fps must be between 1 and 30.");
        if (BitrateKbps is < 100 or > 20000) problems.Add("BitrateKbps must be between 100 and 20000.");
        if (AudioBitrateKbps is < 16 or > 510) problems.Add("AudioBitrateKbps must be between 16 and 510.");
        if (AllowedOrigins.Count == 0) problems.Add("AllowedOrigins must contain at least one origin.");
        foreach (var o in AllowedOrigins)
            if (!Uri.TryCreate(o, UriKind.Absolute, out var u) || u.Scheme != Uri.UriSchemeHttps || u.AbsolutePath != "/")
                problems.Add($"Allowed origin '{o}' must look like https://host with no path.");
        if ((CertPath == null) != (KeyPath == null)) problems.Add("Set both CertPath and KeyPath, or neither.");

        return problems;
    }

    public static bool IsTailscale(IPAddress ip)
    {
        var b = ip.GetAddressBytes();
        return b.Length == 4 && b[0] == 100 && b[1] >= 64 && b[1] <= 127;
    }
}
