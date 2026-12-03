using System.Text;
using Daybook.Core.Models;

namespace Daybook.Core.Services;

public sealed class AiClient
{
    private readonly HttpClient _httpClient;
    private readonly NoteMemoryRetriever _memoryRetriever;
    private readonly WeeklyDigestService _weeklyDigest;

    public AiClient(
        HttpClient? httpClient = null,
        NoteMemoryRetriever? memoryRetriever = null,
        WeeklyDigestService? weeklyDigest = null)
    {
        _httpClient = httpClient ?? new HttpClient { Timeout = TimeSpan.FromSeconds(45) };
        _memoryRetriever = memoryRetriever ?? new NoteMemoryRetriever();
        _weeklyDigest = weeklyDigest ?? new WeeklyDigestService();
    }

    public Task<AiResult> TidyAndExtractAsync(AppSettings settings, string rawText, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(rawText))
        {
            return Task.FromResult(new AiResult(false, string.Empty, "Note text is empty."));
        }

        AiPromptPair prompt = AiPromptBuilder.BuildTidyExtractPrompt(rawText);
        return ExecutePromptAsync(settings, prompt, ct);
    }

    public Task<AiResult> TransformClipboardAsync(
        AppSettings settings,
        ClipboardTransformKind kind,
        string clipboardText,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(clipboardText))
        {
            return Task.FromResult(new AiResult(false, string.Empty, "Clipboard text is empty."));
        }

        AiPromptPair prompt = AiPromptBuilder.BuildClipboardTransformPrompt(kind, clipboardText);
        return ExecutePromptAsync(settings, prompt, ct);
    }

    public async Task<AiResult> AskMyNotesAsync(
        AppSettings settings,
        string notesDirectory,
        string question,
        DateOnly? referenceDate = null,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(question))
        {
            return new AiResult(false, string.Empty, "Enter a question or keyword to search your notes.");
        }

        IReadOnlyList<NoteMemoryMatch> matches = _memoryRetriever.Search(notesDirectory, question, referenceDate, topK: 5);

        if (!IsConfigured(settings, out string missingReason))
        {
            string fallback = NoteMemoryRetriever.FormatOfflineFallback(question, matches, missingReason);
            return new AiResult(true, fallback, IsOfflineFallback: true, OfflineMatches: matches);
        }

        AiPromptPair prompt = AiPromptBuilder.BuildAskNotesPrompt(question, matches);
        AiResult remoteResult = await ExecutePromptAsync(settings, prompt, ct).ConfigureAwait(false);
        if (remoteResult.Success)
        {
            return remoteResult with { OfflineMatches = matches };
        }

        // Clean offline fallback instead of failing when network / endpoint is unreachable.
        string offlineText = NoteMemoryRetriever.FormatOfflineFallback(
            question,
            matches,
            $"AI unreachable ({remoteResult.ErrorMessage}); showing local ranked matches.");
        return new AiResult(true, offlineText, ErrorMessage: remoteResult.ErrorMessage, IsOfflineFallback: true, OfflineMatches: matches);
    }

    public async Task<AiResult> GenerateWeeklyDigestAsync(
        AppSettings settings,
        string notesDirectory,
        DateOnly? referenceDate = null,
        int days = 7,
        CancellationToken ct = default)
    {
        DateOnly refDate = referenceDate ?? DateOnly.FromDateTime(DateTime.Now);
        IReadOnlyList<DatedNoteSnapshot> notes = _weeklyDigest.CollectRecentNotes(notesDirectory, refDate, days);

        if (notes.Count == 0)
        {
            string emptyDigest = WeeklyDigestService.BuildOfflineDigest(notes, refDate, days);
            return new AiResult(true, emptyDigest, IsOfflineFallback: true);
        }

        if (!IsConfigured(settings, out string missingReason))
        {
            string offline = WeeklyDigestService.BuildOfflineDigest(notes, refDate, days, missingReason);
            return new AiResult(true, offline, IsOfflineFallback: true);
        }

        AiPromptPair prompt = AiPromptBuilder.BuildWeeklyDigestPrompt(notes, refDate);
        AiResult remote = await ExecutePromptAsync(settings, prompt, ct).ConfigureAwait(false);
        if (remote.Success)
        {
            return remote;
        }

        string fallback = WeeklyDigestService.BuildOfflineDigest(
            notes,
            refDate,
            days,
            $"AI unreachable ({remote.ErrorMessage}); showing offline task & notes rollup.");
        return new AiResult(true, fallback, ErrorMessage: remote.ErrorMessage, IsOfflineFallback: true);
    }

    public async Task<AiResult> TestConnectionAsync(AppSettings settings, CancellationToken ct = default)
    {
        if (!IsConfigured(settings, out string reason))
        {
            return new AiResult(false, string.Empty, reason);
        }

        var sw = System.Diagnostics.Stopwatch.StartNew();

        if (settings.AiProvider == AiProvider.Gemini)
        {
            var ping = new AiPromptPair(
                "Reply with OK only.",
                "Ping");
            AiResult res = await ExecutePromptAsync(settings, ping, ct).ConfigureAwait(false);
            sw.Stop();
            if (!res.Success)
            {
                return res;
            }

            string model = string.IsNullOrWhiteSpace(settings.GeminiModel) ? "gemini-2.5-flash" : settings.GeminiModel.Trim();
            return new AiResult(true, $"CONNECTED · GEMINI ({model}) · {sw.ElapsedMilliseconds} ms");
        }

        if (!AiPromptBuilder.TryBuildOllamaTagsEndpointUrl(settings.OllamaEndpoint, out string tagsUrl, out string? urlErr))
        {
            return new AiResult(false, string.Empty, urlErr);
        }

        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, tagsUrl);
            using HttpResponseMessage resp = await _httpClient.SendAsync(req, ct).ConfigureAwait(false);
            string json = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            sw.Stop();

            if (!resp.IsSuccessStatusCode)
            {
                return new AiResult(false, string.Empty, $"Ollama HTTP {(int)resp.StatusCode} ({sw.ElapsedMilliseconds} ms)");
            }

            string targetModel = string.IsNullOrWhiteSpace(settings.OllamaModel) ? "llama3.2" : settings.OllamaModel.Trim();
            IReadOnlyList<string> installed = AiPromptBuilder.ParseOllamaInstalledModels(json);
            bool found = installed.Any(m =>
                m.Equals(targetModel, StringComparison.OrdinalIgnoreCase) ||
                m.StartsWith(targetModel + ":", StringComparison.OrdinalIgnoreCase));

            if (!found && installed.Count > 0)
            {
                return new AiResult(
                    false,
                    string.Empty,
                    $"Ollama reachable ({sw.ElapsedMilliseconds} ms), but '{targetModel}' not pulled. Run: ollama pull {targetModel}");
            }

            return new AiResult(true, $"CONNECTED · OLLAMA ({targetModel}) · {sw.ElapsedMilliseconds} ms");
        }
        catch (TaskCanceledException)
        {
            return new AiResult(false, string.Empty, "Ollama connection timed out.");
        }
        catch (HttpRequestException ex)
        {
            return new AiResult(false, string.Empty, $"Cannot reach Ollama: {ex.Message}");
        }
    }

    public static bool IsConfigured(AppSettings settings, out string reason)
    {
        if (settings.AiProvider == AiProvider.Gemini)
        {
            if (string.IsNullOrWhiteSpace(settings.GeminiApiKey))
            {
                reason = "No Gemini API key configured in Settings — showing offline rollup.";
                return false;
            }

            reason = string.Empty;
            return true;
        }

        if (!AiPromptBuilder.TryBuildOllamaChatEndpointUrl(settings.OllamaEndpoint, out _, out string? urlError))
        {
            reason = urlError ?? "Invalid Ollama endpoint configured in Settings — showing offline rollup.";
            return false;
        }

        reason = string.Empty;
        return true;
    }

    public async Task<AiResult> ExecutePromptAsync(AppSettings settings, AiPromptPair prompt, CancellationToken ct = default)
    {
        if (!IsConfigured(settings, out string reason))
        {
            return new AiResult(false, string.Empty, reason);
        }

        try
        {
            if (settings.AiProvider == AiProvider.Gemini)
            {
                string url = AiPromptBuilder.BuildGeminiEndpointUrl(settings.GeminiModel);
                string body = AiPromptBuilder.BuildGeminiRequestJson(prompt);
                using var request = new HttpRequestMessage(HttpMethod.Post, url)
                {
                    Content = new StringContent(body, Encoding.UTF8, "application/json")
                };
                // Pass API key in header rather than URL query string to prevent accidental URI logging.
                request.Headers.Add("x-goog-api-key", settings.GeminiApiKey.Trim());

                using HttpResponseMessage response = await _httpClient.SendAsync(request, ct).ConfigureAwait(false);
                string json = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                {
                    AiPromptBuilder.TryParseGeminiResponse(json, out _, out string? parsedErr);
                    return new AiResult(false, string.Empty, parsedErr ?? $"Gemini HTTP {(int)response.StatusCode}");
                }

                return AiPromptBuilder.TryParseGeminiResponse(json, out string text, out string? err)
                    ? new AiResult(true, text)
                    : new AiResult(false, string.Empty, err);
            }
            else
            {
                if (!AiPromptBuilder.TryBuildOllamaChatEndpointUrl(settings.OllamaEndpoint, out string url, out string? urlErr))
                {
                    return new AiResult(false, string.Empty, urlErr);
                }

                string body = AiPromptBuilder.BuildOllamaRequestJson(settings.OllamaModel, prompt);
                using var request = new HttpRequestMessage(HttpMethod.Post, url)
                {
                    Content = new StringContent(body, Encoding.UTF8, "application/json")
                };

                using HttpResponseMessage response = await _httpClient.SendAsync(request, ct).ConfigureAwait(false);
                string json = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                {
                    AiPromptBuilder.TryParseOllamaResponse(json, out _, out string? parsedErr);
                    return new AiResult(false, string.Empty, parsedErr ?? $"Ollama HTTP {(int)response.StatusCode}");
                }

                return AiPromptBuilder.TryParseOllamaResponse(json, out string text, out string? err)
                    ? new AiResult(true, text)
                    : new AiResult(false, string.Empty, err);
            }
        }
        catch (TaskCanceledException)
        {
            return new AiResult(false, string.Empty, "AI request timed out or was cancelled.");
        }
        catch (HttpRequestException ex)
        {
            return new AiResult(false, string.Empty, $"Network error: {ex.Message}");
        }
        catch (Exception ex)
        {
            return new AiResult(false, string.Empty, $"Unexpected AI error: {ex.Message}");
        }
    }
}
