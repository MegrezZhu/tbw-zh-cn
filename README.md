# Tactical Breach Wizards — Simplified Chinese Localization (`战术破门巫师队` 简体中文汉化)

**English** | [简体中文](README.zh-CN.md)

A non-destructive **BepInEx 5** localization mod and full translation toolchain adding **Simplified Chinese (`简体中文`)** support to *Tactical Breach Wizards* (Unity `2019.4.41f1` x64 Mono). Original game binaries, Unity `.assets` files, and save data remain untouched.

## Previews

- **Main Menu (`BoldUI` + `TacticalSans` CRT terminal):**  
  ![Main Menu Preview](screenshots/main_menu.png)
- **Dialogue — Typewriter Font (`对话字体：打字机` / *LXGW Marker Gothic Regular*):**  
  ![Typewriter Dialogue Preview](screenshots/dialogue_typewriter.png)
- **Dialogue — Plain Font (`对话字体：普通` / *Sarasa UI SC SemiBold*):**  
  ![Plain Dialogue Preview](screenshots/dialogue_plain.png)
- **Tactical Combat HUD (abilities, cost badges, tooltips, turn phase guide):**  
  ![Combat HUD Preview](screenshots/combat_hud.png)
- **Level End Summary (`LevelEndPanel` zone-clear banner, objectives, and stats):**  
  ![Level End Summary Preview](screenshots/level_end.png)
- **Gameplay Options (live `语言：简体中文` & `对话字体` toggles):**  
  ![Gameplay Options Preview](screenshots/gameplay_options.png)

## Features

- **Complete Coverage:**
  - **149 Ink dialogue scripts** (`3,171` dialogue and choice segments) in `translations/ink/`
  - **3,115 static UI/gameplay/ability/perk/status/tutorial/commentary/level entries** (`3,144` runtime keys with `\r\n`/`\r` normalization) in `translations/strings.json`
  - **517 ordered `.NET` regex rules** (trimmed and deduplicated from `608` via compositional speaker/decoration handling, with depth-limited recursive capture-group translation) for formatted/concatenated runtime HUD, tooltips, combat event logs, procedural enemy names, options, and objective text in `translations/patterns.json`
- **Role-Matched Bundled Chinese Typography (`fonts/`):**
  - Bundles 4 SIL OFL 1.1 Simplified Chinese typefaces matched to the game's original font roles into `72pt` (`8px` padding) `SDFAA` dynamic `2048x2048` multi-atlas `TMP_FontAsset`s (with Windows OS fallbacks and `fonts/LICENSE.txt`):
    - **Bold UI (`theboldfont*` / `The Bold Font*`):** `tbw_ui_bold.otf` — *Glow Sans SC Condensed Bold* (`v0.93`)
    - **Heavy Display (`Archivo-Black*`):** `tbw_display_heavy.otf` — *Glow Sans SC Normal Bold* (`v0.93`)
    - **Typewriter / Dossier (`atwriter*`, `Sitka*`):** `tbw_typewriter.ttf` — *LXGW Marker Gothic Regular (霞鹜漫黑 Regular)* (`v1.012`, `1.02x` scale)
    - **Tactical Sans & Plain Dialog (`Bahnschrift*`, `OpenSansRegular`, `LiberationSans`, global fallback):** `tbw_tactical_sans.ttf` — *Sarasa UI SC SemiBold* (`v1.0.44`)
  - Tunes dynamic atlas filtering (`FilterMode.Bilinear`, `anisoLevel = 4`) and per-role fallback material presets (`_FaceDilate`, `_WeightBold`, `_Sharpness`, `UNDERLAY_ON`, `OUTLINE_ON`, `GLOW_ON`) via `TMP_MaterialManager.GetFallbackMaterial` hooks, supports live **`对话字体：打字机` ↔ `普通`** switching, and provides legacy `UnityEngine.UI.Text` fallback.
