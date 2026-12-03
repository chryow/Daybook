using Daybook.Core.Models;
using Daybook.Core.Services;
using Xunit;

namespace Daybook.Tests;

public sealed class DailyLedgerTests : IDisposable
{
    private readonly string _tempDir;
    private readonly DailyLedgerService _ledger;

    public DailyLedgerTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "daybook-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
        _ledger = new DailyLedgerService(_tempDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    [Fact]
    public void OpenOrCreateNote_RollsOverUncheckedTasksFromMostRecentPreviousNote_AndIgnoresChecked()
    {
        DateOnly olderDate = new(2026, 11, 25);
        DateOnly prevDate = new(2026, 11, 28);
        DateOnly today = new(2026, 12, 1);

        _ledger.SaveNote(olderDate, """
            # 2026-11-25
            - [ ] Stale task from older note should not be pulled when newer previous note exists
            """);

        _ledger.SaveNote(prevDate, """
            # 2026-11-28
            ## Tasks
            - [x] Finished shipping build
            - [X] Also completed uppercase check
            - [ ] Review PR #42
              - [ ] Check CI artifacts
            - [ ] Send weekly summary
            """);

        DailyNote created = _ledger.OpenOrCreateNote(today);

        Assert.True(created.WasNewlyCreated);
        Assert.Equal(3, created.CarriedOverCount);
        Assert.Contains("## Carried Over", created.Content);
        Assert.Contains("- [ ] Review PR #42", created.Content);
        Assert.Contains("  - [ ] Check CI artifacts", created.Content);
        Assert.Contains("- [ ] Send weekly summary", created.Content);
        Assert.DoesNotContain("Finished shipping build", created.Content);
        Assert.DoesNotContain("Also completed uppercase check", created.Content);
        Assert.DoesNotContain("Stale task from older note", created.Content);
    }

    [Fact]
    public void OpenOrCreateNote_IsStrictlyIdempotentWhenReopened()
    {
        DateOnly yesterday = new(2026, 11, 30);
        DateOnly today = new(2026, 12, 1);

        _ledger.SaveNote(yesterday, """
            # 2026-11-30
            - [ ] Follow up with design team
            """);

        DailyNote firstOpen = _ledger.OpenOrCreateNote(today);
        Assert.True(firstOpen.WasNewlyCreated);
        Assert.Equal(1, firstOpen.CarriedOverCount);

        // User edits today's note (e.g., checks off carried task or adds notes)
        string modified = firstOpen.Content + "- [ ] New task today\n";
        _ledger.SaveNote(today, modified);

        DailyNote secondOpen = _ledger.OpenOrCreateNote(today);
        Assert.False(secondOpen.WasNewlyCreated);
        Assert.Equal(0, secondOpen.CarriedOverCount);
        Assert.Equal(modified, secondOpen.Content);

        int occurrences = secondOpen.Content.Split("Follow up with design team").Length - 1;
        Assert.Equal(1, occurrences);
    }

    [Fact]
    public void ToggleChecklistAtCaret_TogglesOpenAndDonePreservingIndentation()
    {
        string text = "Header\n  - [ ] Nested task\nDone line";
        int caretOnTask = text.IndexOf("Nested", StringComparison.Ordinal);

        ChecklistToggleResult checkedRes = DailyLedgerService.ToggleChecklistAtCaret(text, caretOnTask);
        Assert.True(checkedRes.Changed);
        Assert.Contains("  - [x] Nested task", checkedRes.UpdatedText);

        ChecklistToggleResult uncheckedRes = DailyLedgerService.ToggleChecklistAtCaret(checkedRes.UpdatedText, checkedRes.NewCaretIndex);
        Assert.True(uncheckedRes.Changed);
        Assert.Contains("  - [ ] Nested task", uncheckedRes.UpdatedText);
    }

    [Fact]
    public void CountChecklistItems_CountsOpenAndDoneAccurately()
    {
        string md = """
            # 2026-12-01
            - [ ] Task one
              - [ ] Subtask two
            - [x] Done one
            - [X] Done two
            - Plain bullet
            - [ ] Task three
            """;

        ChecklistStats stats = DailyLedgerService.CountChecklistItems(md);
        Assert.Equal(3, stats.OpenCount);
        Assert.Equal(2, stats.DoneCount);
    }

    [Fact]
    public void AppendToNote_QuickCapturesLineAndTaskWithoutOverwriting()
    {
        DateOnly today = new(2026, 12, 2);
        _ledger.OpenOrCreateNote(today);

        _ledger.AppendToNote(today, "buy milk", asTask: false);
        DailyNote afterTask = _ledger.AppendToNote(today, "check build", asTask: true);

        Assert.Contains("buy milk", afterTask.Content);
        Assert.Contains("- [ ] check build", afterTask.Content);
    }

    [Theory]
    [InlineData(5, "Good morning")]
    [InlineData(11, "Good morning")]
    [InlineData(12, "Good afternoon")]
    [InlineData(16, "Good afternoon")]
    [InlineData(17, "Good evening")]
    [InlineData(20, "Good evening")]
    [InlineData(21, "Late night")]
    [InlineData(0, "Late night")]
    [InlineData(4, "Late night")]
    public void GreetingHelper_ReturnsExpectedTimeAwareGreeting(int hour, string expected)
    {
        string actual = GreetingHelper.GetGreeting(new DateTime(2026, 12, 2, hour, 30, 0));
        Assert.Equal(expected, actual);
    }
}
