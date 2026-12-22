using System.Security.Cryptography;

namespace Nexus.Companion;

public enum PairResult { Success, NoActiveCode, WrongCode, Expired, TooManyAttempts }

// One-time pairing codes. A code is started on the PC only, lives in memory, expires, works once,
// and is cancelled after too many wrong guesses. Wrong guesses count against the code, not the caller,
// so changing address or device does not reset the limit.
public sealed class PairingManager
{
    public static readonly TimeSpan CodeLifetime = TimeSpan.FromMinutes(5);
    public const int MaxWrongAttempts = 5;

    readonly TimeProvider _time;
    readonly DeviceStore _store;
    readonly object _lock = new();
    string? _code;
    DateTimeOffset _expires;
    int _wrong;

    public PairingManager(DeviceStore store, TimeProvider? time = null) { _store = store; _time = time ?? TimeProvider.System; }

    // Returns an 8-digit code formatted like 1234-5678. Starting a new one cancels the previous one.
    public string Start()
    {
        lock (_lock)
        {
            _code = RandomNumberGenerator.GetInt32(0, 100_000_000).ToString("D8");
            _expires = _time.GetUtcNow() + CodeLifetime;
            _wrong = 0;
            return Format(_code);
        }
    }

    public void Cancel() { lock (_lock) _code = null; }

    public (PairResult Result, string? DeviceId, string? Secret) Redeem(string? attempt, string? deviceName)
    {
        lock (_lock)
        {
            if (_code == null) return (PairResult.NoActiveCode, null, null);
            if (_time.GetUtcNow() >= _expires) { _code = null; return (PairResult.Expired, null, null); }

            var digits = new string((attempt ?? "").Where(char.IsDigit).ToArray());
            var ok = digits.Length == _code.Length &&
                     CryptographicOperations.FixedTimeEquals(System.Text.Encoding.ASCII.GetBytes(digits), System.Text.Encoding.ASCII.GetBytes(_code));
            if (!ok)
            {
                if (++_wrong >= MaxWrongAttempts) { _code = null; return (PairResult.TooManyAttempts, null, null); }
                return (PairResult.WrongCode, null, null);
            }

            _code = null; // single use
            var (device, secret) = _store.Add(deviceName ?? "Phone");
            return (PairResult.Success, device.Id, secret);
        }
    }

    static string Format(string c) => c[..4] + "-" + c[4..];
}
