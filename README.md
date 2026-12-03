# Daybook

Lightweight Windows 10/11 desktop daily desk ledger, AI note/clipboard assistant, and micro-utility kit in **C# (.NET 8 WinForms)** using the **Editorial E-Ink** design system.

## Architecture

- **`Daybook.Core`** (`net8.0`) — Pure, platform-independent engine with zero WinForms/Win32 dependencies:
  - Plain-Markdown daily ledger (`YYYY-MM-DD.md`) with idempotent unchecked task rollover (`- [ ]`) and custom daily note starter templates (`{{date}}`, `{{day}}`)
  - Global full-text note search & `#tag` indexing (`GlobalNoteSearchService`)
  - Local TF-IDF + date-window note memory retriever (`NoteMemoryRetriever`)
  - 7-day Weekly Digest aggregator & offline task rollup (`WeeklyDigestService`)
  - Gemini API (`x-goog-api-key` header) & Local Ollama HTTP client with zero-API offline fallback
  - Sub-millisecond Quick Bar evaluators: Math (`InlineMathEvaluator`), Timezones (`TimezoneEvaluator`), Offline Unit Converter (`UnitConverterEvaluator`), CSPRNG Password / UUID / Unix Timestamp Generators (`UtilityGeneratorEvaluator`), and HEX → RGB/HSL + WCAG Contrast (`ColorContrastEvaluator`)
  - 50-item pin-protected clipboard ledger state machine (`ClipboardLedger`)
  - Focus timer & Stay-Awake state machines (`DeskTimerState`, `StayAwakeState`)
  - Atomic JSON settings & rotating file logger (`SettingsManager`, `RollingLogger`)
- **`Daybook`** (`net8.0-windows`) — Strict Editorial E-Ink WinForms workstation (`#F7F5F0` paper, `#EFECE6` surface, `#1A1A1A` ink, `#B84A39` vermilion stamp accent, `0px` sharp geometry, zero gradients/shadows):
  - Rendered Markdown Preview toggle (`Ctrl+P`) with clickable `[ ]` checkboxes, clickable URLs, and clickable `#tags`
  - System tray host & single-instance mutex
  - Global Win32 hotkeys (`Alt+Space`, `Ctrl+Shift+F`, `Ctrl+Shift+V`, `Ctrl+Shift+E`, `Ctrl+Shift+T`, `Ctrl+Shift+C`)
  - Win32 clipboard listener (`AddClipboardFormatListener`) with password-manager exclusion formats (`ExcludeClipboardContentFromMonitorProcessing` / `CanIncludeInClipboardHistory`) and self-capture loop suppression
  - Always-On-Top window pinning with click-through `1px` vermilion border overlay (`WS_EX_TRANSPARENT | WS_EX_LAYERED | WS_EX_NOACTIVATE`)
  - Stay-Awake (`SetThreadExecutionState`) with guaranteed `ES_CONTINUOUS` reset on toggle off, expiry, and exit
  - Full-screen magnified pixel loupe HEX eyedropper with persistent recent-8 swatches
- **`Daybook.Tests`** (`net8.0`) — Cross-platform xUnit test suite.

## Default Global Shortcuts

| Shortcut | Action |
| --- | --- |
| `Alt + Space` | Quick Command Bar (math, units, timezones, `#HEX` contrast, `uuid`, `pass 20`, `ts`, `> note`, `+ task`, `timer 25m`, commands) |
| `Ctrl + Shift + F` | Global Note Search & `#tags` (click any hit to jump to exact date & line) |
| `Ctrl + Shift + V` | Open Clipboard Ledger (50 entries + permanent pins) |
| `Ctrl + Shift + E` | Open AI Desk with current clipboard loaded for 1-click transforms |
| `Ctrl + Shift + T` | Toggle Always-On-Top on foreground window with `1px` vermilion border |
| `Ctrl + Shift + C` | Launch Screen Eyedropper (`#RRGGBB` + `RGB`) |
| `Ctrl + Enter` (in editor) | Toggle `- [ ]` ↔ `- [x]` on the current line |
| `Ctrl + P` (in editor) | Toggle Rendered Editorial Markdown Preview |

## Build & Test

```bash
dotnet restore Daybook.sln
dotnet build Daybook.sln -c Release
dotnet test Daybook.Tests/Daybook.Tests.csproj -c Release
```
