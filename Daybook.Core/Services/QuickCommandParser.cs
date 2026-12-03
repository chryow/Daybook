using Daybook.Core.Models;

namespace Daybook.Core.Services;

public static class QuickCommandParser
{
    private sealed record CatalogCommand(
        QuickCommandKind Kind,
        string Title,
        string Subtitle,
        string[] Keywords);

    private static readonly CatalogCommand[] Catalog =
    [
        new(QuickCommandKind.OpenToday, "Open Today's Note", "Jump to the daily Markdown ledger", ["today", "note", "ledger", "daily", "journal"]),
        new(QuickCommandKind.OpenSearch, "Search Notes & #tags", "Full-text search across all daily notes (Ctrl+Shift+F)", ["search", "find", "tags", "tag", "grep"]),
        new(QuickCommandKind.OpenClipboard, "Open Clipboard Ledger", "Search & pin recent 50 clipboard entries", ["clipboard", "clip", "history", "paste", "snippets"]),
        new(QuickCommandKind.OpenAiDesk, "Open AI Desk", "Ask My Notes, Weekly Digest & Clipboard Quick-Transforms", ["ai", "ask", "desk", "digest", "weekly", "transform", "gemini", "ollama"]),
        new(QuickCommandKind.ToggleStayAwake, "Toggle Stay-Awake", "Prevent Windows display and system sleep", ["awake", "stay awake", "stay-awake", "caffeine", "sleep", "keep awake"]),
        new(QuickCommandKind.Eyedropper, "Pick Screen Color (Eyedropper)", "Capture #RRGGBB pixel color anywhere on screen", ["pick color", "eyedropper", "color", "colour", "hex", "dropper", "eye"]),
        new(QuickCommandKind.PinForegroundWindow, "Pin Foreground Window", "Toggle Always-On-Top with vermilion border", ["pin", "pin window", "topmost", "always on top", "ontop"]),
        new(QuickCommandKind.OpenTools, "Open Desk Tools", "Timer, Stay-Awake, Pinned Windows, Recent Swatches", ["tools", "timer", "swatches", "utilities"]),
        new(QuickCommandKind.OpenSettings, "Open Settings", "API key, Ollama URL, Templates, Notes folder, Hotkeys", ["settings", "config", "preferences", "template", "api", "hotkeys"])
    ];

    public static QuickCommandResult ParsePrimary(string? input, DateTimeOffset? referenceNowUtc = null)
    {
        var suggestions = GetSuggestions(input, referenceNowUtc);
        return suggestions.Count > 0
            ? suggestions[0]
            : new QuickCommandResult(QuickCommandKind.None, "Type math, units, timezone, #HEX, uuid, pass, ts, > note...", string.Empty);
    }

