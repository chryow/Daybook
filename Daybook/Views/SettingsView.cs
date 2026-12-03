using System.Diagnostics;
using Daybook.Controls;
using Daybook.Core.Models;
using Daybook.Core.Services;
using Daybook.Native;
using Daybook.Theme;

namespace Daybook.Views;

internal sealed class SettingsView : UserControl
{
    private const string PresetDailyTemplate = "## Top 3\n- [ ] \n- [ ] \n- [ ] \n\n## Log\n\n## End of Day\n";

    private readonly Func<AppSettings> _getSettings;
    private readonly Action<AppSettings> _onSaveSettings;

    private readonly EInkButton _providerGeminiBtn;
    private readonly EInkButton _providerOllamaBtn;
    private readonly EInkInputFrame _geminiKeyInput;
    private readonly EInkButton _revealKeyBtn;
    private readonly EInkInputFrame _geminiModelInput;
    private readonly EInkInputFrame _ollamaEndpointInput;
    private readonly EInkInputFrame _ollamaModelInput;
    private readonly EInkInputFrame _notesFolderInput;
    private readonly EInkInputFrame _templateInput;

    private readonly EInkInputFrame _hkQuickBarInput;
    private readonly EInkInputFrame _hkClipboardInput;
    private readonly EInkInputFrame _hkAiClipboardInput;
    private readonly EInkInputFrame _hkWindowPinInput;
    private readonly EInkInputFrame _hkEyedropperInput;
    private readonly EInkInputFrame _hkNoteSearchInput;

    private readonly CheckBox _startupCheck;
    private readonly Label _statusLabel;

    private AiProvider _selectedProvider = AiProvider.Gemini;

