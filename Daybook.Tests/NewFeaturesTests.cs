using System.Net;
using System.Text;
using Daybook.Core.Models;
using Daybook.Core.Services;
using Xunit;

namespace Daybook.Tests;

public sealed class NewFeaturesTests : IDisposable
{
    private readonly string _tempDir;

    public NewFeaturesTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "daybook-v11-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    [Fact]
    public void DailyLedger_AppliesCustomTemplateAndPlaceholdersIdempotently()
    {
        const string template = "## Top 3 ({{date}})\n- [ ] \n\n## Log\n\n## End of Day\n";
        var ledger = new DailyLedgerService(_tempDir, template);
        DateOnly prev = new(2026, 12, 1);
        DateOnly today = new(2026, 12, 2);

        ledger.SaveNote(prev, "# 2026-12-01\n- [ ] Carry this task\n");

        DailyNote created = ledger.OpenOrCreateNote(today);
        Assert.True(created.WasNewlyCreated);
        Assert.Contains("## Carried Over", created.Content);
        Assert.Contains("- [ ] Carry this task", created.Content);
        Assert.Contains("## Top 3 (2026-12-02)", created.Content);
        Assert.Contains("## End of Day", created.Content);

        // Reopening with a different template must NOT alter the existing note
        ledger.DailyNoteTemplate = "## Completely Different";
        DailyNote reopened = ledger.OpenOrCreateNote(today);
        Assert.False(reopened.WasNewlyCreated);
        Assert.Equal(created.Content, reopened.Content);
    }

    [Fact]
    public void ToggleChecklistAtLineIndex_TogglesExactLineForPreviewClicks()
    {
        string md = "# 2026-12-02\n- [ ] First task\n- [x] Second task\n";

        string afterFirst = DailyLedgerService.ToggleChecklistAtLineIndex(md, 1);
        Assert.Contains("- [x] First task", afterFirst);
        Assert.Contains("- [x] Second task", afterFirst);

        string afterSecond = DailyLedgerService.ToggleChecklistAtLineIndex(afterFirst, 2);
        Assert.Contains("- [ ] Second task", afterSecond);
    }

    [Fact]
    public async Task WeeklyDigest_AggregatesLast7DaysAndFallsBackOfflineWhenNoApiKey()
    {
        var ledger = new DailyLedgerService(_tempDir);
        ledger.SaveNote(new DateOnly(2026, 11, 20), "# 2026-11-20\n- [ ] Too old outside 7 days\n");
        ledger.SaveNote(new DateOnly(2026, 11, 28), "# 2026-11-28\n- [ ] Ship v1.0 installer\n- [ ] Write release notes\n");
        ledger.SaveNote(new DateOnly(2026, 12, 1), "# 2026-12-01\n- [x] Ship v1.0 installer\n- Agreed on Editorial E-Ink palette.\n");

        var settings = new AppSettings { AiProvider = AiProvider.Gemini, GeminiApiKey = string.Empty };
        var client = new AiClient();

        AiResult res = await client.GenerateWeeklyDigestAsync(settings, _tempDir, new DateOnly(2026, 12, 2), days: 7);

        Assert.True(res.Success);
        Assert.True(res.IsOfflineFallback);
        Assert.Contains("WEEKLY DIGEST", res.Content);
        Assert.Contains("- [x] Ship v1.0 installer [2026-12-01]", res.Content);
        Assert.Contains("- [ ] Write release notes [2026-11-28]", res.Content);
        // Task completed on Dec 1 should NOT also appear under Still Open
        Assert.DoesNotContain("- [ ] Ship v1.0 installer", res.Content);
        Assert.DoesNotContain("Too old outside 7 days", res.Content);
    }

    [Fact]
    public void GlobalNoteSearch_ExtractsTagsIgnoringHeadingsAndHex_AndFindsExactLineNumbers()
    {
        var ledger = new DailyLedgerService(_tempDir);
        ledger.SaveNote(new DateOnly(2026, 11, 30), """
            # 2026-11-30
            ## Release Prep
            - Finalized vermilion color #B84A39 for #design and #release
            - [ ] Verify SHA256 checksum #release
            """);

        ledger.SaveNote(new DateOnly(2026, 12, 2), """
            # 2026-12-02
            - Met with backend team #work
            - Reviewed #release checklist line
            """);

        var search = new GlobalNoteSearchService();
        IReadOnlyList<TagSummary> tags = search.ListAllTags(_tempDir);

        Assert.Contains(tags, t => t.Tag == "#release" && t.Count == 2);
        Assert.Contains(tags, t => t.Tag == "#design" && t.Count == 1);
        Assert.Contains(tags, t => t.Tag == "#work" && t.Count == 1);
        Assert.DoesNotContain(tags, t => t.Tag.Equals("#b84a39", StringComparison.OrdinalIgnoreCase));

        IReadOnlyList<NoteSearchHit> tagHits = search.Search(_tempDir, query: null, tagFilter: "#release");
        Assert.Equal(3, tagHits.Count);
        Assert.Equal(new DateOnly(2026, 12, 2), tagHits[0].Date);
        Assert.Equal(3, tagHits[0].LineNumber);

        IReadOnlyList<NoteSearchHit> textHits = search.Search(_tempDir, query: "SHA256");
        Assert.Single(textHits);
        Assert.Equal(new DateOnly(2026, 11, 30), textHits[0].Date);
        Assert.Equal(4, textHits[0].LineNumber);
    }

