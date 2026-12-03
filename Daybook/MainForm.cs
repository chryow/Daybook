using Daybook.Controls;
using Daybook.Core.Models;
using Daybook.Core.Services;
using Daybook.Forms;
using Daybook.Native;
using Daybook.Theme;
using Daybook.Views;

namespace Daybook;

internal sealed class MainForm : Form
{
    private const int HotkeyIdQuickBar = 1001;
    private const int HotkeyIdClipboard = 1002;
    private const int HotkeyIdAiClipboard = 1003;
    private const int HotkeyIdWindowPin = 1004;
    private const int HotkeyIdEyedropper = 1005;
    private const int HotkeyIdNoteSearch = 1006;

    // Standard Windows clipboard privacy format names used by password managers & Win+V history
    private const string ClipboardFormatExcludeMonitor = "ExcludeClipboardContentFromMonitorProcessing";
    private const string ClipboardFormatCanIncludeHistory = "CanIncludeInClipboardHistory";

    private readonly uint _singleInstanceShowMessage;
    private readonly SettingsManager _settingsManager;
    private readonly RollingLogger _logger;
    private AppSettings _settings;

    private readonly DailyLedgerService _dailyLedger;
    private readonly GlobalNoteSearchService _noteSearchService;
    private readonly ClipboardLedger _clipboardLedger;
    private readonly DeskTimerState _timerState;
    private readonly StayAwakeManager _stayAwake;
    private readonly WindowPinManager _pinManager;
    private readonly AiClient _aiClient;

    private readonly Icon _appIcon;
    private readonly NotifyIcon _trayIcon;
    private readonly System.Windows.Forms.Timer _heartbeatTimer;

    // Masthead elements
    private readonly Label _greetingLabel;
    private readonly FlowLayoutPanel _pillsFlow;
    private readonly EInkStatusPill _awakePill;
    private readonly EInkStatusPill _timerPill;
    private readonly EInkStatusPill _pinSelfPill;
    private readonly EInkStatusPill _eyePill;

    // Navigation rail
    private readonly EInkNavButton _navToday;
    private readonly EInkNavButton _navSearch;
    private readonly EInkNavButton _navAiDesk;
    private readonly EInkNavButton _navClipboard;
    private readonly EInkNavButton _navTools;
    private readonly EInkNavButton _navSettings;

    // Views
    private readonly EInkPanel _contentHost;
    private readonly TodayLedgerView _todayView;
    private readonly NoteSearchView _searchView;
    private readonly AiDeskView _aiDeskView;
    private readonly ClipboardLedgerView _clipboardView;
    private readonly ToolsView _toolsView;
    private readonly SettingsView _settingsView;

    private readonly Dictionary<string, bool> _hotkeyStatuses = new(StringComparer.OrdinalIgnoreCase);

    private QuickCommandForm? _activeQuickBar;
    private bool _clipboardListenerRegistered;
    private bool _hotkeysRegistered;
    private bool _allowExit;
    private DateOnly _lastKnownDate = DateOnly.FromDateTime(DateTime.Now);

    public MainForm(
        SettingsManager settingsManager,
        RollingLogger logger,
        uint singleInstanceShowMessage)
    {
        _settingsManager = settingsManager;
        _logger = logger;
        _singleInstanceShowMessage = singleInstanceShowMessage;

        _settings = _settingsManager.Load();
        string notesDir = _settingsManager.ResolveNotesDirectory(_settings);
        _dailyLedger = new DailyLedgerService(notesDir, _settings.DailyNoteTemplate);
        _noteSearchService = new GlobalNoteSearchService();

        _clipboardLedger = new ClipboardLedger(ClipboardLedger.DefaultMaxEntries);
        _clipboardLedger.LoadFromFile(_settingsManager.ClipboardFilePath);

        _timerState = new DeskTimerState();
        _stayAwake = new StayAwakeManager();
        _pinManager = new WindowPinManager();
        _aiClient = new AiClient();

        _appIcon = IconFactory.CreateAppIcon();

        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        Text = "Daybook";
        Icon = _appIcon;
        Size = new Size(Math.Max(780, _settings.WindowWidth), Math.Max(520, _settings.WindowHeight));
        MinimumSize = new Size(760, 520);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = EditorialTheme.Paper;
        DoubleBuffered = true;
        KeyPreview = true;

        // === MASTHEAD (#EFECE6, 1px #1A1A1A bottom rule) ===
        var masthead = new EInkPanel
        {
            Dock = DockStyle.Top,
            Height = 52,
            BackColor = EditorialTheme.Surface,
            Padding = new Padding(16, 0, 14, 0)
        };

        var leftMastheadFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Left,
            AutoSize = true,
            WrapContents = false,
            FlowDirection = FlowDirection.LeftToRight,
            BackColor = EditorialTheme.Surface,
            Padding = new Padding(0, 12, 0, 0)
        };

