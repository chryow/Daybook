namespace Daybook.Core.Models;

public enum StayAwakeMode
{
    Off = 0,
    Indefinite = 1,
    Minutes30 = 2,
    Minutes60 = 3,
    Hours2 = 4
}

public sealed record MathEvalResult(
    bool Success,
    double Value,
    string FormattedDisplay,
    string CopyValue,
    string? Error = null);

public sealed record TimezoneEvalResult(
    bool Success,
    DateTimeOffset SourceTime,
    DateTimeOffset TargetTime,
    string SourceZoneLabel,
    string TargetZoneLabel,
    string FormattedDisplay,
    string CopyValue,
    string DayDeltaText);