    [Theory]
    [InlineData("12 km to mi", 7.456454, "mi")]
    [InlineData("72 f to c", 22.222222, "°C")]
    [InlineData("100 c to f", 212.0, "°F")]
    [InlineData("180 lbs to kg", 81.646627, "kg")]
    [InlineData("512 mb to gb", 0.5, "GB")]
    [InlineData("100 km/h to mph", 62.137119, "mph")]
    [InlineData("90 min to hr", 1.5, "hr")]
    public void UnitConverterEvaluator_ConvertsOfflineUnitsAccurately(string query, double expected, string expectedUnit)
    {
        Assert.True(UnitConverterEvaluator.TryEvaluate(query, out UnitEvalResult res));
        Assert.Equal(expectedUnit, res.TargetUnit);
        Assert.Equal(expected, res.TargetValue, precision: 4);

        QuickCommandResult cmd = QuickCommandParser.ParsePrimary(query);
        Assert.Equal(QuickCommandKind.UnitConversion, cmd.Kind);
    }

    [Fact]
    public void UnitConverterEvaluator_RejectsIncompatibleCategories()
    {
        Assert.False(UnitConverterEvaluator.TryEvaluate("12 km to kg", out _));
        Assert.False(UnitConverterEvaluator.TryEvaluate("512 mb to mi", out _));
    }

    [Fact]
    public void UtilityGeneratorEvaluator_GeneratesUuidSecurePasswordAndUnixTimestamps()
    {
        var refUtc = new DateTimeOffset(2026, 12, 2, 15, 30, 0, TimeSpan.Zero);

        QuickCommandResult uuid = QuickCommandParser.ParsePrimary("uuid", refUtc);
        Assert.Equal(QuickCommandKind.UtilityGenerator, uuid.Kind);
        Assert.True(Guid.TryParse(uuid.CopyValue, out _));
        Assert.False(uuid.ExcludeFromClipboardLedger);

        QuickCommandResult pass = QuickCommandParser.ParsePrimary("pass 24", refUtc);
        Assert.Equal(QuickCommandKind.UtilityGenerator, pass.Kind);
        Assert.NotNull(pass.CopyValue);
        Assert.Equal(24, pass.CopyValue!.Length);
        Assert.True(pass.ExcludeFromClipboardLedger);

        QuickCommandResult nowTs = QuickCommandParser.ParsePrimary("ts", refUtc);
        Assert.Equal(QuickCommandKind.UtilityGenerator, nowTs.Kind);
        Assert.Equal(refUtc.ToUnixTimeSeconds().ToString(), nowTs.CopyValue);

        QuickCommandResult decodedTs = QuickCommandParser.ParsePrimary("ts 1733200000", refUtc);
        Assert.Equal(QuickCommandKind.UtilityGenerator, decodedTs.Kind);
        Assert.Contains("2024-12-03", decodedTs.DisplayTitle);
        Assert.Contains("2024-12-03T04:26:40", decodedTs.CopyValue);
    }

    [Fact]
    public void ColorContrastEvaluator_ComputesRgbHslAndWcagContrastRatios()
    {
        Assert.True(ColorContrastEvaluator.TryEvaluate("#B84A39", out ColorContrastResult res));
        Assert.Equal("#B84A39", res.Hex);
        Assert.Equal((byte)184, res.R);
        Assert.Equal((byte)74, res.G);
        Assert.Equal((byte)57, res.B);
        Assert.InRange(res.Hue, 6, 10);
        Assert.True(res.ContrastOnWhite >= 4.5); // Passes WCAG AA on white
        Assert.Equal("AA", res.WcagOnWhite);

        Assert.True(ColorContrastEvaluator.TryEvaluate("#fff", out ColorContrastResult white));
        Assert.Equal("#FFFFFF", white.Hex);
        Assert.Equal(1.0, white.ContrastOnWhite, precision: 2);
        Assert.Equal("AAA", white.WcagOnInk);

        QuickCommandResult cmd = QuickCommandParser.ParsePrimary("#B84A39");
        Assert.Equal(QuickCommandKind.ColorInfo, cmd.Kind);
        Assert.Equal("#B84A39", cmd.ColorSwatchHex);
    }

    [Fact]
    public async Task SecurityHardening_GeminiSendsApiKeyInHeaderAndOllamaRejectsBadSchemes()
    {
        string? capturedHeaderKey = null;
        Uri? capturedUri = null;
        var handler = new CaptureHandler(req =>
        {
            capturedUri = req.RequestUri;
            if (req.Headers.TryGetValues("x-goog-api-key", out var vals))
            {
                capturedHeaderKey = vals.FirstOrDefault();
            }
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"candidates":[{"content":{"parts":[{"text":"OK"}]}}]}""", Encoding.UTF8, "application/json")
            };
        });

        using var http = new HttpClient(handler);
        var client = new AiClient(http);
        var settings = new AppSettings
        {
            AiProvider = AiProvider.Gemini,
            GeminiApiKey = "test-secret-key-123",
            GeminiModel = "gemini-2.5-flash"
        };

        AiResult res = await client.TidyAndExtractAsync(settings, "messy note");
        Assert.True(res.Success);
        Assert.Equal("test-secret-key-123", capturedHeaderKey);
        Assert.DoesNotContain("test-secret-key-123", capturedUri?.ToString() ?? string.Empty);

        Assert.False(AiPromptBuilder.TryBuildOllamaChatEndpointUrl("file:///etc/passwd", out _, out _));
        Assert.False(AiPromptBuilder.TryBuildOllamaChatEndpointUrl("javascript:alert(1)", out _, out _));
        Assert.True(AiPromptBuilder.TryBuildOllamaChatEndpointUrl("http://localhost:11434", out string validUrl, out _));
        Assert.Equal("http://localhost:11434/api/chat", validUrl);
    }

    private sealed class CaptureHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _fn;
        public CaptureHandler(Func<HttpRequestMessage, HttpResponseMessage> fn) => _fn = fn;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(_fn(request));
    }
}
