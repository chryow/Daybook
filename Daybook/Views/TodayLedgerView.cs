using System.Diagnostics;
using Daybook.Controls;
using Daybook.Core.Models;
using Daybook.Core.Services;
using Daybook.Theme;

namespace Daybook.Views;

internal sealed class TodayLedgerView : UserControl
{
    private readonly DailyLedgerService _ledger;
    private readonly AiClient _aiClient;
    private readonly Func<AppSettings> _getSettings;
    private readonly Action<string> _showStatusToast;
    private readonly Action<string> _openTagSearch;

    private readonly ListBox _dateSidebar;
    private readonly Label _dateBanner;
    private readonly TextBox _editor;
    private readonly EInkMarkdownPreview _markdownPreview;
    private readonly EInkButton _previewToggleBtn;
    private readonly Label _footerStats;
    private readonly System.Windows.Forms.Timer _saveDebounceTimer;

    // Non-destructive Tidy & Extract preview diff panel
    private readonly EInkPanel _tidyPanel;
    private readonly TextBox _tidyPreviewBox;
    private readonly Label _tidyHeaderLabel;
    private readonly EInkButton _tidyButton;

    private DateOnly _currentDate;
    private bool _isPreviewMode;
    private bool _suppressEditorChanged;
    private bool _hasUnsavedChanges;
    private int _tidySelectionStart = -1;
    private int _tidySelectionLength;
    private List<DateOnly> _sidebarDates = new();

    public DateOnly CurrentDate => _currentDate;

