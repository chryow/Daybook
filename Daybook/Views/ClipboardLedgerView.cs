using Daybook.Controls;
using Daybook.Core.Models;
using Daybook.Core.Services;
using Daybook.Theme;

namespace Daybook.Views;

internal sealed class ClipboardLedgerView : UserControl
{
    private readonly ClipboardLedger _ledger;
    private readonly Action _persistLedger;
    private readonly Action<string> _copyPlainText;
    private readonly Action<string> _appendToToday;
    private readonly Action<string> _showToast;

    private readonly EInkInputFrame _searchInput;
    private readonly Label _countLabel;
    private readonly EInkButton _pauseBtn;
    private readonly ListBox _entriesList;
    private readonly TextBox _previewBox;
    private readonly EInkButton _pinBtn;
    private readonly EInkButton _copyBtn;
    private readonly EInkButton _appendBtn;
    private readonly EInkButton _deleteBtn;

    private List<ClipboardEntry> _visibleEntries = new();

    public event Action<bool>? PauseStateChanged;

    public ClipboardLedgerView(
        ClipboardLedger ledger,
        Action persistLedger,
        Action<string> copyPlainText,
        Action<string> appendToToday,
        Action<string> showToast)
    {
        _ledger = ledger;
        _persistLedger = persistLedger;
        _copyPlainText = copyPlainText;
        _appendToToday = appendToToday;
        _showToast = showToast;

        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        Dock = DockStyle.Fill;
        BackColor = EditorialTheme.Paper;
        DoubleBuffered = true;
        Padding = new Padding(16, 12, 16, 12);

        // Header bar
        var topBar = new EInkPanel
        {
            Dock = DockStyle.Top,
            Height = 36,
            BackColor = EditorialTheme.Paper
        };

        var clearBtn = new EInkButton("CLEAR UNPINNED")
        {
            Dock = DockStyle.Right,
            Width = 120,
            Height = 28
        };
        clearBtn.Click += (_, _) =>
        {
            int removed = _ledger.ClearUnpinned();
            _persistLedger();
            RefreshList();
            _showToast(removed > 0 ? $"[ CLEARED {removed} UNPINNED ]" : "[ NO UNPINNED ITEMS ]");
        };

        var topGap = new Panel { Dock = DockStyle.Right, Width = 6, BackColor = EditorialTheme.Paper };

        _pauseBtn = new EInkButton("PAUSE LEDGER")
        {
            Dock = DockStyle.Right,
            Width = 114,
            Height = 28
        };
        _pauseBtn.Click += (_, _) =>
        {
            bool paused = _ledger.TogglePaused();
            UpdatePauseVisuals();
            PauseStateChanged?.Invoke(paused);
            _showToast(paused ? "[ CLIPBOARD LEDGER PAUSED ]" : "[ CLIPBOARD LEDGER ACTIVE ]");
        };

        _countLabel = new Label
        {
            Dock = DockStyle.Right,
            Width = 152,
            Font = EditorialTheme.Mono(8f, FontStyle.Bold),
            ForeColor = EditorialTheme.Muted,
            TextAlign = ContentAlignment.MiddleRight,
            Padding = new Padding(0, 0, 10, 0)
        };

        _searchInput = new EInkInputFrame("Filter clipboard ledger (case-insensitive)...")
        {
            Dock = DockStyle.Fill,
            Height = 28
        };
        _searchInput.Input.TextChanged += (_, _) => RefreshList();

        topBar.Controls.Add(_searchInput);
        topBar.Controls.Add(_countLabel);
        topBar.Controls.Add(_pauseBtn);
        topBar.Controls.Add(topGap);
        topBar.Controls.Add(clearBtn);

        var gapTop = new Panel { Dock = DockStyle.Top, Height = 10, BackColor = EditorialTheme.Paper };

        // Main split: left entries list, right full text preview + actions
        var split = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Vertical,
            BackColor = EditorialTheme.Hairline,
            SplitterWidth = 1,
            SplitterDistance = 370
        };
        split.Panel1.BackColor = EditorialTheme.Paper;
        split.Panel2.BackColor = EditorialTheme.Paper;

        var listFrame = new EInkPanel
        {
            Dock = DockStyle.Fill,
            BackColor = EditorialTheme.Paper,
            Padding = new Padding(1)
        };
        listFrame.Paint += (_, e) =>
        {
            using var pen = new Pen(EditorialTheme.Hairline, 1f);
            e.Graphics.DrawRectangle(pen, 0, 0, listFrame.Width - 1, listFrame.Height - 1);
        };

