namespace Daybook.Core.Models;

public sealed record NoteMemoryMatch(
    DateOnly Date,
    string FilePath,
    double Score,
    string Excerpt,
    IReadOnlyList<string> MatchedTerms)
{
    public string DateTag => $"[{Date:yyyy-MM-dd}]";
}
