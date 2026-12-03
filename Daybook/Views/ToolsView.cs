using Daybook.Controls;
using Daybook.Core.Models;
using Daybook.Core.Services;
using Daybook.Native;
using Daybook.Theme;

namespace Daybook.Views;

internal sealed class ToolsView : UserControl
{
    private readonly DeskTimerState _timerState;
    private readonly StayAwakeManager _stayAwake;
    private readonly WindowPinManager _pinManager;
    private readonly Func<AppSettings> _getSettings;
    private readonly Action<TimeSpan, string> _startTimer;
    private readonly Action _togglePauseTimer;
    private readonly Action _resetTimer;
    private readonly Action _toggleSelfPin;
    private readonly Action _launchEyedropper;
    private readonly Action<string> _copyPlainText;
    private readonly Action<string> _showToast;

    private readonly Label _timerReadout;
    private readonly Label _timerStatus;
    private readonly EInkInputFrame _customDurationInput;
    private readonly EInkInputFrame _timerLabelInput;
    private readonly EInkButton _pauseResumeBtn;

    private readonly EInkButton _awakeToggleBtn;
    private readonly Label _awakeStatus;
    private readonly EInkButton[] _awakeModeButtons;
    private StayAwakeMode _selectedAwakeMode = StayAwakeMode.Indefinite;

    private readonly ListBox _pinnedList;
    private List<PinnedWindowInfo> _pinnedItems = new();

    private readonly FlowLayoutPanel _swatchesPanel;