    public TodayLedgerView(
        DailyLedgerService ledger,
        AiClient aiClient,
        Func<AppSettings> getSettings,
        Action<string> showStatusToast,
        Action<string> openTagSearch)
    {
        _ledger = ledger;
        _aiClient = aiClient;
        _getSettings = getSettings;
        _showStatusToast = showStatusToast;
        _openTagSearch = openTagSearch;

        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        Dock = DockStyle.Fill;
        BackColor = EditorialTheme.Paper;
        DoubleBuffered = true;

        _saveDebounceTimer = new System.Windows.Forms.Timer { Interval = 400 };
        _saveDebounceTimer.Tick += (_, _) =>
        {
            _saveDebounceTimer.Stop();
            SaveCurrentNoteImmediate();
        };

        // Top toolbar
        var toolbar = new EInkPanel
        {
            Dock = DockStyle.Top,
            Height = 42,
            BackColor = EditorialTheme.Surface,
            Padding = new Padding(12, 7, 12, 7)
        };

        var prevBtn = new EInkButton("◄ PREV") { Width = 68, Height = 26, Location = new Point(12, 8) };
        var todayBtn = new EInkButton("TODAY") { Width = 60, Height = 26, Location = new Point(84, 8) };
        var nextBtn = new EInkButton("NEXT ►") { Width = 68, Height = 26, Location = new Point(148, 8) };

        _dateBanner = new Label
        {
            Font = EditorialTheme.Serif(10.5f, FontStyle.Bold),
            ForeColor = EditorialTheme.Ink,
            Location = new Point(226, 8),
            Size = new Size(190, 26),
            TextAlign = ContentAlignment.MiddleLeft,
            Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
        };

        _previewToggleBtn = new EInkButton("PREVIEW")
        {
            Width = 78,
            Height = 26,
            Anchor = AnchorStyles.Top | AnchorStyles.Right
        };

        var openFolderBtn = new EInkButton("FOLDER")
        {
            Width = 70,
            Height = 26,
            Anchor = AnchorStyles.Top | AnchorStyles.Right
        };

        _tidyButton = new EInkButton("TIDY & EXTRACT")
        {
            Width = 116,
            Height = 26,
            IsPrimary = true,
            Anchor = AnchorStyles.Top | AnchorStyles.Right
        };

        toolbar.Resize += (_, _) =>
        {
            _tidyButton.Location = new Point(toolbar.Width - _tidyButton.Width - 12, 8);
            openFolderBtn.Location = new Point(_tidyButton.Left - openFolderBtn.Width - 6, 8);
            _previewToggleBtn.Location = new Point(openFolderBtn.Left - _previewToggleBtn.Width - 6, 8);
            _dateBanner.Width = Math.Max(60, _previewToggleBtn.Left - _dateBanner.Left - 8);
        };

        prevBtn.Click += (_, _) => NavigateToDate(_currentDate.AddDays(-1));
        todayBtn.Click += (_, _) => NavigateToDate(DateOnly.FromDateTime(DateTime.Now));
        nextBtn.Click += (_, _) => NavigateToDate(_currentDate.AddDays(1));
        _previewToggleBtn.Click += (_, _) => TogglePreviewMode();
        openFolderBtn.Click += (_, _) => OpenNotesFolder();
        _tidyButton.Click += async (_, _) => await RunTidyAndExtractAsync();

        toolbar.Controls.Add(prevBtn);
        toolbar.Controls.Add(todayBtn);
        toolbar.Controls.Add(nextBtn);
        toolbar.Controls.Add(_dateBanner);
        toolbar.Controls.Add(_previewToggleBtn);
        toolbar.Controls.Add(openFolderBtn);
        toolbar.Controls.Add(_tidyButton);

        // Left date-list sidebar of recent notes
        var sidebarContainer = new EInkPanel
        {
            Dock = DockStyle.Left,
            Width = 124,
            BackColor = EditorialTheme.Surface
        };

        var sidebarTitle = new Label
        {
            Text = "RECENT NOTES",
            Dock = DockStyle.Top,
            Height = 28,
            Font = EditorialTheme.Mono(7.8f, FontStyle.Bold),
            ForeColor = EditorialTheme.Muted,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(10, 0, 0, 0)
        };

        _dateSidebar = new ListBox
        {
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.None,
            BackColor = EditorialTheme.Surface,
            ForeColor = EditorialTheme.Ink,
            Font = EditorialTheme.Mono(8.5f, FontStyle.Regular),
            DrawMode = DrawMode.OwnerDrawFixed,
            ItemHeight = 26,
            IntegralHeight = false
        };
        _dateSidebar.DrawItem += OnDrawDateItem;
        _dateSidebar.SelectedIndexChanged += (_, _) =>
        {
            if (_dateSidebar.SelectedIndex >= 0 && _dateSidebar.SelectedIndex < _sidebarDates.Count)
            {
                DateOnly chosen = _sidebarDates[_dateSidebar.SelectedIndex];
                if (chosen != _currentDate)
                {
                    NavigateToDate(chosen);
                }
            }
        };

        sidebarContainer.Controls.Add(_dateSidebar);
        sidebarContainer.Controls.Add(new EInkRule { Dock = DockStyle.Top });
        sidebarContainer.Controls.Add(sidebarTitle);

        // Editor & Rendered Preview host
        var editorArea = new EInkPanel
        {
            Dock = DockStyle.Fill,
            BackColor = EditorialTheme.Paper,
            Padding = new Padding(16, 12, 16, 8)
        };

        _editor = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            BorderStyle = BorderStyle.None,
            BackColor = EditorialTheme.Paper,
            ForeColor = EditorialTheme.Ink,
            Font = EditorialTheme.Mono(9.5f, FontStyle.Regular),
            ScrollBars = ScrollBars.Vertical,
            AcceptsReturn = true,
            AcceptsTab = true,
            WordWrap = true
        };
        _editor.TextChanged += OnEditorTextChanged;
        _editor.KeyDown += OnEditorKeyDown;

        _markdownPreview = new EInkMarkdownPreview
        {
            Dock = DockStyle.Fill,
            Visible = false
        };
        _markdownPreview.ChecklistToggled += OnPreviewChecklistToggled;
        _markdownPreview.LinkClicked += OnPreviewLinkClicked;
        _markdownPreview.TagClicked += tag => _openTagSearch(tag);

        editorArea.Controls.Add(_editor);
        editorArea.Controls.Add(_markdownPreview);

        // Non-destructive Tidy & Extract preview panel (docked bottom inside editor column)
        _tidyPanel = new EInkPanel
        {
            Dock = DockStyle.Bottom,
            Height = 210,
            BackColor = EditorialTheme.Surface,
            Visible = false
        };

        var tidyBar = new EInkPanel
        {
            Dock = DockStyle.Top,
            Height = 36,
            BackColor = EditorialTheme.Surface,
            Padding = new Padding(12, 5, 12, 5)
        };

        _tidyHeaderLabel = new Label
        {
            Text = "TIDY & EXTRACT PREVIEW (NON-DESTRUCTIVE)",
            Font = EditorialTheme.Mono(8.2f, FontStyle.Bold),
            ForeColor = EditorialTheme.Accent,
            Location = new Point(12, 8),
            Size = new Size(300, 20),
            TextAlign = ContentAlignment.MiddleLeft
        };

