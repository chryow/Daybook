using Daybook.Core.Models;

namespace Daybook.Core.Services;

public sealed class DeskTimerState
{
    private DateTimeOffset? _endTimeUtc;
    private TimeSpan _pausedRemaining = TimeSpan.Zero;
    private bool _completionNotified;

    public bool IsRunning => _endTimeUtc.HasValue;
    public bool IsPaused => !_endTimeUtc.HasValue && _pausedRemaining > TimeSpan.Zero;
    public bool HasActiveTimer => IsRunning || IsPaused;
    public string Label { get; private set; } = string.Empty;
    public TimeSpan InitialDuration { get; private set; } = TimeSpan.Zero;

    public void Start(TimeSpan duration, string? label = null, DateTimeOffset? nowUtc = null)
    {
        if (duration <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(duration), "Duration must be positive.");
        }

        DateTimeOffset now = nowUtc ?? DateTimeOffset.UtcNow;
        InitialDuration = duration;
        Label = label?.Trim() ?? string.Empty;
        _pausedRemaining = TimeSpan.Zero;
        _endTimeUtc = now + duration;
        _completionNotified = false;
    }

    public void Pause(DateTimeOffset? nowUtc = null)
    {
        if (!_endTimeUtc.HasValue)
        {
            return;
        }

        TimeSpan remaining = GetRemaining(nowUtc);
        _endTimeUtc = null;
        _pausedRemaining = remaining > TimeSpan.Zero ? remaining : TimeSpan.Zero;
    }

    public void Resume(DateTimeOffset? nowUtc = null)
    {
        if (_endTimeUtc.HasValue || _pausedRemaining <= TimeSpan.Zero)
        {
            return;
        }

        DateTimeOffset now = nowUtc ?? DateTimeOffset.UtcNow;
        _endTimeUtc = now + _pausedRemaining;
        _pausedRemaining = TimeSpan.Zero;
        _completionNotified = false;
    }

    public void Reset()
    {
        _endTimeUtc = null;
        _pausedRemaining = TimeSpan.Zero;
        InitialDuration = TimeSpan.Zero;
        Label = string.Empty;
        _completionNotified = false;
    }

    public TimeSpan GetRemaining(DateTimeOffset? nowUtc = null)
    {
        if (_endTimeUtc.HasValue)
        {
            DateTimeOffset now = nowUtc ?? DateTimeOffset.UtcNow;
            TimeSpan rem = _endTimeUtc.Value - now;
            return rem > TimeSpan.Zero ? rem : TimeSpan.Zero;
        }

        return _pausedRemaining;
    }

    public bool CheckJustCompleted(DateTimeOffset? nowUtc = null)
    {
        if (!_endTimeUtc.HasValue || _completionNotified)
        {
            return false;
        }

        DateTimeOffset now = nowUtc ?? DateTimeOffset.UtcNow;
        if (now >= _endTimeUtc.Value)
        {
            _completionNotified = true;
            _endTimeUtc = null;
            _pausedRemaining = TimeSpan.Zero;
            return true;
        }

        return false;
    }

    public static string FormatCountdown(TimeSpan remaining)
    {
        if (remaining < TimeSpan.Zero)
        {
            remaining = TimeSpan.Zero;
        }

        int totalSeconds = (int)Math.Ceiling(remaining.TotalSeconds);
        int hours = totalSeconds / 3600;
        int minutes = (totalSeconds % 3600) / 60;
        int seconds = totalSeconds % 60;

        return hours > 0
            ? $"{hours:D2}:{minutes:D2}:{seconds:D2}"
            : $"{minutes:D2}:{seconds:D2}";
    }

    public static bool TryParseDuration(string input, out TimeSpan duration)
    {
        duration = TimeSpan.Zero;
        if (string.IsNullOrWhiteSpace(input))
        {
            return false;
        }

        string trimmed = input.Trim().ToLowerInvariant();

        // MM:SS or HH:MM:SS
        if (trimmed.Contains(':'))
        {
            string[] parts = trimmed.Split(':');
            if (parts.Length == 2 &&
                int.TryParse(parts[0], out int mins) &&
                int.TryParse(parts[1], out int secs) &&
                mins >= 0 && secs >= 0 && secs < 60)
            {
                duration = new TimeSpan(0, mins, secs);
                return duration > TimeSpan.Zero;
            }

            if (parts.Length == 3 &&
                int.TryParse(parts[0], out int hrs) &&
                int.TryParse(parts[1], out int m) &&
                int.TryParse(parts[2], out int s) &&
                hrs >= 0 && m >= 0 && m < 60 && s >= 0 && s < 60)
            {
                duration = new TimeSpan(hrs, m, s);
                return duration > TimeSpan.Zero;
            }

            return false;
        }

        // Plain integer minutes (e.g. "25")
        if (int.TryParse(trimmed, out int plainMinutes) && plainMinutes > 0)
        {
            duration = TimeSpan.FromMinutes(plainMinutes);
            return true;
        }

        // Compact units: 25m, 1h30m, 45s, 2h
        int index = 0;
        TimeSpan total = TimeSpan.Zero;
        bool parsedAny = false;
        while (index < trimmed.Length)
        {
            int numStart = index;
            while (index < trimmed.Length && char.IsDigit(trimmed[index]))
            {
                index++;
            }

            if (index == numStart || index >= trimmed.Length)
            {
                return false;
            }

            if (!int.TryParse(trimmed[numStart..index], out int amount) || amount <= 0)
            {
                return false;
            }

            int unitStart = index;
            while (index < trimmed.Length && char.IsLetter(trimmed[index]))
            {
                index++;
            }

            string unit = trimmed[unitStart..index];
            switch (unit)
            {
                case "h" or "hr" or "hrs" or "hour" or "hours":
                    total += TimeSpan.FromHours(amount);
                    parsedAny = true;
                    break;
                case "m" or "min" or "mins" or "minute" or "minutes":
                    total += TimeSpan.FromMinutes(amount);
                    parsedAny = true;
                    break;
                case "s" or "sec" or "secs" or "second" or "seconds":
                    total += TimeSpan.FromSeconds(amount);
                    parsedAny = true;
                    break;
                default:
                    return false;
            }
        }

        if (parsedAny && total > TimeSpan.Zero)
        {
            duration = total;
            return true;
        }

        return false;
    }
}

