using Daybook.Forms;

namespace Daybook.Native;

internal sealed record PinnedWindowInfo(IntPtr Handle, string Title);

internal sealed class WindowPinManager : IDisposable
{
    private readonly Dictionary<IntPtr, PinBorderOverlayForm> _overlays = new();
    private readonly System.Windows.Forms.Timer _trackingTimer;
    private bool _disposed;

    public event Action? PinnedWindowsChanged;

    public WindowPinManager()
    {
        _trackingTimer = new System.Windows.Forms.Timer { Interval = 50 };
        _trackingTimer.Tick += (_, _) => SyncOverlays();
    }

    public bool IsPinned(IntPtr hWnd) =>
        hWnd != IntPtr.Zero && (_overlays.ContainsKey(hWnd) || Win32.IsTopMost(hWnd));

    public IReadOnlyList<PinnedWindowInfo> GetPinnedWindows()
    {
        var list = new List<PinnedWindowInfo>();
        foreach (IntPtr hWnd in _overlays.Keys)
        {
            if (Win32.IsWindow(hWnd))
            {
                list.Add(new PinnedWindowInfo(hWnd, Win32.GetWindowTitle(hWnd)));
            }
        }

        return list;
    }

    public bool ToggleForegroundWindow(IntPtr excludeHandle = default)
    {
        IntPtr fg = Win32.GetForegroundWindow();
        if (fg == IntPtr.Zero || (excludeHandle != IntPtr.Zero && fg == excludeHandle))
        {
            return false;
        }

        return ToggleWindow(fg);
    }

    public bool ToggleWindow(IntPtr hWnd, bool showToast = true)
    {
        if (hWnd == IntPtr.Zero || !Win32.IsWindow(hWnd))
        {
            return false;
        }

        bool currentlyPinned = _overlays.ContainsKey(hWnd) || Win32.IsTopMost(hWnd);
        if (currentlyPinned)
        {
            UnpinWindow(hWnd, showToast);
            return false;
        }

        PinWindow(hWnd, showToast);
        return true;
    }

    public void PinWindow(IntPtr hWnd, bool showToast = true)
    {
        if (hWnd == IntPtr.Zero || !Win32.IsWindow(hWnd))
        {
            return;
        }

        _ = Win32.SetWindowPos(
            hWnd,
            Win32.HWND_TOPMOST,
            0,
            0,
            0,
            0,
            Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE);

        if (!_overlays.TryGetValue(hWnd, out PinBorderOverlayForm? overlay))
        {
            overlay = new PinBorderOverlayForm();
            _overlays[hWnd] = overlay;
        }

        if (Win32.TryGetVisualWindowBounds(hWnd, out Rectangle bounds))
        {
            overlay.UpdateBoundsTo(bounds);
        }

        if (!_trackingTimer.Enabled)
        {
            _trackingTimer.Start();
        }

        if (showToast)
        {
            OsdToastForm.ShowStamp("[ PINNED ]");
        }

        PinnedWindowsChanged?.Invoke();
    }

    public void UnpinWindow(IntPtr hWnd, bool showToast = true)
    {
        if (hWnd != IntPtr.Zero && Win32.IsWindow(hWnd))
        {
            _ = Win32.SetWindowPos(
                hWnd,
                Win32.HWND_NOTOPMOST,
                0,
                0,
                0,
                0,
                Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE);
        }

        if (_overlays.Remove(hWnd, out PinBorderOverlayForm? overlay))
        {
            SafeCloseOverlay(overlay);
        }

        if (_overlays.Count == 0)
        {
            _trackingTimer.Stop();
        }

        if (showToast)
        {
            OsdToastForm.ShowStamp("[ UNPINNED ]");
        }

        PinnedWindowsChanged?.Invoke();
    }

    public void UnpinAll(bool showToast = false)
    {
        foreach (IntPtr hWnd in _overlays.Keys.ToList())
        {
            UnpinWindow(hWnd, showToast: false);
        }

        if (showToast)
        {
            OsdToastForm.ShowStamp("[ ALL UNPINNED ]");
        }
    }

    private void SyncOverlays()
    {
        if (_overlays.Count == 0)
        {
            _trackingTimer.Stop();
            return;
        }

        var toRemove = new List<IntPtr>();
        foreach ((IntPtr hWnd, PinBorderOverlayForm overlay) in _overlays)
        {
            if (!Win32.IsWindow(hWnd) || !Win32.IsWindowVisible(hWnd) || Win32.IsIconic(hWnd))
            {
                toRemove.Add(hWnd);
                continue;
            }

            if (Win32.TryGetVisualWindowBounds(hWnd, out Rectangle bounds))
            {
                overlay.UpdateBoundsTo(bounds);
            }
        }

        if (toRemove.Count > 0)
        {
            foreach (IntPtr hWnd in toRemove)
            {
                if (_overlays.Remove(hWnd, out PinBorderOverlayForm? overlay))
                {
                    SafeCloseOverlay(overlay);
                }

                // If the window still exists (e.g., minimized), also restore non-topmost cleanly.
                if (Win32.IsWindow(hWnd))
                {
                    _ = Win32.SetWindowPos(
                        hWnd,
                        Win32.HWND_NOTOPMOST,
                        0,
                        0,
                        0,
                        0,
                        Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOACTIVATE);
                }
            }

            if (_overlays.Count == 0)
            {
                _trackingTimer.Stop();
            }

            PinnedWindowsChanged?.Invoke();
        }
    }

    private static void SafeCloseOverlay(PinBorderOverlayForm overlay)
    {
        try
        {
            if (!overlay.IsDisposed)
            {
                overlay.Close();
                overlay.Dispose();
            }
        }
        catch
        {
            // Ignore shutdown race.
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _trackingTimer.Stop();
        _trackingTimer.Dispose();

        foreach (PinBorderOverlayForm overlay in _overlays.Values)
        {
            SafeCloseOverlay(overlay);
        }

        _overlays.Clear();
    }
}
