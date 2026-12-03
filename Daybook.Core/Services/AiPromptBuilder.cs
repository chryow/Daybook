using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Daybook.Core.Models;

namespace Daybook.Core.Services;

public static class AiPromptBuilder
{
    public static AiPromptPair BuildTidyExtractPrompt(string rawText)
    {
        const string systemPrompt =
            "You are Daybook, a crisp editorial desk assistant. " +
            "Clean and organize the user's raw note text into concise Markdown bullet points and concrete unchecked action items using '- [ ] '. " +
            "Preserve all facts, names, dates, and numbers faithfully. Do not add preamble or commentary; return only clean Markdown.";

        string userPrompt = $"Clean and extract action items from this note:\n\n{rawText.Trim()}";
        return new AiPromptPair(systemPrompt, userPrompt);
    }

    public static AiPromptPair BuildClipboardTransformPrompt(ClipboardTransformKind kind, string clipboardText)
    {
        (string system, string instruction) = kind switch
        {
            ClipboardTransformKind.FixLinebreaks => (
                "You repair broken line wraps from PDFs, emails, and copied plain text. " +
                "Rejoin mid-sentence hard line breaks while preserving genuine paragraph breaks, headings, and lists. " +
                "Return only the repaired text with zero commentary.",
                "Repair broken linebreaks in this text:"),
            ClipboardTransformKind.PolishTone => (
                "You are a concise editorial copy-editor. Rewrite the text so it reads clearly, naturally, and professionally " +
                "without changing its meaning or inflating length. Return only the polished text.",
                "Polish the tone and clarity of this text:"),
            ClipboardTransformKind.ToMarkdownTable => (
                "You convert messy lists, CSV, TSV, or semi-structured pasted text into a clean GitHub-Flavored Markdown table. " +
                "Infer sensible column headers if missing. Return only the Markdown table.",
                "Convert this data into a clean Markdown table:"),
            ClipboardTransformKind.Summarize => (
                "You summarize text into crisp, high-signal Markdown bullet points. " +
                "Keep key numbers, decisions, and deadlines. Return only the bullet list.",
                "Summarize this text into concise bullet points:"),
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };

        return new AiPromptPair(system, $"{instruction}\n\n{clipboardText.Trim()}");
    }

    public static AiPromptPair BuildAskNotesPrompt(string question, IReadOnlyList<NoteMemoryMatch> matches)
    {
        const string systemPrompt =
            "You are Daybook, an editorial personal desk memory assistant. " +
            "Answer the user's question using ONLY the provided date-stamped excerpts from their local daily notes. " +
            "Cite exact note dates inline using bracketed tags like [2026-11-28]. " +
            "If the excerpts do not contain enough information, say so plainly without inventing facts.";

        var sb = new StringBuilder();
        sb.AppendLine("Relevant excerpts from local daily notes:");
        sb.AppendLine();

        if (matches.Count == 0)
        {
            sb.AppendLine("(No matching local note excerpts found.)");
        }
        else
        {
            foreach (var match in matches)
            {
                sb.AppendLine($"### {match.DateTag}");
                sb.AppendLine(match.Excerpt);
                sb.AppendLine();
            }
        }

        sb.AppendLine($"Question: {question.Trim()}");
        return new AiPromptPair(systemPrompt, sb.ToString().TrimEnd());
    }

    public static AiPromptPair BuildWeeklyDigestPrompt(IReadOnlyList<DatedNoteSnapshot> notes, DateOnly referenceDate)
    {
        const string systemPrompt =
            "You are Daybook, an editorial personal desk assistant. " +
            "Synthesize the user's last 7 days of daily notes into a concise Friday status report / weekly standup summary in plain Markdown. " +
            "Structure with three crisp sections: '## Completed', '## In Progress / Open', and '## Key Decisions & Highlights'. " +
            "Cite exact dates like [2026-11-28] for concrete milestones. Never invent facts not present in the notes.";

        DateOnly startDate = referenceDate.AddDays(-6);
        var sb = new StringBuilder();
        sb.AppendLine($"Daily notes from {startDate:yyyy-MM-dd} to {referenceDate:yyyy-MM-dd}:");
        sb.AppendLine();

        foreach (DatedNoteSnapshot note in notes)
        {
            sb.AppendLine($"### [{note.Date:yyyy-MM-dd}]");
            sb.AppendLine(note.Content.Trim());
            sb.AppendLine();
        }

        return new AiPromptPair(systemPrompt, sb.ToString().TrimEnd());
    }

    /// <summary>
    /// Builds the Gemini REST endpoint without embedding the API key in the query string
    /// (the key is passed via the x-goog-api-key HTTP header).
    /// </summary>
    public static string BuildGeminiEndpointUrl(string model)
    {
        string cleanModel = string.IsNullOrWhiteSpace(model) ? "gemini-2.5-flash" : model.Trim();
        return $"https://generativelanguage.googleapis.com/v1beta/models/{Uri.EscapeDataString(cleanModel)}:generateContent";
    }

