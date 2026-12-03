namespace Daybook.Core.Models;

public enum AiProvider
{
    Gemini = 0,
    Ollama = 1
}

public sealed class AppSettings
{
    public string NotesDirectory { get; set; } = string.Empty;

    public string DailyNoteTemplate { get; set; } = string.Empty;

    public AiProvider AiProvider { get; set; } = AiProvider.Gemini;

    public string GeminiApiKey { get; set; } = string.Empty;

    public string GeminiModel { get; set; } = "gemini-2.5-flash";

    public string OllamaEndpoint { get; set; } = "http://localhost:11434";

    public string OllamaModel { get; set; } = "llama3.2";

    public bool StartWithWindows { get; set; }

    public string HotkeyQuickBar { get; set; } = "Alt+Space";

    public string HotkeyClipboard { get; set; } = "Ctrl+Shift+V";

    public string HotkeyAiClipboard { get; set; } = "Ctrl+Shift+E";

    public string HotkeyWindowPin { get; set; } = "Ctrl+Shift+T";

    public string HotkeyEyedropper { get; set; } = "Ctrl+Shift+C";

    public string HotkeyNoteSearch { get; set; } = "Ctrl+Shift+F";

    public List<string> RecentColors { get; set; } = new();

    public int WindowWidth { get; set; } = 920;

    public int WindowHeight { get; set; } = 640;

    public AppSettings Clone() => new()
    {
        NotesDirectory = NotesDirectory,
        DailyNoteTemplate = DailyNoteTemplate,
        AiProvider = AiProvider,
        GeminiApiKey = GeminiApiKey,
        GeminiModel = GeminiModel,
        OllamaEndpoint = OllamaEndpoint,
        OllamaModel = OllamaModel,
        StartWithWindows = StartWithWindows,
        HotkeyQuickBar = HotkeyQuickBar,
        HotkeyClipboard = HotkeyClipboard,
        HotkeyAiClipboard = HotkeyAiClipboard,
        HotkeyWindowPin = HotkeyWindowPin,
        HotkeyEyedropper = HotkeyEyedropper,
        HotkeyNoteSearch = HotkeyNoteSearch,
        RecentColors = new List<string>(RecentColors),
        WindowWidth = WindowWidth,
        WindowHeight = WindowHeight
    };
}