    public ToolsView(
        DeskTimerState timerState,
        StayAwakeManager stayAwake,
        WindowPinManager pinManager,
        Func<AppSettings> getSettings,
        Action<TimeSpan, string> startTimer,
        Action togglePauseTimer,
        Action resetTimer,
        Action toggleSelfPin,
        Action launchEyedropper,
        Action<string> copyPlainText,
        Action<string> showToast)
    {
        _timerState = timerState;
        _stayAwake = stayAwake;
        _pinManager = pinManager;
        _getSettings = getSettings;
        _startTimer = startTimer;
        _togglePauseTimer = togglePauseTimer;
        _resetTimer = resetTimer;
        _toggleSelfPin = toggleSelfPin;
        _launchEyedropper = launchEyedropper;
        _copyPlainText = copyPlainText;
        _showToast = showToast;

        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        Dock = DockStyle.Fill;
        BackColor = EditorialTheme.Paper;
        DoubleBuffered = true;
        AutoScroll = true;
        Padding = new Padding(16, 12, 16, 12);

        var grid = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 2,
            BackColor = EditorialTheme.Paper
        };
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        grid.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50f));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 54f));
        grid.RowStyles.Add(new RowStyle(SizeType.Percent, 46f));

        // === CARD 1: DESK TIMER (DPI-safe vertical flow rows) ===
        var timerCard = CreateCard("DESK TIMER");
        timerCard.Margin = new Padding(0, 0, 8, 8);
        var timerBody = (Panel)timerCard.Tag!;

        _timerReadout = new Label
        {
            Text = "25:00",
            Font = EditorialTheme.Mono(22f, FontStyle.Bold),
            ForeColor = EditorialTheme.Ink,
            Dock = DockStyle.Top,
            Height = 38,
            TextAlign = ContentAlignment.MiddleLeft
        };

        _timerStatus = new Label
        {
            Text = "IDLE",
            Font = EditorialTheme.Mono(8f, FontStyle.Bold),
            ForeColor = EditorialTheme.Muted,
            Dock = DockStyle.Top,
            Height = 20,
            TextAlign = ContentAlignment.MiddleLeft
        };

        var presetRow = CreateRowFlow(32);
        var preset15 = new EInkButton("15M") { Size = new Size(56, 26), Margin = new Padding(0, 2, 6, 0) };
        var preset25 = new EInkButton("25M") { Size = new Size(56, 26), Margin = new Padding(0, 2, 6, 0) };
        var preset45 = new EInkButton("45M") { Size = new Size(56, 26), Margin = new Padding(0, 2, 0, 0) };
        presetRow.Controls.AddRange([preset15, preset25, preset45]);

        var inputRow = new TableLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 34,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = EditorialTheme.Paper,
            Padding = new Padding(0, 3, 0, 3)
        };
        inputRow.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 92f));
        inputRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));

        _customDurationInput = new EInkInputFrame("MM:SS") { Dock = DockStyle.Fill, Margin = new Padding(0, 0, 6, 0) };
        _customDurationInput.Input.Text = "25:00";
        _timerLabelInput = new EInkInputFrame("Optional focus label") { Dock = DockStyle.Fill, Margin = new Padding(0) };

        inputRow.Controls.Add(_customDurationInput, 0, 0);
        inputRow.Controls.Add(_timerLabelInput, 1, 0);

        preset15.Click += (_, _) => _startTimer(TimeSpan.FromMinutes(15), _timerLabelInput.Input.Text);
        preset25.Click += (_, _) => _startTimer(TimeSpan.FromMinutes(25), _timerLabelInput.Input.Text);
        preset45.Click += (_, _) => _startTimer(TimeSpan.FromMinutes(45), _timerLabelInput.Input.Text);

        var timerActionRow = CreateRowFlow(34);
        var startBtn = new EInkButton("START") { Size = new Size(82, 28), IsPrimary = true, Margin = new Padding(0, 4, 6, 0) };
        _pauseResumeBtn = new EInkButton("PAUSE") { Size = new Size(82, 28), Margin = new Padding(0, 4, 6, 0) };
        var resetBtn = new EInkButton("RESET") { Size = new Size(76, 28), Margin = new Padding(0, 4, 0, 0) };

        startBtn.Click += (_, _) =>
        {
            if (DeskTimerState.TryParseDuration(_customDurationInput.Input.Text, out TimeSpan dur))
            {
                _startTimer(dur, _timerLabelInput.Input.Text);
            }
            else
            {
                _showToast("[ INVALID MM:SS ]");
            }
        };
        _pauseResumeBtn.Click += (_, _) => _togglePauseTimer();
        resetBtn.Click += (_, _) => _resetTimer();
        timerActionRow.Controls.AddRange([startBtn, _pauseResumeBtn, resetBtn]);

        // DockStyle.Top adds in reverse visual order
        timerBody.Controls.Add(timerActionRow);
        timerBody.Controls.Add(inputRow);
        timerBody.Controls.Add(presetRow);
        timerBody.Controls.Add(_timerStatus);
        timerBody.Controls.Add(_timerReadout);

        // === CARD 2: STAY AWAKE (DPI-safe vertical flow rows) ===
        var awakeCard = CreateCard("STAY AWAKE (WIN32 EXECUTION STATE)");
        awakeCard.Margin = new Padding(8, 0, 0, 8);
        var awakeBody = (Panel)awakeCard.Tag!;

        _awakeStatus = new Label
        {
            Text = "INACTIVE — NORMAL SLEEP POLICY",
            Font = EditorialTheme.Mono(8.3f, FontStyle.Bold),
            ForeColor = EditorialTheme.Muted,
            Dock = DockStyle.Top,
            Height = 26,
            TextAlign = ContentAlignment.MiddleLeft
        };

        var toggleRow = CreateRowFlow(40);
        _awakeToggleBtn = new EInkButton("STAY AWAKE: OFF")
        {
            Size = new Size(192, 32),
            Margin = new Padding(0, 4, 0, 0)
        };
        _awakeToggleBtn.Click += (_, _) => _stayAwake.Toggle(_selectedAwakeMode);
        toggleRow.Controls.Add(_awakeToggleBtn);

        var modeHint = new Label
        {
            Text = "DURATION MODE:",
            Font = EditorialTheme.Mono(7.8f, FontStyle.Bold),
            ForeColor = EditorialTheme.Muted,
            Dock = DockStyle.Top,
            Height = 22,
            TextAlign = ContentAlignment.BottomLeft
        };

        var modeRow = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            WrapContents = true,
            FlowDirection = FlowDirection.LeftToRight,
            BackColor = EditorialTheme.Paper,
            Padding = new Padding(0, 4, 0, 4)
        };

        var mIndef = CreateAwakeModeButton("INDEFINITE", StayAwakeMode.Indefinite, 92);
        var m30 = CreateAwakeModeButton("30 MIN", StayAwakeMode.Minutes30, 68);
        var m60 = CreateAwakeModeButton("60 MIN", StayAwakeMode.Minutes60, 68);
        var m2h = CreateAwakeModeButton("2 HRS", StayAwakeMode.Hours2, 64);
        _awakeModeButtons = [mIndef, m30, m60, m2h];
        modeRow.Controls.AddRange(_awakeModeButtons);

        var awakeFootnote = new Label
        {
            Text = "Resets automatically on toggle off, expiry, or app exit.",
            Font = EditorialTheme.Mono(7.6f, FontStyle.Regular),
            ForeColor = EditorialTheme.Muted,
            Dock = DockStyle.Top,
            Height = 28,
            TextAlign = ContentAlignment.MiddleLeft
        };

        awakeBody.Controls.Add(awakeFootnote);
        awakeBody.Controls.Add(modeRow);
        awakeBody.Controls.Add(modeHint);
        awakeBody.Controls.Add(toggleRow);
        awakeBody.Controls.Add(_awakeStatus);

        // === CARD 3: ALWAYS-ON-TOP PINNED WINDOWS ===
        var pinCard = CreateCard("PINNED WINDOWS  (CTRL+SHIFT+T)");
        pinCard.Margin = new Padding(0, 8, 8, 0);
        var pinBody = (Panel)pinCard.Tag!;

        var pinBtnBar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            AutoSize = true,
            WrapContents = true,
            BackColor = EditorialTheme.Paper,
            FlowDirection = FlowDirection.LeftToRight,
            Padding = new Padding(0, 0, 0, 6)
        };

        var pinSelfBtn = new EInkButton("PIN DAYBOOK") { Width = 104, Height = 26, Margin = new Padding(0, 0, 6, 4) };
        var unpinSelBtn = new EInkButton("UNPIN SELECTED") { Width = 114, Height = 26, Margin = new Padding(0, 0, 6, 4) };
        var unpinAllBtn = new EInkButton("UNPIN ALL") { Width = 84, Height = 26, Margin = new Padding(0, 0, 0, 4) };

        pinSelfBtn.Click += (_, _) => _toggleSelfPin();
        unpinAllBtn.Click += (_, _) => _pinManager.UnpinAll(showToast: true);

        pinBtnBar.Controls.AddRange([pinSelfBtn, unpinSelBtn, unpinAllBtn]);

        var pinListFrame = new EInkPanel
        {
            Dock = DockStyle.Fill,
            BackColor = EditorialTheme.Paper,
            Padding = new Padding(1)
        };
        pinListFrame.Paint += (_, e) =>
        {
            using var pen = new Pen(EditorialTheme.Hairline, 1f);
            e.Graphics.DrawRectangle(pen, 0, 0, pinListFrame.Width - 1, pinListFrame.Height - 1);
        };

        _pinnedList = new ListBox
        {
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.None,
            BackColor = EditorialTheme.Paper,
            ForeColor = EditorialTheme.Ink,
            Font = EditorialTheme.Mono(8.5f, FontStyle.Regular),
            IntegralHeight = false
        };
        unpinSelBtn.Click += (_, _) =>
        {
            if (_pinnedList.SelectedIndex >= 0 && _pinnedList.SelectedIndex < _pinnedItems.Count)
            {
                _pinManager.UnpinWindow(_pinnedItems[_pinnedList.SelectedIndex].Handle);
            }
        };
        pinListFrame.Controls.Add(_pinnedList);

        pinBody.Controls.Add(pinListFrame);
        pinBody.Controls.Add(pinBtnBar);

        // === CARD 4: SCREEN EYEDROPPER & RECENT 8 SWATCHES ===
        var eyeCard = CreateCard("SCREEN EYEDROPPER  (CTRL+SHIFT+C)");
        eyeCard.Margin = new Padding(8, 8, 0, 0);
        var eyeBody = (Panel)eyeCard.Tag!;

        var pickBtn = new EInkButton("PICK SCREEN COLOR")
        {
            Dock = DockStyle.Top,
            Height = 30,
            IsPrimary = true
        };
        pickBtn.Click += (_, _) => _launchEyedropper();

        var swatchHint = new Label
        {
            Text = "RECENT 8 SWATCHES (CLICK TO COPY #RRGGBB):",
            Dock = DockStyle.Top,
            Height = 26,
            Font = EditorialTheme.Mono(7.6f, FontStyle.Bold),
            ForeColor = EditorialTheme.Muted,
            TextAlign = ContentAlignment.BottomLeft
        };

        _swatchesPanel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            BackColor = EditorialTheme.Paper,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = true,
            AutoScroll = true,
            Padding = new Padding(0, 8, 0, 0)
        };

        eyeBody.Controls.Add(_swatchesPanel);
        eyeBody.Controls.Add(swatchHint);
        eyeBody.Controls.Add(pickBtn);

        grid.Controls.Add(timerCard, 0, 0);
        grid.Controls.Add(awakeCard, 1, 0);
        grid.Controls.Add(pinCard, 0, 1);
        grid.Controls.Add(eyeCard, 1, 1);

        Controls.Add(grid);

        RefreshAll();
    }

    public void RefreshAll()
    {
        RefreshTimerAndAwake();
        RefreshPinnedWindows();
        RefreshSwatches();
    }

    public void RefreshTimerAndAwake()
    {
        if (_timerState.HasActiveTimer)
        {
            TimeSpan rem = _timerState.GetRemaining(DateTimeOffset.UtcNow);
            _timerReadout.Text = DeskTimerState.FormatCountdown(rem);
            _timerReadout.ForeColor = _timerState.IsRunning ? EditorialTheme.Accent : EditorialTheme.Ink;
            string labelPart = string.IsNullOrEmpty(_timerState.Label) ? string.Empty : $" · {_timerState.Label}";
            _timerStatus.Text = (_timerState.IsRunning ? "RUNNING" : "PAUSED") + labelPart;
            _pauseResumeBtn.Text = _timerState.IsRunning ? "PAUSE" : "RESUME";
            _pauseResumeBtn.Enabled = true;
        }
        else
        {
            _timerReadout.Text = "00:00";
            _timerReadout.ForeColor = EditorialTheme.Ink;
            _timerStatus.Text = "IDLE — CHOOSE PRESET OR ENTER MM:SS";
            _pauseResumeBtn.Text = "PAUSE";
            _pauseResumeBtn.Enabled = false;
        }

        if (_stayAwake.IsActive)
        {
            TimeSpan? rem = _stayAwake.GetRemaining();
            _awakeStatus.Text = rem.HasValue
                ? $"● ACTIVE ({DeskTimerState.FormatCountdown(rem.Value)} REMAINING)"
                : "● ACTIVE (INDEFINITE)";
            _awakeStatus.ForeColor = EditorialTheme.Accent;
            _awakeToggleBtn.Text = "STAY AWAKE: ON";
            _awakeToggleBtn.IsActive = true;
            _awakeToggleBtn.Invalidate();
            _selectedAwakeMode = _stayAwake.Mode;
        }
        else
        {
            _awakeStatus.Text = "INACTIVE — NORMAL SLEEP POLICY";
            _awakeStatus.ForeColor = EditorialTheme.Muted;
            _awakeToggleBtn.Text = "STAY AWAKE: OFF";
            _awakeToggleBtn.IsActive = false;
            _awakeToggleBtn.Invalidate();
        }

        foreach (var btn in _awakeModeButtons)
        {
            bool active = btn.Tag is StayAwakeMode m && m == _selectedAwakeMode;
            btn.IsActive = active;
            btn.Invalidate();
        }
    }

    public void RefreshPinnedWindows()
    {
        _pinnedItems = _pinManager.GetPinnedWindows().ToList();
        _pinnedList.BeginUpdate();
        _pinnedList.Items.Clear();
        if (_pinnedItems.Count == 0)
        {
            _pinnedList.Items.Add("No windows currently pinned (press Ctrl+Shift+T).");
        }
        else
        {
            foreach (var w in _pinnedItems)
            {
                _pinnedList.Items.Add($"[ PIN ] {w.Title}");
            }
        }
        _pinnedList.EndUpdate();
    }

    public void RefreshSwatches()
    {
        _swatchesPanel.Controls.Clear();
        List<string> colors = _getSettings().RecentColors ?? new List<string>();
        if (colors.Count == 0)
        {
            _swatchesPanel.Controls.Add(new Label
            {
                Text = "No colors picked yet. Press Ctrl+Shift+C to sample screen pixels.",
                Font = EditorialTheme.Mono(8f, FontStyle.Regular),
                ForeColor = EditorialTheme.Muted,
                AutoSize = true
            });
            return;
        }

        foreach (string hex in colors.Take(SettingsManager.MaxRecentColors))
        {
            Color parsed = EditorialTheme.Ink;
            try
            {
                parsed = ColorTranslator.FromHtml(hex);
            }
            catch
            {
                continue;
            }

            var chip = new EInkPanel
            {
                Size = new Size(76, 48),
                BackColor = EditorialTheme.Surface,
                Margin = new Padding(0, 0, 6, 6),
                Cursor = Cursors.Hand
            };

            string capturedHex = hex;
            chip.Paint += (_, e) =>
            {
                using var swatch = new SolidBrush(parsed);
                e.Graphics.FillRectangle(swatch, 1, 1, chip.Width - 2, 26);

                using var rule = new Pen(EditorialTheme.Ink, 1f);
                e.Graphics.DrawLine(rule, 0, 27, chip.Width, 27);
                e.Graphics.DrawRectangle(rule, 0, 0, chip.Width - 1, chip.Height - 1);

                TextRenderer.DrawText(
                    e.Graphics,
                    capturedHex,
                    EditorialTheme.Mono(7.5f, FontStyle.Bold),
                    new Rectangle(0, 27, chip.Width, 20),
                    EditorialTheme.Ink,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            };

            chip.Click += (_, _) =>
            {
                _copyPlainText(capturedHex);
                _showToast($"[ COPIED {capturedHex} ]");
            };

            _swatchesPanel.Controls.Add(chip);
        }
    }

    private EInkButton CreateAwakeModeButton(string label, StayAwakeMode mode, int width)
    {
        var btn = new EInkButton(label)
        {
            Size = new Size(width, 26),
            Margin = new Padding(0, 0, 6, 4),
            Tag = mode
        };
        btn.Click += (_, _) =>
        {
            _selectedAwakeMode = mode;
            if (_stayAwake.IsActive)
            {
                _stayAwake.SetMode(mode);
            }
            RefreshTimerAndAwake();
        };
        return btn;
    }

    private static FlowLayoutPanel CreateRowFlow(int height) => new()
    {
        Dock = DockStyle.Top,
        Height = height,
        WrapContents = false,
        FlowDirection = FlowDirection.LeftToRight,
        BackColor = EditorialTheme.Paper
    };

    private static EInkPanel CreateCard(string title)
    {
        var card = new EInkPanel
        {
            Dock = DockStyle.Fill,
            BackColor = EditorialTheme.Paper,
            Padding = new Padding(1)
        };
        card.Paint += (_, e) =>
        {
            using var pen = new Pen(EditorialTheme.Hairline, 1f);
            e.Graphics.DrawRectangle(pen, 0, 0, card.Width - 1, card.Height - 1);
        };

        var header = new Label
        {
            Text = "  " + title,
            Dock = DockStyle.Top,
            Height = 28,
            BackColor = EditorialTheme.Surface,
            ForeColor = EditorialTheme.Ink,
            Font = EditorialTheme.Serif(9.2f, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft
        };

        var body = new EInkPanel
        {
            Dock = DockStyle.Fill,
            BackColor = EditorialTheme.Paper,
            Padding = new Padding(12, 8, 12, 8)
        };

        card.Controls.Add(body);
        card.Controls.Add(new EInkRule { Dock = DockStyle.Top });
        card.Controls.Add(header);
        card.Tag = body;
        return card;
    }
}
