using System.Text;
using Daybook.Core.Models;

namespace Daybook.Core.Services;

public sealed class AiClient
{
    private readonly HttpClient _httpClient;
    private readonly NoteMemoryRetriever _memoryRetriever;

    public AiClient(HttpClient? httpClient = null, NoteMemoryRetriever? memoryRetriever = null)
    {
        _httpClient = httpClient ?? new HttpClient { Timeout = TimeSpan.FromSeconds(45) };
        _memoryRetriever = memoryRetriever ?? new NoteMemoryRetriever();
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

    public static bool IsConfigured(AppSettings settings, out string reason)
    {
        if (settings.AiProvider == AiProvider.Gemini)
        {
            if (string.IsNullOrWhiteSpace(settings.GeminiApiKey))
            {
                reason = "No Gemini API key configured in Settings — showing ranked local matches.";
                return false;
            }

            reason = string.Empty;
            return true;
        }

        if (string.IsNullOrWhiteSpace(settings.OllamaEndpoint))
        {
            reason = "No Ollama endpoint configured in Settings — showing ranked local matches.";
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
                string url = AiPromptBuilder.BuildGeminiEndpointUrl(settings.GeminiModel, settings.GeminiApiKey);
                string body = AiPromptBuilder.BuildGeminiRequestJson(prompt);
                using var request = new HttpRequestMessage(HttpMethod.Post, url)
                {
                    Content = new StringContent(body, Encoding.UTF8, "application/json")
                };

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
                string url = AiPromptBuilder.BuildOllamaChatEndpointUrl(settings.OllamaEndpoint);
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
