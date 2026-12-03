using System.Diagnostics;
using System.Net;
using System.Text;
using Daybook.Core.Models;
using Daybook.Core.Services;
using Xunit;

namespace Daybook.Tests;

public sealed class SecurityHardeningTests : IDisposable
{
    private readonly string _tempDir;

    public SecurityHardeningTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "daybook-sec-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDir))
        {
            Directory.Delete(_tempDir, recursive: true);
        }
    }

    // === FIX 1: Clipboard Ledger Pause Toggle ===
    [Fact]
    public void ClipboardLedger_WhenPaused_DoesNotRecordEntries_AndResumesCleanly()
    {
        var ledger = new ClipboardLedger(50);
        ledger.Record("before pause", DateTimeOffset.UtcNow);
        Assert.Single(ledger.Entries);

        Assert.True(ledger.TogglePaused());
        Assert.True(ledger.IsPaused);

        ClipboardEntry? skipped = ledger.Record("secret-password-while-paused", DateTimeOffset.UtcNow.AddSeconds(1));
        Assert.Null(skipped);
        Assert.Single(ledger.Entries);
        Assert.DoesNotContain(ledger.Entries, e => e.Text.Contains("secret-password"));

        Assert.False(ledger.TogglePaused());
        Assert.False(ledger.IsPaused);

        ClipboardEntry? resumed = ledger.Record("after resume", DateTimeOffset.UtcNow.AddSeconds(2));
        Assert.NotNull(resumed);
        Assert.Equal(2, ledger.Entries.Count);
        Assert.Equal("after resume", ledger.Entries[0].Text);
    }

    // === FIX 2: ISecretProtector Encrypted Settings Storage + Legacy Plaintext Migration + x-goog-api-key Header ===
    [Fact]
    public void SettingsManager_EncryptsApiKeyAtRest_PreservesInMemoryPlaintext_AndMigratesLegacyKeys()
    {
        var protector = new ReversibleTestSecretProtector();
        var manager = new SettingsManager(_tempDir, protector);

        var settings = new AppSettings
        {
            GeminiApiKey = "AIzaSySuperSecretKey999",
            NotesDirectory = Path.Combine(_tempDir, "notes")
        };

        manager.Save(settings);

        // Caller's in-memory object remains usable plaintext
        Assert.Equal("AIzaSySuperSecretKey999", settings.GeminiApiKey);

        // Disk file MUST NOT contain plaintext API key
        string rawJsonOnDisk = File.ReadAllText(manager.SettingsFilePath, Encoding.UTF8);
        Assert.DoesNotContain("AIzaSySuperSecretKey999", rawJsonOnDisk);
        Assert.Contains("enc:v1:", rawJsonOnDisk);

        // Loading transparently decrypts back to plaintext
        AppSettings reloaded = manager.Load();
        Assert.Equal("AIzaSySuperSecretKey999", reloaded.GeminiApiKey);

        // Simulate legacy plaintext settings.json -> Load() migrates disk file to encrypted automatically
        string legacyJson = """{"geminiApiKey":"LegacyPlaintextKey777"}""";
        File.WriteAllText(manager.SettingsFilePath, legacyJson, Encoding.UTF8);

        AppSettings migrated = manager.Load();
        Assert.Equal("LegacyPlaintextKey777", migrated.GeminiApiKey);

        string migratedDiskJson = File.ReadAllText(manager.SettingsFilePath, Encoding.UTF8);
        Assert.DoesNotContain("LegacyPlaintextKey777", migratedDiskJson);
        Assert.Contains("enc:v1:", migratedDiskJson);
    }

    [Fact]
    public async Task AiClient_SendsGeminiApiKeyInHeaderNotQueryString()
    {
        string? headerKey = null;
        string? requestUrl = null;
        var handler = new StubHandler(req =>
        {
            requestUrl = req.RequestUri?.ToString();
            if (req.Headers.TryGetValues("x-goog-api-key", out IEnumerable<string>? values))
            {
                headerKey = values.FirstOrDefault();
            }

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"candidates":[{"content":{"parts":[{"text":"Done"}]}}]}""", Encoding.UTF8, "application/json")
            };
        });

        using var http = new HttpClient(handler);
        var client = new AiClient(http);
        var settings = new AppSettings
        {
            AiProvider = AiProvider.Gemini,
            GeminiApiKey = "header-only-secret-key",
            GeminiModel = "gemini-2.5-flash"
        };

        AiResult result = await client.TransformClipboardAsync(settings, ClipboardTransformKind.Summarize, "Some text");
        Assert.True(result.Success);
        Assert.Equal("header-only-secret-key", headerKey);
        Assert.NotNull(requestUrl);
        Assert.DoesNotContain("key=", requestUrl, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("header-only-secret-key", requestUrl, StringComparison.Ordinal);
    }

    // === FIX 3: Safe explorer.exe ArgumentList Folder Launch ===
    [Fact]
    public void SafeFolderLauncher_BuildsExplorerWithArgumentList_AndRejectsUnsafeTargets()
    {
        string validDir = Path.Combine(_tempDir, "notes");
        Directory.CreateDirectory(validDir);

        Assert.True(SafeFolderLauncher.TryBuildExplorerStartInfo(validDir, out ProcessStartInfo? psi, out string? err));
        Assert.Null(err);
        Assert.NotNull(psi);
        Assert.Equal("explorer.exe", psi!.FileName);
        Assert.False(psi.UseShellExecute);
        Assert.Single(psi.ArgumentList);
        Assert.Equal(Path.GetFullPath(validDir), psi.ArgumentList[0]);

        // Reject existing executable/file paths
        string fakeExe = Path.Combine(_tempDir, "malicious.exe");
        File.WriteAllText(fakeExe, "stub");
        Assert.False(SafeFolderLauncher.TryBuildExplorerStartInfo(fakeExe, out _, out string? fileErr));
        Assert.Contains("file", fileErr, StringComparison.OrdinalIgnoreCase);

        // Reject URLs and non-filesystem schemes
        Assert.False(SafeFolderLauncher.TryBuildExplorerStartInfo("https://example.com", out _, out _));
        Assert.False(SafeFolderLauncher.TryBuildExplorerStartInfo("ms-settings:windowsupdate", out _, out _));

        // Reject empty / quotes / missing directory when createIfMissing=false
        Assert.False(SafeFolderLauncher.TryBuildExplorerStartInfo("", out _, out _));
        Assert.False(SafeFolderLauncher.TryBuildExplorerStartInfo(validDir + "\" /c calc", out _, out _));
        Assert.False(SafeFolderLauncher.TryBuildExplorerStartInfo(Path.Combine(_tempDir, "missing"), out _, out _, createIfMissing: false));
    }

    // === FIX 4: Ollama http/https URL Validation + Remote Plain HTTP Detection ===
    [Theory]
    [InlineData("http://localhost:11434", true, "http://localhost:11434/api/chat", false)]
    [InlineData("http://127.0.0.1:11434/", true, "http://127.0.0.1:11434/api/chat", false)]
    [InlineData("https://ollama.example.com", true, "https://ollama.example.com/api/chat", false)]
    [InlineData("http://192.168.1.50:11434", true, "http://192.168.1.50:11434/api/chat", true)]
    [InlineData("file:///etc/passwd", false, "", false)]
    [InlineData("ftp://example.com:21", false, "", false)]
    [InlineData("javascript:alert(1)", false, "", false)]
    [InlineData("not-a-valid-url", false, "", false)]
    public void OllamaUrlValidation_EnforcesHttpHttpsAndFlagsInsecureRemoteHttp(
        string input,
        bool expectedValid,
        string expectedUrl,
        bool expectedInsecureRemote)
    {
        bool ok = AiPromptBuilder.TryBuildOllamaChatEndpointUrl(input, out string endpointUrl, out string? error);
        Assert.Equal(expectedValid, ok);
        if (expectedValid)
        {
            Assert.Null(error);
            Assert.Equal(expectedUrl, endpointUrl);
        }
        else
        {
            Assert.NotNull(error);
        }

        Assert.Equal(expectedInsecureRemote, AiPromptBuilder.IsInsecureRemoteOllamaEndpoint(input));
    }

    [Fact]
    public async Task AiClient_TestConnectionAsync_VerifiesGeminiAndOllamaInstalledModels()
    {
        // Gemini success via x-goog-api-key header
        var geminiHandler = new StubHandler(req =>
        {
            Assert.True(req.Headers.Contains("x-goog-api-key"));
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"candidates":[{"content":{"parts":[{"text":"OK"}]}}]}""", Encoding.UTF8, "application/json")
            };
        });
        using var geminiHttp = new HttpClient(geminiHandler);
        var geminiClient = new AiClient(geminiHttp);
        AiResult gRes = await geminiClient.TestConnectionAsync(new AppSettings
        {
            AiProvider = AiProvider.Gemini,
            GeminiApiKey = "valid-key",
            GeminiModel = "gemini-2.5-flash"
        });
        Assert.True(gRes.Success);
        Assert.Contains("CONNECTED · GEMINI (gemini-2.5-flash)", gRes.Content);

        // Ollama reachable with installed model
        var ollamaHandler = new StubHandler(req =>
        {
            Assert.Equal("http://localhost:11434/api/tags", req.RequestUri?.ToString());
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"models":[{"name":"llama3.2:latest"},{"name":"qwen2.5:7b"}]}""", Encoding.UTF8, "application/json")
            };
        });
        using var ollamaHttp = new HttpClient(ollamaHandler);
        var ollamaClient = new AiClient(ollamaHttp);

        AiResult okRes = await ollamaClient.TestConnectionAsync(new AppSettings
        {
            AiProvider = AiProvider.Ollama,
            OllamaEndpoint = "http://localhost:11434",
            OllamaModel = "llama3.2"
        });
        Assert.True(okRes.Success);
        Assert.Contains("CONNECTED · OLLAMA (llama3.2)", okRes.Content);

        // Ollama reachable, but requested model not pulled
        AiResult missingRes = await ollamaClient.TestConnectionAsync(new AppSettings
        {
            AiProvider = AiProvider.Ollama,
            OllamaEndpoint = "http://localhost:11434",
            OllamaModel = "mistral"
        });
        Assert.False(missingRes.Success);
        Assert.Contains("ollama pull mistral", missingRes.ErrorMessage);
    }

    private sealed class ReversibleTestSecretProtector : ISecretProtector
    {
        private const string Prefix = "enc:v1:";

        public bool IsProtected(string? value) =>
            !string.IsNullOrEmpty(value) && value.StartsWith(Prefix, StringComparison.Ordinal);

        public string Protect(string plaintext)
        {
            if (string.IsNullOrEmpty(plaintext) || IsProtected(plaintext)) return plaintext;
            byte[] bytes = Encoding.UTF8.GetBytes(plaintext);
            for (int i = 0; i < bytes.Length; i++) bytes[i] ^= 0x5A;
            return Prefix + Convert.ToBase64String(bytes);
        }

        public string Unprotect(string storedValue)
        {
            if (string.IsNullOrEmpty(storedValue) || !IsProtected(storedValue)) return storedValue;
            byte[] bytes = Convert.FromBase64String(storedValue[Prefix.Length..]);
            for (int i = 0; i < bytes.Length; i++) bytes[i] ^= 0x5A;
            return Encoding.UTF8.GetString(bytes);
        }
    }

    private sealed class StubHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, HttpResponseMessage> _fn;
        public StubHandler(Func<HttpRequestMessage, HttpResponseMessage> fn) => _fn = fn;
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(_fn(request));
    }
}
