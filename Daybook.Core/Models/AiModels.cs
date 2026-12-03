namespace Daybook.Core.Models;

public enum ClipboardTransformKind
{
    FixLinebreaks = 0,
    PolishTone = 1,
    ToMarkdownTable = 2,
    Summarize = 3
}

public sealed record AiPromptPair(string SystemPrompt, string UserPrompt);

public sealed record AiResult(
    bool Success,
    string Content,
    string? ErrorMessage = null,
    bool IsOfflineFallback = false,
    IReadOnlyList<NoteMemoryMatch>? OfflineMatches = null);
