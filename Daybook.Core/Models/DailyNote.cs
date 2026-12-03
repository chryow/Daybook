namespace Daybook.Core.Models;

public sealed record DailyNote(
    DateOnly Date,
    string FilePath,
    string Content,
    bool WasNewlyCreated,
    int CarriedOverCount);

public sealed record ChecklistStats(int OpenCount, int DoneCount);

public sealed record ChecklistToggleResult(string UpdatedText, int NewCaretIndex, bool Changed);