public sealed class StayAwakeState
{
    private DateTimeOffset? _expiresAtUtc;

    public StayAwakeMode Mode { get; private set; } = StayAwakeMode.Off;

    public bool IsActive => Mode != StayAwakeMode.Off;

    public void SetMode(StayAwakeMode mode, DateTimeOffset? nowUtc = null)
    {
        DateTimeOffset now = nowUtc ?? DateTimeOffset.UtcNow;
        Mode = mode;
        _expiresAtUtc = mode switch
        {
            StayAwakeMode.Off => null,
            StayAwakeMode.Indefinite => null,
            StayAwakeMode.Minutes30 => now.AddMinutes(30),
            StayAwakeMode.Minutes60 => now.AddMinutes(60),
            StayAwakeMode.Hours2 => now.AddHours(2),
            _ => null
        };
    }

    public TimeSpan? GetRemaining(DateTimeOffset? nowUtc = null)
    {
        if (Mode == StayAwakeMode.Off || _expiresAtUtc is null)
        {
            return null;
        }

        DateTimeOffset now = nowUtc ?? DateTimeOffset.UtcNow;
        TimeSpan rem = _expiresAtUtc.Value - now;
        return rem > TimeSpan.Zero ? rem : TimeSpan.Zero;
    }

    public bool CheckJustExpired(DateTimeOffset? nowUtc = null)
    {
        if (Mode == StayAwakeMode.Off || _expiresAtUtc is null)
        {
            return false;
        }

        DateTimeOffset now = nowUtc ?? DateTimeOffset.UtcNow;
        if (now >= _expiresAtUtc.Value)
        {
            Mode = StayAwakeMode.Off;
            _expiresAtUtc = null;
            return true;
        }

        return false;
    }
}
