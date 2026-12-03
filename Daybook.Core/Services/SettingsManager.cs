using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Daybook.Core.Models;

namespace Daybook.Core.Services;

public sealed class SettingsManager
{
    public const int MaxRecentColors = 8;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly ISecretProtector _secretProtector;

    public string AppDataDirectory { get; }
    public string SettingsFilePath { get; }
    public string ClipboardFilePath { get; }
    public string LogsDirectory { get; }

    public SettingsManager(string? appDataDirectory = null, ISecretProtector? secretProtector = null)
    {
        _secretProtector = secretProtector ?? PassThroughSecretProtector.Instance;

        AppDataDirectory = string.IsNullOrWhiteSpace(appDataDirectory)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Daybook")
            : appDataDirectory;

        SettingsFilePath = Path.Combine(AppDataDirectory, "settings.json");
        ClipboardFilePath = Path.Combine(AppDataDirectory, "clipboard.json");
        LogsDirectory = Path.Combine(AppDataDirectory, "logs");
    }

    public string GetDefaultNotesDirectory() => Path.Combine(AppDataDirectory, "notes");

    public string ResolveNotesDirectory(AppSettings settings)
    {
        string dir = string.IsNullOrWhiteSpace(settings.NotesDirectory)
            ? GetDefaultNotesDirectory()
            : settings.NotesDirectory.Trim();
        return dir;
    }

    public AppSettings Load()
    {
        try
        {
            if (!File.Exists(SettingsFilePath))
            {
                var defaults = CreateDefaults();
                Save(defaults);
                return defaults;
            }

            string json = File.ReadAllText(SettingsFilePath, Encoding.UTF8);
            var loaded = JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? CreateDefaults();
            Normalize(loaded);

            bool shouldMigratePlaintextSecret = false;
            if (!string.IsNullOrWhiteSpace(loaded.GeminiApiKey))
            {
                bool wasProtected = _secretProtector.IsProtected(loaded.GeminiApiKey);
                loaded.GeminiApiKey = _secretProtector.Unprotect(loaded.GeminiApiKey);

                // Transparently upgrade legacy plaintext API keys on disk to protected ciphertext.
                if (!wasProtected && !string.IsNullOrWhiteSpace(loaded.GeminiApiKey) &&
                    _secretProtector is not PassThroughSecretProtector)
                {
                    shouldMigratePlaintextSecret = true;
                }
            }

            if (shouldMigratePlaintextSecret)
            {
                Save(loaded);
            }

            return loaded;
        }
        catch
        {
            return CreateDefaults();
        }
    }

    public void Save(AppSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        Normalize(settings);

        // Encrypt sensitive fields on a clone so the caller's in-memory AppSettings retains plaintext for live use.
        AppSettings toPersist = settings.Clone();
        if (!string.IsNullOrWhiteSpace(toPersist.GeminiApiKey) &&
            !_secretProtector.IsProtected(toPersist.GeminiApiKey))
        {
            toPersist.GeminiApiKey = _secretProtector.Protect(toPersist.GeminiApiKey);
        }

        Directory.CreateDirectory(AppDataDirectory);
        string json = JsonSerializer.Serialize(toPersist, JsonOptions);
        string tempPath = SettingsFilePath + ".tmp";
        File.WriteAllText(tempPath, json, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        File.Move(tempPath, SettingsFilePath, overwrite: true);
    }

    public static void AddRecentColor(AppSettings settings, string hexColor)
    {
        ArgumentNullException.ThrowIfNull(settings);
        if (string.IsNullOrWhiteSpace(hexColor))
        {
            return;
        }

        string normalized = hexColor.Trim().ToUpperInvariant();
        if (!normalized.StartsWith('#'))
        {
            normalized = "#" + normalized;
        }

        if (normalized.Length != 7)
        {
            return;
        }

        settings.RecentColors ??= new List<string>();
        settings.RecentColors.RemoveAll(c => string.Equals(c, normalized, StringComparison.OrdinalIgnoreCase));
        settings.RecentColors.Insert(0, normalized);
        if (settings.RecentColors.Count > MaxRecentColors)
        {
            settings.RecentColors.RemoveRange(MaxRecentColors, settings.RecentColors.Count - MaxRecentColors);
        }
    }

    private AppSettings CreateDefaults()
    {
        return new AppSettings
        {
            NotesDirectory = GetDefaultNotesDirectory()
        };
    }

    private void Normalize(AppSettings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.NotesDirectory))
        {
            settings.NotesDirectory = GetDefaultNotesDirectory();
        }

        if (string.IsNullOrWhiteSpace(settings.GeminiModel))
        {
            settings.GeminiModel = "gemini-2.5-flash";
        }

        if (string.IsNullOrWhiteSpace(settings.OllamaEndpoint))
        {
            settings.OllamaEndpoint = "http://localhost:11434";
        }

        if (string.IsNullOrWhiteSpace(settings.OllamaModel))
        {
            settings.OllamaModel = "llama3.2";
        }

        settings.RecentColors ??= new List<string>();
        if (settings.RecentColors.Count > MaxRecentColors)
        {
            settings.RecentColors = settings.RecentColors.Take(MaxRecentColors).ToList();
        }

        if (settings.WindowWidth < 720) settings.WindowWidth = 920;
        if (settings.WindowHeight < 480) settings.WindowHeight = 640;
    }
}
