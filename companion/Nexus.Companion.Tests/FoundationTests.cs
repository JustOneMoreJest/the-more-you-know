using Nexus.Companion;
using Xunit;

public class ConfigTests
{
    static CompanionConfig Good() => new() { BindAddress = "100.101.102.103" };

    [Fact] public void Defaults_with_tailscale_address_are_valid() => Assert.Empty(Good().Validate());

    [Fact] public void Missing_bind_address_is_reported() =>
        Assert.Contains(new CompanionConfig().Validate(), p => p.Contains("BindAddress is not set"));

    [Theory]
    [InlineData("0.0.0.0")]
    [InlineData("192.168.1.5")]
    [InlineData("100.63.255.255")]
    [InlineData("100.128.0.1")]
    public void Non_tailscale_bind_is_rejected_unless_allowed(string ip)
    {
        var c = new CompanionConfig { BindAddress = ip };
        Assert.NotEmpty(c.Validate());
        c.AllowNonTailscaleBind = true;
        Assert.Empty(c.Validate());
    }

    [Fact] public void Loopback_is_allowed() => Assert.Empty(new CompanionConfig { BindAddress = "127.0.0.1" }.Validate());

    [Fact] public void Libx264_requires_explicit_gpl_opt_in()
    {
        var c = Good(); c.Encoder = "libx264";
        Assert.NotEmpty(c.Validate());
        c.AllowGplFfmpeg = true;
        Assert.Empty(c.Validate());
    }

    [Fact] public void Unknown_encoder_and_bad_origin_and_ranges_are_rejected()
    {
        var c = Good(); c.Encoder = "rm -rf"; c.Fps = 99; c.AllowedOrigins = new() { "http://evil.example/x" };
        Assert.True(c.Validate().Count >= 3);
    }

    [Fact] public void Save_then_load_round_trips()
    {
        var path = Path.Combine(Path.GetTempPath(), "nexus-test-" + Guid.NewGuid().ToString("N"), "config.json");
        try
        {
            var c = Good(); c.Port = 9443; c.Save(path);
            var loaded = CompanionConfig.Load(path);
            Assert.Equal(9443, loaded.Port);
            Assert.Equal("100.101.102.103", loaded.BindAddress);
        }
        finally { Directory.Delete(Path.GetDirectoryName(path)!, true); }
    }
}

public class LogTests
{
    [Theory]
    [InlineData("GET /ws?t=0123456789abcdef0123456789abcdef HTTP/1.1")]
    [InlineData("Session token: 0123456789abcdef0123456789abcdef")]
    [InlineData("password=hunter2 ok")]
    public void Secrets_are_redacted(string line)
    {
        var r = Log.Redact(line);
        Assert.DoesNotContain("0123456789abcdef", r);
        Assert.DoesNotContain("hunter2", r);
        Assert.Contains("[redacted]", r);
    }

    [Fact] public void File_fingerprints_are_kept() =>
        Assert.Contains("sha256=" + new string('a', 64), Log.Redact("file sha256=" + new string('a', 64)));

    [Fact] public void Words_ending_in_t_are_not_mistaken_for_tokens() => Assert.Equal("Video ended (frames sent=1500, dropped=0)", Log.Redact("Video ended (frames sent=1500, dropped=0)"));
    [Fact] public void Ordinary_text_is_unchanged() => Assert.Equal("CONNECTED from 100.1.2.3", Log.Redact("CONNECTED from 100.1.2.3"));
}

public class FfmpegTests
{
    const string LgplConfig = "ffmpeg version n9.1\nconfiguration: --enable-version3 --enable-libopenh264 --disable-libx264";
    const string GplConfig = "ffmpeg version 7\nconfiguration: --enable-gpl --enable-libx264";

    [Fact] public void Licence_flags_are_detected()
    {
        Assert.False(FfmpegInspector.IsGplConfiguration(LgplConfig));
        Assert.True(FfmpegInspector.IsGplConfiguration(GplConfig));
        Assert.True(FfmpegInspector.IsNonFreeConfiguration("--enable-gpl --enable-nonfree"));
    }

    [Fact] public void Encoder_list_is_parsed()
    {
        const string text = " V....D libx264              libx264 H.264\n V....D h264_nvenc           NVIDIA NVENC\n A....D aac   AAC\n";
        var set = FfmpegInspector.ParseEncoders(text);
        Assert.Contains("libx264", set); Assert.Contains("h264_nvenc", set); Assert.DoesNotContain("aac", set);
    }

    static FfmpegReport Report(bool gpl, bool nonfree, params string[] enc) =>
        new("x", "00", "v", gpl, nonfree, new HashSet<string>(enc));

    [Fact] public void Gpl_and_nonfree_builds_are_refused_by_default()
    {
        var c = new CompanionConfig { BindAddress = "100.1.1.1", Encoder = "h264_nvenc" };
        Assert.Empty(FfmpegInspector.CheckAgainstConfig(Report(false, false, "h264_nvenc"), c));
        Assert.NotEmpty(FfmpegInspector.CheckAgainstConfig(Report(true, false, "h264_nvenc"), c));
        Assert.NotEmpty(FfmpegInspector.CheckAgainstConfig(Report(false, true, "h264_nvenc"), c));
        c.AllowGplFfmpeg = true;
        Assert.Empty(FfmpegInspector.CheckAgainstConfig(Report(true, false, "h264_nvenc"), c));
        Assert.NotEmpty(FfmpegInspector.CheckAgainstConfig(Report(false, true, "h264_nvenc"), c)); // nonfree never allowed
    }

    [Fact] public void Missing_encoder_is_reported() =>
        Assert.NotEmpty(FfmpegInspector.CheckAgainstConfig(Report(false, false, "libopenh264"), new CompanionConfig { Encoder = "h264_nvenc" }));
}
