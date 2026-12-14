# LiveRomaji

Floating overlay that reads **Japanese text from Windows Live Captions**, converts it to
**rōmaji**, and shows an **English translation** next to it — live, lightweight, C#/WPF.

Capture technique is the same as [LiveCaptions-Translator](https://github.com/SakiRinn/LiveCaptions-Translator):
UI Automation reads the `CaptionsTextBlock` element of the `LiveCaptions` process (~4 polls/sec,
one property read — negligible CPU, no audio hooks, no OCR).

## Requirements
- Windows 11 22H2+ with **Live Captions** and the **Japanese** speech language installed
- Build: [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)
- Run only: .NET 8 **Desktop Runtime**
- Internet on first build (NuGet restores MeCab.DotNet) and for Google translation

## Quick start
1. `start.bat`  → kills old exe, deletes old build, builds a fresh one, launches it.
2. `run.bat`    → just launches the existing exe.
3. Press **Win+Ctrl+L** → Live Captions opens. In its ⚙ settings choose language **日本語**.
4. Play Japanese audio. Rows appear: **Romaji | English** (hover a row for the original Japanese + time).

## Controls
| Control | Action |
|---|---|
| Header drag / edge drag | Move / resize freely |
| ⤢ button or double-click header | Toggle small ⇄ large |
| 🌓 slider | Translucent black background darkness (15–100%) |
| 📌 | Always-on-top on/off |
| ⏸ / ▶ (or Space) | Pause: capture+translation keep running in background, table frozen. Resume shows everything buffered. |
| 🗑 | Dustbin: clears all rows **and** the log file (with confirmation) |
| ◀ ▶ / Ctrl+Left, Ctrl+Right | Pagination (go back in history) |
| LIVE / Home | Jump back to newest page (`+N` badge = buffered rows) |
| `25 / page` | Cycle page size 10/25/50/100 |
| Right-click row | Copy romaji / English / Japanese |

## Data locations (survive rebuilds)
- Logs: `%APPDATA%\LiveRomaji\logs\captions.jsonl`
- Settings: `%APPDATA%\LiveRomaji\settings.json` (`romajiEngine`: `auto|ime|mecab`, `targetLanguage`, poll rate…)

## Romaji engines
- **Windows IME** (default when available): built-in `JapanesePhoneticAnalyzer` — no dictionary RAM.
- **MeCab (IPADIC)**: offline fallback via [MeCab.DotNet](https://github.com/kekyo/MeCab.DotNet)
  (LGPL/GPL, IPADIC BSD). Loads once on first use (~1–2 s, then ~1 ms/sentence).
`auto` picks IME if the Japanese language features are installed, otherwise MeCab.

## Translation
Uses the Google dictionary-extension endpoint (`Google2`, strategy 2) exactly as provided,
target language `en`, 8 s timeout, one retry, small in-memory cache for repeated phrases.
The API key is embedded in `src/Core/GoogleTranslator.cs` — it is a public extension key;
replace it there if it ever stops working. Errors show in red in the English cell.

## Performance notes
~0% CPU idle (one UIA property read every 250 ms), UI virtualization, single translation
worker (FIFO, no floods), framework-dependent build (small exe + `dic` folder).
RAM ≈ 60–90 MB with the IME engine; MeCab adds its dictionary on first use.

## Troubleshooting
- **Amber dot / no rows** → Live Captions not running (Win+Ctrl+L) or caption language not Japanese.
- **Romaji column shows kanji** → IME unavailable and `dic` folder missing → rerun `start.bat`.
- **[ERROR] in English column** → network/quota; check connection, or swap the API key.