- **CJK-Aware Typewriter Animation:** Tokenizes Simplified Chinese character-by-character (1 char per tick) inside `SpeechBubble` and `WordByWordText` with English-matched timing (`0.56x` per-character delay), Chinese punctuation pauses (`，；。！？：……`), balanced sound throttling, `<alpha=#00>` hidden-tail tag protection, and zero spurious ASCII spaces between Chinese characters.
- **In-Game Language Switcher & Hotkey:** Adds a native `语言：简体中文` / `Language: English` toggle inside **设置 → 游戏设置** (`GameplayOptionsPanel`) and supports pressing `F9` at any time for instant live EN ↔ ZH switching.

## Repository Layout

```text
tbw-zh-cn/
├── LICENSE                      # Multi-license scope & IP disclaimer
├── LICENSES/
│   ├── MIT.txt                  # MIT License (plugin source & scripts)
│   └── CC-BY-NC-SA-4.0.txt      # CC BY-NC-SA 4.0 (translations & documentation)
├── README.md
├── README.zh-CN.md              # Simplified Chinese README
├── GLOSSARY.md                  # Canonical terminology & translation guidelines
├── .gitignore
├── docs/
│   ├── ARCHITECTURE.md          # Plugin hooks, font fallback, and Ink/UI design
│   └── CONTRIBUTING.md          # Editing translations & updating after game patches
├── fonts/                       # Bundled SIL OFL 1.1 Simplified Chinese fonts
│   ├── LICENSE.txt              # Font credits and SIL OFL 1.1 license text
│   ├── tbw_ui_bold.otf          # Glow Sans SC Condensed Bold
│   ├── tbw_display_heavy.otf    # Glow Sans SC Normal Bold
│   ├── tbw_typewriter.ttf       # LXGW Marker Gothic Regular
│   └── tbw_tactical_sans.ttf    # Sarasa UI SC SemiBold
├── screenshots/                 # Project preview screenshots (1920x804 PNG)
│   ├── main_menu.png
│   ├── dialogue_typewriter.png
│   ├── dialogue_plain.png
│   ├── combat_hud.png
│   ├── level_end.png
│   └── gameplay_options.png
├── src/                         # C# 5.0 BepInEx/Harmony plugin source
│   ├── Plugin.cs
│   ├── FontPatch.cs
│   ├── TranslationManager.cs
│   ├── TextAndInkPatches.cs
│   └── OptionsUiPatch.cs
├── scripts/                     # Build, validation, audit, extraction, and assembly tools
│   ├── build_plugin.ps1
│   ├── package_release.ps1
│   ├── validate_ink.ps1
│   ├── audit_coverage.ps1       # Exhaustive real-DLL coverage & pipeline audit (565 checks)
│   ├── extract_assets.py
│   ├── extract_code_strings.ps1
│   ├── build_and_validate_translations.py
│   └── translate_workflow.py
├── translated/                  # Chunked source translations (Ink & UI/Data)
│   ├── ink_chunks/
│   └── ui_chunks/
└── translations/                # Assembled runtime translation assets deployed with the DLL
    ├── strings.json
    ├── patterns.json
    └── ink/
```

## Prerequisites

1. **Tactical Breach Wizards** installed via Steam (default: `C:\Program Files (x86)\Steam\steamapps\common\Tactical Breach Wizards`).
2. **BepInEx 5 (win x64)** extracted into the game root directory (`BepInEx_win_x64_5.4.23.6.zip`).
   - Important: In `<GameDir>\BepInEx\config\BepInEx.cfg`, set `HideManagerGameObject = true` under `[Chainloader]` so Unity 2019's New Input System startup does not discard the BepInEx manager before `Start()`/`Update()` run.
3. **Build / Validation Tools (for contributors):**
   - Windows .NET Framework 4.x `csc.exe` (`C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`)
   - PowerShell 5.1+
   - Python 3.8+ (standard library only for extraction/assembly scripts)

## Installation (Prebuilt Release)

