using Daybook.Native;
using Daybook.Theme;

namespace Daybook.Forms;

internal sealed class OsdToastForm : Form
{
    private readonly System.Windows.Forms.Timer _closeTimer;
    private readonly string _stampText;

    private OsdToastForm(string stampText, int durationMs)
    {
        _stampText = stampText;
        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        ShowInTaskbar = false;
        TopMost = true;
        DoubleBuffered = true;
        BackColor = EditorialTheme.Surface;
        Font = EditorialTheme.Mono(9.5f, FontStyle.Bold);

        Size measured = TextRenderer.MeasureText(stampText, Font);
        Width = Math.Max(140, measured.Width + 28);
        Height = 34;

        Rectangle area = Screen.FromPoint(Cursor.Position).WorkingArea;
        Location = new Point(
            area.Left + (area.Width - Width) / 2,
            area.Top + 44);

        _closeTimer = new System.Windows.Forms.Timer { Interval = Math.Max(600, durationMs) };
        _closeTimer.Tick += (_, _) =>
        {
            _closeTimer.Stop();
            Close();
        };
    }

    protected override bool ShowWithoutActivation => true;

    protected override CreateParams CreateParams
    {
        get
        {
            CreateParams cp = base.CreateParams;
            cp.ExStyle |= Win32.WS_EX_NOACTIVATE | Win32.WS_EX_TOOLWINDOW | Win32.WS_EX_TOPMOST;
            return cp;
        }
    }

    protected override void OnShown(EventArgs e)
    {
        base.OnShown(e);
        _closeTimer.Start();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        using var bg = new SolidBrush(EditorialTheme.Surface);
        e.Graphics.FillRectangle(bg, ClientRectangle);

        using var border = new Pen(EditorialTheme.Ink, 1f);
        e.Graphics.DrawRectangle(border, 0, 0, Width - 1, Height - 1);

        using var accent = new SolidBrush(EditorialTheme.Accent);
        e.Graphics.FillRectangle(accent, 1, 1, 4, Height - 2);

        TextRenderer.DrawText(
            e.Graphics,
            _stampText,
            Font,
            new Rectangle(6, 0, Width - 8, Height),
            EditorialTheme.Ink,
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _closeTimer.Dispose();
        }
        base.Dispose(disposing);
    }

    public static void ShowStamp(string stampText, int durationMs = 1350)
    {
        var toast = new OsdToastForm(stampText, durationMs);
        toast.Show();
    }
}
