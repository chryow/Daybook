using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Daybook.Core.Services;

public sealed record NoteSearchHit(
    DateOnly Date,
    string FilePath,
    int LineNumber,
    string LineText,
    IReadOnlyList<string> LineTags);

public sealed record TagSummary(string Tag, int Count);

public sealed partial class GlobalNoteSearchService
{
    public IReadOnlyList<TagSummary> ListAllTags(string notesDirectory)
    {
        if (string.IsNullOrWhiteSpace(notesDirectory) || !Directory.Exists(notesDirectory))
        {
            return Array.Empty<TagSummary>();
        }

        var counts = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        foreach ((_, string filePath) in EnumerateDatedNotesDescending(notesDirectory))
        {
            string content;
            try
            {
                content = File.ReadAllText(filePath, Encoding.UTF8);
            }
            catch
            {
                continue;
            }

            foreach (string tag in ExtractTags(content))
            {
                counts[tag] = counts.TryGetValue(tag, out int c) ? c + 1 : 1;
            }
        }

        return counts
            .OrderByDescending(kv => kv.Value)
            .ThenBy(kv => kv.Key, StringComparer.OrdinalIgnoreCase)
            .Select(kv => new TagSummary(kv.Key, kv.Value))
            .ToList();
    }

    public IReadOnlyList<NoteSearchHit> Search(
        string notesDirectory,
        string? query = null,
        string? tagFilter = null,
        int maxHits = 200)
    {
        if (string.IsNullOrWhiteSpace(notesDirectory) || !Directory.Exists(notesDirectory))
        {
            return Array.Empty<NoteSearchHit>();
        }

        string trimmedQuery = query?.Trim() ?? string.Empty;
        string? normalizedTag = NormalizeTag(tagFilter);

        // If the user typed only a #tag in the query box, treat it as a tag filter too.
        if (normalizedTag is null && trimmedQuery.StartsWith('#') && !trimmedQuery.Contains(' '))
        {
            normalizedTag = NormalizeTag(trimmedQuery);
            trimmedQuery = string.Empty;
        }

        var hits = new List<NoteSearchHit>();

        foreach ((DateOnly date, string filePath) in EnumerateDatedNotesDescending(notesDirectory))
        {
            string content;
            try
            {
                content = File.ReadAllText(filePath, Encoding.UTF8);
            }
            catch
            {
                continue;
            }

            string[] lines = content.Replace("\r\n", "\n").Split('\n');
            bool noteHasTag = normalizedTag is null || ExtractTags(content).Any(t => t.Equals(normalizedTag, StringComparison.OrdinalIgnoreCase));
            if (!noteHasTag)
            {
                continue;
            }

            for (int i = 0; i < lines.Length; i++)
            {
                string line = lines[i];
                if (string.IsNullOrWhiteSpace(line))
                {
                    continue;
                }

                IReadOnlyList<string> lineTags = ExtractTags(line);

                bool matchesTag = normalizedTag is null ||
                                  lineTags.Any(t => t.Equals(normalizedTag, StringComparison.OrdinalIgnoreCase));
                bool matchesQuery = string.IsNullOrEmpty(trimmedQuery) ||
                                    line.Contains(trimmedQuery, StringComparison.OrdinalIgnoreCase);

                // If both query and tag filter are present, require query on the line (and tag on the note or line).
                bool include;
                if (!string.IsNullOrEmpty(trimmedQuery) && normalizedTag is not null)
                {
                    include = matchesQuery;
                }
                else if (normalizedTag is not null)
                {
                    include = matchesTag;
                }
                else if (!string.IsNullOrEmpty(trimmedQuery))
                {
                    include = matchesQuery;
                }
                else
                {
                    // Empty query & no tag: show non-heading note/task lines as a recent ledger index.
                    include = !line.TrimStart().StartsWith('#');
                }

                if (include)
                {
                    hits.Add(new NoteSearchHit(date, filePath, i + 1, line.TrimEnd(), lineTags));
                    if (hits.Count >= maxHits)
                    {
                        return hits;
                    }
                }
            }
        }

        return hits;
    }

    public static IReadOnlyList<string> ExtractTags(string text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return Array.Empty<string>();
        }

        var tags = new List<string>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (Match match in TagRegex().Matches(text))
        {
            string raw = match.Groups["tag"].Value;
            // Ignore hex color codes like #B84A39 or #FFF
            if (HexColorBodyRegex().IsMatch(raw))
            {
                continue;
            }

            string tag = "#" + raw.ToLowerInvariant();
            if (seen.Add(tag))
            {
                tags.Add(tag);
            }
        }

        return tags;
    }

    private static string? NormalizeTag(string? tag)
    {
        if (string.IsNullOrWhiteSpace(tag))
        {
            return null;
        }

        string clean = tag.Trim();
        if (!clean.StartsWith('#'))
        {
            clean = "#" + clean;
        }

        return clean.Length > 1 ? clean.ToLowerInvariant() : null;
    }

    private static IEnumerable<(DateOnly Date, string FilePath)> EnumerateDatedNotesDescending(string notesDirectory)
    {
        var items = new List<(DateOnly Date, string FilePath)>();
        foreach (string file in Directory.EnumerateFiles(notesDirectory, "*.md", SearchOption.TopDirectoryOnly))
        {
            string stem = Path.GetFileNameWithoutExtension(file);
            if (DateOnly.TryParseExact(stem, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly date))
            {
                items.Add((date, file));
            }
        }

        items.Sort((a, b) => b.Date.CompareTo(a.Date));
        return items;
    }

    // Matches #tag preceded by start-of-string or whitespace/open-paren, starting with a letter (excludes Markdown headings "## Foo")
    [GeneratedRegex(@"(?:^|[\s\(\[])#(?<tag>[A-Za-z][A-Za-z0-9_\-/]{0,31})\b")]
    private static partial Regex TagRegex();

    [GeneratedRegex(@"^(?:[0-9A-Fa-f]{3}|[0-9A-Fa-f]{6})$")]
    private static partial Regex HexColorBodyRegex();
}
