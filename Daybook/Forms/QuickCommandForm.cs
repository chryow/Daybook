using Daybook.Core.Models;
using Daybook.Core.Services;
using Daybook.Theme;

namespace Daybook.Forms;

internal sealed class QuickCommandForm : Form
{
    private readonly TextBox _inputBox;
    private readonly ListBox _resultsList;
    private readonly Label _hintFooter;
    private readonly Action<QuickCommandResult> _onExecute;
    private IReadOnlyList<QuickCommandResult> _currentItems = Array.Empty<QuickCommandResult>();
    private bool _closing;

    public QuickCommandForm(Action<QuickCommandResult> onExecute)
    {
        _onExecute = onExecute;

        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        DoubleBuffered = true;
        KeyPreview = true;
        BackColor = EditorialTheme.Paper;
        Width = 620;
        Height = 356;

        // Position centered near upper-third of the active monitor
        Rectangle screen = Screen.FromPoint(Cursor.Position).WorkingArea;
        Location = new Point(
            screen.Left + (screen.Width - Width) / 2,
            screen.Top + Math.Max(40, (int)(screen.Height * 0.22)));

        var topStrip = new Panel
        {
            Dock = DockStyle.Top,
            Height = 46,
            BackColor = EditorialTheme.Paper,
            Padding = new Padding(14, 12, 14, 8)
        };

        var promptGlyph = new Label
        {
            Text = "›",
            Font = EditorialTheme.Serif(14f, FontStyle.Bold),
            ForeColor = EditorialTheme.Accent,
            Dock = DockStyle.Left,
            Width = 22,
            TextAlign = ContentAlignment.MiddleLeft
        };

        _inputBox = new TextBox
        {
            BorderStyle = BorderStyle.None,
            BackColor = EditorialTheme.Paper,
            ForeColor = EditorialTheme.Ink,
            Font = EditorialTheme.Mono(10.5f, FontStyle.Regular),
            Dock = DockStyle.Fill,
            PlaceholderText = "Math, units (12 km to mi), timezone, #HEX, uuid, pass 20, ts, > note, timer 25m..."
        };
        _inputBox.TextChanged += (_, _) => RefreshSuggestions();

        topStrip.Controls.Add(_inputBox);
        topStrip.Controls.Add(promptGlyph);

        var dividerTop = new Panel { Dock = DockStyle.Top, Height = 1, BackColor = EditorialTheme.Ink };

        _resultsList = new ListBox
        {
            Dock = DockStyle.Fill,
            BorderStyle = BorderStyle.None,
            BackColor = EditorialTheme.Paper,
            ForeColor = EditorialTheme.Ink,
            DrawMode = DrawMode.OwnerDrawFixed,
            ItemHeight = 46,
            IntegralHeight = false
        };
        _resultsList.DrawItem += OnDrawResultItem;
        _resultsList.MouseDoubleClick += (_, _) => ExecuteSelected();
        _resultsList.MouseClick += (_, e) =>
        {
            int idx = _resultsList.IndexFromPoint(e.Location);
            if (idx >= 0)
            {
                _resultsList.SelectedIndex = idx;
                ExecuteSelected();
            }
        };

        var dividerBottom = new Panel { Dock = DockStyle.Bottom, Height = 1, BackColor = EditorialTheme.Hairline };

        _hintFooter = new Label
        {
            Dock = DockStyle.Bottom,
            Height = 26,
            BackColor = EditorialTheme.Surface,
            ForeColor = EditorialTheme.Muted,
            Font = EditorialTheme.Mono(7.8f, FontStyle.Regular),
            Text = "  ENTER COPY / RUN  ·  UNITS  ·  #HEX  ·  UUID / PASS / TS  ·  > NOTE  ·  ESC CLOSE",
            TextAlign = ContentAlignment.MiddleLeft
        };

        // Add inner controls inside 1px outer border padding
        Padding = new Padding(1);
        Controls.Add(_resultsList);
        Controls.Add(dividerTop);
        Controls.Add(topStrip);
        Controls.Add(dividerBottom);
        Controls.Add(_hintFooter);

        Deactivate += (_, _) => CloseSafely();

        RefreshSuggestions();
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        Activate();
        _inputBox.Focus();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        switch (keyData)
        {
            case Keys.Escape:
                CloseSafely();
                return true;
            case Keys.Enter:
                ExecuteSelected();
                return true;
            case Keys.Down:
                if (_resultsList.Items.Count > 0)
                {
                    _resultsList.SelectedIndex = Math.Min(_resultsList.Items.Count - 1, _resultsList.SelectedIndex + 1);
                }
                return true;
            case Keys.Up:
                if (_resultsList.Items.Count > 0)
                {
                    _resultsList.SelectedIndex = Math.Max(0, _resultsList.SelectedIndex - 1);
                }
                return true;
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var pen = new Pen(EditorialTheme.Ink, 1f);
        e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
    }

    private void RefreshSuggestions()
    {
        _currentItems = QuickCommandParser.GetSuggestions(_inputBox.Text, DateTimeOffset.UtcNow);
        _resultsList.BeginUpdate();
        _resultsList.Items.Clear();
        foreach (var item in _currentItems)
        {
            _resultsList.Items.Add(item);
        }

        if (_resultsList.Items.Count > 0)
        {
            _resultsList.SelectedIndex = 0;
        }
        _resultsList.EndUpdate();

        int visibleRows = Math.Clamp(_currentItems.Count, 1, 6);
        Height = 46 + 1 + (visibleRows * _resultsList.ItemHeight) + 1 + 26 + 2;
    }

    private void OnDrawResultItem(object? sender, DrawItemEventArgs e)
    {
        if (e.Index < 0 || e.Index >= _currentItems.Count)
        {
            return;
        }

        QuickCommandResult item = _currentItems[e.Index];
        bool selected = (e.State & DrawItemState.Selected) == DrawItemState.Selected;

        Color bg = selected ? EditorialTheme.Surface : EditorialTheme.Paper;
        using var bgBrush = new SolidBrush(bg);
        e.Graphics.FillRectangle(bgBrush, e.Bounds);

        if (selected)
        {
            using var stamp = new SolidBrush(EditorialTheme.Accent);
            e.Graphics.FillRectangle(stamp, e.Bounds.Left, e.Bounds.Top, 3, e.Bounds.Height);
        }

        var tagRect = new Rectangle(e.Bounds.Left + 12, e.Bounds.Top + 13, 46, 18);

        if (!string.IsNullOrEmpty(item.ColorSwatchHex))
        {
            Color swatchColor = EditorialTheme.Accent;
            try
            {
                swatchColor = ColorTranslator.FromHtml(item.ColorSwatchHex);
            }
            catch
            {
                // Fallback safely.
            }

            using var swatchBrush = new SolidBrush(swatchColor);
            using var inkPen = new Pen(EditorialTheme.Ink, 1f);
            e.Graphics.FillRectangle(swatchBrush, tagRect);
            e.Graphics.DrawRectangle(inkPen, tagRect);
        }
        else
        {
            string tag = item.Kind switch
            {
                QuickCommandKind.Math => "MATH",
                QuickCommandKind.Timezone => "TIME",
                QuickCommandKind.UnitConversion => "UNIT",
                QuickCommandKind.UtilityGenerator => "GEN",
                QuickCommandKind.ColorInfo => "HEX",
                QuickCommandKind.QuickCapture => item.CaptureAsTask ? "TASK" : "NOTE",
                QuickCommandKind.StartTimer or QuickCommandKind.StopTimer => "TIMER",
                _ => "CMD"
            };

            using var tagBg = new SolidBrush(selected ? EditorialTheme.AccentTint : EditorialTheme.Surface);
            using var tagBorder = new Pen(selected ? EditorialTheme.Accent : EditorialTheme.Hairline, 1f);
            e.Graphics.FillRectangle(tagBg, tagRect);
            e.Graphics.DrawRectangle(tagBorder, tagRect);

            using var tagFont = EditorialTheme.Mono(7.5f, FontStyle.Bold);
            TextRenderer.DrawText(
                e.Graphics,
                tag,
                tagFont,
                tagRect,
                selected ? EditorialTheme.Accent : EditorialTheme.Muted,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        var titleRect = new Rectangle(e.Bounds.Left + 68, e.Bounds.Top + 5, e.Bounds.Width - 80, 20);
        var subRect = new Rectangle(e.Bounds.Left + 68, e.Bounds.Top + 25, e.Bounds.Width - 80, 16);

        bool isLiveResult = item.Kind is QuickCommandKind.Math
            or QuickCommandKind.Timezone
            or QuickCommandKind.UnitConversion
            or QuickCommandKind.UtilityGenerator
            or QuickCommandKind.ColorInfo;

        using var titleFont = EditorialTheme.Mono(isLiveResult ? 9.6f : 9.2f, FontStyle.Bold);
        using var subFont = EditorialTheme.Mono(7.8f, FontStyle.Regular);

        TextRenderer.DrawText(
            e.Graphics,
            item.DisplayTitle,
            titleFont,
            titleRect,
            isLiveResult ? EditorialTheme.Accent : EditorialTheme.Ink,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        TextRenderer.DrawText(
            e.Graphics,
            item.Subtitle,
            subFont,
            subRect,
            EditorialTheme.Muted,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);

        using var rule = new Pen(EditorialTheme.Hairline, 1f);
        e.Graphics.DrawLine(rule, e.Bounds.Left, e.Bounds.Bottom - 1, e.Bounds.Right, e.Bounds.Bottom - 1);
    }

    private void ExecuteSelected()
    {
        if (_resultsList.SelectedIndex < 0 || _resultsList.SelectedIndex >= _currentItems.Count)
        {
            return;
        }

        QuickCommandResult selected = _currentItems[_resultsList.SelectedIndex];
        CloseSafely();
        _onExecute(selected);
    }

    private void CloseSafely()
    {
        if (_closing || IsDisposed)
        {
            return;
        }

        _closing = true;
        Close();
    }
}
