using System.Globalization;
using System.Text.RegularExpressions;

namespace Daybook.Core.Services;

public sealed record ColorContrastResult(
    bool Success,
    string Hex,
    byte R,
    byte G,
    byte B,
    int Hue,
    int Saturation,
    int Lightness,
    double ContrastOnWhite,
    double ContrastOnPaper,
    double ContrastOnInk,
    string WcagOnWhite,
    string WcagOnInk,
    string FormattedDisplay,
    string Subtitle,
    string CopyValue);

public static partial class ColorContrastEvaluator
{
    public static bool TryEvaluate(string? input, out ColorContrastResult result)
    {
        result = new ColorContrastResult(false, string.Empty, 0, 0, 0, 0, 0, 0, 0, 0, 0, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty);
        if (string.IsNullOrWhiteSpace(input))
        {
            return false;
        }

        Match match = HexRegex().Match(input.Trim());
        if (!match.Success)
        {
            return false;
        }

        string raw = match.Groups["hex"].Value.ToUpperInvariant();
        if (raw.Length == 3)
        {
            raw = $"{raw[0]}{raw[0]}{raw[1]}{raw[1]}{raw[2]}{raw[2]}";
        }

        byte r = byte.Parse(raw[0..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        byte g = byte.Parse(raw[2..4], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        byte b = byte.Parse(raw[4..6], NumberStyles.HexNumber, CultureInfo.InvariantCulture);

        (int h, int s, int l) = RgbToHsl(r, g, b);

        double lum = RelativeLuminance(r, g, b);
        double lumWhite = RelativeLuminance(255, 255, 255);
        double lumPaper = RelativeLuminance(0xF7, 0xF5, 0xF0);
        double lumInk = RelativeLuminance(0x1A, 0x1A, 0x1A);

        double vsWhite = Math.Round(ContrastRatio(lum, lumWhite), 2);
        double vsPaper = Math.Round(ContrastRatio(lum, lumPaper), 2);
        double vsInk = Math.Round(ContrastRatio(lum, lumInk), 2);

        string wcagWhite = WcagGrade(vsWhite);
        string wcagInk = WcagGrade(vsInk);

        string hex = "#" + raw;
        string display = $"{hex}  ·  RGB({r}, {g}, {b})  ·  HSL({h}°, {s}%, {l}%)";
        string subtitle = $"WCAG  vs #FFF: {vsWhite:0.00}:1 ({wcagWhite})  ·  vs Paper: {vsPaper:0.00}:1  ·  vs #1A1A1A: {vsInk:0.00}:1 ({wcagInk})";
        string copy = $"{hex} | rgb({r}, {g}, {b}) | hsl({h}, {s}%, {l}%)";

        result = new ColorContrastResult(
            true,
            hex,
            r,
            g,
            b,
            h,
            s,
            l,
            vsWhite,
            vsPaper,
            vsInk,
            wcagWhite,
            wcagInk,
            display,
            subtitle,
            copy);
        return true;
    }

    public static double RelativeLuminance(byte r, byte g, byte b)
    {
        double lr = LinearizeChannel(r / 255.0);
        double lg = LinearizeChannel(g / 255.0);
        double lb = LinearizeChannel(b / 255.0);
        return (0.2126 * lr) + (0.7152 * lg) + (0.0722 * lb);
    }

    public static double ContrastRatio(double lumA, double lumB)
    {
        double lighter = Math.Max(lumA, lumB);
        double darker = Math.Min(lumA, lumB);
        return (lighter + 0.05) / (darker + 0.05);
    }

    public static string WcagGrade(double ratio) => ratio switch
    {
        >= 7.0 => "AAA",
        >= 4.5 => "AA",
        >= 3.0 => "AA-Lg",
        _ => "FAIL"
    };

    private static double LinearizeChannel(double c) =>
        c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);

    private static (int H, int S, int L) RgbToHsl(byte rByte, byte gByte, byte bByte)
    {
        double r = rByte / 255.0;
        double g = gByte / 255.0;
        double b = bByte / 255.0;

        double max = Math.Max(r, Math.Max(g, b));
        double min = Math.Min(r, Math.Min(g, b));
        double l = (max + min) / 2.0;

        double h = 0;
        double s = 0;
        double delta = max - min;

        if (delta > 1e-9)
        {
            s = l > 0.5 ? delta / (2.0 - max - min) : delta / (max + min);

            if (Math.Abs(max - r) < 1e-9)
            {
                h = ((g - b) / delta) + (g < b ? 6.0 : 0.0);
            }
            else if (Math.Abs(max - g) < 1e-9)
            {
                h = ((b - r) / delta) + 2.0;
            }
            else
            {
                h = ((r - g) / delta) + 4.0;
            }

            h *= 60.0;
        }

        return ((int)Math.Round(h) % 360, (int)Math.Round(s * 100.0), (int)Math.Round(l * 100.0));
    }

    [GeneratedRegex(@"^#(?<hex>[0-9A-Fa-f]{3}|[0-9A-Fa-f]{6})$")]
    private static partial Regex HexRegex();
}
