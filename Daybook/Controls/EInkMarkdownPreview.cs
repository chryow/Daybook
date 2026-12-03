using System.Drawing.Drawing2D;
using System.Text.RegularExpressions;
using Daybook.Core.Services;
using Daybook.Theme;

namespace Daybook.Controls;

/// <summary>
/// Lightweight, zero-dependency Editorial E-Ink Markdown preview panel with clickable checkboxes,
/// clickable http/https links, and clickable #tags.
/// </summary>
internal sealed partial class EInkMarkdownPreview : UserControl
{
    private enum HitKind
    {
        Checkbox,
        Link,
        Tag
    }

    private sealed record HitTarget(Rectangle Bounds, HitKind Kind, int LineIndex, string Value);

    private readonly List<HitTarget> _hitTargets = new();
    private string _markdown = string.Empty;
    private int _contentHeight = 200;

    public event Action<int>? ChecklistToggled;
    public event Action<string>? LinkClicked;
    public event Action<string>? TagClicked;

    public EInkMarkdownPreview()
    {
        DoubleBuffered = true;
        AutoScroll = true;
        BackColor = EditorialTheme.Paper;
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
    }

    public void SetMarkdown(string markdown)
    {
        _markdown = (markdown ?? string.Empty).Replace("\r\n", "\n");
        RecalculateLayout();
        Invalidate();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        RecalculateLayout();
        Invalidate();
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        Point logical = ToLogicalPoint(e.Location);
        HitTarget? hit = FindHit(logical);
        Cursor = hit is not null ? Cursors.Hand : Cursors.Default;
        base.OnMouseMove(e);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button == MouseButtons.Left)
        {
            Point logical = ToLogicalPoint(e.Location);
            HitTarget? hit = FindHit(logical);
            if (hit is not null)
            {
                switch (hit.Kind)
                {
                    case HitKind.Checkbox:
                        ChecklistToggled?.Invoke(hit.LineIndex);
                        return;
                    case HitKind.Link:
                        LinkClicked?.Invoke(hit.Value);
                        return;
                    case HitKind.Tag:
                        TagClicked?.Invoke(hit.Value);
                        return;
                }
            }
        }

        base.OnMouseDown(e);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.SmoothingMode = SmoothingMode.None;

        using var bg = new SolidBrush(EditorialTheme.Paper);
        g.FillRectangle(bg, ClientRectangle);

