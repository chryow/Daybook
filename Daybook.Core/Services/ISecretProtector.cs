namespace Daybook.Core.Services;

/// <summary>
/// Platform-agnostic secret protection abstraction. On Windows, backed by DPAPI
/// (CurrentUser scope); on non-Windows/tests, defaults to PassThroughSecretProtector
/// or a mock protector.
/// </summary>
public interface ISecretProtector
{
    bool IsProtected(string? value);
    string Protect(string plaintext);
    string Unprotect(string storedValue);
}

public sealed class PassThroughSecretProtector : ISecretProtector
{
    public static PassThroughSecretProtector Instance { get; } = new();

    private PassThroughSecretProtector()
    {
    }

    public bool IsProtected(string? value) => false;

    public string Protect(string plaintext) => plaintext ?? string.Empty;

    public string Unprotect(string storedValue) => storedValue ?? string.Empty;
}
