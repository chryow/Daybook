using Daybook.Core.Models;
using Daybook.Core.Services;

namespace Daybook.Native;

internal sealed class StayAwakeManager : IDisposable
{
    private readonly StayAwakeState _state = new();
    private bool _disposed;

    public StayAwakeMode Mode => _state.Mode;
    public bool IsActive => _state.IsActive;

    public event Action? StateChanged;

    public void SetMode(StayAwakeMode mode)
    {
        _state.SetMode(mode, DateTimeOffset.UtcNow);
        ApplyExecutionState(_state.IsActive);
        StateChanged?.Invoke();
    }

    public void Toggle(StayAwakeMode defaultActiveMode = StayAwakeMode.Indefinite)
    {
        if (_state.IsActive)
        {
            Disable();
        }
        else
        {
            SetMode(defaultActiveMode == StayAwakeMode.Off ? StayAwakeMode.Indefinite : defaultActiveMode);
        }
    }

    public void Disable()
    {
        bool wasActive = _state.IsActive;
        _state.SetMode(StayAwakeMode.Off, DateTimeOffset.UtcNow);
        ResetSystemExecutionState();
        if (wasActive)
        {
            StateChanged?.Invoke();
        }
    }

    public TimeSpan? GetRemaining() => _state.GetRemaining(DateTimeOffset.UtcNow);

    public bool TickCheckExpired()
    {
        if (_state.CheckJustExpired(DateTimeOffset.UtcNow))
        {
            ResetSystemExecutionState();
            StateChanged?.Invoke();
            return true;
        }

        // Re-assert display/system required while active to survive edge cases.
        if (_state.IsActive)
        {
            ApplyExecutionState(true);
        }

        return false;
    }

    public static void ResetSystemExecutionState()
    {
        try
        {
            _ = Win32.SetThreadExecutionState(Win32.ES_CONTINUOUS);
        }
        catch
        {
            // Safe cleanup fallback on shutdown.
        }
    }

    private static void ApplyExecutionState(bool keepAwake)
    {
        try
        {
            uint flags = keepAwake
                ? Win32.ES_CONTINUOUS | Win32.ES_DISPLAY_REQUIRED | Win32.ES_SYSTEM_REQUIRED
                : Win32.ES_CONTINUOUS;
            _ = Win32.SetThreadExecutionState(flags);
        }
        catch
        {
            // Ignore platform errors cleanly.
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Disable();
    }
}
