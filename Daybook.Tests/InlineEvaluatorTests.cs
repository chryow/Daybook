using Daybook.Core.Models;
using Daybook.Core.Services;
using Xunit;

namespace Daybook.Tests;

public sealed class InlineEvaluatorTests
{
    [Theory]
    [InlineData("2 + 3 * 4", 14d)]
    [InlineData("(2 + 3) * 4", 20d)]
    [InlineData("2 ^ 10", 1024d)]
    [InlineData("2 ^ 3 ^ 2", 512d)]
    [InlineData("-5 + 10 * 2", 15d)]
    [InlineData("15% of 240", 36d)]
    [InlineData("240 + 10%", 264d)]
    [InlineData("240 - 10%", 216d)]
    [InlineData("480,000 / 3", 160000d)]
    [InlineData("480k / 3", 160000d)]
    [InlineData("1.5m / 3", 500000d)]
    [InlineData("1,200,000 + 250k", 1450000d)]
    public void InlineMathEvaluator_EvaluatesValidExpressionsAccurately(string expr, double expected)
    {
        bool ok = InlineMathEvaluator.TryEvaluate(expr, out MathEvalResult result);
        Assert.True(ok, $"Expected '{expr}' to evaluate, error: {result.Error}");
        Assert.True(result.Success);
        Assert.Equal(expected, result.Value, precision: 6);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("10 / 0")]
    [InlineData("2 + * 3")]
    [InlineData("(2 + 3")]
    [InlineData("hello world")]
    [InlineData("timer 25m")]
    [InlineData("7pm PST to WIB")]
    [InlineData("42")]
    public void InlineMathEvaluator_RejectsInvalidOrNonMathExpressions(string expr)
    {
        bool ok = InlineMathEvaluator.TryEvaluate(expr, out MathEvalResult result);
        Assert.False(ok);
        Assert.False(result.Success);
    }

    [Fact]
    public void TimezoneEvaluator_Converts7pmPstToWibNextDay()
    {
        var refUtc = new DateTimeOffset(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

        bool ok = TimezoneEvaluator.TryEvaluate("7pm PST to WIB", out TimezoneEvalResult res, refUtc);

        Assert.True(ok);
        Assert.Equal(10, res.TargetTime.Hour);
        Assert.Equal(0, res.TargetTime.Minute);
        Assert.Equal("WIB", res.TargetZoneLabel);
        Assert.Contains("+1 day", res.DayDeltaText);
        Assert.Contains("10:00 WIB", res.FormattedDisplay);
    }

    [Fact]
    public void TimezoneEvaluator_Converts1400UtcToGmtPlus7()
    {
        var refUtc = new DateTimeOffset(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

        bool ok = TimezoneEvaluator.TryEvaluate("14:00 UTC to GMT+7", out TimezoneEvalResult res, refUtc);

        Assert.True(ok);
        Assert.Equal(21, res.TargetTime.Hour);
        Assert.Equal(0, res.TargetTime.Minute);
        Assert.Equal("GMT+7", res.TargetZoneLabel);
        Assert.Equal(string.Empty, res.DayDeltaText);
    }

    [Fact]
    public void TimezoneEvaluator_Converts1030JstToWib()
    {
        var refUtc = new DateTimeOffset(2026, 12, 2, 12, 0, 0, TimeSpan.Zero);

        bool ok = TimezoneEvaluator.TryEvaluate("10:30 JST to WIB", out TimezoneEvalResult res, refUtc);

        Assert.True(ok);
        Assert.Equal(8, res.TargetTime.Hour);
        Assert.Equal(30, res.TargetTime.Minute);
        Assert.Equal("WIB", res.TargetZoneLabel);
    }

    [Fact]
    public void TimezoneEvaluator_Converts1400UtcToSgt_AndSupportsNowInPst()
    {
        var refUtc = new DateTimeOffset(2026, 12, 2, 20, 15, 0, TimeSpan.Zero);

        Assert.True(TimezoneEvaluator.TryEvaluate("14:00 UTC to SGT", out TimezoneEvalResult sgt, refUtc));
        Assert.Equal(22, sgt.TargetTime.Hour);
        Assert.Equal(0, sgt.TargetTime.Minute);

        Assert.True(TimezoneEvaluator.TryEvaluate("now in PST", out TimezoneEvalResult nowPst, refUtc));
        Assert.Equal(12, nowPst.TargetTime.Hour);
        Assert.Equal(15, nowPst.TargetTime.Minute);
        Assert.Equal("PST", nowPst.TargetZoneLabel);
    }
}
