using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using Daybook.Theme;

namespace Daybook.Forms;

internal sealed class EyedropperOverlayForm : Form
{
    private const int SampleGrid = 11; // 11x11 pixels around cursor
    private const int ZoomFactor = 12; // 132x132 magnified loupe

    private readonly Bitmap _screenBitmap;
    private readonly Rectangle _virtualBounds;
    private Point _cursorLocal;
    private Color _currentColor = EditorialTheme.Ink;

    public Color? PickedColor { get; private set; }
    public string? PickedHex => PickedColor.HasValue
        ? $"#{PickedColor.Value.R:X2}{PickedColor.Value.G:X2}{PickedColor.Value.B:X2}"
        : null;

    public EyedropperOverlayForm()
    {
        _virtualBounds = SystemInformation.VirtualScreen;
        _screenBitmap = CaptureVirtualScreen(_virtualBounds);

        FormBorderStyle = FormBorderStyle.None;
        StartPosition = FormStartPosition.Manual;
        Bounds = _virtualBounds;
        ShowInTaskbar = false;
        TopMost = true;
        DoubleBuffered = true;
        Cursor = Cursors.Cross;
        KeyPreview = true;

        UpdateCursorPoint(Cursor.Position);
    }

    private static Bitmap CaptureVirtualScreen(Rectangle bounds)
    {
        var bmp = new Bitmap(Math.Max(1, bounds.Width), Math.Max(1, bounds.Height), PixelFormat.Format32bppArgb);
        using var g = Graphics.FromImage(bmp);
        g.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size, CopyPixelOperation.SourceCopy);
        return bmp;
    }

    private void UpdateCursorPoint(Point screenPoint)
    {
        int x = Math.Clamp(screenPoint.X - _virtualBounds.Left, 0, _screenBitmap.Width - 1);
        int y = Math.Clamp(screenPoint.Y - _virtualBounds.Top, 0, _screenBitmap.Height - 1);
        _cursorLocal = new Point(x, y);
        _currentColor = _screenBitmap.GetPixel(x, y);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        UpdateCursorPoint(Cursor.Position);
        Invalidate();
        base.OnMouseMove(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            UpdateCursorPoint(Cursor.Position);
            PickedColor = _currentColor;
            DialogResult = DialogResult.OK;
            Close();
            return;
        }

        if (e.Button == MouseButtons.Right)
        {
            DialogResult = DialogResult.Cancel;
            Close();
            return;
        }

        base.OnMouseDown(e);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Escape)
        {
            DialogResult = DialogResult.Cancel;
            Close();
            return;
        }

        // Allow 1px keyboard nudging + Enter to pick precisely.
        if (e.KeyCode is Keys.Left or Keys.Right or Keys.Up or Keys.Down)
        {
            Point p = Cursor.Position;
            int dx = e.KeyCode == Keys.Left ? -1 : (e.KeyCode == Keys.Right ? 1 : 0);
            int dy = e.KeyCode == Keys.Up ? -1 : (e.KeyCode == Keys.Down ? 1 : 0);
            Cursor.Position = new Point(p.X + dx, p.Y + dy);
            UpdateCursorPoint(Cursor.Position);
            Invalidate();
            e.Handled = true;
            return;
        }

        if (e.KeyCode == Keys.Enter)
        {
            PickedColor = _currentColor;
            DialogResult = DialogResult.OK;
            Close();
            return;
        }

        base.OnKeyDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.InterpolationMode = InterpolationMode.NearestNeighbor;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.SmoothingMode = SmoothingMode.None;

        g.DrawImageUnscaled(_screenBitmap, 0, 0);

        int loupeSize = SampleGrid * ZoomFactor; // 132
        int infoHeight = 52;
        int cardWidth = loupeSize + 2;
        int cardHeight = loupeSize + infoHeight + 2;

        int boxX = _cursorLocal.X + 20;
        int boxY = _cursorLocal.Y + 20;
        if (boxX + cardWidth > Width - 8)
        {
            boxX = _cursorLocal.X - cardWidth - 20;
        }
        if (boxY + cardHeight > Height - 8)
        {
            boxY = _cursorLocal.Y - cardHeight - 20;
        }

        boxX = Math.Clamp(boxX, 4, Math.Max(4, Width - cardWidth - 4));
        boxY = Math.Clamp(boxY, 4, Math.Max(4, Height - cardHeight - 4));

        // Loupe card background
        using var cardBg = new SolidBrush(EditorialTheme.Paper);
        g.FillRectangle(cardBg, boxX, boxY, cardWidth, cardHeight);

        int half = SampleGrid / 2;
        int loupeX = boxX + 1;
        int loupeY = boxY + 1;

        for (int gy = -half; gy <= half; gy++)
        {
            for (int gx = -half; gx <= half; gx++)
            {
                int sx = _cursorLocal.X + gx;
                int sy = _cursorLocal.Y + gy;
                Color px = (sx >= 0 && sx < _screenBitmap.Width && sy >= 0 && sy < _screenBitmap.Height)
                    ? _screenBitmap.GetPixel(sx, sy)
                    : Color.Black;

                using var pxBrush = new SolidBrush(px);
                int rx = loupeX + (gx + half) * ZoomFactor;
                int ry = loupeY + (gy + half) * ZoomFactor;
                g.FillRectangle(pxBrush, rx, ry, ZoomFactor, ZoomFactor);
            }
        }

        // Crisp 1px pixel grid lines
        using var gridPen = new Pen(Color.FromArgb(70, 26, 26, 26), 1f);
        for (int i = 1; i < SampleGrid; i++)
        {
            g.DrawLine(gridPen, loupeX + i * ZoomFactor, loupeY, loupeX + i * ZoomFactor, loupeY + loupeSize);
            g.DrawLine(gridPen, loupeX, loupeY + i * ZoomFactor, loupeX + loupeSize, loupeY + i * ZoomFactor);
        }

        // Central 1px vermilion reticle around exact target pixel
        int centerX = loupeX + half * ZoomFactor;
        int centerY = loupeY + half * ZoomFactor;
        using var reticlePen = new Pen(EditorialTheme.Accent, 2f);
        g.DrawRectangle(reticlePen, centerX, centerY, ZoomFactor, ZoomFactor);

        // Editorial info strip under loupe
        int infoY = loupeY + loupeSize;
        using var surfaceBrush = new SolidBrush(EditorialTheme.Surface);
        g.FillRectangle(surfaceBrush, loupeX, infoY, loupeSize, infoHeight);

        using var dividerPen = new Pen(EditorialTheme.Ink, 1f);
        g.DrawLine(dividerPen, loupeX, infoY, loupeX + loupeSize, infoY);

        // Color swatch block (0px)
        using var swatchBrush = new SolidBrush(_currentColor);
        g.FillRectangle(swatchBrush, loupeX + 8, infoY + 10, 28, 32);
        g.DrawRectangle(dividerPen, loupeX + 8, infoY + 10, 28, 32);

        string hex = $"#{_currentColor.R:X2}{_currentColor.G:X2}{_currentColor.B:X2}";
        string rgb = $"RGB({_currentColor.R},{_currentColor.G},{_currentColor.B})";

        using var hexFont = EditorialTheme.Mono(9.5f, FontStyle.Bold);
        using var rgbFont = EditorialTheme.Mono(7.5f, FontStyle.Regular);

        TextRenderer.DrawText(
            g,
            hex,
            hexFont,
            new Rectangle(loupeX + 42, infoY + 8, loupeSize - 46, 18),
            EditorialTheme.Ink,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

        TextRenderer.DrawText(
            g,
            rgb,
            rgbFont,
            new Rectangle(loupeX + 42, infoY + 26, loupeSize - 46, 18),
            EditorialTheme.Muted,
            TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);

        // Sharp 1px outer frame
        g.DrawRectangle(dividerPen, boxX, boxY, cardWidth - 1, cardHeight - 1);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _screenBitmap.Dispose();
        }
        base.Dispose(disposing);
    }
}