    public static IReadOnlyList<QuickCommandResult> GetSuggestions(string? input, DateTimeOffset? referenceNowUtc = null)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return Catalog
                .Select(c => new QuickCommandResult(c.Kind, c.Title, c.Subtitle))
                .ToList();
        }

        string trimmed = input.Trim();

        // 1. Quick-capture straight into today's note: "> buy milk" or "+ check build"
        if (trimmed.StartsWith('>') || trimmed.StartsWith('+'))
        {
            bool asTask = trimmed.StartsWith('+');
            string captureBody = trimmed[1..].Trim();
            string preview = string.IsNullOrEmpty(captureBody)
                ? (asTask ? "Type task to append as - [ ] ..." : "Type line to append to today's note...")
                : (asTask ? $"- [ ] {captureBody}" : captureBody);

            return
            [
                new QuickCommandResult(
                    QuickCommandKind.QuickCapture,
                    $"Capture to Today: {preview}",
                    asTask ? "Appends unchecked task to today's .md without opening main window" : "Appends line to today's .md without opening main window",
                    CaptureText: captureBody,
                    CaptureAsTask: asTask)
            ];
        }

        // 2. Timer command: "timer 25m", "timer 25m Deep focus", "timer 15:00", "timer stop"
        if (TryParseTimerCommand(trimmed, out QuickCommandResult timerCmd))
        {
            return [timerCmd];
        }

        // 3. HEX Contrast & Color Converter: "#B84A39", "#fff"
        if (ColorContrastEvaluator.TryEvaluate(trimmed, out ColorContrastResult colorRes))
        {
            return
            [
                new QuickCommandResult(
                    QuickCommandKind.ColorInfo,
                    colorRes.FormattedDisplay,
                    colorRes.Subtitle,
                    CopyValue: colorRes.CopyValue,
                    ColorSwatchHex: colorRes.Hex)
            ];
        }

        // 4. Instant Utility Generators: "uuid", "pass 20", "ts", "ts 1733200000"
        if (UtilityGeneratorEvaluator.TryEvaluate(trimmed, out QuickCommandResult genRes, referenceNowUtc))
        {
            return [genRes];
        }

        // 5. Offline Unit Converter: "12 km to mi", "72 f to c", "180 lbs to kg", "512 mb to gb"
        if (UnitConverterEvaluator.TryEvaluate(trimmed, out UnitEvalResult unitRes))
        {
            return
            [
                new QuickCommandResult(
                    QuickCommandKind.UnitConversion,
                    unitRes.FormattedDisplay,
                    "Offline unit conversion — press Enter to copy result",
                    CopyValue: unitRes.CopyValue)
            ];
        }

        // 6. Inline Math evaluator (<1ms)
        if (InlineMathEvaluator.TryEvaluate(trimmed, out MathEvalResult math))
        {
            return
            [
                new QuickCommandResult(
                    QuickCommandKind.Math,
                    $"= {math.FormattedDisplay}",
                    "Press Enter to copy result to clipboard",
                    CopyValue: math.CopyValue)
            ];
        }

        // 7. Inline Timezone evaluator (<1ms)
        if (TimezoneEvaluator.TryEvaluate(trimmed, out TimezoneEvalResult tz, referenceNowUtc))
        {
            return
            [
                new QuickCommandResult(
                    QuickCommandKind.Timezone,
                    tz.FormattedDisplay,
                    "Press Enter to copy converted time to clipboard",
                    CopyValue: tz.CopyValue)
            ];
        }

        // 8. Instant utility / navigation commands
        var matches = new List<(int Score, QuickCommandResult Result)>();
        foreach (var cmd in Catalog)
        {
            int score = ScoreCommand(trimmed, cmd);
            if (score > 0)
            {
                matches.Add((score, new QuickCommandResult(cmd.Kind, cmd.Title, cmd.Subtitle)));
            }
        }

        if (matches.Count > 0)
        {
            return matches
                .OrderByDescending(m => m.Score)
                .Select(m => m.Result)
                .ToList();
        }

        // Offer quick capture fallback if no built-in command matched.
        return
        [
            new QuickCommandResult(
                QuickCommandKind.QuickCapture,
                $"Capture to Today: {trimmed}",
                "No command matched — press Enter to append directly to today's note",
                CaptureText: trimmed,
                CaptureAsTask: false)
        ];
    }

    private static bool TryParseTimerCommand(string trimmed, out QuickCommandResult command)
    {
        command = default!;
        if (!trimmed.StartsWith("timer", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        string rest = trimmed.Length == 5 ? string.Empty : trimmed[5..].Trim();
        if (string.IsNullOrEmpty(rest))
        {
            return false;
        }

        if (rest.Equals("stop", StringComparison.OrdinalIgnoreCase) ||
            rest.Equals("reset", StringComparison.OrdinalIgnoreCase) ||
            rest.Equals("cancel", StringComparison.OrdinalIgnoreCase))
        {
            command = new QuickCommandResult(
                QuickCommandKind.StopTimer,
                "Stop Desk Timer",
                "Clears the currently running focus timer");
            return true;
        }

        string[] parts = rest.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0 || !DeskTimerState.TryParseDuration(parts[0], out TimeSpan duration))
        {
            return false;
        }

        string label = parts.Length > 1 ? parts[1].Trim() : string.Empty;
        string displayDuration = DeskTimerState.FormatCountdown(duration);
        string title = string.IsNullOrEmpty(label)
            ? $"Start Timer: {displayDuration}"
            : $"Start Timer: {displayDuration} — {label}";

        command = new QuickCommandResult(
            QuickCommandKind.StartTimer,
            title,
            "Starts live focus countdown in masthead & tray tooltip",
            TimerDuration: duration,
            TimerLabel: label);
        return true;
    }

    private static int ScoreCommand(string query, CatalogCommand cmd)
    {
        int best = 0;
        foreach (string kw in cmd.Keywords)
        {
            if (kw.Equals(query, StringComparison.OrdinalIgnoreCase))
            {
                best = Math.Max(best, 100);
            }
            else if (kw.StartsWith(query, StringComparison.OrdinalIgnoreCase))
            {
                best = Math.Max(best, 80);
            }
            else if (kw.Contains(query, StringComparison.OrdinalIgnoreCase) ||
                     query.Contains(kw, StringComparison.OrdinalIgnoreCase))
            {
                best = Math.Max(best, 55);
            }
        }

        if (cmd.Title.Contains(query, StringComparison.OrdinalIgnoreCase))
        {
            best = Math.Max(best, 60);
        }

        return best;
    }
}