        g.TranslateTransform(AutoScrollPosition.X, AutoScrollPosition.Y);
        RenderDocument(g, recordHits: true);
    }

    private void RecalculateLayout()
    {
        using Graphics g = CreateGraphics();
        int h = RenderDocument(g, recordHits: false);
        _contentHeight = Math.Max(h + 32, ClientSize.Height);
        AutoScrollMinSize = new Size(0, _contentHeight);
    }

    private int RenderDocument(Graphics g, bool recordHits)
    {
        if (recordHits)
        {
            _hitTargets.Clear();
        }

        int padX = 20;
        int y = 14;
        int maxWidth = Math.Max(180, ClientSize.Width - (padX * 2) - SystemInformation.VerticalScrollBarWidth - 6);

        string[] lines = _markdown.Split('\n');
        bool inCodeFence = false;

        using var h1Font = EditorialTheme.Serif(14f, FontStyle.Bold);
        using var h2Font = EditorialTheme.Serif(11.5f, FontStyle.Bold);
        using var h3Font = EditorialTheme.Serif(10f, FontStyle.Bold);
        using var bodyFont = EditorialTheme.Mono(9.2f, FontStyle.Regular);
        using var strikeFont = EditorialTheme.Mono(9.2f, FontStyle.Strikeout);
        using var codeFont = EditorialTheme.Mono(8.6f, FontStyle.Regular);
        using var linkFont = EditorialTheme.Mono(9.2f, FontStyle.Underline);
        using var tagFont = EditorialTheme.Mono(8.5f, FontStyle.Bold);

        using var hairlinePen = new Pen(EditorialTheme.Hairline, 1f);
        using var inkPen = new Pen(EditorialTheme.Ink, 1f);
        using var accentPen = new Pen(EditorialTheme.Accent, 1f);
        using var accentBrush = new SolidBrush(EditorialTheme.Accent);
        using var surfaceBrush = new SolidBrush(EditorialTheme.Surface);

        for (int i = 0; i < lines.Length; i++)
        {
            string raw = lines[i];
            string trimmed = raw.Trim();

            if (trimmed.StartsWith("```"))
            {
                inCodeFence = !inCodeFence;
                y += 6;
                continue;
            }

            if (inCodeFence)
            {
                int rowH = 20;
                var codeRect = new Rectangle(padX, y, maxWidth, rowH);
                if (recordHits)
                {
                    g.FillRectangle(surfaceBrush, codeRect);
                    g.DrawLine(hairlinePen, codeRect.Left, codeRect.Top, codeRect.Left, codeRect.Bottom);
                    TextRenderer.DrawText(g, "  " + raw, codeFont, codeRect, EditorialTheme.Ink,
                        TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix | TextFormatFlags.EndEllipsis);
                }
                y += rowH;
                continue;
            }

            if (string.IsNullOrWhiteSpace(trimmed))
            {
                y += 10;
                continue;
            }

            // Horizontal rule
            if (trimmed is "---" or "***" or "___")
            {
                if (recordHits)
                {
                    g.DrawLine(hairlinePen, padX, y + 6, padX + maxWidth, y + 6);
                }
                y += 14;
                continue;
            }

            // Headings
            if (trimmed.StartsWith("# "))
            {
                string heading = trimmed[2..].Trim();
                int h = MeasureWrappedHeight(g, heading, h1Font, maxWidth);
                if (recordHits)
                {
                    TextRenderer.DrawText(g, heading, h1Font, new Rectangle(padX, y, maxWidth, h), EditorialTheme.Ink,
                        TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                    g.DrawLine(inkPen, padX, y + h + 4, padX + maxWidth, y + h + 4);
                }
                y += h + 12;
                continue;
            }

            if (trimmed.StartsWith("## "))
            {
                string heading = trimmed[3..].Trim();
                int h = MeasureWrappedHeight(g, heading, h2Font, maxWidth);
                if (recordHits)
                {
                    TextRenderer.DrawText(g, heading, h2Font, new Rectangle(padX, y, maxWidth, h), EditorialTheme.Ink,
                        TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                    g.DrawLine(hairlinePen, padX, y + h + 3, padX + maxWidth, y + h + 3);
                }
                y += h + 10;
                continue;
            }

            if (trimmed.StartsWith("### "))
            {
                string heading = trimmed[4..].Trim();
                int h = MeasureWrappedHeight(g, heading, h3Font, maxWidth);
                if (recordHits)
                {
                    TextRenderer.DrawText(g, heading, h3Font, new Rectangle(padX, y, maxWidth, h), EditorialTheme.Muted,
                        TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
                }
                y += h + 8;
                continue;
            }

            // Blockquote
            if (trimmed.StartsWith("> "))
            {
                string quote = trimmed[2..].Trim();
                int h = MeasureWrappedHeight(g, quote, bodyFont, maxWidth - 18);
                if (recordHits)
                {
                    g.FillRectangle(accentBrush, padX + 2, y + 2, 2, Math.Max(14, h - 2));
                    DrawRichLine(g, quote, padX + 14, y, maxWidth - 18, bodyFont, linkFont, tagFont, EditorialTheme.Muted, i, recordHits);
                }
                y += h + 6;
                continue;
            }

            // Task item (- [ ] / - [x])
            Match taskMatch = TaskLineRegex().Match(raw);
            if (taskMatch.Success)
            {
                int indentPx = Math.Min(64, taskMatch.Groups["indent"].Value.Length * 8);
                bool isChecked = !string.IsNullOrWhiteSpace(taskMatch.Groups["state"].Value);
                string taskBody = taskMatch.Groups["body"].Value.Trim();

                int boxX = padX + indentPx;
                int boxY = y + 3;
                var boxRect = new Rectangle(boxX, boxY, 13, 13);
                var hitBox = new Rectangle(boxX - 3, y, 22, 20);

                Font itemFont = isChecked ? strikeFont : bodyFont;
                Color itemColor = isChecked ? EditorialTheme.Muted : EditorialTheme.Ink;
                int textX = boxX + 22;
                int textW = Math.Max(80, maxWidth - indentPx - 22);
                int h = Math.Max(20, MeasureWrappedHeight(g, taskBody, itemFont, textW));

                if (recordHits)
                {
                    _hitTargets.Add(new HitTarget(hitBox, HitKind.Checkbox, i, isChecked ? "x" : " "));
                    if (isChecked)
                    {
                        g.FillRectangle(accentBrush, boxRect);
                        g.DrawRectangle(accentPen, boxRect);
                        using var paperPen = new Pen(EditorialTheme.Paper, 1.5f);
                        g.DrawLine(paperPen, boxX + 3, boxY + 6, boxX + 5, boxY + 9);
                        g.DrawLine(paperPen, boxX + 5, boxY + 9, boxX + 10, boxY + 3);
                    }
                    else
                    {
                        g.DrawRectangle(inkPen, boxRect);
                    }

                    DrawRichLine(g, taskBody, textX, y, textW, itemFont, linkFont, tagFont, itemColor, i, recordHits);
                }

                y += h + 5;
                continue;
            }

            // Plain bullet (- / *)
            Match bulletMatch = BulletLineRegex().Match(raw);
            if (bulletMatch.Success)
            {
                int indentPx = Math.Min(64, bulletMatch.Groups["indent"].Value.Length * 8);
                string body = bulletMatch.Groups["body"].Value.Trim();
                int textX = padX + indentPx + 16;
                int textW = Math.Max(80, maxWidth - indentPx - 16);
                int h = Math.Max(18, MeasureWrappedHeight(g, body, bodyFont, textW));

                if (recordHits)
                {
                    g.FillRectangle(accentBrush, padX + indentPx + 4, y + 7, 4, 4);
                    DrawRichLine(g, body, textX, y, textW, bodyFont, linkFont, tagFont, EditorialTheme.Ink, i, recordHits);
                }

                y += h + 5;
                continue;
            }

            // Regular paragraph line
            int lineH = Math.Max(18, MeasureWrappedHeight(g, trimmed, bodyFont, maxWidth));
            if (recordHits)
            {
                DrawRichLine(g, trimmed, padX, y, maxWidth, bodyFont, linkFont, tagFont, EditorialTheme.Ink, i, recordHits);
            }
            y += lineH + 5;
        }

        return y;
    }

    private void DrawRichLine(
        Graphics g,
        string text,
        int x,
        int y,
        int maxWidth,
        Font normalFont,
        Font linkFont,
        Font tagFont,
        Color normalColor,
        int lineIndex,
        bool recordHits)
    {
        var tokens = TokenizeInline(text);
        if (tokens.Count == 1 && tokens[0].Kind == InlineTokenKind.Plain)
        {
            TextRenderer.DrawText(g, tokens[0].Display, normalFont, new Rectangle(x, y, maxWidth, 400), normalColor,
                TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
            return;
        }

        int curX = x;
        int curY = y;
        int lineHeight = TextRenderer.MeasureText(g, "Ag", normalFont, Size.Empty, TextFormatFlags.NoPadding).Height + 2;

        foreach (InlineToken tok in tokens)
        {
            Font f = tok.Kind switch
            {
                InlineTokenKind.Link => linkFont,
                InlineTokenKind.Tag => tagFont,
                _ => normalFont
            };
            Color c = tok.Kind switch
            {
                InlineTokenKind.Link => EditorialTheme.Accent,
                InlineTokenKind.Tag => EditorialTheme.Accent,
                _ => normalColor
            };

            Size sz = TextRenderer.MeasureText(g, tok.Display, f, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
            if (curX > x && curX + sz.Width > x + maxWidth)
            {
                curX = x;
                curY += lineHeight;
            }

            var rect = new Rectangle(curX, curY, Math.Min(sz.Width + 2, maxWidth), lineHeight);
            TextRenderer.DrawText(g, tok.Display, f, rect, c, TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);

            if (recordHits && tok.Kind == InlineTokenKind.Link)
            {
                _hitTargets.Add(new HitTarget(rect, HitKind.Link, lineIndex, tok.Target));
            }
            else if (recordHits && tok.Kind == InlineTokenKind.Tag)
            {
                _hitTargets.Add(new HitTarget(rect, HitKind.Tag, lineIndex, tok.Target));
            }

            curX += sz.Width;
        }
    }

    private enum InlineTokenKind { Plain, Link, Tag }
    private readonly record struct InlineToken(InlineTokenKind Kind, string Display, string Target);

    private static List<InlineToken> TokenizeInline(string text)
    {
        var tokens = new List<InlineToken>();
        int pos = 0;

        foreach (Match m in InlineInteractiveRegex().Matches(text))
        {
            if (m.Index > pos)
            {
                tokens.Add(new InlineToken(InlineTokenKind.Plain, text[pos..m.Index], string.Empty));
            }

            if (m.Groups["mdurl"].Success)
            {
                tokens.Add(new InlineToken(InlineTokenKind.Link, m.Groups["mdlabel"].Value, m.Groups["mdurl"].Value));
            }
            else if (m.Groups["url"].Success)
            {
                string url = m.Groups["url"].Value.TrimEnd('.', ',', ';', ')');
                tokens.Add(new InlineToken(InlineTokenKind.Link, url, url));
                int trimmedLen = m.Groups["url"].Value.Length - url.Length;
                if (trimmedLen > 0)
                {
                    tokens.Add(new InlineToken(InlineTokenKind.Plain, m.Groups["url"].Value[^trimmedLen..], string.Empty));
                }
            }
            else if (m.Groups["tag"].Success)
            {
                string rawTag = m.Groups["tag"].Value;
                IReadOnlyList<string> valid = GlobalNoteSearchService.ExtractTags(rawTag);
                if (valid.Count > 0)
                {
                    tokens.Add(new InlineToken(InlineTokenKind.Tag, rawTag, valid[0]));
                }
                else
                {
                    tokens.Add(new InlineToken(InlineTokenKind.Plain, rawTag, string.Empty));
                }
            }

            pos = m.Index + m.Length;
        }

        if (pos < text.Length)
        {
            tokens.Add(new InlineToken(InlineTokenKind.Plain, text[pos..], string.Empty));
        }

        return tokens;
    }

    private static int MeasureWrappedHeight(Graphics g, string text, Font font, int width)
    {
        if (string.IsNullOrEmpty(text)) return 18;
        Size measured = TextRenderer.MeasureText(g, text, font, new Size(Math.Max(60, width), 4000),
            TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        return Math.Max(18, measured.Height);
    }

    private Point ToLogicalPoint(Point clientPoint) =>
        new(clientPoint.X - AutoScrollPosition.X, clientPoint.Y - AutoScrollPosition.Y);

    private HitTarget? FindHit(Point logicalPoint)
    {
        foreach (HitTarget target in _hitTargets)
        {
            if (target.Bounds.Contains(logicalPoint))
            {
                return target;
            }
        }
        return null;
    }

    [GeneratedRegex(@"^(?<indent>\s*)-\s+\[(?<state>[\sxX])\]\s*(?<body>.*)$")]
    private static partial Regex TaskLineRegex();

    [GeneratedRegex(@"^(?<indent>\s*)[-\*]\s+(?<body>.+)$")]
    private static partial Regex BulletLineRegex();

    [GeneratedRegex(@"\[(?<mdlabel>[^\]]+)\]\((?<mdurl>https?://[^\s\)]+)\)|(?<url>https?://[^\s<>\)]+)|(?<tag>#[A-Za-z][A-Za-z0-9_\-/]{0,31})\b")]
    private static partial Regex InlineInteractiveRegex();
}