    public SettingsView(Func<AppSettings> getSettings, Action<AppSettings> onSaveSettings)
    {
        _getSettings = getSettings;
        _onSaveSettings = onSaveSettings;

        Dock = DockStyle.Fill;
        BackColor = EditorialTheme.Paper;
        DoubleBuffered = true;
        AutoScroll = true;
        Padding = new Padding(18, 14, 18, 14);

        var content = new EInkPanel
        {
            Location = new Point(18, 14),
            Size = new Size(680, 700),
            BackColor = EditorialTheme.Paper
        };

        int y = 0;

        AddSectionHeader(content, "AI ASSISTANT CONFIGURATION", ref y);

        AddRowLabel(content, "PROVIDER", y);
        _providerGeminiBtn = new EInkButton("GEMINI API") { Location = new Point(170, y), Size = new Size(116, 26) };
        _providerOllamaBtn = new EInkButton("LOCAL OLLAMA") { Location = new Point(294, y), Size = new Size(124, 26) };
        _providerGeminiBtn.Click += (_, _) => SetProvider(AiProvider.Gemini);
        _providerOllamaBtn.Click += (_, _) => SetProvider(AiProvider.Ollama);
        content.Controls.Add(_providerGeminiBtn);
        content.Controls.Add(_providerOllamaBtn);
        y += 36;

        AddRowLabel(content, "GEMINI API KEY", y);
        _geminiKeyInput = new EInkInputFrame("Optional free-tier Gemini API key") { Location = new Point(170, y), Size = new Size(380, 28) };
        _geminiKeyInput.Input.UseSystemPasswordChar = true;
        _revealKeyBtn = new EInkButton("SHOW") { Location = new Point(558, y), Size = new Size(68, 28) };
        _revealKeyBtn.Click += (_, _) =>
        {
            _geminiKeyInput.Input.UseSystemPasswordChar = !_geminiKeyInput.Input.UseSystemPasswordChar;
            _revealKeyBtn.Text = _geminiKeyInput.Input.UseSystemPasswordChar ? "SHOW" : "HIDE";
            _revealKeyBtn.Invalidate();
        };
        content.Controls.Add(_geminiKeyInput);
        content.Controls.Add(_revealKeyBtn);
        y += 36;

        AddRowLabel(content, "GEMINI MODEL", y);
        _geminiModelInput = new EInkInputFrame("gemini-2.5-flash") { Location = new Point(170, y), Size = new Size(240, 28) };
        content.Controls.Add(_geminiModelInput);
        y += 36;

        AddRowLabel(content, "OLLAMA URL", y);
        _ollamaEndpointInput = new EInkInputFrame("http://localhost:11434") { Location = new Point(170, y), Size = new Size(240, 28) };
        content.Controls.Add(_ollamaEndpointInput);
        var ollamaModelLbl = new Label
        {
            Text = "MODEL",
            Location = new Point(420, y),
            Size = new Size(52, 28),
            Font = EditorialTheme.Mono(8f, FontStyle.Bold),
            ForeColor = EditorialTheme.Muted,
            TextAlign = ContentAlignment.MiddleLeft
        };
        _ollamaModelInput = new EInkInputFrame("llama3.2") { Location = new Point(474, y), Size = new Size(152, 28) };
        content.Controls.Add(ollamaModelLbl);
        content.Controls.Add(_ollamaModelInput);
        y += 44;

        AddSectionHeader(content, "NOTES STORAGE, TEMPLATE & WINDOWS STARTUP", ref y);

        AddRowLabel(content, "NOTES FOLDER", y);
        _notesFolderInput = new EInkInputFrame(@"%AppData%\Daybook\notes") { Location = new Point(170, y), Size = new Size(310, 28) };
        var browseBtn = new EInkButton("BROWSE") { Location = new Point(486, y), Size = new Size(68, 28) };
        var openBtn = new EInkButton("OPEN") { Location = new Point(560, y), Size = new Size(66, 28) };
        browseBtn.Click += (_, _) =>
        {
            using var dialog = new FolderBrowserDialog
            {
                SelectedPath = _notesFolderInput.Input.Text,
                Description = "Select Daybook Markdown Notes Folder"
            };
            if (dialog.ShowDialog(this) == DialogResult.OK)
            {
                _notesFolderInput.Input.Text = dialog.SelectedPath;
            }
        };
        openBtn.Click += (_, _) => OpenConfiguredNotesFolder();
        content.Controls.Add(_notesFolderInput);
        content.Controls.Add(browseBtn);
        content.Controls.Add(openBtn);
        y += 36;

        AddRowLabel(content, "DAILY TEMPLATE", y);
        _templateInput = new EInkInputFrame("Optional starter template for new days (supports {{date}} & {{day}}; blank = ## Notes)", multiline: true)
        {
            Location = new Point(170, y),
            Size = new Size(456, 86)
        };
        content.Controls.Add(_templateInput);
        y += 92;

        var presetBtn = new EInkButton("PRESET: TOP 3 / LOG / EOD") { Location = new Point(170, y), Size = new Size(196, 24) };
        var clearTplBtn = new EInkButton("USE DEFAULT") { Location = new Point(372, y), Size = new Size(102, 24) };
        presetBtn.Click += (_, _) => _templateInput.Input.Text = PresetDailyTemplate.Replace("\n", Environment.NewLine);
        clearTplBtn.Click += (_, _) => _templateInput.Input.Text = string.Empty;
        content.Controls.Add(presetBtn);
        content.Controls.Add(clearTplBtn);
        y += 32;

        _startupCheck = new CheckBox
        {
            Text = "Start Daybook with Windows (HKCU Run Registry)",
            Location = new Point(170, y),
            Size = new Size(420, 24),
            Font = EditorialTheme.Mono(8.6f, FontStyle.Regular),
            ForeColor = EditorialTheme.Ink,
            BackColor = EditorialTheme.Paper
        };
        content.Controls.Add(_startupCheck);
        y += 38;

        AddSectionHeader(content, "GLOBAL HOTKEYS", ref y);

        _hkQuickBarInput = AddHotkeyRow(content, "QUICK BAR", y, "Alt+Space", 170);
        _hkClipboardInput = AddHotkeyRow(content, "CLIPBOARD", y, "Ctrl+Shift+V", 470, labelX: 380);
        y += 34;
        _hkAiClipboardInput = AddHotkeyRow(content, "AI CLIPBOARD", y, "Ctrl+Shift+E", 170);
        _hkWindowPinInput = AddHotkeyRow(content, "PIN WINDOW", y, "Ctrl+Shift+T", 470, labelX: 380);
        y += 34;
        _hkEyedropperInput = AddHotkeyRow(content, "EYEDROPPER", y, "Ctrl+Shift+C", 170);
        _hkNoteSearchInput = AddHotkeyRow(content, "NOTE SEARCH", y, "Ctrl+Shift+F", 470, labelX: 380);
        y += 42;

        var saveBtn = new EInkButton("SAVE SETTINGS")
        {
            Location = new Point(170, y),
            Size = new Size(140, 32),
            IsPrimary = true
        };
        saveBtn.Click += (_, _) => SaveSettings();

        _statusLabel = new Label
        {
            Location = new Point(324, y),
            Size = new Size(340, 32),
            Font = EditorialTheme.Mono(8.5f, FontStyle.Bold),
            ForeColor = EditorialTheme.Accent,
            TextAlign = ContentAlignment.MiddleLeft
        };

        content.Controls.Add(saveBtn);
        content.Controls.Add(_statusLabel);
        content.Height = y + 52;

        Controls.Add(content);
        LoadFromSettings();
    }

    public void LoadFromSettings()
    {
        AppSettings s = _getSettings();
        SetProvider(s.AiProvider);
        _geminiKeyInput.Input.Text = s.GeminiApiKey;
        _geminiModelInput.Input.Text = s.GeminiModel;
        _ollamaEndpointInput.Input.Text = s.OllamaEndpoint;
        _ollamaModelInput.Input.Text = s.OllamaModel;
        _notesFolderInput.Input.Text = s.NotesDirectory;
        _templateInput.Input.Text = (s.DailyNoteTemplate ?? string.Empty).Replace("\r\n", "\n").Replace("\n", Environment.NewLine);
        _hkQuickBarInput.Input.Text = s.HotkeyQuickBar;
        _hkClipboardInput.Input.Text = s.HotkeyClipboard;
        _hkAiClipboardInput.Input.Text = s.HotkeyAiClipboard;
        _hkWindowPinInput.Input.Text = s.HotkeyWindowPin;
        _hkEyedropperInput.Input.Text = s.HotkeyEyedropper;
        _hkNoteSearchInput.Input.Text = string.IsNullOrWhiteSpace(s.HotkeyNoteSearch) ? "Ctrl+Shift+F" : s.HotkeyNoteSearch;
        _startupCheck.Checked = StartupManager.IsEnabled() || s.StartWithWindows;
        _statusLabel.Text = string.Empty;
    }

