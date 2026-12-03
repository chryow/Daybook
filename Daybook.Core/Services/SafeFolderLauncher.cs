using System.Diagnostics;

namespace Daybook.Core.Services;

/// <summary>
/// Builds a safe explorer.exe ProcessStartInfo using ArgumentList and UseShellExecute = false,
/// rejecting executables, URLs, or non-directory paths.
/// </summary>
public static class SafeFolderLauncher
{
    public static bool TryBuildExplorerStartInfo(
        string? directoryPath,
        out ProcessStartInfo? startInfo,
        out string? error,
        bool createIfMissing = false)
    {
        startInfo = null;
        error = null;

        if (string.IsNullOrWhiteSpace(directoryPath))
        {
            error = "Directory path cannot be empty.";
            return false;
        }

        string trimmed = directoryPath.Trim();

        // Reject URI schemes (e.g. http://, https://, file://, ms-settings:)
        if (Uri.TryCreate(trimmed, UriKind.Absolute, out Uri? uri) && !uri.IsFile)
        {
            error = "URLs and non-filesystem schemes cannot be opened as a folder.";
            return false;
        }

        // Reject paths with embedded control characters or quotes
        if (trimmed.Any(c => char.IsControl(c) || c == '"'))
        {
            error = "Directory path contains invalid characters.";
            return false;
        }

        string fullPath;
        try
        {
            fullPath = Path.GetFullPath(trimmed);
        }
        catch (Exception ex)
        {
            error = $"Invalid directory path: {ex.Message}";
            return false;
        }

        // Never open an existing file (such as an .exe, .bat, or .cmd)
        if (File.Exists(fullPath))
        {
            error = "Target path points to a file rather than a directory.";
            return false;
        }

        if (createIfMissing && !Directory.Exists(fullPath))
        {
            Directory.CreateDirectory(fullPath);
        }

        if (!Directory.Exists(fullPath))
        {
            error = "Directory does not exist.";
            return false;
        }

        var psi = new ProcessStartInfo
        {
            FileName = "explorer.exe",
            UseShellExecute = false
        };
        psi.ArgumentList.Add(fullPath);

        startInfo = psi;
        return true;
    }
}
