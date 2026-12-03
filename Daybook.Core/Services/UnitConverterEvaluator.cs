using System.Globalization;
using System.Text.RegularExpressions;

namespace Daybook.Core.Services;

public sealed record UnitEvalResult(
    bool Success,
    double SourceValue,
    string SourceUnit,
    double TargetValue,
    string TargetUnit,
    string FormattedDisplay,
    string CopyValue);

public static partial class UnitConverterEvaluator
{
    private enum UnitCategory
    {
        Length,
        Mass,
        Data,
        Volume,
        Speed,
        Time,
        Temperature
    }

    private sealed record UnitDef(UnitCategory Category, double ToBaseFactor, string CanonicalSymbol);

    private static readonly Dictionary<string, UnitDef> Units = BuildUnitMap();

    public static bool TryEvaluate(string? input, out UnitEvalResult result)
    {
        result = new UnitEvalResult(false, 0, string.Empty, 0, string.Empty, string.Empty, string.Empty);
        if (string.IsNullOrWhiteSpace(input))
        {
            return false;
        }

        Match match = ConvertRegex().Match(input.Trim());
        if (!match.Success)
        {
            return false;
        }

        string rawNum = match.Groups["val"].Value.Replace(",", string.Empty);
        if (!double.TryParse(rawNum, NumberStyles.Float, CultureInfo.InvariantCulture, out double value))
        {
            return false;
        }

        string fromRaw = match.Groups["from"].Value.Trim();
        string toRaw = match.Groups["to"].Value.Trim();

        if (!Units.TryGetValue(fromRaw, out UnitDef? fromDef) ||
            !Units.TryGetValue(toRaw, out UnitDef? toDef) ||
            fromDef.Category != toDef.Category)
        {
            return false;
        }

        double converted = fromDef.Category == UnitCategory.Temperature
            ? ConvertTemperature(value, fromDef.CanonicalSymbol, toDef.CanonicalSymbol)
            : (value * fromDef.ToBaseFactor) / toDef.ToBaseFactor;

        if (double.IsNaN(converted) || double.IsInfinity(converted))
        {
            return false;
        }

        double rounded = Math.Abs(converted) < 1e-12 ? 0 : Math.Round(converted, 6);
        string srcFormatted = value.ToString("#,##0.####", CultureInfo.InvariantCulture);
        string dstFormatted = rounded.ToString("#,##0.####", CultureInfo.InvariantCulture);
        string copyRaw = rounded.ToString("0.####", CultureInfo.InvariantCulture);

        string display = $"{dstFormatted} {toDef.CanonicalSymbol}  ←  {srcFormatted} {fromDef.CanonicalSymbol}";
        string copy = $"{copyRaw} {toDef.CanonicalSymbol}";

        result = new UnitEvalResult(true, value, fromDef.CanonicalSymbol, rounded, toDef.CanonicalSymbol, display, copy);
        return true;
    }

    private static double ConvertTemperature(double value, string from, string to)
    {
        double celsius = from switch
        {
            "°C" => value,
            "°F" => (value - 32.0) * 5.0 / 9.0,
            "K" => value - 273.15,
            _ => value
        };

        return to switch
        {
            "°C" => celsius,
            "°F" => (celsius * 9.0 / 5.0) + 32.0,
            "K" => celsius + 273.15,
            _ => celsius
        };
    }

