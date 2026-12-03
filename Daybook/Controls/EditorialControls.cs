using System.Drawing.Drawing2D;
using Daybook.Theme;

namespace Daybook.Controls;

internal sealed class EInkPanel : Panel
{
    public EInkPanel()
    {
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }
}

internal sealed class EInkRule : Control
{
    public Color RuleColor { get; set; } = EditorialTheme.Hairline;

    public EInkRule(bool vertical = false, Color? color = null)
    {
        DoubleBuffered = true;
        RuleColor = color ?? EditorialTheme.Hairline;
        if (vertical)
        {
            Width = 1;
        }
        else
        {
            Height = 1;
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        using var brush = new SolidBrush(RuleColor);
        e.Graphics.FillRectangle(brush, ClientRectangle);
    }
}

internal sealed class EInkButton : Control
{
    private bool _hovered;
    private bool _pressed;

    public bool IsPrimary { get; set; }
    public bool IsActive { get; set; }
    public bool AccentOnHover { get; set; } = true;

    public EInkButton(string text = "")
    {
        Text = text;
        Font = EditorialTheme.Mono(8.5f, FontStyle.Bold);
        Height = 28;
        Cursor = Cursors.Hand;
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.Selectable, true);
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        _hovered = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hovered = false;
        _pressed = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            _pressed = true;
            Invalidate();
        }
        base.OnMouseDown(e);
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        _pressed = false;
        Invalidate();
        base.OnMouseUp(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode is Keys.Enter or Keys.Space)
        {
            e.Handled = true;
            OnClick(EventArgs.Empty);
        }
        base.OnKeyDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.None;

        Color bg;
        Color fg;
        Color border;

        if (!Enabled)
        {
            bg = EditorialTheme.Surface;
            fg = EditorialTheme.Hairline;
            border = EditorialTheme.Hairline;
        }
        else if (IsPrimary)
        {
            bg = _pressed ? EditorialTheme.Ink : (_hovered ? EditorialTheme.Accent : EditorialTheme.Ink);
            fg = EditorialTheme.Paper;
            border = bg;
        }
        else if (IsActive)
        {
            bg = _hovered ? EditorialTheme.Accent : EditorialTheme.AccentTint;
            fg = _hovered ? EditorialTheme.Paper : EditorialTheme.Accent;
            border = EditorialTheme.Accent;
        }
        else
        {
            bg = _pressed ? EditorialTheme.SurfaceHover : (_hovered ? EditorialTheme.SurfaceHover : EditorialTheme.Surface);
            fg = (_hovered && AccentOnHover) ? EditorialTheme.Accent : EditorialTheme.Ink;
            border = (_hovered && AccentOnHover) ? EditorialTheme.Accent : EditorialTheme.Hairline;
        }

        using var bgBrush = new SolidBrush(bg);
        g.FillRectangle(bgBrush, ClientRectangle);

        using var borderPen = new Pen(border, 1f);
        g.DrawRectangle(borderPen, 0, 0, Width - 1, Height - 1);

        TextRenderer.DrawText(
            g,
            Text,
            Font,
            ClientRectangle,
            fg,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
    }
}

internal sealed class EInkNavButton : Control
{
    private bool _hovered;
    private bool _selected;

    public bool Selected
    {
        get => _selected;
        set
        {
            if (_selected != value)
            {
                _selected = value;
                Invalidate();
            }
        }
    }

    public string BadgeText { get; set; } = string.Empty;

