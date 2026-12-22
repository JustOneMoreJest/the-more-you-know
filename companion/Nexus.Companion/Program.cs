using Nexus.Companion;

// Nexus companion, foundation stage: settings, logging and ffmpeg checks only.
// It does not open any network port and does not stream yet.
//
//   NexusCompanion init  [--config <path>]   write a default settings file
//   NexusCompanion check [--config <path>]   validate settings and inspect ffmpeg
//   NexusCompanion serve [--config <path>]   run the pairing, sign-in and video server (no input yet)
static string? Arg(string[] a, string name) { var i = Array.IndexOf(a, name); return i >= 0 && i + 1 < a.Length ? a[i + 1] : null; }

var command = args.FirstOrDefault() ?? "help";
var configPath = Arg(args, "--config") ?? CompanionConfig.DefaultPath;
var log = new Log(CompanionConfig.DefaultDirectory);

switch (command)
{
    case "init":
        if (File.Exists(configPath)) { Console.WriteLine($"Config already exists: {configPath} (not overwritten)"); return 1; }
        new CompanionConfig().Save(configPath);
        Console.WriteLine($"Wrote default settings to {configPath}. Edit BindAddress (your Tailscale 100.x address) and FfmpegPath.");
        return 0;

    case "check":
    {
        CompanionConfig config;
        try { config = CompanionConfig.Load(configPath); }
        catch (Exception e) when (e is System.Text.Json.JsonException or InvalidDataException or IOException)
        { log.Error($"Could not read settings '{configPath}': {e.Message}"); return 1; }

        var problems = config.Validate();
        if (config.FfmpegPath == null) problems.Add("FfmpegPath is not set.");
        else
        {
            try
            {
                var report = await FfmpegInspector.InspectAsync(config.FfmpegPath);
                log.Info($"ffmpeg: {report.VersionLine}");
                log.Info($"ffmpeg file: {report.Path} sha256={report.Sha256}");
                log.Info($"ffmpeg licence: {(report.IsNonFree ? "NONFREE" : report.IsGpl ? "GPL" : "LGPL")}; selected encoder '{config.Encoder}' available: {report.Encoders.Contains(config.Encoder)}");
                problems.AddRange(FfmpegInspector.CheckAgainstConfig(report, config));
            }
            catch (Exception e) when (e is FileNotFoundException or TimeoutException or InvalidOperationException or System.ComponentModel.Win32Exception)
            { problems.Add($"Could not inspect ffmpeg: {e.Message}"); }
        }

        foreach (var p in problems) log.Warn(p);
        log.Info(problems.Count == 0 ? "All checks passed." : $"{problems.Count} problem(s) found.");
        return problems.Count == 0 ? 0 : 2;
    }

    case "serve":
        return await Serve.RunAsync(configPath, log);

    default:
        Console.WriteLine("Usage: NexusCompanion init|check|serve [--config <path>]");
        return command == "help" ? 0 : 1;
}