1. Complete **Prerequisites 1 & 2** above (install *Tactical Breach Wizards* via Steam, extract **BepInEx 5 (win x64)** into the game root directory, and set `HideManagerGameObject = true` under `[Chainloader]` in `<GameDir>\BepInEx\config\BepInEx.cfg`).
2. Download `TBWSimplifiedChinese-v*.zip` from [GitHub Releases](https://github.com/MegrezZhu/tbw-zh-cn/releases).
3. Extract the archive directly into the *Tactical Breach Wizards* game root directory so that `BepInEx\plugins\TBWSimplifiedChinese\TBWSimplifiedChinese.dll`, `translations\`, and `fonts\` are placed inside `BepInEx\plugins\`.
4. Launch the game normally via Steam (it defaults to **Simplified Chinese (`zh-CN`)**; toggle anytime via **设置 → 游戏设置** or **`F9`**).

## Build & Deploy (From Source)

Run from the repository root (`E:\dev\tbw-zh-cn`):

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\build_plugin.ps1
```

Optional parameters:
- `-GameDir "<path>"` — override the game installation directory.
- `-SkipDeploy` — compile `build\TBWSimplifiedChinese.dll` only without copying to the game folder.

To validate all 149 Ink scripts against the game's `Ink-Libraries.dll`, verify zero case-insensitive collisions in `strings.json`, and compile/bounds-check all 517 `.NET` regex rules:

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\validate_ink.ps1
```

To run the exhaustive real-DLL coverage audit (`565` checks across all `59` `ConfidenceGoal` classes, `39` `LevelObjective` classes, Developer Commentary, Polaroids, Optional Chats, menus/HUD/EventLog, and pipeline idempotency & tag-balance checks):

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\audit_coverage.ps1
```

To build, validate, and package a drop-in release archive (`build\TBWSimplifiedChinese-v<version>.zip` + `.sha256`):

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\package_release.ps1
```

## Usage & Configuration

- Launch *Tactical Breach Wizards* normally via Steam — it defaults to **Simplified Chinese (`zh-CN`)**.
- Switch languages anytime via **设置 → 游戏设置 → 语言：简体中文** (or **Options → Gameplay Options → Language: English**), or press **`F9`**.
- Configuration is stored in `<GameDir>\BepInEx\config\com.tbw.simplifiedchinese.cfg`:

```ini
[General]
Language = zh-CN
ToggleHotkey = F9

[Diagnostics]
LogUntranslated = false
```

Set `LogUntranslated = true` temporarily to record unseen (`[MISS]`) or partially translated (`[PARTIAL]`) active-UI English strings to `<GameDir>\BepInEx\plugins\TBWSimplifiedChinese\untranslated.log` (merged across sessions without wiping prior entries).

## Uninstalling

To revert the game to unmodified English, remove `winhttp.dll`, `doorstop_config.ini`, `.doorstop_version`, `changelog.txt`, and the `BepInEx` folder from the game installation directory (or delete `BepInEx\plugins\TBWSimplifiedChinese` to disable only this plugin).

## License & Disclaimer

This repository uses a multi-license structure (see [`LICENSE`](LICENSE) for full scope details):

| Component | Paths | License |
| :--- | :--- | :--- |
| **Plugin Code & Tooling** | `src/`, `scripts/` | [MIT License](LICENSES/MIT.txt) |
| **Translations, Glossary & Docs** | `translations/`, `translated/`, `GLOSSARY.md`, `docs/`, `README*.md` | [CC BY-NC-SA 4.0](LICENSES/CC-BY-NC-SA-4.0.txt) |
| **Bundled Chinese Fonts** | `fonts/` | [SIL OFL 1.1](fonts/LICENSE.txt) |
| **Original Game IP & Assets** | Game strings/keys, Ink structures, `screenshots/` | All Rights Reserved (Suspicious Developments) |

- **External Runtime Dependencies:** BepInEx 5 (LGPL-2.1) and Harmony (MIT) are not bundled in this repository; users obtain them separately under their respective licenses.
- **Disclaimer:** This is an unofficial, non-commercial fan localization for *Tactical Breach Wizards* and requires a legitimate copy of the game. *Tactical Breach Wizards* and all original game text, dialogue scripts, artwork, trademarks, and screenshots belong to **Suspicious Developments**. This project is not affiliated with or endorsed by Suspicious Developments, and any rights-holder requests will be promptly honored.
