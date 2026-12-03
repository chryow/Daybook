namespace Daybook.Core.Services;

public static class GreetingHelper
{
    /// <summary>
    /// Returns a time-aware editorial greeting:
    /// 05:00–11:59 Good morning
    /// 12:00–16:59 Good afternoon
    /// 17:00–20:59 Good evening
    /// 21:00–04:59 Late night
    /// </summary>
    public static string GetGreeting(DateTime localTime)
    {
        int hour = localTime.Hour;
        return hour switch
        {
            >= 5 and <= 11 => "Good morning",
            >= 12 and <= 16 => "Good afternoon",
            >= 17 and <= 20 => "Good evening",
            _ => "Late night"
        };
    }

    public static string FormatHeaderDate(DateOnly date) =>
        date.ToString("dddd, MMM d, yyyy", System.Globalization.CultureInfo.InvariantCulture);
}
