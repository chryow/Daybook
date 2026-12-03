using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Daybook.Core.Services;

public sealed record DatedNoteSnapshot(DateOnly Date, string Content);

public sealed partial class WeeklyDigestService
{
    public IReadOnlyList<DatedNoteSnapshot> CollectRecentNotes(
        string notesDirectory,
        DateOnly referenceDate,
        int days = 7)
    {
        if (string.IsNullOrWhiteSpace(notesDirectory) || !Directory.Exists(notesDirectory))
        {
            return Array.Empty<DatedNoteSnapshot>();
        }

        int span = Math.Max(1, days);
        DateOnly startDate = referenceDate.AddDays(-(span - 1));
        var results = new List<DatedNoteSnapshot>();

        foreach (string file in Directory.EnumerateFiles(notesDirectory, "*.md", SearchOption.TopDirectoryOnly))
        {
            string stem = Path.GetFileNameWithoutExtension(file);
            if (!DateOnly.TryParseExact(stem, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly date))
            {
                continue;
            }

            if (date < startDate || date > referenceDate)
            {
                continue;
            }

            try
            {
                string content = File.ReadAllText(file, Encoding.UTF8);
                results.Add(new DatedNoteSnapshot(date, content));
            }
            catch
            {
                // Skip unreadable file cleanly.
            }
        }

        results.Sort((a, b) => a.Date.CompareTo(b.Date));
        return results;
    }

    public static string BuildOfflineDigest(
        IReadOnlyList<DatedNoteSnapshot> notes,
        DateOnly referenceDate,
        int days = 7,
        string? headerNote = null)
    {
        DateOnly startDate = referenceDate.AddDays(-(Math.Max(1, days) - 1));
        var sb = new StringBuilder();
        sb.AppendLine($"WEEKLY DIGEST ({startDate:yyyy-MM-dd} → {referenceDate:yyyy-MM-dd})");
        if (!string.IsNullOrWhiteSpace(headerNote))
        {
            sb.AppendLine(headerNote.Trim());
        }

        if (notes.Count == 0)
        {
            sb.AppendLine(new string('─', 48));
            sb.AppendLine("No daily notes recorded in the past 7 days.");
            return sb.ToString().TrimEnd();
        }

        var completed = new List<string>();
        var open = new List<string>();
        var highlights = new List<string>();
        var seenCompleted = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var seenOpen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        // Scan newest-first when deduplicating tasks so a task completed later doesn't also appear as open.
        for (int i = notes.Count - 1; i >= 0; i--)
        {
            DatedNoteSnapshot note = notes[i];
            foreach (string rawLine in note.Content.Replace("\r\n", "\n").Split('\n'))
            {
                string trimmed = rawLine.Trim();
                if (string.IsNullOrEmpty(trimmed) || trimmed.StartsWith('#'))
                {
                    continue;
                }

                Match doneMatch = CheckedTaskRegex().Match(trimmed);
                if (doneMatch.Success)
                {
                    string body = doneMatch.Groups[1].Value.Trim();
                    if (!string.IsNullOrEmpty(body) && seenCompleted.Add(body))
                    {
                        completed.Add($"- [x] {body} [{note.Date:yyyy-MM-dd}]");
                    }
                    continue;
                }

                Match openMatch = UncheckedTaskRegex().Match(trimmed);
                if (openMatch.Success)
                {
                    string body = openMatch.Groups[1].Value.Trim();
                    if (!string.IsNullOrEmpty(body) && !seenCompleted.Contains(body) && seenOpen.Add(body))
                    {
                        open.Add($"- [ ] {body} [{note.Date:yyyy-MM-dd}]");
                    }
                    continue;
                }

                string cleanBullet = trimmed.StartsWith("- ") ? trimmed[2..].Trim() : trimmed;
                if (cleanBullet.Length > 0 && highlights.Count < 14)
                {
                    highlights.Add($"- [{note.Date:yyyy-MM-dd}] {cleanBullet}");
                }
            }
        }

        completed.Reverse();
        open.Reverse();
        highlights.Reverse();

        sb.AppendLine($"{notes.Count} active day{(notes.Count == 1 ? "" : "s")} · {completed.Count} completed · {open.Count} open");
        sb.AppendLine(new string('─', 48));

        sb.AppendLine("## Completed");
        if (completed.Count == 0)
        {
            sb.AppendLine("- (No completed tasks marked with `- [x]` this week)");
        }
        else
        {
            foreach (string item in completed) sb.AppendLine(item);
        }

        sb.AppendLine();
        sb.AppendLine("## Still Open");
        if (open.Count == 0)
        {
            sb.AppendLine("- (All tracked tasks completed)");
        }
        else
        {
            foreach (string item in open) sb.AppendLine(item);
        }

        if (highlights.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine("## Notes & Highlights");
            foreach (string item in highlights) sb.AppendLine(item);
        }

        return sb.ToString().TrimEnd();
    }

    [GeneratedRegex(@"^-\s+\[[xX]\]\s+(.+)$")]
    private static partial Regex CheckedTaskRegex();

    [GeneratedRegex(@"^-\s+\[\s\]\s+(.+)$")]
    private static partial Regex UncheckedTaskRegex();
}
