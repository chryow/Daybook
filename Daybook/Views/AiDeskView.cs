using Daybook.Controls;
using Daybook.Core.Models;
using Daybook.Core.Services;
using Daybook.Theme;

namespace Daybook.Views;

internal sealed class AiDeskView : UserControl
{
    private readonly AiClient _aiClient;
    private readonly Func<AppSettings> _getSettings;
    private readonly Func<string> _getNotesDir;
    private readonly Func<string> _readClipboardText;
    private readonly Action<string> _copyPlainText;
    private readonly Action<string> _appendToToday;
    private readonly Action<string> _showToast;

    private readonly EInkInputFrame _askInput;
    private readonly EInkButton _askButton;
    private readonly EInkButton _digestButton;
    private readonly TextBox _askOutput;

    private readonly TextBox _clipSourceBox;
    private readonly TextBox _clipResultBox;
    private readonly EInkButton[] _transformButtons;

    public AiDeskView(
        AiClient aiClient,
        Func<AppSettings> getSettings,
        Func<string> getNotesDir,
        Func<string> readClipboardText,
        Action<string> copyPlainText,
        Action<string> appendToToday,
        Action<string> showToast)
    {
        _aiClient = aiClient;
        _getSettings = getSettings;
        _getNotesDir = getNotesDir;
        _readClipboardText = readClipboardText;
        _copyPlainText = copyPlainText;
        _appendToToday = appendToToday;
        _showToast = showToast;

        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        Dock = DockStyle.Fill;
        BackColor = EditorialTheme.Paper;
        DoubleBuffered = true;
        Padding = new Padding(16, 12, 16, 12);

        var split = new SplitContainer
        {
            Dock = DockStyle.Fill,
            Orientation = Orientation.Horizontal,
            BackColor = EditorialTheme.Hairline,
            SplitterWidth = 1,
            SplitterDistance = 264
        };
        split.Panel1.BackColor = EditorialTheme.Paper;
        split.Panel2.BackColor = EditorialTheme.Paper;

        // === TOP PANEL: ASK MY NOTES + WEEKLY DIGEST ===
        var askTitle = new Label
        {
            Text = "ASK MY NOTES  &  WEEKLY DIGEST (7D)",
            Dock = DockStyle.Top,
            Height = 24,
            Font = EditorialTheme.Serif(10.5f, FontStyle.Bold),
            ForeColor = EditorialTheme.Ink,
            TextAlign = ContentAlignment.MiddleLeft
        };

        var askBar = new EInkPanel
        {
            Dock = DockStyle.Top,
            Height = 36,
            BackColor = EditorialTheme.Paper,
            Padding = new Padding(0, 4, 0, 4)
        };

        _digestButton = new EInkButton("WEEKLY DIGEST")
        {
            Dock = DockStyle.Right,
            Width = 120
        };
        _digestButton.Click += async (_, _) => await RunWeeklyDigestAsync();

        var digestSpacer = new Panel { Dock = DockStyle.Right, Width = 6, BackColor = EditorialTheme.Paper };

        _askButton = new EInkButton("ASK DESK")
        {
            Dock = DockStyle.Right,
            Width = 88,
            IsPrimary = true
        };
        _askButton.Click += async (_, _) => await RunAskNotesAsync();

        var askSpacer = new Panel { Dock = DockStyle.Right, Width = 8, BackColor = EditorialTheme.Paper };

        _askInput = new EInkInputFrame("Ask across daily notes (e.g. \"what did we decide last week?\")")
        {
            Dock = DockStyle.Fill
        };
        _askInput.Input.KeyDown += async (_, e) =>
        {
            if (e.KeyCode == Keys.Enter)
            {
                e.SuppressKeyPress = true;
                await RunAskNotesAsync();
            }
        };

        askBar.Controls.Add(_askInput);
        askBar.Controls.Add(askSpacer);
        askBar.Controls.Add(_askButton);
        askBar.Controls.Add(digestSpacer);
        askBar.Controls.Add(_digestButton);

        var askOutputFrame = new EInkPanel
        {
            Dock = DockStyle.Fill,
            BackColor = EditorialTheme.Surface,
            Padding = new Padding(1)
        };
        var askOutputInner = new EInkPanel
        {
            Dock = DockStyle.Fill,
            BackColor = EditorialTheme.Paper,
            Padding = new Padding(10, 8, 10, 8)
        };
        _askOutput = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            BorderStyle = BorderStyle.None,
            BackColor = EditorialTheme.Paper,
            ForeColor = EditorialTheme.Ink,
            Font = EditorialTheme.Mono(8.8f, FontStyle.Regular),
            ScrollBars = ScrollBars.Vertical,
            Text = "Ask a question across all local YYYY-MM-DD.md notes with [YYYY-MM-DD] citations, or click WEEKLY DIGEST to generate a 7-day Friday standup report (with automatic offline task rollup fallback)."
        };
        askOutputInner.Controls.Add(_askOutput);
        askOutputFrame.Controls.Add(askOutputInner);
        askOutputFrame.Paint += (_, e) =>
        {
            using var pen = new Pen(EditorialTheme.Hairline, 1f);
            e.Graphics.DrawRectangle(pen, 0, 0, askOutputFrame.Width - 1, askOutputFrame.Height - 1);
        };