        var applyBtn = new EInkButton("APPLY") { Width = 72, Height = 24, IsPrimary = true };
        var insertBtn = new EInkButton("INSERT BELOW") { Width = 108, Height = 24 };
        var dismissBtn = new EInkButton("DISMISS") { Width = 74, Height = 24 };

        tidyBar.Resize += (_, _) =>
        {
            dismissBtn.Location = new Point(tidyBar.Width - dismissBtn.Width - 12, 6);
            insertBtn.Location = new Point(dismissBtn.Left - insertBtn.Width - 6, 6);
            applyBtn.Location = new Point(insertBtn.Left - applyBtn.Width - 6, 6);
        };

        applyBtn.Click += (_, _) => ApplyTidyPreview(insertBelow: false);
        insertBtn.Click += (_, _) => ApplyTidyPreview(insertBelow: true);
        dismissBtn.Click += (_, _) => _tidyPanel.Visible = false;

        tidyBar.Controls.Add(_tidyHeaderLabel);
        tidyBar.Controls.Add(applyBtn);
        tidyBar.Controls.Add(insertBtn);
        tidyBar.Controls.Add(dismissBtn);

        _tidyPreviewBox = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            BorderStyle = BorderStyle.None,
            BackColor = EditorialTheme.Paper,
            ForeColor = EditorialTheme.Ink,
            Font = EditorialTheme.Mono(9f, FontStyle.Regular),
            ScrollBars = ScrollBars.Vertical,
            WordWrap = true
        };

        var tidyContentWrap = new EInkPanel
        {
            Dock = DockStyle.Fill,
            BackColor = EditorialTheme.Paper,
            Padding = new Padding(14, 10, 14, 10)
        };
        tidyContentWrap.Controls.Add(_tidyPreviewBox);

        _tidyPanel.Controls.Add(tidyContentWrap);
        _tidyPanel.Controls.Add(new EInkRule { Dock = DockStyle.Top });
        _tidyPanel.Controls.Add(tidyBar);
        _tidyPanel.Controls.Add(new EInkRule(color: EditorialTheme.Accent) { Dock = DockStyle.Top });

        // Bottom live checklist status strip
        var statusBar = new EInkPanel
        {
            Dock = DockStyle.Bottom,
            Height = 28,
            BackColor = EditorialTheme.Surface,
            Padding = new Padding(14, 0, 14, 0)
        };

        _footerStats = new Label
        {
            Dock = DockStyle.Fill,
            Font = EditorialTheme.Mono(8.2f, FontStyle.Bold),
            ForeColor = EditorialTheme.Muted,
            TextAlign = ContentAlignment.MiddleLeft,
            Text = "0 OPEN · 0 DONE · SAVED"
        };

        var shortcutHint = new Label
        {
            Dock = DockStyle.Right,
            Width = 260,
            Font = EditorialTheme.Mono(7.8f, FontStyle.Regular),
            ForeColor = EditorialTheme.Muted,
            TextAlign = ContentAlignment.MiddleRight,
            Text = "CTRL+ENTER TASK · CTRL+P PREVIEW"
        };

        statusBar.Controls.Add(_footerStats);
        statusBar.Controls.Add(shortcutHint);

        // Assemble right column (editor + tidy preview + status strip)
        var rightColumn = new EInkPanel { Dock = DockStyle.Fill, BackColor = EditorialTheme.Paper };
        rightColumn.Controls.Add(editorArea);
        rightColumn.Controls.Add(_tidyPanel);
        rightColumn.Controls.Add(new EInkRule { Dock = DockStyle.Bottom });
        rightColumn.Controls.Add(statusBar);

        Controls.Add(rightColumn);
        Controls.Add(new EInkRule(vertical: true) { Dock = DockStyle.Left });
        Controls.Add(sidebarContainer);
        Controls.Add(new EInkRule { Dock = DockStyle.Top });
        Controls.Add(toolbar);

        NavigateToDate(DateOnly.FromDateTime(DateTime.Now));
    }

    public void NavigateToDate(DateOnly date)
    {
        FlushPendingSave();
        _currentDate = date;
        DailyNote note = _ledger.OpenOrCreateNote(date);

        _suppressEditorChanged = true;
        _editor.Text = note.Content.Replace("\n", Environment.NewLine);
        _editor.SelectionStart = _editor.TextLength;
        _editor.SelectionLength = 0;
        _suppressEditorChanged = false;
        _hasUnsavedChanges = false;
        _tidyPanel.Visible = false;

        if (_isPreviewMode)
        {
            _markdownPreview.SetMarkdown(_editor.Text);
        }

        _dateBanner.Text = $"{date:yyyy-MM-dd} · {date:ddd, MMM d}";
        RefreshDateSidebar();
        UpdateChecklistFooter("SAVED");

        if (note.WasNewlyCreated && note.CarriedOverCount > 0)
        {
            _showStatusToast($"[ CARRIED OVER {note.CarriedOverCount} TASK{(note.CarriedOverCount == 1 ? "" : "S")} ]");
        }
    }

    public void JumpToDateAndLine(DateOnly date, int oneBasedLineNumber)
    {
        if (_isPreviewMode)
        {
            SetPreviewMode(false);
        }

        if (date != _currentDate)
        {
            NavigateToDate(date);
        }

        int lineIdx = Math.Max(0, oneBasedLineNumber - 1);
        int charIndex = _editor.GetFirstCharIndexFromLine(lineIdx);
        if (charIndex >= 0 && charIndex <= _editor.TextLength)
        {
            string[] lines = _editor.Lines;
            int lineLen = lineIdx < lines.Length ? lines[lineIdx].Length : 0;
            _editor.SelectionStart = charIndex;
            _editor.SelectionLength = lineLen;
            _editor.ScrollToCaret();
        }

        _editor.Focus();
    }

    public void ReloadIfShowing(DateOnly date)
    {
        if (date != _currentDate)
        {
            RefreshDateSidebar();
            return;
        }

        FlushPendingSave();
        DailyNote note = _ledger.OpenOrCreateNote(date);
        _suppressEditorChanged = true;
        _editor.Text = note.Content.Replace("\n", Environment.NewLine);
        _editor.SelectionStart = _editor.TextLength;
        _suppressEditorChanged = false;

        if (_isPreviewMode)
        {
            _markdownPreview.SetMarkdown(_editor.Text);
        }

        UpdateChecklistFooter("SAVED");
        RefreshDateSidebar();
    }

    public void TogglePreviewMode() => SetPreviewMode(!_isPreviewMode);

    public void SetPreviewMode(bool preview)
    {
        _isPreviewMode = preview;
        if (_isPreviewMode)
        {
            FlushPendingSave();
            _markdownPreview.SetMarkdown(_editor.Text);
            _editor.Visible = false;
            _markdownPreview.Visible = true;
            _markdownPreview.BringToFront();
            _previewToggleBtn.Text = "EDIT";
            _previewToggleBtn.IsActive = true;
        }
        else
        {
            _markdownPreview.Visible = false;
            _editor.Visible = true;
            _editor.BringToFront();
            _editor.Focus();
            _previewToggleBtn.Text = "PREVIEW";
            _previewToggleBtn.IsActive = false;
        }

        _previewToggleBtn.Invalidate();
    }

    public void FlushPendingSave()
    {
        _saveDebounceTimer.Stop();
        if (_hasUnsavedChanges)
        {
            SaveCurrentNoteImmediate();
        }
    }

    public void FocusEditor()
    {
        if (_isPreviewMode)
        {
            _markdownPreview.Focus();
        }
        else
        {
            _editor.Focus();
        }
    }

    private void OnPreviewChecklistToggled(int zeroBasedLineIndex)
    {
        string normalized = _editor.Text.Replace("\r\n", "\n");
        string updated = DailyLedgerService.ToggleChecklistAtLineIndex(normalized, zeroBasedLineIndex);

        _suppressEditorChanged = true;
        _editor.Text = updated.Replace("\n", Environment.NewLine);
        _suppressEditorChanged = false;

        SaveCurrentNoteImmediate();
        _markdownPreview.SetMarkdown(_editor.Text);
    }

    private void OnPreviewLinkClicked(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = uri.AbsoluteUri,
                UseShellExecute = true
            });
        }
        catch (Exception ex)
        {
            _showStatusToast($"[ LINK ERROR: {ex.Message} ]");
        }
    }

    private void OnEditorTextChanged(object? sender, EventArgs e)
    {
        if (_suppressEditorChanged)
        {
            return;
        }

        _hasUnsavedChanges = true;
        UpdateChecklistFooter("SAVING…");
        _saveDebounceTimer.Stop();
        _saveDebounceTimer.Start();
    }

    private void OnEditorKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Control && e.KeyCode == Keys.Enter)
        {
            e.SuppressKeyPress = true;
            e.Handled = true;
            ToggleChecklistOnCurrentLine();
            return;
        }

        if (e.Control && e.KeyCode == Keys.S)
        {
            e.SuppressKeyPress = true;
            e.Handled = true;
            FlushPendingSave();
            _showStatusToast("[ SAVED ]");
            return;
        }

        if (e.Control && e.KeyCode == Keys.P)
        {
            e.SuppressKeyPress = true;
            e.Handled = true;
            TogglePreviewMode();
        }
    }

    private void ToggleChecklistOnCurrentLine()
    {
        string normalized = _editor.Text.Replace("\r\n", "\n");
        int caretNorm = MapWinFormsIndexToNormalized(_editor.Text, _editor.SelectionStart);

        ChecklistToggleResult toggled = DailyLedgerService.ToggleChecklistAtCaret(normalized, caretNorm);
        if (!toggled.Changed)
        {
            return;
        }

        string winText = toggled.UpdatedText.Replace("\n", Environment.NewLine);
        int winCaret = MapNormalizedIndexToWinForms(toggled.UpdatedText, toggled.NewCaretIndex);

        _suppressEditorChanged = true;
        _editor.Text = winText;
        _editor.SelectionStart = Math.Clamp(winCaret, 0, _editor.TextLength);
        _editor.SelectionLength = 0;
        _suppressEditorChanged = false;

        _hasUnsavedChanges = true;
        UpdateChecklistFooter("SAVING…");
        _saveDebounceTimer.Stop();
        _saveDebounceTimer.Start();
    }

    private static int MapWinFormsIndexToNormalized(string winText, int index)
    {
        int clamped = Math.Clamp(index, 0, winText.Length);
        int crCount = 0;
        for (int i = 0; i < clamped; i++)
        {
            if (winText[i] == '\r') crCount++;
        }

        return clamped - crCount;
    }

    private static int MapNormalizedIndexToWinForms(string normalizedText, int normIndex)
    {
        int clamped = Math.Clamp(normIndex, 0, normalizedText.Length);
        int lfCount = 0;
        for (int i = 0; i < clamped; i++)
        {
            if (normalizedText[i] == '\n') lfCount++;
        }

        return clamped + lfCount;
    }

    private void SaveCurrentNoteImmediate()
    {
        try
        {
            string normalized = _editor.Text.Replace("\r\n", "\n");
            _ledger.SaveNote(_currentDate, normalized);
            _hasUnsavedChanges = false;
            UpdateChecklistFooter("SAVED");
        }
        catch (Exception ex)
        {
            UpdateChecklistFooter($"SAVE ERROR: {ex.Message}");
        }
    }

    private void UpdateChecklistFooter(string saveState)
    {
        ChecklistStats stats = DailyLedgerService.CountChecklistItems(_editor.Text);
        _footerStats.Text = $"{stats.OpenCount} OPEN · {stats.DoneCount} DONE · {saveState}";
    }

    private void RefreshDateSidebar()
    {
        _sidebarDates = _ledger.ListNoteDates(60).ToList();
        if (!_sidebarDates.Contains(_currentDate))
        {
            _sidebarDates.Insert(0, _currentDate);
            _sidebarDates.Sort((a, b) => b.CompareTo(a));
        }

        _dateSidebar.BeginUpdate();
        _dateSidebar.Items.Clear();
        foreach (DateOnly d in _sidebarDates)
        {
            _dateSidebar.Items.Add(d);
        }

        int selectedIdx = _sidebarDates.IndexOf(_currentDate);
        if (selectedIdx >= 0)
        {
            _dateSidebar.SelectedIndex = selectedIdx;
        }
        _dateSidebar.EndUpdate();
    }

    private void OnDrawDateItem(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= _sidebarDates.Count)
        {
            return;
        }

        DateOnly date = _sidebarDates[e.Index];
        bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;
        bool isToday = date == DateOnly.FromDateTime(DateTime.Now);

        Color bg = selected ? EditorialTheme.Paper : EditorialTheme.Surface;
        using var bgBrush = new SolidBrush(bg);
        e.Graphics.FillRectangle(bgBrush, e.Bounds);

        if (selected)
        {
            using var stamp = new SolidBrush(EditorialTheme.Accent);
            e.Graphics.FillRectangle(stamp, e.Bounds.Left, e.Bounds.Top, 3, e.Bounds.Height);
        }

        string label = isToday ? $"{date:yyyy-MM-dd} •" : $"{date:yyyy-MM-dd}";
        Color fg = selected ? EditorialTheme.Ink : (isToday ? EditorialTheme.Accent : EditorialTheme.Muted);
        using var font = EditorialTheme.Mono(8.3f, selected || isToday ? FontStyle.Bold : FontStyle.Regular);

        TextRenderer.DrawText(
            e.Graphics,
            label,
            font,
            new Rectangle(e.Bounds.Left + 10, e.Bounds.Top, e.Bounds.Width - 12, e.Bounds.Height),
            fg,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }

    private void OpenNotesFolder()
    {
        try
        {
            if (!SafeFolderLauncher.TryBuildExplorerStartInfo(_ledger.NotesDirectory, out ProcessStartInfo? psi, out string? error, createIfMissing: true) || psi is null)
            {
                MessageBox.Show(this, $"Could not open folder:\n{error}", "Daybook", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            Process.Start(psi);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Could not open folder:\n{ex.Message}", "Daybook", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private async Task RunTidyAndExtractAsync()
    {
        string sourceText;
        if (!_isPreviewMode && _editor.SelectionLength > 0)
        {
            _tidySelectionStart = _editor.SelectionStart;
            _tidySelectionLength = _editor.SelectionLength;
            sourceText = _editor.SelectedText;
            _tidyHeaderLabel.Text = "TIDY & EXTRACT PREVIEW (SELECTION)";
        }
        else
        {
            _tidySelectionStart = -1;
            _tidySelectionLength = 0;
            sourceText = _editor.Text;
            _tidyHeaderLabel.Text = "TIDY & EXTRACT PREVIEW (FULL NOTE)";
        }

        if (string.IsNullOrWhiteSpace(sourceText))
        {
            _showStatusToast("[ NOTE IS EMPTY ]");
            return;
        }

        _tidyButton.Enabled = false;
        _tidyButton.Text = "WORKING…";
        _tidyPanel.Visible = true;
        _tidyPreviewBox.Text = "Cleaning note & extracting action items...";

        try
        {
            AiResult result = await _aiClient.TidyAndExtractAsync(_getSettings(), sourceText);
            if (result.Success)
            {
                _tidyPreviewBox.Text = result.Content.Replace("\r\n", "\n").Replace("\n", Environment.NewLine);
            }
            else
            {
                _tidyPreviewBox.Text = $"Unable to tidy note: {result.ErrorMessage}\r\n\r\nConfigure Gemini API Key or local Ollama endpoint in Settings.";
            }
        }
        finally
        {
            _tidyButton.Text = "TIDY & EXTRACT";
            _tidyButton.Enabled = true;
        }
    }

    private void ApplyTidyPreview(bool insertBelow)
    {
        string preview = _tidyPreviewBox.Text.Trim();
        if (string.IsNullOrEmpty(preview) || preview.StartsWith("Unable to tidy note:"))
        {
            return;
        }

        if (insertBelow)
        {
            string trimmed = _editor.Text.TrimEnd();
            _editor.Text = string.IsNullOrEmpty(trimmed)
                ? preview + Environment.NewLine
                : trimmed + Environment.NewLine + Environment.NewLine + "## Tidied Summary" + Environment.NewLine + preview + Environment.NewLine;
        }
        else if (_tidySelectionStart >= 0 && _tidySelectionLength > 0 && _tidySelectionStart + _tidySelectionLength <= _editor.TextLength)
        {
            _editor.Text = _editor.Text[.._tidySelectionStart] + preview + _editor.Text[(_tidySelectionStart + _tidySelectionLength)..];
        }
        else
        {
            _editor.Text = preview + Environment.NewLine;
        }

        _tidyPanel.Visible = false;
        SaveCurrentNoteImmediate();
        if (_isPreviewMode)
        {
            _markdownPreview.SetMarkdown(_editor.Text);
        }

        _showStatusToast(insertBelow ? "[ INSERTED BELOW ]" : "[ APPLIED TO NOTE ]");
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            FlushPendingSave();
            _saveDebounceTimer.Dispose();
        }
        base.Dispose(disposing);
    }
}
