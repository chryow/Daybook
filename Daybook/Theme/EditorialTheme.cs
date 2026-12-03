using System.Drawing.Text;

namespace Daybook.Theme;

internal static class EditorialTheme
{
    // Strict Editorial E-Ink Palette
    public static readonly Color Paper = Color.FromArgb(0xF7, 0xF5, 0xF0);        // #F7F5F0
    public static readonly Color Surface = Color.FromArgb(0xEF, 0xEC, 0xE6);      // #EFECE6
    public static readonly Color SurfaceHover = Color.FromArgb(0xE5, 0xE1, 0xD8); // flat hover
    public static readonly Color Ink = Color.FromArgb(0x1A, 0x1A, 0x1A);          // #1A1A1A
    public static readonly Color Muted = Color.FromArgb(0x6B, 0x6A, 0x65);        // #6B6A65
    public static readonly Color Hairline = Color.FromArgb(0xD4, 0xD0, 0xC8);     // #D4D0C8
    public static readonly Color Accent = Color.FromArgb(0xB8, 0x4A, 0x39);       // #B84A39
    public static readonly Color AccentTint = Color.FromArgb(0xF4, 0xE6, 0xE3);   // flat vermilion paper wash

    private static readonly string MonoFamilyName = ResolveMonoFamily();

    public static Font Serif(float size, FontStyle style = FontStyle.Bold) =>
        new("Georgia", size, style, GraphicsUnit.Point);

    public static Font Mono(float size = 9f, FontStyle style = FontStyle.Regular) =>
        new(MonoFamilyName, size, style, GraphicsUnit.Point);

    private static string ResolveMonoFamily()
    {
        try
        {
            using var fonts = new InstalledFontCollection();
            foreach (FontFamily family in fonts.Families)
            {
                if (family.Name.Equals("Cascadia Mono", StringComparison.OrdinalIgnoreCase))
                {
                    return "Cascadia Mono";
                }
            }
        }
        catch
        {
            // Fallback below.
        }

        return "Consolas";
    }
}
