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

    public string AppDataDirectory { get; }
    public string SettingsFilePath { get; }
    public string ClipboardFilePath { get; }
    public string LogsDirectory { get; }

    public SettingsManager(string? appDataDirectory = null)
    {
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

        Directory.CreateDirectory(AppDataDirectory);
        string json = JsonSerializer.Serialize(settings, JsonOptions);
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
