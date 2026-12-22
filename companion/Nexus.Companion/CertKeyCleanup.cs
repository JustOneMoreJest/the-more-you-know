using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;

namespace Nexus.Companion;

// On Windows the TLS certificate key has to be imported into the user's key store while the server runs.
// This records the key's name so it can be deleted on shutdown, and at next start if the companion crashed.
public static class CertKeyCleanup
{
    public static string MarkerPath => Path.Combine(CompanionConfig.DefaultDirectory, "cert-key.marker");

    public static void Record(X509Certificate2 cert, string markerPath)
    {
        if (!OperatingSystem.IsWindows()) return;
        var name = KeyName(cert);
        if (name == null) return;
        Directory.CreateDirectory(Path.GetDirectoryName(markerPath)!);
        File.WriteAllText(markerPath, name);
    }

    // Returns true if a key was deleted. Never throws: cleanup problems must not stop the companion.
    public static bool DeleteRecorded(string markerPath, Action<string>? warn = null)
    {
        if (!OperatingSystem.IsWindows() || !File.Exists(markerPath)) return false;
        try
        {
            var name = File.ReadAllText(markerPath).Trim();
            var deleted = name.Length > 0 && DeleteKey(name);
            File.Delete(markerPath);
            return deleted;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or CryptographicException)
        {
            warn?.Invoke($"Could not remove the temporary certificate key: {e.Message}");
            return false;
        }
    }

    [SupportedOSPlatform("windows")]
    static string? KeyName(X509Certificate2 cert) =>
        cert.GetRSAPrivateKey() is RSACng rsa ? rsa.Key.UniqueName
        : cert.GetECDsaPrivateKey() is ECDsaCng ec ? ec.Key.UniqueName : null;

    [SupportedOSPlatform("windows")]
    static bool DeleteKey(string name)
    {
        if (!CngKey.Exists(name, CngProvider.MicrosoftSoftwareKeyStorageProvider, CngKeyOpenOptions.UserKey)) return false;
        using var key = CngKey.Open(name, CngProvider.MicrosoftSoftwareKeyStorageProvider, CngKeyOpenOptions.UserKey);
        key.Delete();
        return true;
    }
}