    private static Dictionary<string, UnitDef> BuildUnitMap()
    {
        var map = new Dictionary<string, UnitDef>(StringComparer.OrdinalIgnoreCase);

        void Add(UnitCategory cat, double factor, string symbol, params string[] aliases)
        {
            var def = new UnitDef(cat, factor, symbol);
            foreach (string alias in aliases)
            {
                map[alias] = def;
            }
        }

        // Length (base: meter)
        Add(UnitCategory.Length, 0.001, "mm", "mm", "millimeter", "millimeters");
        Add(UnitCategory.Length, 0.01, "cm", "cm", "centimeter", "centimeters");
        Add(UnitCategory.Length, 1.0, "m", "m", "meter", "meters", "metre", "metres");
        Add(UnitCategory.Length, 1000.0, "km", "km", "kilometer", "kilometers", "kilometre", "kilometres");
        Add(UnitCategory.Length, 0.0254, "in", "in", "inch", "inches");
        Add(UnitCategory.Length, 0.3048, "ft", "ft", "foot", "feet");
        Add(UnitCategory.Length, 0.9144, "yd", "yd", "yard", "yards");
        Add(UnitCategory.Length, 1609.344, "mi", "mi", "mile", "miles");

        // Mass (base: gram)
        Add(UnitCategory.Mass, 0.001, "mg", "mg", "milligram", "milligrams");
        Add(UnitCategory.Mass, 1.0, "g", "g", "gram", "grams");
        Add(UnitCategory.Mass, 1000.0, "kg", "kg", "kilogram", "kilograms", "kilo", "kilos");
        Add(UnitCategory.Mass, 28.349523125, "oz", "oz", "ounce", "ounces");
        Add(UnitCategory.Mass, 453.59237, "lb", "lb", "lbs", "pound", "pounds");

        // Data storage (base: byte, binary 1024 for KB/MB/GB/TB matching OS/RAM conventions)
        Add(UnitCategory.Data, 0.125, "bit", "bit", "bits", "b");
        Add(UnitCategory.Data, 1.0, "B", "byte", "bytes");
        Add(UnitCategory.Data, 1024.0, "KB", "kb", "kib", "kilobyte", "kilobytes");
        Add(UnitCategory.Data, 1024.0 * 1024.0, "MB", "mb", "mib", "megabyte", "megabytes");
        Add(UnitCategory.Data, 1024.0 * 1024.0 * 1024.0, "GB", "gb", "gib", "gigabyte", "gigabytes");
        Add(UnitCategory.Data, 1024.0 * 1024.0 * 1024.0 * 1024.0, "TB", "tb", "tib", "terabyte", "terabytes");

        // Volume (base: milliliter)
        Add(UnitCategory.Volume, 1.0, "ml", "ml", "milliliter", "milliliters");
        Add(UnitCategory.Volume, 1000.0, "L", "l", "liter", "liters", "litre", "litres");
        Add(UnitCategory.Volume, 29.5735295625, "fl oz", "floz", "fl_oz");
        Add(UnitCategory.Volume, 236.5882365, "cup", "cup", "cups");
        Add(UnitCategory.Volume, 3785.411784, "gal", "gal", "gallon", "gallons");

        // Speed (base: m/s)
        Add(UnitCategory.Speed, 1.0, "m/s", "m/s", "mps");
        Add(UnitCategory.Speed, 1000.0 / 3600.0, "km/h", "km/h", "kmh", "kph");
        Add(UnitCategory.Speed, 1609.344 / 3600.0, "mph", "mph");
        Add(UnitCategory.Speed, 1852.0 / 3600.0, "kt", "kt", "knot", "knots");

        // Time (base: second)
        Add(UnitCategory.Time, 1.0, "s", "sec", "secs", "second", "seconds");
        Add(UnitCategory.Time, 60.0, "min", "min", "mins", "minute", "minutes");
        Add(UnitCategory.Time, 3600.0, "hr", "hr", "hrs", "hour", "hours");
        Add(UnitCategory.Time, 86400.0, "day", "day", "days");

        // Temperature (affine)
        Add(UnitCategory.Temperature, 1.0, "°C", "c", "°c", "celsius", "celcius");
        Add(UnitCategory.Temperature, 1.0, "°F", "f", "°f", "fahrenheit");
        Add(UnitCategory.Temperature, 1.0, "K", "k", "kelvin");

        return map;
    }

    [GeneratedRegex(@"^(?<val>-?\d[\d,]*(?:\.\d+)?)\s*(?<from>[A-Za-z°/_]+)\s+(?:to|in|->)\s+(?<to>[A-Za-z°/_]+)$", RegexOptions.IgnoreCase)]
    private static partial Regex ConvertRegex();
}
