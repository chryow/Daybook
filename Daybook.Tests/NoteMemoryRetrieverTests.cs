using Daybook.Core.Models;
using Daybook.Core.Services;
using Xunit;

namespace Daybook.Tests;

public sealed class NoteMemoryRetrieverTests : IDisposable
{
    private readonly string _notesDir;
    private readonly DailyLedgerService _ledger;
    private readonly NoteMemoryRetriever _retriever;

    public NoteMemoryRetrieverTests()
    {
        _notesDir = Path.Combine(Path.GetTempPath(), "daybook-mem-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_notesDir);
        _ledger = new DailyLedgerService(_notesDir);
        _retriever = new NoteMemoryRetriever();
    }

    public void Dispose()
    {
        if (Directory.Exists(_notesDir))
        {
            Directory.Delete(_notesDir, recursive: true);
        }
    }

    [Fact]
    public void Search_RanksMostRelevantDatedNoteFirstAndReturnsDateTaggedExcerpts()
    {
        _ledger.SaveNote(new DateOnly(2026, 11, 20), """
            # 2026-11-20
            - Bought espresso beans and oat milk.
            - Cleaned keyboard switches.
            """);

        _ledger.SaveNote(new DateOnly(2026, 11, 28), """
            # 2026-11-28
            ## Architecture Decision
            - Migrated PostgreSQL read replicas to Tokyo region for lower latency.
            - Set PgBouncer pool size to 60 connections.
            """);

        _ledger.SaveNote(new DateOnly(2026, 12, 1), """
            # 2026-12-01
            - Quick check on latency dashboard.
            """);

        IReadOnlyList<NoteMemoryMatch> matches = _retriever.Search(
            _notesDir,
            "PostgreSQL PgBouncer Tokyo latency",
            referenceDate: new DateOnly(2026, 12, 2));

        Assert.NotEmpty(matches);
        Assert.Equal(new DateOnly(2026, 11, 28), matches[0].Date);
        Assert.Equal("[2026-11-28]", matches[0].DateTag);
        Assert.Contains("PgBouncer", matches[0].Excerpt);
    }

    [Fact]
    public void Search_RespectsYesterdayAndLastWeekDateHints()
    {
        _ledger.SaveNote(new DateOnly(2026, 11, 10), """
            # 2026-11-10
            - Discussed vendor invoice #101 with finance.
            """);

        _ledger.SaveNote(new DateOnly(2026, 12, 1), """
            # 2026-12-01
            - Discussed vendor invoice #202 with finance team.
            """);

        IReadOnlyList<NoteMemoryMatch> matches = _retriever.Search(
            _notesDir,
            "what vendor invoice did we discuss yesterday",
            referenceDate: new DateOnly(2026, 12, 2));

        Assert.NotEmpty(matches);
        Assert.Equal(new DateOnly(2026, 12, 1), matches[0].Date);
        Assert.Contains("#202", matches[0].Excerpt);
    }

    [Fact]
    public void FormatOfflineFallback_IncludesDateTagsAndExcerptsCleanly()
    {
        var matches = new List<NoteMemoryMatch>
        {
            new(new DateOnly(2026, 11, 28), "2026-11-28.md", 4.25, "- Migrated PostgreSQL replicas.", ["postgresql"])
        };

        string formatted = NoteMemoryRetriever.FormatOfflineFallback("postgresql", matches, "No API key configured.");

        Assert.Contains("LOCAL NOTE SEARCH (OFFLINE MODE)", formatted);
        Assert.Contains("[2026-11-28]", formatted);
        Assert.Contains("Migrated PostgreSQL replicas", formatted);
    }
}
