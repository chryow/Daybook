using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Daybook.Core.Models;

namespace Daybook.Core.Services;

public sealed partial class DailyLedgerService
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    public string NotesDirectory { get; private set; }

    public string DailyNoteTemplate { get; set; }

    public DailyLedgerService(string notesDirectory, string? dailyNoteTemplate = null)
    {
        if (string.IsNullOrWhiteSpace(notesDirectory))
        {
            throw new ArgumentException("Notes directory cannot be empty.", nameof(notesDirectory));
        }

        NotesDirectory = notesDirectory;
        DailyNoteTemplate = dailyNoteTemplate ?? string.Empty;
        Directory.CreateDirectory(NotesDirectory);
    }

    public void SetNotesDirectory(string notesDirectory)
    {
        if (string.IsNullOrWhiteSpace(notesDirectory))
        {
            throw new ArgumentException("Notes directory cannot be empty.", nameof(notesDirectory));
        }

        NotesDirectory = notesDirectory;
        Directory.CreateDirectory(NotesDirectory);
    }

    public string GetNoteFilePath(DateOnly date) =>
        Path.Combine(NotesDirectory, $"{date:yyyy-MM-dd}.md");

    /// <summary>
    /// Opens an existing daily note or creates it for the very first time, rolling over unchecked
    /// Markdown tasks (- [ ] ...) from the most recent previous daily note and applying any configured
    /// starter template. Strictly idempotent when reopening an already-created note.
    /// </summary>
    public DailyNote OpenOrCreateNote(DateOnly date, string? templateOverride = null)
    {
        Directory.CreateDirectory(NotesDirectory);
        string path = GetNoteFilePath(date);

        if (File.Exists(path))
        {
            string existing = File.ReadAllText(path, Encoding.UTF8);
            return new DailyNote(date, path, existing, WasNewlyCreated: false, CarriedOverCount: 0);
        }

        IReadOnlyList<string> rolledTasks = ExtractUncheckedTasksFromMostRecentPreviousNote(date);
        string effectiveTemplate = templateOverride ?? DailyNoteTemplate;
        string initialContent = BuildInitialNoteContent(date, rolledTasks, effectiveTemplate);
        SaveNote(date, initialContent);

        return new DailyNote(date, path, initialContent, WasNewlyCreated: true, CarriedOverCount: rolledTasks.Count);
    }

    public void SaveNote(DateOnly date, string content)
    {
        Directory.CreateDirectory(NotesDirectory);
        string path = GetNoteFilePath(date);
        string normalized = NormalizeLineEndings(content ?? string.Empty);
        string tempPath = path + ".tmp";
        File.WriteAllText(tempPath, normalized, Utf8NoBom);
        File.Move(tempPath, path, overwrite: true);
    }

    public DailyNote AppendToNote(DateOnly date, string text, bool asTask = false)
    {
        DailyNote note = OpenOrCreateNote(date);
        string trimmed = text.Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return note;
        }

        string lineToAppend = asTask && !UncheckedTaskRegex().IsMatch(trimmed) && !CheckedTaskRegex().IsMatch(trimmed)
            ? $"- [ ] {trimmed}"
            : trimmed;

        string current = note.Content.TrimEnd('\r', '\n');
        string updated = string.IsNullOrEmpty(current)
            ? lineToAppend + "\n"
            : current + "\n" + lineToAppend + "\n";

        SaveNote(date, updated);
        return note with { Content = updated };
    }

    public IReadOnlyList<DateOnly> ListNoteDates(int maxCount = 90)
    {
        if (!Directory.Exists(NotesDirectory))
        {
            return Array.Empty<DateOnly>();
        }

        var dates = new List<DateOnly>();
        foreach (string file in Directory.EnumerateFiles(NotesDirectory, "*.md", SearchOption.TopDirectoryOnly))
        {
            string stem = Path.GetFileNameWithoutExtension(file);
            if (DateOnly.TryParseExact(stem, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly parsed))
            {
                dates.Add(parsed);
            }
        }

        dates.Sort((a, b) => b.CompareTo(a));
        if (maxCount > 0 && dates.Count > maxCount)
        {
            return dates.Take(maxCount).ToList();
        }

        return dates;
    }

    public IReadOnlyList<string> ExtractUncheckedTasksFromMostRecentPreviousNote(DateOnly targetDate)
    {
        if (!Directory.Exists(NotesDirectory))
        {
            return Array.Empty<string>();
        }

        DateOnly? previousDate = null;
        string? previousPath = null;

        foreach (string file in Directory.EnumerateFiles(NotesDirectory, "*.md", SearchOption.TopDirectoryOnly))
        {
            string stem = Path.GetFileNameWithoutExtension(file);
            if (!DateOnly.TryParseExact(stem, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly parsed))
            {
                continue;
            }

            if (parsed < targetDate && (previousDate is null || parsed > previousDate.Value))
            {
                previousDate = parsed;
                previousPath = file;
            }
        }

        if (previousPath is null)
        {
            return Array.Empty<string>();
        }

        string content = File.ReadAllText(previousPath, Encoding.UTF8);
        return ExtractUncheckedTasks(content);
    }

    public static IReadOnlyList<string> ExtractUncheckedTasks(string markdown)
    {
        if (string.IsNullOrEmpty(markdown))
        {
            return Array.Empty<string>();
        }

        var tasks = new List<string>();
        foreach (string rawLine in markdown.Replace("\r\n", "\n").Split('\n'))
        {
            if (UncheckedTaskRegex().IsMatch(rawLine))
            {
                tasks.Add(rawLine.TrimEnd());
            }
        }

        return tasks;
    }

    public static ChecklistStats CountChecklistItems(string markdown)
    {
        if (string.IsNullOrEmpty(markdown))
        {
            return new ChecklistStats(0, 0);
        }

        int open = 0;
        int done = 0;
        foreach (string rawLine in markdown.Replace("\r\n", "\n").Split('\n'))
        {
            if (UncheckedTaskRegex().IsMatch(rawLine))
            {
                open++;
            }
            else if (CheckedTaskRegex().IsMatch(rawLine))
            {
                done++;
            }
        }

        return new ChecklistStats(open, done);
    }

    /// <summary>
    /// Toggles - [ ] <-> - [x] on the line containing caretIndex, preserving indentation.
    /// If the line has no checkbox, turns a plain bullet or text line into an unchecked task.
    /// </summary>
    public static ChecklistToggleResult ToggleChecklistAtCaret(string text, int caretIndex)
    {
        string source = text ?? string.Empty;
        int safeCaret = Math.Clamp(caretIndex, 0, source.Length);

        int lineStart = safeCaret;
        while (lineStart > 0 && source[lineStart - 1] != '\n')
        {
            lineStart--;
        }

        int lineEnd = safeCaret;
        while (lineEnd < source.Length && source[lineEnd] != '\n' && source[lineEnd] != '\r')
        {
            lineEnd++;
        }

        string line = source[lineStart..lineEnd];
        string replacement;
        int caretDelta = 0;

        Match uncheckedMatch = UncheckedTaskPrefixRegex().Match(line);
        if (uncheckedMatch.Success)
        {
            replacement = uncheckedMatch.Groups[1].Value + "- [x]" + line[uncheckedMatch.Length..];
        }
        else
        {
            Match checkedMatch = CheckedTaskPrefixRegex().Match(line);
            if (checkedMatch.Success)
            {
                replacement = checkedMatch.Groups[1].Value + "- [ ]" + line[checkedMatch.Length..];
            }
            else
            {
                Match bulletMatch = PlainBulletPrefixRegex().Match(line);
                if (bulletMatch.Success)
                {
                    replacement = bulletMatch.Groups[1].Value + "- [ ] " + line[bulletMatch.Length..];
                    caretDelta = 4;
                }
                else
                {
                    int leadingLen = line.Length - line.TrimStart().Length;
                    string indent = line[..leadingLen];
                    string body = line[leadingLen..];
                    replacement = indent + "- [ ] " + body;
                    caretDelta = 6;
                }
            }
        }

        string updated = source[..lineStart] + replacement + source[lineEnd..];
        int newCaret = Math.Clamp(safeCaret + caretDelta, lineStart, lineStart + replacement.Length);
        return new ChecklistToggleResult(updated, newCaret, Changed: !string.Equals(line, replacement, StringComparison.Ordinal));
    }

    public static string ToggleChecklistAtLineIndex(string markdown, int zeroBasedLineIndex)
    {
        string normalized = NormalizeLineEndings(markdown ?? string.Empty);
        string[] lines = normalized.Split('\n');
        if (zeroBasedLineIndex < 0 || zeroBasedLineIndex >= lines.Length)
        {
            return normalized;
        }

        string line = lines[zeroBasedLineIndex];
        Match uncheckedMatch = UncheckedTaskPrefixRegex().Match(line);
        if (uncheckedMatch.Success)
        {
            lines[zeroBasedLineIndex] = uncheckedMatch.Groups[1].Value + "- [x]" + line[uncheckedMatch.Length..];
        }
        else
        {
            Match checkedMatch = CheckedTaskPrefixRegex().Match(line);
            if (checkedMatch.Success)
            {
                lines[zeroBasedLineIndex] = checkedMatch.Groups[1].Value + "- [ ]" + line[checkedMatch.Length..];
            }
        }

        return string.Join('\n', lines);
    }

    private static string BuildInitialNoteContent(DateOnly date, IReadOnlyList<string> carriedOverTasks, string? dailyNoteTemplate)
    {
        var sb = new StringBuilder();
        sb.Append("# ")
          .Append(date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))
          .Append(" — ")
          .Append(date.ToString("dddd, MMM d", CultureInfo.InvariantCulture))
          .Append('\n')
          .Append('\n');

        if (carriedOverTasks.Count > 0)
        {
            sb.Append("## Carried Over\n");
            foreach (string task in carriedOverTasks)
            {
                sb.Append(task).Append('\n');
            }

            sb.Append('\n');
        }

        if (!string.IsNullOrWhiteSpace(dailyNoteTemplate))
        {
            string rendered = NormalizeLineEndings(dailyNoteTemplate)
                .Replace("{{date}}", date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase)
                .Replace("{{day}}", date.ToString("dddd, MMM d", CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase)
                .TrimEnd('\n');
            sb.Append(rendered).Append('\n');
        }
        else
        {
            sb.Append("## Notes\n");
        }

        return sb.ToString();
    }

    private static string NormalizeLineEndings(string content) =>
        content.Replace("\r\n", "\n");

    [GeneratedRegex(@"^\s*-\s+\[\s\](?:\s|$)")]
    private static partial Regex UncheckedTaskRegex();

    [GeneratedRegex(@"^\s*-\s+\[[xX]\](?:\s|$)")]
    private static partial Regex CheckedTaskRegex();

    [GeneratedRegex(@"^(\s*)-\s+\[\s\]")]
    private static partial Regex UncheckedTaskPrefixRegex();

    [GeneratedRegex(@"^(\s*)-\s+\[[xX]\]")]
    private static partial Regex CheckedTaskPrefixRegex();

    [GeneratedRegex(@"^(\s*)-\s+")]
    private static partial Regex PlainBulletPrefixRegex();
}
