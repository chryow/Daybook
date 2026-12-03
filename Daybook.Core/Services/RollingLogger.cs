using System.Text;

namespace Daybook.Core.Services;

public sealed class RollingLogger
{
    private readonly object _gate = new();
    private readonly string _logFilePath;
    private readonly string _crashLogFilePath;
    private readonly long _maxBytes;

    public RollingLogger(string logsDirectory, long maxBytes = 1024 * 1024)
    {
        Directory.CreateDirectory(logsDirectory);
        _logFilePath = Path.Combine(logsDirectory, "daybook.log");
        _crashLogFilePath = Path.Combine(logsDirectory, "crash.log");
        _maxBytes = Math.Max(64 * 1024, maxBytes);
    }

    public string LogFilePath => _logFilePath;
    public string CrashLogFilePath => _crashLogFilePath;

    public void Info(string message) => WriteLine("INFO", message);

    public void Warn(string message) => WriteLine("WARN", message);

    public void Error(string message, Exception? ex = null)
    {
        string full = ex is null ? message : $"{message}{Environment.NewLine}{ex}";
        WriteLine("ERROR", full);
    }

    public void Crash(string context, Exception ex)
    {
        string entry = $"[{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss zzz}] CRASH ({context}){Environment.NewLine}{ex}{Environment.NewLine}{new string('-', 72)}{Environment.NewLine}";
        lock (_gate)
        {
            try
            {
                File.AppendAllText(_crashLogFilePath, entry, Encoding.UTF8);
            }
            catch
            {
                // Best-effort crash logging.
            }
        }

        WriteLine("CRASH", $"{context}: {ex.Message}");
    }

    private void WriteLine(string level, string message)
    {
        string line = $"[{DateTimeOffset.Now:yyyy-MM-dd HH:mm:ss}] [{level}] {message}{Environment.NewLine}";
        lock (_gate)
        {
            try
            {
                RotateIfNeeded();
                File.AppendAllText(_logFilePath, line, Encoding.UTF8);
            }
            catch
            {
                // Best-effort logging.
            }
        }
    }

    private void RotateIfNeeded()
    {
        if (!File.Exists(_logFilePath))
        {
            return;
        }

        var info = new FileInfo(_logFilePath);
        if (info.Length < _maxBytes)
        {
            return;
        }

        string archivePath = _logFilePath + ".1";
        if (File.Exists(archivePath))
        {
            File.Delete(archivePath);
        }

        File.Move(_logFilePath, archivePath);
    }
}
