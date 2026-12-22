using System.Text.RegularExpressions;

namespace Nexus.Companion;

// Small file logger. Secrets (session tokens, long hex/base64-like strings) are masked before anything is written.
public sealed class Log
{
    const long MaxBytes = 1_000_000;
    static readonly Regex TokenParam = new(@"(?i)([?&]?\b(?:t|token|key|secret|password)=)[^&\s""']+", RegexOptions.Compiled);
    static readonly Regex LongHex = new(@"(?<!sha256=)\b[0-9a-fA-F]{24,}\b", RegexOptions.Compiled);

    readonly string _path;
    readonly object _lock = new();

    public Log(string directory)
    {
        Directory.CreateDirectory(directory);
        _path = Path.Combine(directory, "companion.log");
    }

    public static string Redact(string text)
    {
        text = TokenParam.Replace(text, "$1[redacted]");
        return LongHex.Replace(text, "[redacted]");
    }

    public void Info(string message) => Write("INFO", message);
    public void Warn(string message) => Write("WARN", message);
    public void Error(string message) => Write("ERROR", message);

    void Write(string level, string message)
    {
        var line = $"{DateTime.UtcNow:yyyy-MM-dd HH:mm:ss}Z {level} {Redact(message).ReplaceLineEndings(" ")}";
        Console.WriteLine(line);
        lock (_lock)
        {
            try
            {
                if (File.Exists(_path) && new FileInfo(_path).Length > MaxBytes)
                    File.Move(_path, _path + ".1", overwrite: true);
                File.AppendAllText(_path, line + Environment.NewLine);
            }
            catch (IOException) { /* logging must never crash the app */ }
            catch (UnauthorizedAccessException) { }
        }
    }
}
