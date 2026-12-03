using System.Security.Cryptography;
using System.Text;
using Daybook.Core.Services;

namespace Daybook.Native;

/// <summary>
/// Windows DPAPI (CurrentUser scope) implementation of ISecretProtector.
/// Stored format: "dpapi:v1:<base64>". Legacy plaintext strings are read seamlessly
/// and upgraded to encrypted ciphertext on the next save.
/// </summary>
internal sealed class DpapiSecretProtector : ISecretProtector
{
    public const string Prefix = "dpapi:v1:";
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("Daybook.Settings.Secret.v1");

    public bool IsProtected(string? value) =>
        !string.IsNullOrEmpty(value) && value.StartsWith(Prefix, StringComparison.Ordinal);

    public string Protect(string plaintext)
    {
        if (string.IsNullOrEmpty(plaintext))
        {
            return string.Empty;
        }

        if (IsProtected(plaintext))
        {
            return plaintext;
        }

        byte[] raw = Encoding.UTF8.GetBytes(plaintext);
        try
        {
            byte[] encrypted = ProtectedData.Protect(raw, Entropy, DataProtectionScope.CurrentUser);
            return Prefix + Convert.ToBase64String(encrypted);
        }
        finally
        {
            Array.Clear(raw, 0, raw.Length);
        }
    }

    public string Unprotect(string storedValue)
    {
        if (string.IsNullOrEmpty(storedValue))
        {
            return string.Empty;
        }

        // Legacy plaintext key — return as-is so SettingsManager migrates it cleanly.
        if (!IsProtected(storedValue))
        {
            return storedValue;
        }

        try
        {
            byte[] cipher = Convert.FromBase64String(storedValue[Prefix.Length..]);
            byte[] raw = ProtectedData.Unprotect(cipher, Entropy, DataProtectionScope.CurrentUser);
            try
            {
                return Encoding.UTF8.GetString(raw);
            }
            finally
            {
                Array.Clear(raw, 0, raw.Length);
            }
        }
        catch
        {
            // If settings.json was moved to another Windows user/machine, fail closed without crashing.
            return string.Empty;
        }
    }
}