    public static string BuildGeminiRequestJson(AiPromptPair prompt)
    {
        var payload = new
        {
            system_instruction = new
            {
                parts = new[] { new { text = prompt.SystemPrompt } }
            },
            contents = new[]
            {
                new
                {
                    role = "user",
                    parts = new[] { new { text = prompt.UserPrompt } }
                }
            },
            generationConfig = new
            {
                temperature = 0.2
            }
        };

        return JsonSerializer.Serialize(payload);
    }

    public static bool TryBuildOllamaChatEndpointUrl(string baseUrl, out string endpointUrl, out string? error)
    {
        endpointUrl = string.Empty;
        error = null;

        string trimmed = string.IsNullOrWhiteSpace(baseUrl)
            ? "http://localhost:11434"
            : baseUrl.Trim().TrimEnd('/');

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out Uri? uri) ||
            (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            error = "Ollama endpoint must be a valid http:// or https:// URL.";
            return false;
        }

        endpointUrl = $"{trimmed}/api/chat";
        return true;
    }

    /// <summary>
    /// Returns true if the URL uses plain HTTP to a non-loopback host (notes would traverse the network unencrypted).
    /// </summary>
    public static bool IsInsecureRemoteOllamaEndpoint(string? baseUrl)
    {
        if (string.IsNullOrWhiteSpace(baseUrl))
        {
            return false;
        }

        if (!Uri.TryCreate(baseUrl.Trim(), UriKind.Absolute, out Uri? uri))
        {
            return false;
        }

        return uri.Scheme == Uri.UriSchemeHttp && !uri.IsLoopback;
    }

    public static string BuildOllamaChatEndpointUrl(string baseUrl)
    {
        return TryBuildOllamaChatEndpointUrl(baseUrl, out string url, out _)
            ? url
            : "http://localhost:11434/api/chat";
    }

    public static bool TryBuildOllamaTagsEndpointUrl(string baseUrl, out string endpointUrl, out string? error)
    {
        endpointUrl = string.Empty;
        if (!TryBuildOllamaChatEndpointUrl(baseUrl, out string chatUrl, out error))
        {
            return false;
        }

        endpointUrl = chatUrl[..^"/api/chat".Length] + "/api/tags";
        return true;
    }

    public static IReadOnlyList<string> ParseOllamaInstalledModels(string json)
    {
        var models = new List<string>();
        try
        {
            JsonNode? root = JsonNode.Parse(json);
            if (root?["models"] is not JsonArray arr)
            {
                return models;
            }

            foreach (JsonNode? item in arr)
            {
                string? name = item?["name"]?.GetValue<string>();
                if (!string.IsNullOrWhiteSpace(name))
                {
                    models.Add(name.Trim());
                }
            }
        }
        catch
        {
            // Return empty list on malformed JSON.
        }

        return models;
    }

    public static string BuildOllamaRequestJson(string model, AiPromptPair prompt)
    {
        string cleanModel = string.IsNullOrWhiteSpace(model) ? "llama3.2" : model.Trim();
        var payload = new
        {
            model = cleanModel,
            stream = false,
            messages = new[]
            {
                new { role = "system", content = prompt.SystemPrompt },
                new { role = "user", content = prompt.UserPrompt }
            }
        };

        return JsonSerializer.Serialize(payload);
    }

    public static bool TryParseGeminiResponse(string json, out string text, out string? error)
    {
        text = string.Empty;
        error = null;

        try
        {
            JsonNode? root = JsonNode.Parse(json);
            if (root is null)
            {
                error = "Empty response from Gemini.";
                return false;
            }

            string? apiError = root["error"]?["message"]?.GetValue<string>();
            if (!string.IsNullOrWhiteSpace(apiError))
            {
                error = apiError;
                return false;
            }

            JsonArray? parts = root["candidates"]?[0]?["content"]?["parts"] as JsonArray;
            if (parts is null || parts.Count == 0)
            {
                error = "Gemini returned no content candidates.";
                return false;
            }

            var sb = new StringBuilder();
            foreach (JsonNode? part in parts)
            {
                string? piece = part?["text"]?.GetValue<string>();
                if (!string.IsNullOrEmpty(piece))
                {
                    sb.Append(piece);
                }
            }

            text = sb.ToString().Trim();
            if (string.IsNullOrEmpty(text))
            {
                error = "Gemini response text was empty.";
                return false;
            }

            return true;
        }
        catch (Exception ex)
        {
            error = $"Failed to parse Gemini response: {ex.Message}";
            return false;
        }
    }

    public static bool TryParseOllamaResponse(string json, out string text, out string? error)
    {
        text = string.Empty;
        error = null;

        try
        {
            JsonNode? root = JsonNode.Parse(json);
            if (root is null)
            {
                error = "Empty response from Ollama.";
                return false;
            }

            string? apiError = root["error"]?.GetValue<string>();
            if (!string.IsNullOrWhiteSpace(apiError))
            {
                error = apiError;
                return false;
            }

            string? content = root["message"]?["content"]?.GetValue<string>()
                              ?? root["response"]?.GetValue<string>();

            if (string.IsNullOrWhiteSpace(content))
            {
                error = "Ollama returned an empty message.";
                return false;
            }

            text = content.Trim();
            return true;
        }
        catch (Exception ex)
        {
            error = $"Failed to parse Ollama response: {ex.Message}";
            return false;
        }
    }
}