        _entriesList = new ListBox
        {
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.None,
            BackColor = EditorialTheme.Paper,
            ForeColor = EditorialTheme.Ink,
            DrawMode = DrawMode.OwnerDrawFixed,
            ItemHeight = 46,
            IntegralHeight = false
        };
        _entriesList.DrawItem += OnDrawEntryItem;
        _entriesList.SelectedIndexChanged += (_, _) => UpdatePreviewAndButtons();
        _entriesList.DoubleClick += (_, _) => CopySelectedEntry();

        listFrame.Controls.Add(_entriesList);
        split.Panel1.Controls.Add(listFrame);

        // Right preview panel
        var rightWrap = new EInkPanel
        {
            Dock = DockStyle.Fill,
            BackColor = EditorialTheme.Paper,
            Padding = new Padding(10, 0, 0, 0)
        };

        var actionBar = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 36,
            BackColor = EditorialTheme.Paper,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Padding = new Padding(0, 0, 0, 6)
        };

        _copyBtn = new EInkButton("COPY PLAIN TEXT") { Width = 128, Height = 26, IsPrimary = true, Margin = new Padding(0, 0, 6, 0) };
        _pinBtn = new EInkButton("PIN") { Width = 68, Height = 26, Margin = new Padding(0, 0, 6, 0) };
        _appendBtn = new EInkButton("+ TODAY") { Width = 78, Height = 26, Margin = new Padding(0, 0, 6, 0) };
        _deleteBtn = new EInkButton("DEL") { Width = 52, Height = 26, Margin = new Padding(0) };

        _copyBtn.Click += (_, _) => CopySelectedEntry();
        _pinBtn.Click += (_, _) => TogglePinSelected();
        _appendBtn.Click += (_, _) =>
        {
            ClipboardEntry? sel = GetSelectedEntry();
            if (sel is not null)
            {
                _appendToToday(sel.Text);
                _showToast("[ APPENDED TO TODAY ]");
            }
        };
        _deleteBtn.Click += (_, _) =>
        {
            ClipboardEntry? sel = GetSelectedEntry();
            if (sel is not null && _ledger.Remove(sel.Id))
            {
                _persistLedger();
                RefreshList();
            }
        };

        actionBar.Controls.AddRange([_copyBtn, _pinBtn, _appendBtn, _deleteBtn]);

        var previewFrame = new EInkPanel
        {
            Dock = DockStyle.Fill,
            BackColor = EditorialTheme.Paper,
            Padding = new Padding(1)
        };
        previewFrame.Paint += (_, e) =>
        {
            using var pen = new Pen(EditorialTheme.Hairline, 1f);
            e.Graphics.DrawRectangle(pen, 0, 0, previewFrame.Width - 1, previewFrame.Height - 1);
        };

        var previewInner = new EInkPanel
        {
            Dock = DockStyle.Fill,
            BackColor = EditorialTheme.Paper,
            Padding = new Padding(10, 8, 10, 8)
        };

        _previewBox = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            BorderStyle = BorderStyle.None,
            BackColor = EditorialTheme.Paper,
            ForeColor = EditorialTheme.Ink,
            Font = EditorialTheme.Mono(8.8f, FontStyle.Regular),
            ScrollBars = ScrollBars.Vertical,
            WordWrap = true
        };

        previewInner.Controls.Add(_previewBox);
        previewFrame.Controls.Add(previewInner);

        rightWrap.Controls.Add(previewFrame);
        rightWrap.Controls.Add(actionBar);
        split.Panel2.Controls.Add(rightWrap);

        Controls.Add(split);
        Controls.Add(gapTop);
        Controls.Add(topBar);

        RefreshList();
    }

    public void FocusSearch() => _searchInput.Input.Focus();

    public void RefreshList()
    {
        string? prevId = GetSelectedEntry()?.Id;
        IReadOnlyList<ClipboardEntry> filtered = _ledger.Search(_searchInput.Input.Text);

        // Display pinned items at top while keeping newest-first within each group.
        _visibleEntries = filtered
            .OrderByDescending(e => e.IsPinned)
            .ThenByDescending(e => e.TimestampUtc)
            .ToList();

        UpdatePauseVisuals();

        _entriesList.BeginUpdate();
        _entriesList.Items.Clear();
        foreach (var entry in _visibleEntries)
        {
            _entriesList.Items.Add(entry);
        }

        if (_visibleEntries.Count > 0)
        {
            int idx = prevId is not null ? _visibleEntries.FindIndex(e => e.Id == prevId) : -1;
            _entriesList.SelectedIndex = idx >= 0 ? idx : 0;
        }
        _entriesList.EndUpdate();

        UpdatePreviewAndButtons();
    }

    public void UpdatePauseVisuals()
    {
        bool paused = _ledger.IsPaused;
        _pauseBtn.Text = paused ? "RESUME LEDGER" : "PAUSE LEDGER";
        _pauseBtn.IsActive = paused;
        _pauseBtn.Invalidate();

        _countLabel.Text = paused
            ? $"PAUSED · {_ledger.Entries.Count}/{_ledger.MaxEntries}"
            : $"{_ledger.Entries.Count} / {_ledger.MaxEntries} · {_ledger.PinnedCount} PIN";
        _countLabel.ForeColor = paused ? EditorialTheme.Accent : EditorialTheme.Muted;
    }

    private ClipboardEntry? GetSelectedEntry()
    {
        int idx = _entriesList.SelectedIndex;
        return idx >= 0 && idx < _visibleEntries.Count ? _visibleEntries[idx] : null;
    }

    private void UpdatePreviewAndButtons()
    {
        ClipboardEntry? entry = GetSelectedEntry();
        bool hasSelection = entry is not null;
        _copyBtn.Enabled = hasSelection;
        _pinBtn.Enabled = hasSelection;
        _appendBtn.Enabled = hasSelection;
        _deleteBtn.Enabled = hasSelection;

        if (entry is null)
        {
            _previewBox.Text = "No clipboard entries recorded yet. Copy any text anywhere in Windows and it will appear here automatically.";
            _pinBtn.Text = "PIN";
            _pinBtn.IsActive = false;
            return;
        }

        _previewBox.Text = entry.Text.Replace("\r\n", "\n").Replace("\n", Environment.NewLine);
        _pinBtn.Text = entry.IsPinned ? "UNPIN" : "PIN";
        _pinBtn.IsActive = entry.IsPinned;
        _pinBtn.Invalidate();
    }

    private void CopySelectedEntry()
    {
        ClipboardEntry? entry = GetSelectedEntry();
        if (entry is null)
        {
            return;
        }

        _copyPlainText(entry.Text);
        _showToast("[ COPIED PLAIN TEXT ]");
    }

    private void TogglePinSelected()
    {
        ClipboardEntry? entry = GetSelectedEntry();
        if (entry is null)
        {
            return;
        }

        _ledger.TogglePin(entry.Id);
        _persistLedger();
        RefreshList();
    }

    private void OnDrawEntryItem(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= _visibleEntries.Count)
        {
            return;
        }

        ClipboardEntry entry = _visibleEntries[e.Index];
        bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;

        Color bg = selected ? EditorialTheme.Surface : EditorialTheme.Paper;
        using var bgBrush = new SolidBrush(bg);
        e.Graphics.FillRectangle(bgBrush, e.Bounds);

        if (selected)
        {
            using var accent = new SolidBrush(EditorialTheme.Accent);
            e.Graphics.FillRectangle(accent, e.Bounds.Left, e.Bounds.Top, 3, e.Bounds.Height);
        }

        string singleLine = entry.Text.Replace("\r\n", " ").Replace("\n", " ").Replace("\t", " ").Trim();
        if (singleLine.Length > 90)
        {
            singleLine = singleLine[..87] + "...";
        }

        string meta = entry.IsPinned
            ? $"[ PIN ]  {entry.TimestampUtc.ToLocalTime():MMM dd HH:mm}  ·  {entry.Text.Length} chars"
            : $"{entry.TimestampUtc.ToLocalTime():MMM dd HH:mm}  ·  {entry.Text.Length} chars";

        using var textFont = EditorialTheme.Mono(8.6f, selected ? FontStyle.Bold : FontStyle.Regular);
        using var metaFont = EditorialTheme.Mono(7.5f, entry.IsPinned ? FontStyle.Bold : FontStyle.Regular);

        TextRenderer.DrawText(
            e.Graphics,
            singleLine,
            textFont,
            new Rectangle(e.Bounds.Left + 10, e.Bounds.Top + 4, e.Bounds.Width - 18, 20),
            EditorialTheme.Ink,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        TextRenderer.DrawText(
            e.Graphics,
            meta,
            metaFont,
            new Rectangle(e.Bounds.Left + 10, e.Bounds.Top + 24, e.Bounds.Width - 18, 16),
            entry.IsPinned ? EditorialTheme.Accent : EditorialTheme.Muted,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        using var rule = new Pen(EditorialTheme.Hairline, 1f);
        e.Graphics.DrawLine(rule, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
    }
}
