using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Daybook.Core.Models;
using Daybook.Core.Services;
using Xunit;

namespace Daybook.Tests;

public sealed class AiBuilderAndClientTests : IDisposable
{
    private readonly string _notesDir;

    public AiBuilderAndClientTests()
    {
        _notesDir = Path.Combine(Path.GetTempPath(), "daybook-ai-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_notesDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_notesDir))
        {
            Directory.Delete(_notesDir, recursive: true);
        }
    }

    [Fact]
    public void BuildGeminiRequestJson_FormatsSystemInstructionAndUserContents()
    {
        AiPromptPair prompt = AiPromptBuilder.BuildClipboardTransformPrompt(
            ClipboardTransformKind.FixLinebreaks,
            "This sentence was\nbroken across lines.");

        string json = AiPromptBuilder.BuildGeminiRequestJson(prompt);
        JsonNode? root = JsonNode.Parse(json);

        Assert.NotNull(root);
        Assert.Contains("broken line wraps", root!["system_instruction"]?["parts"]?[0]?["text"]?.GetValue<string>());
        Assert.Contains("This sentence was", root["contents"]?[0]?["parts"]?[0]?["text"]?.GetValue<string>());
    }

    [Fact]
    public void BuildOllamaRequestJson_FormatsModelStreamFalseAndMessages()
    {
        AiPromptPair prompt = AiPromptBuilder.BuildClipboardTransformPrompt(
            ClipboardTransformKind.ToMarkdownTable,
            "Name\tScore\nAlice\t98");

        string json = AiPromptBuilder.BuildOllamaRequestJson("qwen2.5", prompt);
        JsonNode? root = JsonNode.Parse(json);

        Assert.NotNull(root);
        Assert.Equal("qwen2.5", root!["model"]?.GetValue<string>());
        Assert.False(root["stream"]?.GetValue<bool>());
        Assert.Equal("system", root["messages"]?[0]?["role"]?.GetValue<string>());
        Assert.Equal("user", root["messages"]?[1]?["role"]?.GetValue<string>());
        Assert.Contains("Markdown table", root["messages"]?[1]?["content"]?.GetValue<string>());
    }

    [Theory]
    [InlineData(ClipboardTransformKind.FixLinebreaks, "linebreak")]
    [InlineData(ClipboardTransformKind.PolishTone, "Polish")]
    [InlineData(ClipboardTransformKind.ToMarkdownTable, "Markdown table")]
    [InlineData(ClipboardTransformKind.Summarize, "bullet")]
    public void BuildClipboardTransformPrompt_ContainsKindSpecificGuidance(ClipboardTransformKind kind, string expectedToken)
    {
        AiPromptPair prompt = AiPromptBuilder.BuildClipboardTransformPrompt(kind, "Sample text");
        Assert.Contains(expectedToken, prompt.UserPrompt, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void BuildAskNotesPrompt_InjectsDateTaggedExcerpts()
    {
        var matches = new List<NoteMemoryMatch>
        {
            new(new DateOnly(2026, 11, 28), "2026-11-28.md", 3.1, "- Finalized release checklist.", ["release"])
        };

        AiPromptPair prompt = AiPromptBuilder.BuildAskNotesPrompt("When was the release checklist finalized?", matches);

        Assert.Contains("[2026-11-28]", prompt.UserPrompt);
        Assert.Contains("Finalized release checklist", prompt.UserPrompt);
        Assert.Contains("Cite exact note dates", prompt.SystemPrompt);
    }

    [Fact]
    public void ResponseParsers_ExtractGeminiAndOllamaTextCleanly()
    {
        string geminiJson = """{"candidates":[{"content":{"parts":[{"text":"- [ ] Ship v1.0"}]}}]}""";
        Assert.True(AiPromptBuilder.TryParseGeminiResponse(geminiJson, out string geminiText, out string? gErr));
        Assert.Null(gErr);
        Assert.Equal("- [ ] Ship v1.0", geminiText);

        string ollamaJson = """{"message":{"role":"assistant","content":"Cleaned summary."}}""";
        Assert.True(AiPromptBuilder.TryParseOllamaResponse(ollamaJson, out string ollamaText, out string? oErr));
        Assert.Null(oErr);
        Assert.Equal("Cleaned summary.", ollamaText);
    }

    [Fact]
    public async Task AiClient_GracefullyFallsBackWhenGeminiApiKeyIsMissing()
    {
        var ledger = new DailyLedgerService(_notesDir);
        ledger.SaveNote(new DateOnly(2026, 11, 29), """
            # 2026-11-29
            - Agreed on Editorial E-Ink palette with vermilion accent #B84A39.
            """);

        var settings = new AppSettings
        {
            AiProvider = AiProvider.Gemini,
            GeminiApiKey = string.Empty
        };

        var client = new AiClient();

        // Clipboard transform returns clear non-throwing failure
        AiResult transformRes = await client.TransformClipboardAsync(settings, ClipboardTransformKind.Summarize, "Some text");
        Assert.False(transformRes.Success);
        Assert.Contains("API key", transformRes.ErrorMessage, StringComparison.OrdinalIgnoreCase);

        // Ask My Notes falls back cleanly to ranked local Markdown search matches
        AiResult askRes = await client.AskMyNotesAsync(settings, _notesDir, "vermilion accent", new DateOnly(2026, 12, 2));
        Assert.True(askRes.Success);
        Assert.True(askRes.IsOfflineFallback);
        Assert.Contains("[2026-11-29]", askRes.Content);
        Assert.Contains("#B84A39", askRes.Content);
    }

    [Fact]
    public async Task AiClient_ExecutesOllamaRequestThroughHttpClient()
    {
        var handler = new StubHttpMessageHandler(_ =>
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"message":{"role":"assistant","content":"Polished output."}}""", Encoding.UTF8, "application/json")
            });

        using var http = new HttpClient(handler);
        var client = new AiClient(http);
        var settings = new AppSettings
        {
            AiProvider = AiProvider.Ollama,
            OllamaEndpoint = "http://localhost:11434",
            OllamaModel = "llama3.2"
        };

        AiResult res = await client.TransformClipboardAsync(settings, ClipboardTransformKind.PolishTone, "raw draft");
        Assert.True(res.Success);
        Assert.Equal("Polished output.", res.Content);
        Assert.Equal("http://localhost:11434/api/chat", handler.LastRequestUri?.ToString());
    }

    private sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;
        public Uri? LastRequestUri { get; private set; }

        public StubHttpMessageHandler(Func<HttpRequestMessage, HttpResponseMessage> responder)
        {
            _responder = responder;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastRequestUri = request.RequestUri;
            return Task.FromResult(_responder(request));
        }
    }
}