    public EInkNavButton(string text)
    {
        Text = text;
        Font = EditorialTheme.Mono(9f, FontStyle.Bold);
        Height = 40;
        Cursor = Cursors.Hand;
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        _hovered = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hovered = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.None;

        Color bg = _selected
            ? EditorialTheme.Paper
            : (_hovered ? EditorialTheme.SurfaceHover : EditorialTheme.Surface);
        using var bgBrush = new SolidBrush(bg);
        g.FillRectangle(bgBrush, ClientRectangle);

        if (_selected)
        {
            using var stampBrush = new SolidBrush(EditorialTheme.Accent);
            g.FillRectangle(stampBrush, 0, 0, 3, Height);
        }

        using var rulePen = new Pen(EditorialTheme.Hairline, 1f);
        g.DrawLine(rulePen, 0, Height - 1, Width - 1, Height - 1);

        Color textColor = _selected ? EditorialTheme.Ink : (_hovered ? EditorialTheme.Accent : EditorialTheme.Muted);
        var textRect = new Rectangle(14, 0, Width - 20, Height);
        TextRenderer.DrawText(
            g,
            Text,
            Font,
            textRect,
            textColor,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

        if (!string.IsNullOrEmpty(BadgeText))
        {
            TextRenderer.DrawText(
                g,
                BadgeText,
                EditorialTheme.Mono(8f, FontStyle.Regular),
                new Rectangle(0, 0, Width - 10, Height),
                _selected ? EditorialTheme.Accent : EditorialTheme.Muted,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }
    }
}

internal sealed class EInkStatusPill : Control
{
    private bool _hovered;
    private bool _isActive;

    public bool IsActive
    {
        get => _isActive;
        set
        {
            if (_isActive != value)
            {
                _isActive = value;
                Invalidate();
            }
        }
    }

    public EInkStatusPill(string text)
    {
        Text = text;
        Font = EditorialTheme.Mono(8.5f, FontStyle.Bold);
        Height = 26;
        Cursor = Cursors.Hand;
        DoubleBuffered = true;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
    }

    protected override void OnMouseEnter(EventArgs e)
    {
        _hovered = true;
        Invalidate();
        base.OnMouseEnter(e);
    }

    protected override void OnMouseLeave(EventArgs e)
    {
        _hovered = false;
        Invalidate();
        base.OnMouseLeave(e);
    }

    protected override void OnTextChanged(EventArgs e)
    {
        base.OnTextChanged(e);
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.None;

        Color bg = _isActive
            ? (_hovered ? EditorialTheme.Accent : EditorialTheme.AccentTint)
            : (_hovered ? EditorialTheme.SurfaceHover : EditorialTheme.Paper);
        Color fg = _isActive
            ? (_hovered ? EditorialTheme.Paper : EditorialTheme.Accent)
            : (_hovered ? EditorialTheme.Accent : EditorialTheme.Ink);
        Color border = _isActive || _hovered ? EditorialTheme.Accent : EditorialTheme.Hairline;

        using var bgBrush = new SolidBrush(bg);
        g.FillRectangle(bgBrush, ClientRectangle);

        using var borderPen = new Pen(border, 1f);
        g.DrawRectangle(borderPen, 0, 0, Width - 1, Height - 1);

        TextRenderer.DrawText(
            g,
            Text,
            Font,
            ClientRectangle,
            fg,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }
}

internal sealed class EInkInputFrame : Panel
{
    private bool _focused;

    public TextBox Input { get; }

    public EInkInputFrame(string placeholder = "", bool multiline = false, bool readOnly = false)
    {
        DoubleBuffered = true;
        BackColor = EditorialTheme.Paper;
        Padding = new Padding(8, 6, 8, 6);
        Height = multiline ? 120 : 30;

        Input = new TextBox
        {
            BorderStyle = BorderStyle.None,
            BackColor = EditorialTheme.Paper,
            ForeColor = EditorialTheme.Ink,
            Font = EditorialTheme.Mono(9f, FontStyle.Regular),
            Multiline = multiline,
            ReadOnly = readOnly,
            Dock = DockStyle.Fill,
            PlaceholderText = placeholder,
            ScrollBars = multiline ? ScrollBars.Vertical : ScrollBars.None,
            AcceptsReturn = multiline,
            AcceptsTab = multiline
        };

        Input.GotFocus += (_, _) => { _focused = true; Invalidate(); };
        Input.LostFocus += (_, _) => { _focused = false; Invalidate(); };
        Controls.Add(Input);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        using var pen = new Pen(_focused ? EditorialTheme.Ink : EditorialTheme.Hairline, 1f);
        e.Graphics.DrawRectangle(pen, 0, 0, Width - 1, Height - 1);
    }
}
