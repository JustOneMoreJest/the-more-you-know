using System.Security.Cryptography.X509Certificates;
using Microsoft.AspNetCore.Builder;

namespace Nexus.Companion;

// The `serve` command: starts the server and reads simple commands from the console.
static class Serve
{
    public static async Task<int> RunAsync(string configPath, Log log)
    {
        CompanionConfig config;
        try { config = CompanionConfig.Load(configPath); }
        catch (Exception e) when (e is System.Text.Json.JsonException or InvalidDataException or IOException)
        { log.Error($"Could not read settings '{configPath}': {e.Message}"); return 1; }

        var problems = config.Validate();
        if (problems.Count > 0) { foreach (var p in problems) log.Warn(p); log.Error("Fix the settings above, then run `check`."); return 2; }

        var loopback = System.Net.IPAddress.IsLoopback(System.Net.IPAddress.Parse(config.BindAddress!));
        if (config.CertPath == null && !loopback)
        { log.Error("CertPath and KeyPath are required unless BindAddress is 127.0.0.1. Phones need HTTPS (wss) to connect."); return 2; }

        if (CertKeyCleanup.DeleteRecorded(CertKeyCleanup.MarkerPath, log.Warn)) log.Info("Removed a certificate key left by an earlier run");
        X509Certificate2? cert = null;
        try { if (config.CertPath != null) cert = CompanionServer.LoadCertificate(config.CertPath, config.KeyPath!); }
        catch (Exception e) when (e is System.Security.Cryptography.CryptographicException or IOException or ArgumentException)
        { log.Error($"Could not load the certificate: {e.Message}"); return 2; }
        if (cert != null) CertKeyCleanup.Record(cert, CertKeyCleanup.MarkerPath);

        var store = new DeviceStore(Path.Combine(CompanionConfig.DefaultDirectory, "devices.json"));
        var pairing = new PairingManager(store);
        VideoSourceFactory? video = null;
        if (config.FfmpegPath == null) log.Warn("FfmpegPath is not set: video is disabled.");
        else
        {
            try
            {
                var report = await FfmpegInspector.InspectAsync(config.FfmpegPath);
                var ffmpegProblems = FfmpegInspector.CheckAgainstConfig(report, config);
                foreach (var p in ffmpegProblems) log.Warn(p);
                if (ffmpegProblems.Count == 0) video = () => new FfmpegVideoSource(config, log);
                else log.Warn("Video is disabled until the ffmpeg problems above are fixed.");
            }
            catch (Exception e) when (e is FileNotFoundException or TimeoutException or InvalidOperationException or System.ComponentModel.Win32Exception)
            { log.Warn($"Could not inspect ffmpeg ({e.Message}): video is disabled."); }
        }
        IInputInjector? input = config.AllowInput && OperatingSystem.IsWindows() ? new WindowsInputInjector(config.Width) : null;
        IAudioBackend? audio = config.AllowAudio && OperatingSystem.IsWindows() ? new WindowsAudioBackend(config.AudioBitrateKbps) : null;
        // If the process is killed or crashes while the PC speakers are muted for the phone, put them back.
        if (audio != null) AppDomain.CurrentDomain.ProcessExit += (_, _) => MuteGuard.RestoreLeftover();
        var server = new CompanionServer(config, store, pairing, log, video, input, audio);
        var app = server.Build(cert);
        await app.StartAsync();
        log.Info($"Listening on {(cert != null ? "wss" : "ws")}://{config.BindAddress}:{config.Port}/ws ({(video != null ? $"video: {config.Encoder} {config.Width}px {config.Fps} fps" : "video disabled")}; remote input {(input != null ? "on" : "off")}; audio {(audio != null ? $"on ({config.AudioBitrateKbps} kbps)" : "off")})");
        Console.WriteLine("Commands: pair | list | revoke <id> | disconnect | quit");

        using var hotkey = EmergencyHotkey.TryStart(() =>
        {
            var dropped = server.DisconnectActive();
            log.Warn($"Emergency hotkey pressed ({(dropped ? "phone disconnected" : "nobody was connected")})");
            Console.WriteLine(dropped ? "Emergency hotkey: phone disconnected." : "Emergency hotkey: nobody was connected.");
        }, log.Warn);
        if (hotkey != null) Console.WriteLine($"Emergency disconnect hotkey: {EmergencyHotkey.Description} (works from any window)");

        using var quit = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; quit.Cancel(); };

        while (!quit.IsCancellationRequested)
        {
            var line = await Task.Run(() => Console.ReadLine(), quit.Token).ConfigureAwait(false);
            if (line == null) break;
            var parts = line.Trim().Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) continue;
            switch (parts[0].ToLowerInvariant())
            {
                case "pair":
                    // The code is shown only here, never written to the log file.
                    Console.WriteLine($"Pairing code: {pairing.Start()}  (valid {PairingManager.CodeLifetime.TotalMinutes:0} minutes, one use)");
                    log.Info("Pairing code started");
                    break;
                case "list":
                    foreach (var d in store.List())
                        Console.WriteLine($"{d.Id}  {d.Name}  paired {d.PairedAt:yyyy-MM-dd}  last seen {(d.LastSeen?.ToString("yyyy-MM-dd HH:mm") ?? "never")}{(d.Revoked ? "  REVOKED" : "")}");
                    break;
                case "revoke":
                    if (parts.Length < 2) { Console.WriteLine("Usage: revoke <id>"); break; }
                    var id = parts[1].Trim();
                    if (store.Revoke(id)) { log.Info($"Device {id} revoked"); server.DisconnectDevice(id); Console.WriteLine("Revoked."); }
                    else Console.WriteLine("No such active device.");
                    break;
                case "disconnect":
                    Console.WriteLine(server.DisconnectActive() ? "Disconnected." : "Nobody is connected.");
                    break;
                case "quit": quit.Cancel(); break;
                default: Console.WriteLine("Commands: pair | list | revoke <id> | disconnect | quit"); break;
            }
        }

        await app.StopAsync();
        if (cert != null)
        {
            cert.Dispose();
            if (CertKeyCleanup.DeleteRecorded(CertKeyCleanup.MarkerPath, log.Warn)) log.Info("Removed the temporary certificate key");
        }
        return 0;
    }
}
