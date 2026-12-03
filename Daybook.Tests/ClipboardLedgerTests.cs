using Daybook.Core.Models;
using Daybook.Core.Services;
using Xunit;

namespace Daybook.Tests;

public sealed class ClipboardLedgerTests
{
    [Fact]
    public void Record_DeduplicatesByBumpingExistingItemToTopAndPreservingPin()
    {
        var ledger = new ClipboardLedger(50);
        var t0 = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

        ClipboardEntry first = ledger.Record("alpha", t0)!;
        ledger.SetPinned(first.Id, true);
        ledger.Record("beta", t0.AddMinutes(1));
        ledger.Record("gamma", t0.AddMinutes(2));

        ClipboardEntry bumped = ledger.Record("alpha", t0.AddMinutes(3))!;

        Assert.Equal(3, ledger.Entries.Count);
        Assert.Equal("alpha", ledger.Entries[0].Text);
        Assert.Equal(first.Id, bumped.Id);
        Assert.True(ledger.Entries[0].IsPinned);
    }

    [Fact]
    public void Record_Enforces50ItemCapByEvictingOldestUnpinnedWhilePreservingAllPinned()
    {
        var ledger = new ClipboardLedger(50);
        var t0 = new DateTimeOffset(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

        ClipboardEntry pinned1 = ledger.Record("PINNED_ONE", t0)!;
        ClipboardEntry pinned2 = ledger.Record("PINNED_TWO", t0.AddSeconds(1))!;
        ledger.SetPinned(pinned1.Id, true);
        ledger.SetPinned(pinned2.Id, true);

        for (int i = 1; i <= 55; i++)
        {
            ledger.Record($"entry-{i:D2}", t0.AddSeconds(10 + i));
        }

        Assert.Equal(50, ledger.Entries.Count);
        Assert.Contains(ledger.Entries, e => e.Text == "PINNED_ONE" && e.IsPinned);
        Assert.Contains(ledger.Entries, e => e.Text == "PINNED_TWO" && e.IsPinned);
        Assert.DoesNotContain(ledger.Entries, e => e.Text == "entry-01");
        Assert.DoesNotContain(ledger.Entries, e => e.Text == "entry-07");
        Assert.Contains(ledger.Entries, e => e.Text == "entry-55");
    }

    [Fact]
    public void Search_IsCaseInsensitive_AndClearUnpinnedPreservesPins()
    {
        var ledger = new ClipboardLedger(50);
        ClipboardEntry pinned = ledger.Record("SELECT * FROM Invoices", DateTimeOffset.UtcNow)!;
        ledger.SetPinned(pinned.Id, true);
        ledger.Record("meeting notes for invoices Q4", DateTimeOffset.UtcNow.AddSeconds(1));
        ledger.Record("unrelated snippet", DateTimeOffset.UtcNow.AddSeconds(2));

        IReadOnlyList<ClipboardEntry> hits = ledger.Search("INVOICES");
        Assert.Equal(2, hits.Count);

        int removed = ledger.ClearUnpinned();
        Assert.Equal(2, removed);
        Assert.Single(ledger.Entries);
        Assert.Equal("SELECT * FROM Invoices", ledger.Entries[0].Text);
    }

    [Fact]
    public void SelfCaptureSuppression_SuppressesImmediateMatchingCopyOnce()
    {
        var ledger = new ClipboardLedger(50);
        var now = new DateTimeOffset(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);

        ledger.SuppressSelfCapture("plain snippet", TimeSpan.FromSeconds(2), now);

        Assert.True(ledger.ShouldSuppressCapture("plain snippet", now.AddMilliseconds(500)));
        Assert.False(ledger.ShouldSuppressCapture("plain snippet", now.AddMilliseconds(600)));
    }

    [Fact]
    public void SaveAndLoad_RoundTripsEntriesAndPinState()
    {
        string tempFile = Path.Combine(Path.GetTempPath(), $"daybook-clip-{Guid.NewGuid():N}.json");
        try
        {
            var ledger = new ClipboardLedger(50);
            ClipboardEntry p = ledger.Record("keep forever", DateTimeOffset.UtcNow)!;
            ledger.SetPinned(p.Id, true);
            ledger.Record("recent line", DateTimeOffset.UtcNow.AddSeconds(1));
            ledger.SaveToFile(tempFile);

            var reloaded = new ClipboardLedger(50);
            reloaded.LoadFromFile(tempFile);

            Assert.Equal(2, reloaded.Entries.Count);
            Assert.Contains(reloaded.Entries, e => e.Text == "keep forever" && e.IsPinned);
            Assert.Contains(reloaded.Entries, e => e.Text == "recent line" && !e.IsPinned);
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }
}
