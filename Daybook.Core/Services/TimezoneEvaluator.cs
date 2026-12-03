using System.Globalization;
using System.Text.RegularExpressions;
using Daybook.Core.Models;

namespace Daybook.Core.Services;

public static partial class TimezoneEvaluator
{
    private static readonly Dictionary<string, (TimeSpan Offset, string Label)> FixedAliasMap =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["WIB"] = (TimeSpan.FromHours(7), "WIB"),
            ["WITA"] = (TimeSpan.FromHours(8), "WITA"),
            ["WIT"] = (TimeSpan.FromHours(9), "WIT"),
            ["UTC"] = (TimeSpan.Zero, "UTC"),
            ["GMT"] = (TimeSpan.Zero, "GMT"),
            ["PST"] = (TimeSpan.FromHours(-8), "PST"),
            ["PDT"] = (TimeSpan.FromHours(-7), "PDT"),
            ["MST"] = (TimeSpan.FromHours(-7), "MST"),
            ["MDT"] = (TimeSpan.FromHours(-6), "MDT"),
            ["CST"] = (TimeSpan.FromHours(-6), "CST"),
            ["CDT"] = (TimeSpan.FromHours(-5), "CDT"),
            ["EST"] = (TimeSpan.FromHours(-5), "EST"),
            ["EDT"] = (TimeSpan.FromHours(-4), "EDT"),
            ["JST"] = (TimeSpan.FromHours(9), "JST"),
            ["SGT"] = (TimeSpan.FromHours(8), "SGT"),
            ["KST"] = (TimeSpan.FromHours(9), "KST"),
            ["CET"] = (TimeSpan.FromHours(1), "CET"),
            ["CEST"] = (TimeSpan.FromHours(2), "CEST"),
            ["BST"] = (TimeSpan.FromHours(1), "BST"),
            ["IST"] = (new TimeSpan(5, 30, 0), "IST"),
            ["AEST"] = (TimeSpan.FromHours(10), "AEST"),
            ["AEDT"] = (TimeSpan.FromHours(11), "AEDT")
        };

    public static bool TryEvaluate(string? input, out TimezoneEvalResult result, DateTimeOffset? referenceNowUtc = null)
    {
        result = new TimezoneEvalResult(false, default, default, string.Empty, string.Empty, string.Empty, string.Empty, string.Empty);
        if (string.IsNullOrWhiteSpace(input))
        {
            return false;
        }

        string trimmed = input.Trim();
        DateTimeOffset nowUtc = (referenceNowUtc ?? DateTimeOffset.UtcNow).ToUniversalTime();

        // Pattern 1: "now in PST" / "time in WIB" / "current time in JST"
        Match nowMatch = NowInZoneRegex().Match(trimmed);
        if (nowMatch.Success)
        {
            string zoneToken = nowMatch.Groups["zone"].Value.Trim();
            if (!TryResolveZone(zoneToken, out TimeZoneInfo targetTz, out string targetLabel))
            {
                return false;
            }

            DateTimeOffset targetTime = TimeZoneInfo.ConvertTime(nowUtc, targetTz);
            string formatted24 = targetTime.ToString("HH:mm", CultureInfo.InvariantCulture);
            string formatted12 = targetTime.ToString("h:mm tt", CultureInfo.InvariantCulture);
            string datePart = targetTime.ToString("ddd, MMM d", CultureInfo.InvariantCulture);

            string display = $"{formatted24} {targetLabel} ({formatted12} · {datePart})";
            string copy = $"{formatted24} {targetLabel}";
            result = new TimezoneEvalResult(true, nowUtc, targetTime, "UTC", targetLabel, display, copy, string.Empty);
            return true;
        }

        // Pattern 2: "7pm PST to WIB", "10:30 JST to GMT+7", "14:00 UTC to SGT", "7:30 pm PST in WIB"
        Match convertMatch = ConvertTimeRegex().Match(trimmed);
        if (convertMatch.Success)
        {
            if (!TryParseClockTime(
                    convertMatch.Groups["hour"].Value,
                    convertMatch.Groups["minute"].Value,
                    convertMatch.Groups["ampm"].Value,
                    out int hour24,
                    out int minute))
            {
                return false;
            }

            string fromToken = convertMatch.Groups["from"].Value.Trim();
            string toToken = convertMatch.Groups["to"].Value.Trim();

            if (!TryResolveZone(fromToken, out TimeZoneInfo sourceTz, out string sourceLabel) ||
                !TryResolveZone(toToken, out TimeZoneInfo targetTz, out string targetLabel))
            {
                return false;
            }

            DateTimeOffset sourceNow = TimeZoneInfo.ConvertTime(nowUtc, sourceTz);
            DateTime unspecifiedSource = new(sourceNow.Year, sourceNow.Month, sourceNow.Day, hour24, minute, 0, DateTimeKind.Unspecified);
            TimeSpan sourceOffset = sourceTz.GetUtcOffset(unspecifiedSource);
            DateTimeOffset sourceTime = new(unspecifiedSource, sourceOffset);
            DateTimeOffset targetTime = TimeZoneInfo.ConvertTime(sourceTime, targetTz);

            int dayDiff = (targetTime.Date - sourceTime.Date).Days;
            string dayDelta = dayDiff switch
            {
                > 0 => $" (+{dayDiff} day{(dayDiff == 1 ? "" : "s")})",
                < 0 => $" ({dayDiff} day{(dayDiff == -1 ? "" : "s")})",
                _ => string.Empty
            };

            string src24 = sourceTime.ToString("HH:mm", CultureInfo.InvariantCulture);
            string dst24 = targetTime.ToString("HH:mm", CultureInfo.InvariantCulture);
            string dst12 = targetTime.ToString("h:mm tt", CultureInfo.InvariantCulture);

            string display = $"{dst24} {targetLabel} ({dst12}){dayDelta}  ←  {src24} {sourceLabel}";
            string copy = $"{dst24} {targetLabel}{dayDelta}";
            result = new TimezoneEvalResult(true, sourceTime, targetTime, sourceLabel, targetLabel, display, copy, dayDelta.Trim());
            return true;
        }

        return false;
    }

    public static bool TryResolveZone(string token, out TimeZoneInfo timeZone, out string displayLabel)
    {
        timeZone = TimeZoneInfo.Utc;
        displayLabel = "UTC";

        if (string.IsNullOrWhiteSpace(token))
        {
            return false;
        }

        string clean = token.Trim();
        if (FixedAliasMap.TryGetValue(clean, out var alias))
        {
            timeZone = TimeZoneInfo.CreateCustomTimeZone(
                id: $"Daybook.{alias.Label}",
                baseUtcOffset: alias.Offset,
                displayName: alias.Label,
                standardDisplayName: alias.Label);
            displayLabel = alias.Label;
            return true;
        }

        // Offset formats: GMT+7, GMT-05:30, UTC+8, UTC-4
        Match offsetMatch = OffsetZoneRegex().Match(clean);
        if (offsetMatch.Success)
        {
            string prefix = offsetMatch.Groups["prefix"].Value.ToUpperInvariant();
            string sign = offsetMatch.Groups["sign"].Value;
            int hours = int.Parse(offsetMatch.Groups["hours"].Value, CultureInfo.InvariantCulture);
            int mins = offsetMatch.Groups["mins"].Success
                ? int.Parse(offsetMatch.Groups["mins"].Value, CultureInfo.InvariantCulture)
                : 0;

            if (hours > 14 || mins >= 60)
            {
                return false;
            }

            TimeSpan offset = new(hours, mins, 0);
            if (sign == "-")
            {
                offset = -offset;
            }

            string label = mins > 0
                ? $"{prefix}{sign}{hours}:{mins:D2}"
                : $"{prefix}{sign}{hours}";

            timeZone = TimeZoneInfo.CreateCustomTimeZone(
                id: $"Daybook.{label}",
                baseUtcOffset: offset,
                displayName: label,
                standardDisplayName: label);
            displayLabel = label;
            return true;
        }

        // Fallback to system TimeZoneInfo (IANA or Windows IDs).
        if (TimeZoneInfo.TryFindSystemTimeZoneById(clean, out TimeZoneInfo? systemTz) && systemTz is not null)
        {
            timeZone = systemTz;
            displayLabel = clean;
            return true;
        }

        return false;
    }

    private static bool TryParseClockTime(string hourStr, string minuteStr, string ampmStr, out int hour24, out int minute)
    {
        hour24 = 0;
        minute = 0;

        if (!int.TryParse(hourStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out int hour))
        {
            return false;
        }

        if (!string.IsNullOrEmpty(minuteStr))
        {
            if (!int.TryParse(minuteStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out minute) || minute < 0 || minute > 59)
            {
                return false;
            }
        }

        if (!string.IsNullOrEmpty(ampmStr))
        {
            if (hour < 1 || hour > 12)
            {
                return false;
            }

            bool isPm = ampmStr.Equals("pm", StringComparison.OrdinalIgnoreCase);
            hour24 = (hour % 12) + (isPm ? 12 : 0);
            return true;
        }

        if (hour < 0 || hour > 23)
        {
            return false;
        }

        // Require either a colon minute or am/pm so bare integers don't match accidentally.
        if (string.IsNullOrEmpty(minuteStr))
        {
            return false;
        }

        hour24 = hour;
        return true;
    }

    [GeneratedRegex(@"^(?:now|time|current\s+time)\s+(?:in\s+)?(?<zone>[A-Za-z0-9_/\+\-:]+)$", RegexOptions.IgnoreCase)]
    private static partial Regex NowInZoneRegex();

    [GeneratedRegex(@"^(?<hour>\d{1,2})(?::(?<minute>\d{2}))?\s*(?<ampm>am|pm)?\s+(?<from>[A-Za-z0-9_/\+\-:]+)\s+(?:to|in|->)\s+(?<to>[A-Za-z0-9_/\+\-:]+)$", RegexOptions.IgnoreCase)]
    private static partial Regex ConvertTimeRegex();

    [GeneratedRegex(@"^(?<prefix>GMT|UTC)(?<sign>[\+\-])(?<hours>\d{1,2})(?::?(?<mins>\d{2}))?$", RegexOptions.IgnoreCase)]
    private static partial Regex OffsetZoneRegex();
}