        var askActionBar = new EInkPanel
        {
            Dock = DockStyle.Bottom,
            Height = 32,
            BackColor = EditorialTheme.Paper,
            Padding = new Padding(0, 4, 0, 4)
        };
        var copyAskBtn = new EInkButton("COPY OUTPUT") { Dock = DockStyle.Right, Width = 104, Height = 24 };
        var askActGap = new Panel { Dock = DockStyle.Right, Width = 6, BackColor = EditorialTheme.Paper };
        var appendAskBtn = new EInkButton("APPEND TO TODAY") { Dock = DockStyle.Right, Width = 124, Height = 24 };

        copyAskBtn.Click += (_, _) =>
        {
            if (!string.IsNullOrWhiteSpace(_askOutput.Text))
            {
                _copyPlainText(_askOutput.Text);
                _showToast("[ COPIED OUTPUT ]");
            }
        };
        appendAskBtn.Click += (_, _) =>
        {
            if (!string.IsNullOrWhiteSpace(_askOutput.Text))
            {
                _appendToToday(_askOutput.Text);
                _showToast("[ APPENDED TO TODAY ]");
            }
        };

        askActionBar.Controls.Add(appendAskBtn);
        askActionBar.Controls.Add(askActGap);
        askActionBar.Controls.Add(copyAskBtn);

        var askSpacerTop = new Panel { Dock = DockStyle.Top, Height = 6, BackColor = EditorialTheme.Paper };

        split.Panel1.Controls.Add(askOutputFrame);
        split.Panel1.Controls.Add(askSpacerTop);
        split.Panel1.Controls.Add(askBar);
        split.Panel1.Controls.Add(askTitle);
        split.Panel1.Controls.Add(askActionBar);

        // === BOTTOM PANEL: CLIPBOARD QUICK-TRANSFORM ===
        var clipHeaderPanel = new EInkPanel
        {
            Dock = DockStyle.Top,
            Height = 30,
            BackColor = EditorialTheme.Paper,
            Padding = new Padding(0, 6, 0, 0)
        };

        var clipTitle = new Label
        {
            Text = "CLIPBOARD QUICK-TRANSFORM  (CTRL+SHIFT+E)",
            Dock = DockStyle.Fill,
            Font = EditorialTheme.Serif(10.5f, FontStyle.Bold),
            ForeColor = EditorialTheme.Ink,
            TextAlign = ContentAlignment.MiddleLeft
        };

        var refreshClipBtn = new EInkButton("LOAD CLIPBOARD")
        {
            Dock = DockStyle.Right,
            Width = 122,
            Height = 24
        };
        refreshClipBtn.Click += (_, _) => LoadFromClipboard();

        clipHeaderPanel.Controls.Add(clipTitle);
        clipHeaderPanel.Controls.Add(refreshClipBtn);

        var actionsFlow = new FlowLayoutPanel
        {
            Dock = DockStyle.Top,
            Height = 36,
            BackColor = EditorialTheme.Paper,
            FlowDirection = FlowDirection.LeftToRight,
            WrapContents = false,
            Padding = new Padding(0, 4, 0, 4)
        };

