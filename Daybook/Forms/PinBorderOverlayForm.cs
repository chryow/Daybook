using Daybook.Native;
using Daybook.Theme;

namespace Daybook.Forms;

/// <summary>
/// Click-through 1px vermilion (#B84A39) border overlay tracking an Always-On-Top pinned window.
/// Uses WS_EX_TRANSPARENT | WS_EX_LAYERED | WS_EX_NOACTIVATE so clicks pass straight through.
/// </summary>
internal sealed class PinBorderOverlayForm : Form
{
    private static readonly Color MaskKey = Color.FromArgb(255, 0, 255);

    public PinBorderOverlayForm()
    {
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        DoubleBuffered = true;
        BackColor = MaskKey;
        TransparencyKey = MaskKey;
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            cp.ExStyle |= Win32.WS_EX_TRANSPARENT | Win32.WS_EX_LAYERED | Win32.WS_EX_NOACTIVATE | Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_TOPMOST;
            return cp;
        }
    }

    public void UpdateBoundsTo(Rectangle targetBounds)
    {
        if (targetBounds.Width <= 0 || targetBounds.Height <= 0)
        {
            return;
        }

        if (Bounds != targetBounds)
        {
            Bounds = targetBounds;
            Invalidate();
        }

        if (!Visible)
        {
            Show();
        }

        _ = Win32.SetWindowPos(
            Handle,
            Win32.HWND_TOPMOST,
            targetBounds.Left,
            targetBounds.Top,
            targetBounds.Width,
            targetBounds.Height,
            Win32.SWP_NOACTIVATE | Win32.SWP_SHOWWINDOW);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        using var maskBrush = new SolidBrush(MaskKey);
        e.Graphics.FillRectangle(maskBrush, ClientRectangle);

        using var vermilionPen = new Pen(EditorialTheme.Accent, 1f);
        e.Graphics.DrawRectangle(vermilionPen, 0, 0, Width - 1, Height - 1);
    }
}
