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
    private readonly AiClient _aiClient;
    private readonly Func<IReadOnlyDictionary<string, bool>> _getHotkeyStatuses;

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

    private readonly Dictionary<string, Label> _hotkeyStatusLabels = new(StringComparer.OrdinalIgnoreCase);

    private readonly CheckBox _startupCheck;
    private readonly EInkButton _testAiBtn;
    private readonly Label _statusLabel;

    private AiProvider _selectedProvider = AiProvider.Gemini;

    public SettingsView(
        Func<AppSettings> getSettings,
        Action<AppSettings> onSaveSettings,
        AiClient aiClient,
        Func<IReadOnlyDictionary<string, bool>> getHotkeyStatuses)
    {
        _getSettings = getSettings;
        _onSaveSettings = onSaveSettings;
        _aiClient = aiClient;
        _getHotkeyStatuses = getHotkeyStatuses;

        AutoScaleDimensions = new SizeF(96F, 96F);
        AutoScaleMode = AutoScaleMode.Dpi;
        Dock = DockStyle.Fill;
        BackColor = EditorialTheme.Paper;
        DoubleBuffered = true;
        AutoScroll = true;
        Padding = new Padding(18, 14, 18, 14);

        var content = new EInkPanel
        {
            Location = new Point(18, 14),
            Size = new Size(720, 740),
            BackColor = EditorialTheme.Paper
        };

        int y = 0;

        AddSectionHeader(content, "AI ASSISTANT CONFIGURATION", ref y);

        AddRowLabel(content, "PROVIDER", y);
        _providerGeminiBtn = new EInkButton("GEMINI API") { Location = new Point(166, y), Size = new Size(116, 26) };
        _providerOllamaBtn = new EInkButton("LOCAL OLLAMA") { Location = new Point(290, y), Size = new Size(124, 26) };
        _providerGeminiBtn.Click += (_, _) => SetProvider(AiProvider.Gemini);
        _providerOllamaBtn.Click += (_, _) => SetProvider(AiProvider.Ollama);
        content.Controls.Add(_providerGeminiBtn);
        content.Controls.Add(_providerOllamaBtn);
        y += 36;

        AddRowLabel(content, "GEMINI API KEY", y);
        _geminiKeyInput = new EInkInputFrame("Optional free-tier Gemini API key (encrypted via Windows DPAPI)") { Location = new Point(166, y), Size = new Size(410, 28) };
        _geminiKeyInput.Input.UseSystemPasswordChar = true;
        _revealKeyBtn = new EInkButton("SHOW") { Location = new Point(584, y), Size = new Size(68, 28) };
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
        _geminiModelInput = new EInkInputFrame("gemini-2.5-flash") { Location = new Point(166, y), Size = new Size(240, 28) };
        content.Controls.Add(_geminiModelInput);
        y += 36;

        AddRowLabel(content, "OLLAMA URL", y);
        _ollamaEndpointInput = new EInkInputFrame("http://localhost:11434") { Location = new Point(166, y), Size = new Size(240, 28) };
        content.Controls.Add(_ollamaEndpointInput);
        var ollamaModelLbl = new Label
        {
            Text = "MODEL",
            Location = new Point(416, y),
            Size = new Size(54, 28),
            Font = EditorialTheme.Mono(8f, FontStyle.Bold),
            ForeColor = EditorialTheme.Muted,
            TextAlign = ContentAlignment.MiddleLeft
        };
        _ollamaModelInput = new EInkInputFrame("llama3.2") { Location = new Point(474, y), Size = new Size(178, 28) };
        content.Controls.Add(ollamaModelLbl);
        content.Controls.Add(_ollamaModelInput);
        y += 44;

        AddSectionHeader(content, "NOTES STORAGE, TEMPLATE & WINDOWS STARTUP", ref y);

        AddRowLabel(content, "NOTES FOLDER", y);
        _notesFolderInput = new EInkInputFrame(@"%AppData%\Daybook\notes") { Location = new Point(166, y), Size = new Size(340, 28) };
        var browseBtn = new EInkButton("BROWSE") { Location = new Point(512, y), Size = new Size(68, 28) };
        var openBtn = new EInkButton("OPEN") { Location = new Point(586, y), Size = new Size(66, 28) };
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
            Location = new Point(166, y),
            Size = new Size(486, 86)
        };
        content.Controls.Add(_templateInput);
        y += 92;

        var presetBtn = new EInkButton("PRESET: TOP 3 / LOG / EOD") { Location = new Point(166, y), Size = new Size(200, 24) };
        var clearTplBtn = new EInkButton("USE DEFAULT") { Location = new Point(372, y), Size = new Size(106, 24) };
        presetBtn.Click += (_, _) => _templateInput.Input.Text = PresetDailyTemplate.Replace("\n", Environment.NewLine);
        clearTplBtn.Click += (_, _) => _templateInput.Input.Text = string.Empty;
        content.Controls.Add(presetBtn);
        content.Controls.Add(clearTplBtn);
        y += 32;

        _startupCheck = new CheckBox
        {
            Text = "Start Daybook with Windows (HKCU Run Registry)",
            Location = new Point(166, y),
            Size = new Size(460, 24),
            Font = EditorialTheme.Mono(8.6f, FontStyle.Regular),
            ForeColor = EditorialTheme.Ink,
            BackColor = EditorialTheme.Paper
        };
        content.Controls.Add(_startupCheck);
        y += 38;

        AddSectionHeader(content, "GLOBAL HOTKEYS  (LIVE REGISTRATION STATUS)", ref y);

        _hkQuickBarInput = AddHotkeyRow(content, "QuickBar", "QUICK BAR", y, "Alt+Space", 166, labelX: 0);
        _hkClipboardInput = AddHotkeyRow(content, "Clipboard", "CLIPBOARD", y, "Ctrl+Shift+V", 500, labelX: 400);
        y += 34;
        _hkAiClipboardInput = AddHotkeyRow(content, "AiClipboard", "AI CLIPBOARD", y, "Ctrl+Shift+E", 166, labelX: 0);
        _hkWindowPinInput = AddHotkeyRow(content, "WindowPin", "PIN WINDOW", y, "Ctrl+Shift+T", 500, labelX: 400);
        y += 34;
        _hkEyedropperInput = AddHotkeyRow(content, "Eyedropper", "EYEDROPPER", y, "Ctrl+Shift+C", 166, labelX: 0);
        _hkNoteSearchInput = AddHotkeyRow(content, "NoteSearch", "NOTE SEARCH", y, "Ctrl+Shift+F", 500, labelX: 400);
        y += 42;

        var saveBtn = new EInkButton("SAVE SETTINGS")
        {
            Location = new Point(166, y),
            Size = new Size(140, 32),
            IsPrimary = true
        };
        saveBtn.Click += (_, _) => SaveSettings();

        _testAiBtn = new EInkButton("TEST AI CONNECTION")
        {
            Location = new Point(314, y),
            Size = new Size(164, 32)
        };
        _testAiBtn.Click += async (_, _) => await TestAiConnectionAsync();

        y += 40;

        _statusLabel = new Label
        {
            Location = new Point(166, y),
            Size = new Size(520, 34),
            Font = EditorialTheme.Mono(8.3f, FontStyle.Bold),
            ForeColor = EditorialTheme.Accent,
            TextAlign = ContentAlignment.MiddleLeft
        };

        content.Controls.Add(saveBtn);
        content.Controls.Add(_testAiBtn);
        content.Controls.Add(_statusLabel);
        content.Height = y + 48;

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
        RefreshHotkeyStatuses();
    }

    public void RefreshHotkeyStatuses()
    {
        IReadOnlyDictionary<string, bool> statuses = _getHotkeyStatuses();
        foreach ((string key, Label lbl) in _hotkeyStatusLabels)
        {
            if (statuses.TryGetValue(key, out bool ok))
            {
                lbl.Text = ok ? "● OK" : "⚠ CONFLICT";
                lbl.ForeColor = ok ? EditorialTheme.Muted : EditorialTheme.Accent;
            }
            else
            {
                lbl.Text = "—";
                lbl.ForeColor = EditorialTheme.Muted;
            }
        }
    }

    private void SetProvider(AiProvider provider)
    {
        _selectedProvider = provider;
        _providerGeminiBtn.IsActive = provider == AiProvider.Gemini;
        _providerOllamaBtn.IsActive = provider == AiProvider.Ollama;
        _providerGeminiBtn.Invalidate();
        _providerOllamaBtn.Invalidate();
    }

    private AppSettings BuildCandidateSettings()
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
        return updated;
    }

    private void SaveSettings()
    {
        AppSettings updated = BuildCandidateSettings();

        if (!AiPromptBuilder.TryBuildOllamaChatEndpointUrl(updated.OllamaEndpoint, out _, out string? ollamaError))
        {
            _statusLabel.ForeColor = EditorialTheme.Accent;
            _statusLabel.Text = ollamaError ?? "Ollama URL must start with http:// or https://";
            return;
        }

        _ = StartupManager.SetEnabled(updated.StartWithWindows);
        _onSaveSettings(updated);
        RefreshHotkeyStatuses();

        bool anyConflict = _getHotkeyStatuses().Values.Any(v => !v);
        if (AiPromptBuilder.IsInsecureRemoteOllamaEndpoint(updated.OllamaEndpoint))
        {
            _statusLabel.ForeColor = EditorialTheme.Accent;
            _statusLabel.Text = "SAVED · WARNING: REMOTE OLLAMA USES PLAIN HTTP";
        }
        else if (anyConflict)
        {
            _statusLabel.ForeColor = EditorialTheme.Accent;
            _statusLabel.Text = "SAVED · ONE OR MORE HOTKEYS HAVE A CONFLICT (SEE ⚠ ABOVE)";
        }
        else
        {
            _statusLabel.ForeColor = EditorialTheme.Ink;
            _statusLabel.Text = "SAVED · KEY ENCRYPTED (DPAPI) & HOTKEYS REGISTERED";
        }
    }

    private async Task TestAiConnectionAsync()
    {
        AppSettings candidate = BuildCandidateSettings();
        _testAiBtn.Enabled = false;
        _testAiBtn.Text = "TESTING…";
        _statusLabel.ForeColor = EditorialTheme.Muted;
        _statusLabel.Text = candidate.AiProvider == AiProvider.Gemini
            ? "Testing Gemini API connection..."
            : $"Testing Ollama endpoint ({candidate.OllamaEndpoint})...";

        try
        {
            AiResult result = await _aiClient.TestConnectionAsync(candidate);
            if (result.Success)
            {
                _statusLabel.ForeColor = EditorialTheme.Ink;
                _statusLabel.Text = result.Content;
            }
            else
            {
                _statusLabel.ForeColor = EditorialTheme.Accent;
                _statusLabel.Text = $"CONNECTION FAILED · {result.ErrorMessage}";
            }
        }
        finally
        {
            _testAiBtn.Text = "TEST AI CONNECTION";
            _testAiBtn.Enabled = true;
        }
    }

    private void OpenConfiguredNotesFolder()
    {
        try
        {
            if (!SafeFolderLauncher.TryBuildExplorerStartInfo(_notesFolderInput.Input.Text, out ProcessStartInfo? psi, out string? error, createIfMissing: true) || psi is null)
            {
                _statusLabel.ForeColor = EditorialTheme.Accent;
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
            Size = new Size(654, 22),
            Font = EditorialTheme.Serif(10f, FontStyle.Bold),
            ForeColor = EditorialTheme.Ink
        };
        var rule = new EInkRule { Location = new Point(0, y + 24), Size = new Size(654, 1) };
        parent.Controls.Add(lbl);
        parent.Controls.Add(rule);
        y += 34;
    }

    private static void AddRowLabel(Control parent, string text, int y, int x = 0, int width = 158)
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

    private EInkInputFrame AddHotkeyRow(Control parent, string statusKey, string label, int y, string placeholder, int inputX, int labelX)
    {
        AddRowLabel(parent, label, y, labelX, inputX - labelX - 6);
        var frame = new EInkInputFrame(placeholder)
        {
            Location = new Point(inputX, y),
            Size = new Size(134, 28)
        };
        var badge = new Label
        {
            Text = "—",
            Location = new Point(inputX + 138, y),
            Size = new Size(84, 28),
            Font = EditorialTheme.Mono(7.5f, FontStyle.Bold),
            ForeColor = EditorialTheme.Muted,
            TextAlign = ContentAlignment.MiddleLeft
        };
        _hotkeyStatusLabels[statusKey] = badge;
        parent.Controls.Add(frame);
        parent.Controls.Add(badge);
        return frame;
    }
}