        var btnFix = new EInkButton("FIX LINEBREAKS") { Width = 122, Height = 26, Margin = new Padding(0, 0, 6, 0) };
        var btnPolish = new EInkButton("POLISH TONE") { Width = 104, Height = 26, Margin = new Padding(0, 0, 6, 0) };
        var btnTable = new EInkButton("TO MD TABLE") { Width = 106, Height = 26, Margin = new Padding(0, 0, 6, 0) };
        var btnSummary = new EInkButton("SUMMARIZE") { Width = 96, Height = 26, Margin = new Padding(0, 0, 6, 0) };

        btnFix.Click += async (_, _) => await RunClipboardTransformAsync(ClipboardTransformKind.FixLinebreaks);
        btnPolish.Click += async (_, _) => await RunClipboardTransformAsync(ClipboardTransformKind.PolishTone);
        btnTable.Click += async (_, _) => await RunClipboardTransformAsync(ClipboardTransformKind.ToMarkdownTable);
        btnSummary.Click += async (_, _) => await RunClipboardTransformAsync(ClipboardTransformKind.Summarize);

        _transformButtons = [btnFix, btnPolish, btnTable, btnSummary];
        actionsFlow.Controls.AddRange(_transformButtons);

        var ioTable = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            BackColor = EditorialTheme.Paper,
            Margin = new Padding(0)
        };
        ioTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 45f));
        ioTable.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 55f));
        ioTable.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

        (_clipSourceBox, Control srcCard) = CreateFramedBox("CLIPBOARD INPUT", readOnly: false);
        (_clipResultBox, Control resCard) = CreateFramedBox("TRANSFORM RESULT", readOnly: true);
        srcCard.Margin = new Padding(0, 0, 6, 0);
        resCard.Margin = new Padding(6, 0, 0, 0);

        ioTable.Controls.Add(srcCard, 0, 0);
        ioTable.Controls.Add(resCard, 1, 0);

        var resultBar = new EInkPanel
        {
            Dock = DockStyle.Bottom,
            Height = 34,
            BackColor = EditorialTheme.Paper,
            Padding = new Padding(0, 6, 0, 0)
        };

        var copyResBtn = new EInkButton("COPY RESULT") { Width = 112, Height = 26, IsPrimary = true, Dock = DockStyle.Right };
        var gap = new Panel { Width = 8, Dock = DockStyle.Right, BackColor = EditorialTheme.Paper };
        var appendBtn = new EInkButton("APPEND TO TODAY") { Width = 132, Height = 26, Dock = DockStyle.Right };

        copyResBtn.Click += (_, _) =>
        {
            if (!string.IsNullOrWhiteSpace(_clipResultBox.Text))
            {
                _copyPlainText(_clipResultBox.Text);
                _showToast("[ COPIED RESULT ]");
            }
        };

        appendBtn.Click += (_, _) =>
        {
            if (!string.IsNullOrWhiteSpace(_clipResultBox.Text))
            {
                _appendToToday(_clipResultBox.Text);
                _showToast("[ APPENDED TO TODAY ]");
            }
        };

        resultBar.Controls.Add(appendBtn);
        resultBar.Controls.Add(gap);
        resultBar.Controls.Add(copyResBtn);

        split.Panel2.Controls.Add(ioTable);
        split.Panel2.Controls.Add(actionsFlow);
        split.Panel2.Controls.Add(clipHeaderPanel);
        split.Panel2.Controls.Add(resultBar);

        Controls.Add(split);
    }

    public void LoadFromClipboard(bool focusResultArea = false)
    {
        string text = _readClipboardText();
        _clipSourceBox.Text = text.Replace("\r\n", "\n").Replace("\n", Environment.NewLine);
        if (focusResultArea)
        {
            _clipSourceBox.Focus();
        }
    }

    public void FocusAskInput() => _askInput.Input.Focus();

    private async Task RunAskNotesAsync()
    {
        string question = _askInput.Input.Text.Trim();
        if (string.IsNullOrEmpty(question))
        {
            return;
        }

        _askButton.Enabled = false;
        _digestButton.Enabled = false;
        _askButton.Text = "SEARCHING…";
        _askOutput.Text = "Searching local daily notes...";

        try
        {
            AiResult result = await _aiClient.AskMyNotesAsync(
                _getSettings(),
                _getNotesDir(),
                question,
                DateOnly.FromDateTime(DateTime.Now));

            _askOutput.Text = result.Content.Replace("\r\n", "\n").Replace("\n", Environment.NewLine);
        }
        finally
        {
            _askButton.Text = "ASK DESK";
            _askButton.Enabled = true;
            _digestButton.Enabled = true;
        }
    }

    private async Task RunWeeklyDigestAsync()
    {
        _askButton.Enabled = false;
        _digestButton.Enabled = false;
        _digestButton.Text = "COMPILING…";
        _askOutput.Text = "Aggregating the last 7 daily notes into a weekly digest...";

        try
        {
            AiResult result = await _aiClient.GenerateWeeklyDigestAsync(
                _getSettings(),
                _getNotesDir(),
                DateOnly.FromDateTime(DateTime.Now),
                days: 7);

            _askOutput.Text = result.Content.Replace("\r\n", "\n").Replace("\n", Environment.NewLine);
            _showToast(result.IsOfflineFallback ? "[ OFFLINE WEEKLY ROLLUP ]" : "[ WEEKLY DIGEST READY ]");
        }
        finally
        {
            _digestButton.Text = "WEEKLY DIGEST";
            _askButton.Enabled = true;
            _digestButton.Enabled = true;
        }
    }

    private async Task RunClipboardTransformAsync(ClipboardTransformKind kind)
    {
        if (string.IsNullOrWhiteSpace(_clipSourceBox.Text))
        {
            LoadFromClipboard();
        }

        string input = _clipSourceBox.Text.Trim();
        if (string.IsNullOrEmpty(input))
        {
            _clipResultBox.Text = "Clipboard is empty. Copy some text first, then click a transform button.";
            return;
        }

        foreach (var btn in _transformButtons) btn.Enabled = false;
        _clipResultBox.Text = "Transforming...";

        try
        {
            AiResult result = await _aiClient.TransformClipboardAsync(_getSettings(), kind, input);
            _clipResultBox.Text = result.Success
                ? result.Content.Replace("\r\n", "\n").Replace("\n", Environment.NewLine)
                : $"Transform unavailable: {result.ErrorMessage}\r\n\r\nConfigure Gemini API Key or local Ollama endpoint in Settings.";
        }
        finally
        {
            foreach (var btn in _transformButtons) btn.Enabled = true;
        }
    }

    private static (TextBox Box, Control Card) CreateFramedBox(string header, bool readOnly)
    {
        var outer = new EInkPanel
        {
            Dock = DockStyle.Fill,
            BackColor = EditorialTheme.Paper,
            Padding = new Padding(1)
        };
        outer.Paint += (_, e) =>
        {
            using var pen = new Pen(EditorialTheme.Hairline, 1f);
            e.Graphics.DrawRectangle(pen, 0, 0, outer.Width - 1, outer.Height - 1);
        };

        var hdr = new Label
        {
            Text = "  " + header,
            Dock = DockStyle.Top,
            Height = 22,
            BackColor = EditorialTheme.Surface,
            ForeColor = EditorialTheme.Muted,
            Font = EditorialTheme.Mono(7.8f, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft
        };

        var inner = new EInkPanel
        {
            Dock = DockStyle.Fill,
            BackColor = EditorialTheme.Paper,
            Padding = new Padding(8, 6, 8, 6)
        };

        var tb = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = readOnly,
            BorderStyle = BorderStyle.None,
            BackColor = EditorialTheme.Paper,
            ForeColor = EditorialTheme.Ink,
            Font = EditorialTheme.Mono(8.8f, FontStyle.Regular),
            ScrollBars = ScrollBars.Vertical,
            WordWrap = true
        };

        inner.Controls.Add(tb);
        outer.Controls.Add(inner);
        outer.Controls.Add(new EInkRule { Dock = DockStyle.Top });
        outer.Controls.Add(hdr);
        return (tb, outer);
    }
}
