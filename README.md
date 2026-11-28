# Tactical Breach Wizards — Simplified Chinese Localization (`战术破门巫师队` 简体中文汉化)

A non-destructive **BepInEx 5** localization mod and full translation toolchain adding **Simplified Chinese (`简体中文`)** support to *Tactical Breach Wizards* (Unity `2019.4.41f1` x64 Mono). Original game binaries, Unity `.assets` files, and save data remain untouched.

## Features

- **Complete Coverage:**
  - **149 Ink dialogue scripts** (`3,171` dialogue and choice segments) in `translations/ink/`
  - **2,727 static UI/gameplay/ability/perk/status/tutorial/level entries** (`2,742` runtime keys with newline normalization) in `translations/strings.json`
  - **413 ordered `.NET` regex rules** for formatted/concatenated runtime HUD, options, and objective text in `translations/patterns.json`
- **Dynamic Chinese Font Rendering:** Automatically loads Windows `Deng.ttf` (with fallback to `DengXian` / `Microsoft YaHei` / `SimHei`) into a dynamic multi-atlas `TMP_FontAsset` (`SDFAA`) and registers it as a fallback across `TMP_Settings` and every loaded `TMP_FontAsset`, plus legacy `UnityEngine.UI.Text` support.
- **CJK-Aware Typewriter Animation:** Tokenizes Simplified Chinese character-by-character/2-char cadence inside `SpeechBubble` and `WordByWordText` without inserting spurious ASCII spaces between Chinese characters.
- **In-Game Language Switcher & Hotkey:** Adds a native `语言：简体中文` / `Language: English` toggle inside **设置 → 游戏设置** (`GameplayOptionsPanel`) and supports pressing `F9` at any time for instant live EN ↔ ZH switching.

## Repository Layout

```text
tbw-zh-cn/
├── README.md
├── GLOSSARY.md                  # Canonical terminology & translation guidelines
├── .gitignore
├── docs/
│   ├── ARCHITECTURE.md          # Plugin hooks, font fallback, and Ink/UI design
│   └── CONTRIBUTING.md          # Editing translations & updating after game patches
├── src/                         # C# 5.0 BepInEx/Harmony plugin source
│   ├── Plugin.cs
│   ├── FontPatch.cs
│   ├── TranslationManager.cs
│   ├── TextAndInkPatches.cs
│   └── OptionsUiPatch.cs
├── scripts/                     # Build, validation, extraction, and assembly tools
│   ├── build_plugin.ps1
│   ├── validate_ink.ps1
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

## Build & Deploy

Run from the repository root (`E:\dev\tbw-zh-cn`):

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\build_plugin.ps1
```

Optional parameters:
- `-GameDir "<path>"` — override the game installation directory.
- `-SkipDeploy` — compile `build\TBWSimplifiedChinese.dll` only without copying to the game folder.

To validate all 149 Ink scripts against the game's `Ink-Libraries.dll` and compile-check all regex rules in `.NET`:

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\validate_ink.ps1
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

Set `LogUntranslated = true` temporarily to record any unseen English UI strings to `<GameDir>\BepInEx\plugins\TBWSimplifiedChinese\untranslated.log`.

## Uninstalling

To revert the game to unmodified English, remove `winhttp.dll`, `doorstop_config.ini`, `.doorstop_version`, `changelog.txt`, and the `BepInEx` folder from the game installation directory (or delete `BepInEx\plugins\TBWSimplifiedChinese` to disable only this plugin).
