using System.Drawing.Drawing2D;
using System.Drawing.Text;
using Daybook.Native;

namespace Daybook.Theme;

internal static class IconFactory
{
    public static Icon CreateAppIcon()
    {
        // Prefer the embedded executable icon (Assets\daybook.ico) so taskbar, tray, and Explorer match 100%.
        try
        {
            string? exePath = Environment.ProcessPath;
            if (!string.IsNullOrWhiteSpace(exePath) && File.Exists(exePath))
            {
                using Icon? associated = Icon.ExtractAssociatedIcon(exePath);
                if (associated is not null)
                {
                    return (Icon)associated.Clone();
                }
            }
        }
        catch
        {
            // Fall through to synthesized icon.
        }

        using var bmp = new Bitmap(32, 32);
        using (var g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.None;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.Clear(EditorialTheme.Paper);

            using var borderPen = new Pen(EditorialTheme.Ink, 2f);
            g.DrawRectangle(borderPen, 1, 1, 29, 29);

            using var accentBrush = new SolidBrush(EditorialTheme.Accent);
            g.FillRectangle(accentBrush, 23, 5, 4, 4);

            using var font = EditorialTheme.Serif(15f, FontStyle.Bold);
            using var inkBrush = new SolidBrush(EditorialTheme.Ink);
            var sf = new StringFormat
            {
                Alignment = StringAlignment.Center,
                LineAlignment = StringAlignment.Center
            };
            g.DrawString("D", font, inkBrush, new RectangleF(0, 1, 31, 31), sf);
        }

        IntPtr hIcon = bmp.GetHicon();
        try
        {
            using Icon temp = Icon.FromHandle(hIcon);
            return (Icon)temp.Clone();
        }
        finally
        {
            _ = Win32.DestroyIcon(hIcon);
        }
    }
}
