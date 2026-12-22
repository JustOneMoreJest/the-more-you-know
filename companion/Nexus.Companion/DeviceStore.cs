using System.Security.Cryptography;
using System.Text.Json;

namespace Nexus.Companion;

public sealed record Device(string Id, string Name, DateTimeOffset PairedAt, DateTimeOffset? LastSeen, bool Revoked, string SecretHash);

// Remembers paired phones. Only a SHA-256 fingerprint of each device secret is stored, never the secret itself.
// The secrets are 256-bit random values, so a plain fast hash is appropriate (unlike human passwords).
public sealed class DeviceStore
{
    static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    readonly string _path;
    readonly TimeProvider _time;
    readonly object _lock = new();
    List<Device> _devices;

    public DeviceStore(string path, TimeProvider? time = null)
    {
        _path = path;
        _time = time ?? TimeProvider.System;
        _devices = File.Exists(path) ? JsonSerializer.Deserialize<List<Device>>(File.ReadAllText(path)) ?? new() : new();
    }

    public static string Hash(string secret) =>
        Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(secret))).ToLowerInvariant();

    // Creates a device and returns its secret. The secret is shown to the phone once and cannot be recovered later.
    public (Device Device, string Secret) Add(string name)
    {
        name = Sanitize(name);
        var secret = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).Replace('+', '-').Replace('/', '_').TrimEnd('=');
        var device = new Device(Convert.ToHexString(RandomNumberGenerator.GetBytes(8)).ToLowerInvariant(), name,
                                _time.GetUtcNow(), null, false, Hash(secret));
        lock (_lock) { _devices.Add(device); Save(); }
        return (device, secret);
    }

    // Returns the device if the secret belongs to a non-revoked device; otherwise null.
    public Device? Authenticate(string? secret)
    {
        if (string.IsNullOrEmpty(secret) || secret.Length > 128) return null;
        var hash = System.Text.Encoding.ASCII.GetBytes(Hash(secret));
        lock (_lock)
        {
            Device? match = null;
            foreach (var d in _devices) // check all entries so timing does not reveal which one matched
                if (CryptographicOperations.FixedTimeEquals(hash, System.Text.Encoding.ASCII.GetBytes(d.SecretHash)) && !d.Revoked)
                    match = d;
            if (match == null) return null;
            var updated = match with { LastSeen = _time.GetUtcNow() };
            _devices[_devices.IndexOf(match)] = updated;
            Save();
            return updated;
        }
    }

    public IReadOnlyList<Device> List() { lock (_lock) return _devices.ToList(); }

    public bool Revoke(string id)
    {
        lock (_lock)
        {
            var i = _devices.FindIndex(d => d.Id == id);
            if (i < 0 || _devices[i].Revoked) return false;
            _devices[i] = _devices[i] with { Revoked = true };
            Save();
            return true;
        }
    }

    static string Sanitize(string name)
    {
        var clean = new string((name ?? "").Where(c => !char.IsControl(c)).ToArray()).Trim();
        if (clean.Length == 0) clean = "Phone";
        return clean.Length > 40 ? clean[..40] : clean;
    }

    void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_path))!);
        var tmp = _path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(_devices, Json));
        File.Move(tmp, _path, overwrite: true); // replace in one step so a crash cannot leave a half-written file
    }
}
