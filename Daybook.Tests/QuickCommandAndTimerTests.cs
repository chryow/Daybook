using Daybook.Core.Models;
using Daybook.Core.Services;
using Xunit;

namespace Daybook.Tests;

public sealed class QuickCommandAndTimerTests
{
    [Fact]
    public void ParsePrimary_DistinguishesQuickCapturePlainAndTask()
    {
        QuickCommandResult noteCmd = QuickCommandParser.ParsePrimary("> buy milk");
        Assert.Equal(QuickCommandKind.QuickCapture, noteCmd.Kind);
        Assert.Equal("buy milk", noteCmd.CaptureText);
        Assert.False(noteCmd.CaptureAsTask);

        QuickCommandResult taskCmd = QuickCommandParser.ParsePrimary("+ check build");
        Assert.Equal(QuickCommandKind.QuickCapture, taskCmd.Kind);
        Assert.Equal("check build", taskCmd.CaptureText);
        Assert.True(taskCmd.CaptureAsTask);
    }

    [Fact]
    public void ParsePrimary_ParsesTimerCommandsWithOptionalLabel()
    {
        QuickCommandResult t1 = QuickCommandParser.ParsePrimary("timer 25m");
        Assert.Equal(QuickCommandKind.StartTimer, t1.Kind);
        Assert.Equal(TimeSpan.FromMinutes(25), t1.TimerDuration);

        QuickCommandResult t2 = QuickCommandParser.ParsePrimary("timer 15:00 Deep focus");
        Assert.Equal(QuickCommandKind.StartTimer, t2.Kind);
        Assert.Equal(TimeSpan.FromMinutes(15), t2.TimerDuration);
        Assert.Equal("Deep focus", t2.TimerLabel);

        QuickCommandResult stop = QuickCommandParser.ParsePrimary("timer stop");
        Assert.Equal(QuickCommandKind.StopTimer, stop.Kind);
    }

    [Fact]
    public void ParsePrimary_RoutesMathTimezoneAndUtilityCommands()
    {
        var refUtc = new DateTimeOffset(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

        QuickCommandResult math = QuickCommandParser.ParsePrimary("15% of 240", refUtc);
        Assert.Equal(QuickCommandKind.Math, math.Kind);
        Assert.Equal("36", math.CopyValue);

        QuickCommandResult tz = QuickCommandParser.ParsePrimary("7pm PST to WIB", refUtc);
        Assert.Equal(QuickCommandKind.Timezone, tz.Kind);
        Assert.Contains("10:00 WIB", tz.CopyValue);

        Assert.Equal(QuickCommandKind.Eyedropper, QuickCommandParser.ParsePrimary("pick color").Kind);
        Assert.Equal(QuickCommandKind.ToggleStayAwake, QuickCommandParser.ParsePrimary("stay awake").Kind);
        Assert.Equal(QuickCommandKind.PinForegroundWindow, QuickCommandParser.ParsePrimary("pin window").Kind);
        Assert.Equal(QuickCommandKind.OpenClipboard, QuickCommandParser.ParsePrimary("clipboard").Kind);
        Assert.Equal(QuickCommandKind.OpenToday, QuickCommandParser.ParsePrimary("today").Kind);
    }

    [Fact]
    public void DeskTimerState_TracksCountdownPauseResumeAndCompletionOnce()
    {
        var timer = new DeskTimerState();
        var t0 = new DateTimeOffset(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);

        timer.Start(TimeSpan.FromMinutes(10), "Sprint", t0);
        Assert.True(timer.IsRunning);
        Assert.Equal(TimeSpan.FromMinutes(7), timer.GetRemaining(t0.AddMinutes(3)));

        timer.Pause(t0.AddMinutes(3));
        Assert.True(timer.IsPaused);
        Assert.Equal(TimeSpan.FromMinutes(7), timer.GetRemaining(t0.AddMinutes(50)));

        timer.Resume(t0.AddMinutes(50));
        Assert.False(timer.CheckJustCompleted(t0.AddMinutes(56)));
        Assert.True(timer.CheckJustCompleted(t0.AddMinutes(57)));
        Assert.False(timer.CheckJustCompleted(t0.AddMinutes(58))); // Fires once
    }

    [Fact]
    public void StayAwakeState_ExpiresTimedModeAndKeepsIndefiniteActive()
    {
        var awake = new StayAwakeState();
        var t0 = new DateTimeOffset(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);

        awake.SetMode(StayAwakeMode.Minutes30, t0);
        Assert.True(awake.IsActive);
        Assert.False(awake.CheckJustExpired(t0.AddMinutes(29)));
        Assert.True(awake.CheckJustExpired(t0.AddMinutes(30)));
        Assert.False(awake.IsActive);

        awake.SetMode(StayAwakeMode.Indefinite, t0);
        Assert.False(awake.CheckJustExpired(t0.AddDays(5)));
        Assert.True(awake.IsActive);
    }

    [Fact]
    public void SettingsManager_AddRecentColor_MaintainsMax8AndDeduplicates()
    {
        var settings = new AppSettings();
        for (int i = 0; i < 10; i++)
        {
            SettingsManager.AddRecentColor(settings, $"#11220{i}");
        }

        Assert.Equal(8, settings.RecentColors.Count);
        Assert.Equal("#112209", settings.RecentColors[0]);

        SettingsManager.AddRecentColor(settings, "#112205");
        Assert.Equal(8, settings.RecentColors.Count);
        Assert.Equal("#112205", settings.RecentColors[0]);
    }
}