    private void SetProvider(AiProvider provider)
    {
        _selectedProvider = provider;
        _providerGeminiBtn.IsActive = provider == AiProvider.Gemini;
        _providerOllamaBtn.IsActive = provider == AiProvider.Ollama;
        _providerGeminiBtn.Invalidate();
        _providerOllamaBtn.Invalidate();
    }

    private void SaveSettings()
    {
        AppSettings updated = _getSettings().Clone();
        updated.AiProvider = _selectedProvider;
        updated.GeminiApiKey = _geminiKeyInput.Input.Text.Trim();
        updated.GeminiModel = string.IsNullOrWhiteSpace(_geminiModelInput.Input.Text)
            ? "gemini-2.5-flash"
            : _geminiModelInput.Input.Text.Trim();
        updated.OllamaEndpoint = string.IsNullOrWhiteSpace(_ollamaEndpointInput.Input.Text)
            ? "http://localhost:11434"
            : _ollamaEndpointInput.Input.Text.Trim();

        if (!AiPromptBuilder.TryBuildOllamaChatEndpointUrl(updated.OllamaEndpoint, out _, out string? ollamaError))
        {
            _statusLabel.Text = ollamaError ?? "Ollama URL must start with http:// or https://";
            return;
        }

        updated.OllamaModel = string.IsNullOrWhiteSpace(_ollamaModelInput.Input.Text)
            ? "llama3.2"
            : _ollamaModelInput.Input.Text.Trim();
        updated.NotesDirectory = _notesFolderInput.Input.Text.Trim();
        updated.DailyNoteTemplate = _templateInput.Input.Text.Replace("\r\n", "\n").TrimEnd('\n');
        updated.HotkeyQuickBar = _hkQuickBarInput.Input.Text.Trim();
        updated.HotkeyClipboard = _hkClipboardInput.Input.Text.Trim();
        updated.HotkeyAiClipboard = _hkAiClipboardInput.Input.Text.Trim();
        updated.HotkeyWindowPin = _hkWindowPinInput.Input.Text.Trim();
        updated.HotkeyEyedropper = _hkEyedropperInput.Input.Text.Trim();
        updated.HotkeyNoteSearch = _hkNoteSearchInput.Input.Text.Trim();
        updated.StartWithWindows = _startupCheck.Checked;

        _ = StartupManager.SetEnabled(updated.StartWithWindows);
        _onSaveSettings(updated);
        _statusLabel.Text = AiPromptBuilder.IsInsecureRemoteOllamaEndpoint(updated.OllamaEndpoint)
            ? "SAVED · WARNING: REMOTE OLLAMA USES PLAIN HTTP"
            : "SAVED · KEY ENCRYPTED (DPAPI) & PREFERENCES UPDATED";
    }

    private void OpenConfiguredNotesFolder()
    {
        try
        {
            if (!SafeFolderLauncher.TryBuildExplorerStartInfo(_notesFolderInput.Input.Text, out ProcessStartInfo? psi, out string? error, createIfMissing: true) || psi is null)
            {
                _statusLabel.Text = error ?? "Invalid notes directory path.";
                return;
            }

            Process.Start(psi);
        }
        catch
        {
            // Ignore shell errors cleanly.
        }
    }

    private static void AddSectionHeader(Control parent, string title, ref int y)
    {
        var lbl = new Label
        {
            Text = title,
            Location = new Point(0, y),
            Size = new Size(630, 22),
            Font = EditorialTheme.Serif(10f, FontStyle.Bold),
            ForeColor = EditorialTheme.Ink
        };
        var rule = new EInkRule { Location = new Point(0, y + 24), Size = new Size(626, 1) };
        parent.Controls.Add(lbl);
        parent.Controls.Add(rule);
        y += 34;
    }

    private static void AddRowLabel(Control parent, string text, int y, int x = 0, int width = 160)
    {
        parent.Controls.Add(new Label
        {
            Text = text,
            Location = new Point(x, y),
            Size = new Size(width, 28),
            Font = EditorialTheme.Mono(8f, FontStyle.Bold),
            ForeColor = EditorialTheme.Muted,
            TextAlign = ContentAlignment.MiddleLeft
        });
    }

    private static EInkInputFrame AddHotkeyRow(Control parent, string label, int y, string placeholder, int inputX, int labelX = 0)
    {
        AddRowLabel(parent, label, y, labelX, inputX - labelX - 8);
        var frame = new EInkInputFrame(placeholder)
        {
            Location = new Point(inputX, y),
            Size = new Size(156, 28)
        };
        parent.Controls.Add(frame);
        return frame;
    }
}
