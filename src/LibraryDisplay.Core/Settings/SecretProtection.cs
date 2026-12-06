using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;

namespace LibraryDisplay.Core.Settings;

/// <summary>Encrypts small secrets (the Google Books API key) for storage in settings.json.</summary>
public interface ISecretProtector
{
    /// <summary>Returns a base64 blob that only <see cref="TryUnprotect"/> on this machine/user can read.</summary>
    string Protect(string secret);

    /// <summary>False when the blob is damaged or was written by another user or machine.</summary>
    bool TryUnprotect(string protectedBase64, out string secret);
}

/// <summary>Windows DPAPI, CurrentUser scope (spec §5, §8).</summary>
[SupportedOSPlatform("windows")]
public sealed class DpapiSecretProtector : ISecretProtector
{
    // Not a secret: separates our blobs from other DPAPI users of the same account.
    private static readonly byte[] Entropy = "LibraryDisplay.settings.v1"u8.ToArray();

    public string Protect(string secret)
    {
        ArgumentNullException.ThrowIfNull(secret);
        var bytes = ProtectedData.Protect(Encoding.UTF8.GetBytes(secret), Entropy, DataProtectionScope.CurrentUser);
        return Convert.ToBase64String(bytes);
    }

    public bool TryUnprotect(string protectedBase64, out string secret)
    {
        secret = string.Empty;
        if (string.IsNullOrWhiteSpace(protectedBase64))
        {
            return false;
        }

        try
        {
            var bytes = ProtectedData.Unprotect(Convert.FromBase64String(protectedBase64), Entropy, DataProtectionScope.CurrentUser);
            secret = Encoding.UTF8.GetString(bytes);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
        catch (CryptographicException)
        {
            return false;
        }
    }
}