        var brandLabel = new Label
        {
            Text = "DAYBOOK",
            Font = EditorialTheme.Serif(13.5f, FontStyle.Bold),
            ForeColor = EditorialTheme.Ink,
            AutoSize = true,
            Margin = new Padding(0, 0, 10, 0)
        };

        var brandDot = new Panel
        {
            BackColor = EditorialTheme.Accent,
            Size = new Size(5, 5),
            Margin = new Padding(0, 10, 10, 0)
        };

        _greetingLabel = new Label
        {
            Font = EditorialTheme.Serif(10.5f, FontStyle.Regular),
            ForeColor = EditorialTheme.Muted,
            AutoSize = true,
            Margin = new Padding(0, 3, 0, 0)
        };

        leftMastheadFlow.Controls.AddRange([brandLabel, brandDot, _greetingLabel]);

        _pillsFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Right,
            AutoSize = true,
            WrapContents = false,
            FlowDirection = FlowDirection.LeftToRight,
            BackColor = EditorialTheme.Surface,
            Padding = new Padding(0, 12, 0, 0)
        };

        _awakePill = new EInkStatusPill("[ ● AWAKE ]") { Width = 104, IsActive = true, Visible = false, Margin = new Padding(0, 0, 6, 0) };
        _timerPill = new EInkStatusPill("[ ⏱ 25:00 ]") { Width = 102, IsActive = true, Visible = false, Margin = new Padding(0, 0, 6, 0) };
        _pinSelfPill = new EInkStatusPill("[ PIN ]") { Width = 68, Margin = new Padding(0, 0, 6, 0) };
        _eyePill = new EInkStatusPill("[ EYE ]") { Width = 68, Margin = new Padding(0) };

        _awakePill.Click += (_, _) => _stayAwake.Toggle(StayAwakeMode.Indefinite);
        _pinSelfPill.Click += (_, _) => ToggleSelfPin();
        _eyePill.Click += (_, _) => LaunchEyedropper();

        _pillsFlow.Controls.AddRange([_awakePill, _timerPill, _pinSelfPill, _eyePill]);
        masthead.Controls.Add(_pillsFlow);
        masthead.Controls.Add(leftMastheadFlow);

        // === LEFT COMPACT NAVIGATION RAIL (#EFECE6, 1px #D4D0C8 right rule) ===
        var navRail = new EInkPanel
        {
            Dock = DockStyle.Left,
            Width = 148,
            BackColor = EditorialTheme.Surface
        };

        _navToday = new EInkNavButton("TODAY") { Dock = DockStyle.Top };
        _navSearch = new EInkNavButton("SEARCH") { Dock = DockStyle.Top };
        _navAiDesk = new EInkNavButton("AI DESK") { Dock = DockStyle.Top };
        _navClipboard = new EInkNavButton("CLIPBOARD")
        {
            Dock = DockStyle.Top,
            BadgeText = _clipboardLedger.Entries.Count > 0 ? _clipboardLedger.Entries.Count.ToString() : string.Empty
        };
        _navTools = new EInkNavButton("TOOLS") { Dock = DockStyle.Top };
        _navSettings = new EInkNavButton("SETTINGS") { Dock = DockStyle.Top };

        var quickBarRailBtn = new EInkButton("QUICK BAR  ALT+SPC")
        {
            Dock = DockStyle.Bottom,
            Height = 32,
            Font = EditorialTheme.Mono(7.6f, FontStyle.Bold)
        };
        quickBarRailBtn.Click += (_, _) => ShowQuickCommandBar();

        var navBottomPad = new EInkPanel
        {
            Dock = DockStyle.Bottom,
            Height = 46,
            BackColor = EditorialTheme.Surface,
            Padding = new Padding(10, 6, 10, 8)
        };
        navBottomPad.Controls.Add(quickBarRailBtn);

        // Add in reverse DockStyle.Top order so TODAY is at the very top.
        navRail.Controls.Add(navBottomPad);
        navRail.Controls.Add(_navSettings);
        navRail.Controls.Add(_navTools);
        navRail.Controls.Add(_navClipboard);
        navRail.Controls.Add(_navAiDesk);
        navRail.Controls.Add(_navSearch);
        navRail.Controls.Add(_navToday);

        // === FOOTER (#EFECE6, 1px #1A1A1A top rule) ===
        var footer = new EInkPanel
        {
            Dock = DockStyle.Bottom,
            Height = 28,
            BackColor = EditorialTheme.Surface,
            Padding = new Padding(14, 0, 14, 0)
        };

        var footerLeft = new Label
        {
            Text = "ALT+SPACE QUICK BAR · CTRL+SHIFT+F SEARCH · CTRL+SHIFT+T PIN · CTRL+SHIFT+C PICK",
            Dock = DockStyle.Fill,
            Font = EditorialTheme.Mono(7.8f, FontStyle.Regular),
            ForeColor = EditorialTheme.Muted,
            TextAlign = ContentAlignment.MiddleLeft
        };

        var footerRight = new Label
        {
            Text = "v1.1 // chryow",
            Dock = DockStyle.Right,
            Width = 110,
            Font = EditorialTheme.Mono(8f, FontStyle.Bold),
            ForeColor = EditorialTheme.Muted,
            TextAlign = ContentAlignment.MiddleRight
        };

        footer.Controls.Add(footerLeft);
        footer.Controls.Add(footerRight);

        // === CONTENT VIEWS ===
        _contentHost = new EInkPanel
        {
            Dock = DockStyle.Fill,
            BackColor = EditorialTheme.Paper
        };

        _todayView = new TodayLedgerView(
            _dailyLedger,
            _aiClient,
            () => _settings,
            ShowOsdStamp,
            OpenTagSearch);

        _searchView = new NoteSearchView(
            _noteSearchService,
            () => _dailyLedger.NotesDirectory,
            JumpToNoteDateAndLine);

        _aiDeskView = new AiDeskView(
            _aiClient,
            () => _settings,
            () => _dailyLedger.NotesDirectory,
            ReadSystemClipboardText,
            CopyPlainTextSafe,
            AppendTextToToday,
            ShowOsdStamp);

        _clipboardView = new ClipboardLedgerView(
            _clipboardLedger,
            PersistClipboardLedger,
            CopyPlainTextSafe,
            AppendTextToToday,
            ShowOsdStamp);
        _clipboardView.PauseStateChanged += _ => UpdateClipboardNavBadge();

        _toolsView = new ToolsView(
            _timerState,
            _stayAwake,
            _pinManager,
            () => _settings,
            StartDeskTimer,
            TogglePauseDeskTimer,
            ResetDeskTimer,
            ToggleSelfPin,
            LaunchEyedropper,
            CopyPlainTextSafe,
            ShowOsdStamp);

        _settingsView = new SettingsView(
            () => _settings,
            ApplyUpdatedSettings,
            _aiClient,
            () => _hotkeyStatuses);

        _navToday.Click += (_, _) => SwitchToView(_todayView, _navToday);
        _navSearch.Click += (_, _) =>
        {
            _todayView.FlushPendingSave();
            SwitchToView(_searchView, _navSearch);
            _searchView.FocusSearch();
        };
        _navAiDesk.Click += (_, _) => SwitchToView(_aiDeskView, _navAiDesk);
        _navClipboard.Click += (_, _) =>
        {
            _clipboardView.RefreshList();
            SwitchToView(_clipboardView, _navClipboard);
        };
        _navTools.Click += (_, _) =>
        {
            _toolsView.RefreshAll();
            SwitchToView(_toolsView, _navTools);
        };
        _timerPill.Click += (_, _) =>
        {
            _toolsView.RefreshAll();
            SwitchToView(_toolsView, _navTools);
        };
        _navSettings.Click += (_, _) =>
        {
            _settingsView.LoadFromSettings();
            SwitchToView(_settingsView, _navSettings);
        };

        // Main layout assembly
        Controls.Add(_contentHost);
        Controls.Add(new EInkRule(vertical: true) { Dock = DockStyle.Left });
        Controls.Add(navRail);
        Controls.Add(new EInkRule(color: EditorialTheme.Ink) { Dock = DockStyle.Top });
        Controls.Add(masthead);
        Controls.Add(new EInkRule(color: EditorialTheme.Ink) { Dock = DockStyle.Bottom });
        Controls.Add(footer);

        // === SYSTEM TRAY ===
        _trayIcon = BuildTrayIcon();

        // === EVENT SUBSCRIPTIONS ===
        _stayAwake.StateChanged += OnStatusChanged;
        _pinManager.PinnedWindowsChanged += () =>
        {
            UpdatePinSelfPill();
            _toolsView.RefreshPinnedWindows();
        };

        _heartbeatTimer = new System.Windows.Forms.Timer { Interval = 500 };
        _heartbeatTimer.Tick += (_, _) => OnHeartbeatTick();
        _heartbeatTimer.Start();

        UpdateGreetingHeader();
        UpdateMastheadAndTray();
        SwitchToView(_todayView, _navToday);
    }

    protected override void OnHandleCreated(EventArgs e)
    {
        base.OnHandleCreated(e);
        RegisterAllGlobalHotkeys();
        _clipboardListenerRegistered = Win32.AddClipboardFormatListener(Handle);
        if (!_clipboardListenerRegistered)
        {
            _logger.Warn("AddClipboardFormatListener returned false.");
        }
    }

    protected override void WndProc(ref Message m)
    {
        if (m.Msg == Win32.WM_HOTKEY)
        {
            HandleGlobalHotkey(m.WParam.ToInt32());
            return;
        }

        if (m.Msg == Win32.WM_CLIPBOARDUPDATE)
        {
            HandleClipboardUpdated();
            return;
        }

        if (_singleInstanceShowMessage != 0 && (uint)m.Msg == _singleInstanceShowMessage)
        {
            RestoreAndFocusMainWindow();
            return;
        }

        base.WndProc(ref m);
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        // Fast tab navigation without conflicting with normal typing or editor arrow keys
        if (keyData == (Keys.Control | Keys.D1)) { SwitchToView(_todayView, _navToday); return true; }
        if (keyData == (Keys.Control | Keys.D2)) { OpenGlobalSearch(); return true; }
        if (keyData == (Keys.Control | Keys.D3)) { SwitchToView(_aiDeskView, _navAiDesk); return true; }
        if (keyData == (Keys.Control | Keys.D4)) { _clipboardView.RefreshList(); SwitchToView(_clipboardView, _navClipboard); return true; }
        if (keyData == (Keys.Control | Keys.D5)) { _toolsView.RefreshAll(); SwitchToView(_toolsView, _navTools); return true; }
        if (keyData == (Keys.Control | Keys.D6)) { _settingsView.LoadFromSettings(); SwitchToView(_settingsView, _navSettings); return true; }
        if (keyData == (Keys.Control | Keys.Shift | Keys.F)) { OpenGlobalSearch(); return true; }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        if (!_allowExit && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            _todayView.FlushPendingSave();
            Hide();
            return;
        }

        CleanupNativeResources();
        base.OnFormClosing(e);
    }

    private void ExitApplication()
    {
        _allowExit = true;
        Close();
    }

    private void CleanupNativeResources()
    {
        try
        {
            _heartbeatTimer.Stop();
            _todayView.FlushPendingSave();

            if (WindowState == FormWindowState.Normal)
            {
                _settings.WindowWidth = Width;
                _settings.WindowHeight = Height;
            }
            _settingsManager.Save(_settings);
            PersistClipboardLedger();

            UnregisterAllGlobalHotkeys();

            if (_clipboardListenerRegistered && IsHandleCreated)
            {
                _ = Win32.RemoveClipboardFormatListener(Handle);
                _clipboardListenerRegistered = false;
            }

            _pinManager.Dispose();
            _stayAwake.Dispose();
            StayAwakeManager.ResetSystemExecutionState();

            _trayIcon.Visible = false;
            _trayIcon.Dispose();
        }
        catch (Exception ex)
        {
            _logger.Error("Error during shutdown cleanup", ex);
            StayAwakeManager.ResetSystemExecutionState();
        }
    }

    private NotifyIcon BuildTrayIcon()
    {
        var menu = new ContextMenuStrip
        {
            BackColor = EditorialTheme.Surface,
            ForeColor = EditorialTheme.Ink,
            Font = EditorialTheme.Mono(8.5f, FontStyle.Regular)
        };

        menu.Items.Add("Open Daybook", null, (_, _) => RestoreAndFocusMainWindow());
        menu.Items.Add("Quick Command Bar (Alt+Space)", null, (_, _) => ShowQuickCommandBar());
        menu.Items.Add("Search Notes & #tags (Ctrl+Shift+F)", null, (_, _) => { RestoreAndFocusMainWindow(); OpenGlobalSearch(); });
        menu.Items.Add("Screen Eyedropper (Ctrl+Shift+C)", null, (_, _) => LaunchEyedropper());
        menu.Items.Add("Toggle Stay-Awake", null, (_, _) => _stayAwake.Toggle(StayAwakeMode.Indefinite));
        menu.Items.Add("Pause / Resume Clipboard Ledger", null, (_, _) =>
        {
            bool paused = _clipboardLedger.TogglePaused();
            _clipboardView.UpdatePauseVisuals();
            UpdateClipboardNavBadge();
            ShowOsdStamp(paused ? "[ CLIPBOARD LEDGER PAUSED ]" : "[ CLIPBOARD LEDGER ACTIVE ]");
        });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("Exit Daybook", null, (_, _) => ExitApplication());

        var tray = new NotifyIcon
        {
            Icon = _appIcon,
            Text = "Daybook",
            Visible = true,
            ContextMenuStrip = menu
        };

        tray.MouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left)
            {
                if (Visible && WindowState != FormWindowState.Minimized)
                {
                    _todayView.FlushPendingSave();
                    Hide();
                }
                else
                {
                    RestoreAndFocusMainWindow();
                }
            }
        };

        return tray;
    }

    private void SwitchToView(UserControl view, EInkNavButton activeNav)
    {
        _todayView.FlushPendingSave();

        _navToday.Selected = activeNav == _navToday;
        _navSearch.Selected = activeNav == _navSearch;
        _navAiDesk.Selected = activeNav == _navAiDesk;
        _navClipboard.Selected = activeNav == _navClipboard;
        _navTools.Selected = activeNav == _navTools;
        _navSettings.Selected = activeNav == _navSettings;

        if (!_contentHost.Controls.Contains(view))
        {
            _contentHost.Controls.Clear();
            _contentHost.Controls.Add(view);
        }

        view.BringToFront();
        if (view == _todayView)
        {
            _todayView.FocusEditor();
        }
        else if (view == _clipboardView)
        {
            _clipboardView.FocusSearch();
        }
        else if (view == _aiDeskView)
        {
            _aiDeskView.FocusAskInput();
        }
    }

    private void OpenGlobalSearch(string? initialTag = null)
    {
        _todayView.FlushPendingSave();
        SwitchToView(_searchView, _navSearch);
        _searchView.FocusSearch(initialTag);
    }

    private void OpenTagSearch(string tag)
    {
        OpenGlobalSearch(tag);
    }

    private void JumpToNoteDateAndLine(DateOnly date, int lineNumber)
    {
        SwitchToView(_todayView, _navToday);
        _todayView.JumpToDateAndLine(date, lineNumber);
    }

    private void RestoreAndFocusMainWindow()
    {
        if (!Visible)
        {
            Show();
        }

        if (WindowState == FormWindowState.Minimized)
        {
            _ = Win32.ShowWindow(Handle, Win32.SW_RESTORE);
            WindowState = FormWindowState.Normal;
        }

        Activate();
        _ = Win32.SetForegroundWindow(Handle);
    }

    private void RegisterAllGlobalHotkeys()
    {
        UnregisterAllGlobalHotkeys();
        _hotkeyStatuses.Clear();
        if (!IsHandleCreated)
        {
            return;
        }

        TryRegisterOne(HotkeyIdQuickBar, "QuickBar", _settings.HotkeyQuickBar);
        TryRegisterOne(HotkeyIdClipboard, "Clipboard", _settings.HotkeyClipboard);
        TryRegisterOne(HotkeyIdAiClipboard, "AiClipboard", _settings.HotkeyAiClipboard);
        TryRegisterOne(HotkeyIdWindowPin, "WindowPin", _settings.HotkeyWindowPin);
        TryRegisterOne(HotkeyIdEyedropper, "Eyedropper", _settings.HotkeyEyedropper);
        TryRegisterOne(HotkeyIdNoteSearch, "NoteSearch", string.IsNullOrWhiteSpace(_settings.HotkeyNoteSearch) ? "Ctrl+Shift+F" : _settings.HotkeyNoteSearch);
        _hotkeysRegistered = true;
        _settingsView.RefreshHotkeyStatuses();
    }

    private void TryRegisterOne(int id, string statusKey, string shortcut)
    {
        if (!HotkeyParser.TryParse(shortcut, out uint mods, out uint vk))
        {
            _hotkeyStatuses[statusKey] = false;
            _logger.Warn($"Invalid hotkey string skipped: '{shortcut}'");
            return;
        }

        bool registered = Win32.RegisterHotKey(Handle, id, mods, vk);
        _hotkeyStatuses[statusKey] = registered;
        if (!registered)
        {
            _logger.Warn($"Could not register global hotkey '{shortcut}' (id={id}). It may already be bound by another app.");
        }
    }

    private void UnregisterAllGlobalHotkeys()
    {
        if (!_hotkeysRegistered || !IsHandleCreated)
        {
            return;
        }

        _ = Win32.UnregisterHotKey(Handle, HotkeyIdQuickBar);
        _ = Win32.UnregisterHotKey(Handle, HotkeyIdClipboard);
        _ = Win32.UnregisterHotKey(Handle, HotkeyIdAiClipboard);
        _ = Win32.UnregisterHotKey(Handle, HotkeyIdWindowPin);
        _ = Win32.UnregisterHotKey(Handle, HotkeyIdEyedropper);
        _ = Win32.UnregisterHotKey(Handle, HotkeyIdNoteSearch);
        _hotkeysRegistered = false;
    }

    private void HandleGlobalHotkey(int id)
    {
        switch (id)
        {
            case HotkeyIdQuickBar:
                ShowQuickCommandBar();
                break;
            case HotkeyIdClipboard:
                RestoreAndFocusMainWindow();
                _clipboardView.RefreshList();
                SwitchToView(_clipboardView, _navClipboard);
                break;
            case HotkeyIdAiClipboard:
                RestoreAndFocusMainWindow();
                _aiDeskView.LoadFromClipboard(focusResultArea: true);
                SwitchToView(_aiDeskView, _navAiDesk);
                break;
            case HotkeyIdWindowPin:
                _ = _pinManager.ToggleForegroundWindow();
                break;
            case HotkeyIdEyedropper:
                LaunchEyedropper();
                break;
            case HotkeyIdNoteSearch:
                RestoreAndFocusMainWindow();
                OpenGlobalSearch();
                break;
        }
    }

    private void ShowQuickCommandBar()
    {
        if (_activeQuickBar is not null && !_activeQuickBar.IsDisposed)
        {
            _activeQuickBar.Close();
            _activeQuickBar = null;
            return;
        }

        _activeQuickBar = new QuickCommandForm(ExecuteQuickCommand);
        _activeQuickBar.FormClosed += (_, _) => _activeQuickBar = null;
        _activeQuickBar.Show();
    }

    private void ExecuteQuickCommand(QuickCommandResult cmd)
    {
        switch (cmd.Kind)
        {
            case QuickCommandKind.Math:
            case QuickCommandKind.Timezone:
            case QuickCommandKind.UnitConversion:
            case QuickCommandKind.ColorInfo:
            case QuickCommandKind.UtilityGenerator:
                if (!string.IsNullOrEmpty(cmd.CopyValue))
                {
                    if (cmd.ExcludeFromClipboardLedger)
                    {
                        CopySensitivePlainText(cmd.CopyValue);
                        ShowOsdStamp("[ COPIED SECRET (EXCLUDED) ]");
                    }
                    else
                    {
                        CopyPlainTextSafe(cmd.CopyValue);
                        string preview = cmd.CopyValue.Length > 28 ? cmd.CopyValue[..25] + "…" : cmd.CopyValue;
                        ShowOsdStamp($"[ COPIED {preview} ]");
                    }
                }
                break;

            case QuickCommandKind.QuickCapture:
                if (!string.IsNullOrWhiteSpace(cmd.CaptureText))
                {
                    DateOnly today = DateOnly.FromDateTime(DateTime.Now);
                    _todayView.FlushPendingSave();
                    _dailyLedger.AppendToNote(today, cmd.CaptureText, cmd.CaptureAsTask);
                    _todayView.ReloadIfShowing(today);
                    ShowOsdStamp(cmd.CaptureAsTask ? "[ TASK CAPTURED ]" : "[ CAPTURED TO TODAY ]");
                }
                break;

            case QuickCommandKind.StartTimer:
                if (cmd.TimerDuration.HasValue)
                {
                    StartDeskTimer(cmd.TimerDuration.Value, cmd.TimerLabel ?? string.Empty);
                    ShowOsdStamp($"[ TIMER {DeskTimerState.FormatCountdown(cmd.TimerDuration.Value)} ]");
                }
                break;

            case QuickCommandKind.StopTimer:
                ResetDeskTimer();
                ShowOsdStamp("[ TIMER CLEARED ]");
                break;

            case QuickCommandKind.ToggleStayAwake:
                _stayAwake.Toggle(StayAwakeMode.Indefinite);
                ShowOsdStamp(_stayAwake.IsActive ? "[ STAY AWAKE ON ]" : "[ STAY AWAKE OFF ]");
                break;

            case QuickCommandKind.Eyedropper:
                LaunchEyedropper();
                break;

            case QuickCommandKind.PinForegroundWindow:
                _ = _pinManager.ToggleForegroundWindow();
                break;

            case QuickCommandKind.OpenToday:
                RestoreAndFocusMainWindow();
                _todayView.NavigateToDate(DateOnly.FromDateTime(DateTime.Now));
                SwitchToView(_todayView, _navToday);
                break;

            case QuickCommandKind.OpenSearch:
                RestoreAndFocusMainWindow();
                OpenGlobalSearch();
                break;

            case QuickCommandKind.OpenClipboard:
                RestoreAndFocusMainWindow();
                _clipboardView.RefreshList();
                SwitchToView(_clipboardView, _navClipboard);
                break;

            case QuickCommandKind.OpenAiDesk:
                RestoreAndFocusMainWindow();
                SwitchToView(_aiDeskView, _navAiDesk);
                break;

            case QuickCommandKind.OpenTools:
                RestoreAndFocusMainWindow();
                _toolsView.RefreshAll();
                SwitchToView(_toolsView, _navTools);
                break;

            case QuickCommandKind.OpenSettings:
                RestoreAndFocusMainWindow();
                _settingsView.LoadFromSettings();
                SwitchToView(_settingsView, _navSettings);
                break;
        }
    }

    private void HandleClipboardUpdated()
    {
        if (_clipboardLedger.IsPaused || IsClipboardMarkedExcludedFromHistory())
        {
            return;
        }

        string text = ReadSystemClipboardText();
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        if (_clipboardLedger.ShouldSuppressCapture(text))
        {
            return;
        }

        ClipboardEntry? recorded = _clipboardLedger.Record(text, DateTimeOffset.UtcNow);
        if (recorded is not null)
        {
            PersistClipboardLedger();
            UpdateClipboardNavBadge();
            _clipboardView.RefreshList();
        }
    }

    private void UpdateClipboardNavBadge()
    {
        _navClipboard.BadgeText = _clipboardLedger.IsPaused
            ? "PAUSED"
            : (_clipboardLedger.Entries.Count > 0 ? _clipboardLedger.Entries.Count.ToString() : string.Empty);
        _navClipboard.Invalidate();
    }

    private static bool IsClipboardMarkedExcludedFromHistory()
    {
        try
        {
            if (Clipboard.ContainsData(ClipboardFormatExcludeMonitor))
            {
                return true;
            }

            if (Clipboard.ContainsData(ClipboardFormatCanIncludeHistory))
            {
                object? val = Clipboard.GetData(ClipboardFormatCanIncludeHistory);
                if (val is MemoryStream ms && ms.Length >= 4)
                {
                    byte[] buf = ms.ToArray();
                    if (BitConverter.ToInt32(buf, 0) == 0)
                    {
                        return true;
                    }
                }
            }
        }
        catch
        {
            // Ignore transient clipboard lock.
        }

        return false;
    }

    private string ReadSystemClipboardText()
    {
        for (int attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                if (Clipboard.ContainsText())
                {
                    return Clipboard.GetText(TextDataFormat.UnicodeText);
                }

                return string.Empty;
            }
            catch
            {
                Thread.Sleep(25);
            }
        }

        return string.Empty;
    }

    private void CopyPlainTextSafe(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        _clipboardLedger.SuppressSelfCapture(text);
        for (int attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                Clipboard.SetText(text, TextDataFormat.UnicodeText);
                return;
            }
            catch
            {
                Thread.Sleep(25);
            }
        }
    }

    private void CopySensitivePlainText(string secretText)
    {
        if (string.IsNullOrEmpty(secretText))
        {
            return;
        }

        _clipboardLedger.SuppressSelfCapture(secretText, TimeSpan.FromSeconds(5));
        for (int attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                var data = new DataObject();
                data.SetText(secretText, TextDataFormat.UnicodeText);
                data.SetData(ClipboardFormatExcludeMonitor, new MemoryStream(BitConverter.GetBytes(1)));
                data.SetData(ClipboardFormatCanIncludeHistory, new MemoryStream(BitConverter.GetBytes(0)));
                Clipboard.SetDataObject(data, copy: true);
                return;
            }
            catch
            {
                Thread.Sleep(25);
            }
        }
    }

    private void AppendTextToToday(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return;
        }

        DateOnly today = DateOnly.FromDateTime(DateTime.Now);
        _todayView.FlushPendingSave();
        _dailyLedger.AppendToNote(today, text, asTask: false);
        _todayView.ReloadIfShowing(today);
    }

    private void PersistClipboardLedger()
    {
        try
        {
            _clipboardLedger.SaveToFile(_settingsManager.ClipboardFilePath);
        }
        catch (Exception ex)
        {
            _logger.Error("Failed to save clipboard.json", ex);
        }
    }

    private void StartDeskTimer(TimeSpan duration, string label)
    {
        _timerState.Start(duration, label, DateTimeOffset.UtcNow);
        UpdateMastheadAndTray();
        _toolsView.RefreshTimerAndAwake();
    }

    private void TogglePauseDeskTimer()
    {
        if (_timerState.IsRunning)
        {
            _timerState.Pause(DateTimeOffset.UtcNow);
        }
        else if (_timerState.IsPaused)
        {
            _timerState.Resume(DateTimeOffset.UtcNow);
        }

        UpdateMastheadAndTray();
        _toolsView.RefreshTimerAndAwake();
    }

    private void ResetDeskTimer()
    {
        _timerState.Reset();
        UpdateMastheadAndTray();
        _toolsView.RefreshTimerAndAwake();
    }

    private void ToggleSelfPin()
    {
        if (!IsHandleCreated)
        {
            return;
        }

        _ = _pinManager.ToggleWindow(Handle, showToast: true);
        UpdatePinSelfPill();
    }

    private void UpdatePinSelfPill()
    {
        bool pinned = IsHandleCreated && _pinManager.IsPinned(Handle);
        _pinSelfPill.IsActive = pinned;
        _pinSelfPill.Text = pinned ? "[ ● PIN ]" : "[ PIN ]";
        _pinSelfPill.Width = pinned ? 78 : 68;
    }

    private void LaunchEyedropper()
    {
        try
        {
            using var overlay = new EyedropperOverlayForm();
            if (overlay.ShowDialog() == DialogResult.OK && !string.IsNullOrEmpty(overlay.PickedHex))
            {
                string hex = overlay.PickedHex;
                CopyPlainTextSafe(hex);
                SettingsManager.AddRecentColor(_settings, hex);
                _settingsManager.Save(_settings);
                _toolsView.RefreshSwatches();
                ShowOsdStamp($"[ COPIED {hex} ]");
            }
        }
        catch (Exception ex)
        {
            _logger.Error("Eyedropper failed", ex);
        }
    }

    private void ApplyUpdatedSettings(AppSettings updated)
    {
        string previousNotesDir = _dailyLedger.NotesDirectory;
        _settings = updated;
        _settingsManager.Save(_settings);

        _dailyLedger.DailyNoteTemplate = _settings.DailyNoteTemplate;

        string resolvedNotesDir = _settingsManager.ResolveNotesDirectory(_settings);
        if (!string.Equals(previousNotesDir, resolvedNotesDir, StringComparison.OrdinalIgnoreCase))
        {
            _todayView.FlushPendingSave();
            _dailyLedger.SetNotesDirectory(resolvedNotesDir);
            _todayView.NavigateToDate(DateOnly.FromDateTime(DateTime.Now));
        }

        RegisterAllGlobalHotkeys();
        ShowOsdStamp("[ SETTINGS SAVED ]");
    }

    private void OnHeartbeatTick()
    {
        DateTime nowLocal = DateTime.Now;
        DateOnly today = DateOnly.FromDateTime(nowLocal);
        if (today != _lastKnownDate)
        {
            _lastKnownDate = today;
            _todayView.NavigateToDate(today);
        }

        UpdateGreetingHeader();

        if (_stayAwake.TickCheckExpired())
        {
            ShowOsdStamp("[ STAY AWAKE ENDED ]");
        }

        if (_timerState.CheckJustCompleted(DateTimeOffset.UtcNow))
        {
            string finishedLabel = _timerState.Label;
            var alert = new TimerAlertForm(finishedLabel);
            alert.SnoozeRequested += snooze => StartDeskTimer(snooze, finishedLabel);
            alert.Show();
        }

        UpdateMastheadAndTray();
        if (_contentHost.Controls.Contains(_toolsView))
        {
            _toolsView.RefreshTimerAndAwake();
        }
    }

    private void OnStatusChanged()
    {
        UpdateMastheadAndTray();
        _toolsView.RefreshTimerAndAwake();
    }

    private void UpdateGreetingHeader()
    {
        DateTime now = DateTime.Now;
        string greeting = GreetingHelper.GetGreeting(now);
        string dateText = GreetingHelper.FormatHeaderDate(DateOnly.FromDateTime(now));
        _greetingLabel.Text = $"{greeting}  —  {dateText}";
    }

    private void UpdateMastheadAndTray()
    {
        _awakePill.Visible = _stayAwake.IsActive;
        if (_stayAwake.IsActive)
        {
            TimeSpan? rem = _stayAwake.GetRemaining();
            _awakePill.Text = rem.HasValue
                ? $"[ ● AWAKE {DeskTimerState.FormatCountdown(rem.Value)} ]"
                : "[ ● AWAKE ]";
            _awakePill.Width = rem.HasValue ? 136 : 104;
        }

        _timerPill.Visible = _timerState.HasActiveTimer;
        if (_timerState.HasActiveTimer)
        {
            string cd = DeskTimerState.FormatCountdown(_timerState.GetRemaining(DateTimeOffset.UtcNow));
            _timerPill.Text = _timerState.IsPaused ? $"[ ⏸ {cd} ]" : $"[ ⏱ {cd} ]";
            _timerPill.Width = 102;
        }

        UpdatePinSelfPill();

        // Keep NotifyIcon tooltip within Windows 63-char limit.
        var tooltipParts = new List<string> { "Daybook" };
        if (_timerState.HasActiveTimer)
        {
            tooltipParts.Add($"⏱ {DeskTimerState.FormatCountdown(_timerState.GetRemaining(DateTimeOffset.UtcNow))}");
        }
        if (_stayAwake.IsActive)
        {
            tooltipParts.Add("● AWAKE");
        }

        string tooltip = string.Join(" · ", tooltipParts);
        _trayIcon.Text = tooltip.Length > 63 ? tooltip[..63] : tooltip;
    }

    private static void ShowOsdStamp(string text)
    {
        OsdToastForm.ShowStamp(text);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _heartbeatTimer.Dispose();
            _appIcon.Dispose();
        }
        base.Dispose(disposing);
    }
}
