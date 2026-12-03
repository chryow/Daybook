namespace Daybook.Core.Models;

public enum QuickCommandKind
{
    None = 0,
    Math = 1,
    Timezone = 2,
    QuickCapture = 3,
    StartTimer = 4,
    StopTimer = 5,
    ToggleStayAwake = 6,
    OpenToday = 7,
    OpenClipboard = 8,
    OpenAiDesk = 9,
    OpenTools = 10,
    OpenSettings = 11,
    Eyedropper = 12,
    PinForegroundWindow = 13,
    UnitConversion = 14,
    UtilityGenerator = 15,
    ColorInfo = 16,
    OpenSearch = 17
}

public sealed record QuickCommandResult(
    QuickCommandKind Kind,
    string DisplayTitle,
    string Subtitle,
    string? CopyValue = null,
    string? CaptureText = null,
    bool CaptureAsTask = false,
    TimeSpan? TimerDuration = null,
    string? TimerLabel = null,
    bool ExcludeFromClipboardLedger = false,
    string? ColorSwatchHex = null);
