using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Daybook.Core.Models;

namespace Daybook.Core.Services;

public sealed partial class NoteMemoryRetriever
{
    private static readonly HashSet<string> StopWords = new(StringComparer.OrdinalIgnoreCase)
    {
        "the", "and", "for", "with", "that", "this", "from", "what", "when", "where",
        "which", "who", "whom", "whose", "why", "how", "about", "into", "over", "under",
        "did", "does", "done", "was", "were", "are", "been", "have", "has", "had",
        "will", "would", "could", "should", "can", "may", "might", "must", "shall",
        "you", "your", "our", "their", "they", "them", "his", "her", "its", "not",
        "but", "all", "any", "some", "out", "off", "then", "than", "too", "very",
        "just", "note", "notes", "daybook", "find", "search", "show", "tell", "say",
        "said", "wrote", "write", "mention", "mentioned", "last", "past", "week", "month",
        "today", "yesterday"
    };

    private sealed record IndexedNote(
        DateOnly Date,
        string FilePath,
        string Content,
        string[] Lines,
        Dictionary<string, int> TermFrequencies,
        int TotalTerms);

    public IReadOnlyList<NoteMemoryMatch> Search(
        string notesDirectory,
        string query,
        DateOnly? referenceDate = null,
        int topK = 5)
    {
        if (string.IsNullOrWhiteSpace(notesDirectory) || !Directory.Exists(notesDirectory) || string.IsNullOrWhiteSpace(query))
        {
            return Array.Empty<NoteMemoryMatch>();
        }

        DateOnly today = referenceDate ?? DateOnly.FromDateTime(DateTime.Now);
        (DateOnly? windowStart, DateOnly? windowEnd, DateOnly? explicitDate) = ParseDateHints(query, today);
        List<string> queryTerms = Tokenize(query).Where(t => !StopWords.Contains(t)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        var documents = LoadNotes(notesDirectory);
        if (documents.Count == 0)
        {
            return Array.Empty<NoteMemoryMatch>();
        }

        // Document frequency per query term for TF-IDF weighting.
        var docFreq = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (string term in queryTerms)
        {
            int count = documents.Count(d => d.TermFrequencies.ContainsKey(term));
            docFreq[term] = count;
        }

        int docCount = documents.Count;
        var scored = new List<NoteMemoryMatch>();

        foreach (var doc in documents)
        {
            bool inDateWindow = windowStart.HasValue && windowEnd.HasValue &&
                                doc.Date >= windowStart.Value && doc.Date <= windowEnd.Value;
            bool exactDateHit = explicitDate.HasValue && doc.Date == explicitDate.Value;

            // If user specified a strict date hint and has no keyword terms, match by date window directly.
            double score = 0;
            var matchedTerms = new List<string>();

            foreach (string term in queryTerms)
            {
                if (doc.TermFrequencies.TryGetValue(term, out int tf) && tf > 0)
                {
                    matchedTerms.Add(term);
                    double normalizedTf = (double)tf / Math.Max(1, doc.TotalTerms);
                    double idf = Math.Log((docCount + 1.0) / (docFreq[term] + 1.0)) + 1.0;
                    score += (normalizedTf * 10.0 + Math.Log(1 + tf)) * idf;
                }
                else
                {
                    // Mild partial/prefix boost for longer query tokens (e.g. "deploy" matching "deployment").
                    if (term.Length >= 4 && doc.TermFrequencies.Keys.Any(k => k.StartsWith(term, StringComparison.OrdinalIgnoreCase)))
                    {
                        matchedTerms.Add(term);
                        score += 0.45;
                    }
                }
            }

            if (matchedTerms.Count > 1)
            {
                // Multi-term coverage bonus.
                score *= 1.0 + (0.25 * (matchedTerms.Count - 1));
            }

            if (exactDateHit)
            {
                score += 5.0;
            }
            else if (inDateWindow)
            {
                score = queryTerms.Count == 0 ? 2.0 : score * 1.45;
            }
            else if (windowStart.HasValue && queryTerms.Count == 0)
            {
                continue;
            }

            if (score <= 0)
            {
                continue;
            }

            // Tiny recency tie-breaker so newer notes win exact ties.
            int daysOld = Math.Max(0, today.DayNumber - doc.Date.DayNumber);
            score += 0.05 / (1.0 + (daysOld / 30.0));

            string excerpt = ExtractBestExcerpt(doc.Lines, matchedTerms);
            scored.Add(new NoteMemoryMatch(doc.Date, doc.FilePath, Math.Round(score, 4), excerpt, matchedTerms));
        }

        return scored
            .OrderByDescending(m => m.Score)
            .ThenByDescending(m => m.Date)
            .Take(Math.Max(1, topK))
            .ToList();
    }

    public static string FormatOfflineFallback(string query, IReadOnlyList<NoteMemoryMatch> matches, string? reason = null)
    {
        var sb = new StringBuilder();
        sb.AppendLine("LOCAL NOTE SEARCH (OFFLINE MODE)");
        if (!string.IsNullOrWhiteSpace(reason))
        {
            sb.AppendLine(reason.Trim());
        }

        sb.AppendLine($"Query: {query.Trim()}");
        sb.AppendLine(new string('─', 48));

        if (matches.Count == 0)
        {
            sb.AppendLine("No matching snippets found in your local daily notes.");
            return sb.ToString().TrimEnd();
        }

        foreach (var match in matches)
        {
            sb.AppendLine($"{match.DateTag} (relevance {match.Score:0.00})");
            foreach (string line in match.Excerpt.Split('\n'))
            {
                sb.AppendLine($"  {line}");
            }

            sb.AppendLine();
        }

        return sb.ToString().TrimEnd();
    }

    private static List<IndexedNote> LoadNotes(string notesDirectory)
    {
        var list = new List<IndexedNote>();
        foreach (string file in Directory.EnumerateFiles(notesDirectory, "*.md", SearchOption.TopDirectoryOnly))
        {
            string stem = Path.GetFileNameWithoutExtension(file);
            if (!DateOnly.TryParseExact(stem, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly date))
            {
                continue;
            }

            try
            {
                string content = File.ReadAllText(file, Encoding.UTF8);
                string[] lines = content.Replace("\r\n", "\n").Split('\n');
                var freqs = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                int total = 0;

                foreach (string token in Tokenize(content))
                {
                    if (StopWords.Contains(token))
                    {
                        continue;
                    }

                    freqs[token] = freqs.TryGetValue(token, out int existing) ? existing + 1 : 1;
                    total++;
                }

                list.Add(new IndexedNote(date, file, content, lines, freqs, total));
            }
            catch
            {
                // Skip unreadable files cleanly.
            }
        }

        return list;
    }

    private static (DateOnly? Start, DateOnly? End, DateOnly? ExplicitDate) ParseDateHints(string query, DateOnly today)
    {
        DateOnly? explicitDate = null;
        Match dateMatch = IsoDateRegex().Match(query);
        if (dateMatch.Success &&
            DateOnly.TryParseExact(dateMatch.Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out DateOnly parsed))
        {
            explicitDate = parsed;
        }

        string lower = query.ToLowerInvariant();
        if (lower.Contains("yesterday"))
        {
            DateOnly y = today.AddDays(-1);
            return (y, y, explicitDate);
        }

        if (lower.Contains("today"))
        {
            return (today, today, explicitDate);
        }

        if (lower.Contains("last week") || lower.Contains("past week"))
        {
            return (today.AddDays(-7), today, explicitDate);
        }

        if (lower.Contains("this week"))
        {
            int diff = ((int)today.DayOfWeek + 6) % 7; // Monday start
            return (today.AddDays(-diff), today, explicitDate);
        }

        if (lower.Contains("last month") || lower.Contains("past month"))
        {
            return (today.AddDays(-30), today, explicitDate);
        }

        return (null, null, explicitDate);
    }

    private static string ExtractBestExcerpt(string[] lines, IReadOnlyList<string> matchedTerms)
    {
        if (lines.Length == 0)
        {
            return string.Empty;
        }

        int bestLine = 0;
        int bestHits = -1;

        for (int i = 0; i < lines.Length; i++)
        {
            string line = lines[i];
            if (string.IsNullOrWhiteSpace(line) || line.StartsWith("# "))
            {
                continue;
            }

            int hits = 0;
            foreach (string term in matchedTerms)
            {
                if (line.Contains(term, StringComparison.OrdinalIgnoreCase))
                {
                    hits++;
                }
            }

            if (hits > bestHits)
            {
                bestHits = hits;
                bestLine = i;
            }
        }

        int start = Math.Max(0, bestLine - 1);
        int end = Math.Min(lines.Length - 1, bestLine + 2);
        var snippetLines = new List<string>();
        for (int i = start; i <= end; i++)
        {
            string trimmed = lines[i].TrimEnd();
            if (!string.IsNullOrWhiteSpace(trimmed))
            {
                snippetLines.Add(trimmed);
            }
        }

        string excerpt = string.Join('\n', snippetLines);
        if (excerpt.Length > 360)
        {
            excerpt = excerpt[..357] + "...";
        }

        return excerpt;
    }

    private static IEnumerable<string> Tokenize(string text)
    {
        foreach (Match match in WordTokenRegex().Matches(text))
        {
            string token = match.Value.ToLowerInvariant();
            if (token.Length >= 2)
            {
                yield return token;
            }
        }
    }

    [GeneratedRegex(@"[A-Za-z0-9]+")]
    private static partial Regex WordTokenRegex();

    [GeneratedRegex(@"\b\d{4}-\d{2}-\d{2}\b")]
    private static partial Regex IsoDateRegex();
}
