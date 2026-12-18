# Tactical Breach Wizards — Simplified Chinese Localization (`战术破门巫师队` 简体中文汉化)

**English** | [简体中文](README.zh-CN.md)

A free, non-destructive **Simplified Chinese (`简体中文`)** localization mod for *Tactical Breach Wizards* powered by BepInEx 5. Original game binaries, `.assets` files, and save data are **never modified**. Includes instant **`F9`** EN ↔ ZH switching, an in-game dialogue font toggle, and runtime overlays for the 8 narrative ending illustrations.

[Installation](#installation) · [Updating & Uninstalling](#updating--uninstalling) · [FAQ](#faq) · [Previews](#previews) · [Developer & Build Info](#developer--build-info)

---

## Installation

Setup takes about 2 minutes in **5 steps**. First, download **2 zip files**:

1. **BepInEx 5 (mod loader):** Go to [BepInEx Releases](https://github.com/BepInEx/BepInEx/releases) and download the latest **`BepInEx_win_x64_5.4.x.zip`** (for example `BepInEx_win_x64_5.4.23.6.zip`).
   > [!IMPORTANT]
   > Pick **5.4.x `win_x64`** — do **not** download `BepInEx 6` or `x86`.
2. **This localization mod:** Go to [GitHub Releases](https://github.com/MegrezZhu/tbw-zh-cn/releases) and download the latest **`TBWSimplifiedChinese-v*.zip`** (do **not** download `Source code`).

### Step 1: Open the game root folder

In your Steam library, right-click *Tactical Breach Wizards* → **Manage** → **Browse local files**. The folder that opens is the **game root folder**.

(The default Windows path is usually `C:\Program Files (x86)\Steam\steamapps\common\Tactical Breach Wizards`.)

### Step 2: Install BepInEx 5 and launch the game once

1. Extract `BepInEx_win_x64_5.4.x.zip` **directly** into the game root folder.
   - Make sure the `BepInEx` folder and `winhttp.dll` sit **directly next to** `Tactical Breach Wizards.exe` — do **not** leave them nested inside an extra `BepInEx_win_x64_xxx` folder.
   - *Linux / Steam Deck:* In Steam, right-click the game → **Properties** → **Launch Options** and set `WINEDLLOVERRIDES="winhttp=n,b" %command%`.
2. **Launch the game once** via Steam until the main menu loads, then **exit**.
   - This first run automatically creates `BepInEx\config\BepInEx.cfg` (it does not exist right after extracting).

### Step 3: Edit `BepInEx.cfg` (required — change one word)

1. Inside the game root folder, open **`BepInEx` → `config`** and find **`BepInEx.cfg`** (if Windows hides file extensions, it appears simply as `BepInEx`).
   > [!WARNING]
   > Make sure you open the right file — **not** `doorstop_config.ini` in the game root, and **not** `com.tbw.simplifiedchinese.cfg` in the same folder.
2. **Right-click** `BepInEx.cfg` → **Open with → Notepad**.
3. Near the very top (around lines 9–17, or press `Ctrl+F` and search for ASCII `[Chainloader]` or `HideManagerGameObject`), find:
   ```ini
   [Chainloader]
   ...
   HideManagerGameObject = false
   ```
4. Change `false` to **`true`**:
   ```ini
   HideManagerGameObject = true
   ```
5. Press **`Ctrl+S`** to save and close Notepad.

<details>
<summary>Why is this setting needed? (optional)</summary>

*Tactical Breach Wizards* uses Unity 2019's New Input System, which causes BepInEx to initialize before Scene 0 finishes loading. Enabling `HideManagerGameObject = true` prevents Unity from destroying the BepInEx manager object early so `Start()`, `Update()`, hotkeys, and scene refreshes run reliably.

</details>

### Step 4: Extract the localization mod

Extract `TBWSimplifiedChinese-v*.zip` **directly** into the same game root folder (if prompted to merge or overwrite folders, choose **Yes**).

Your final folder structure should look like this:

```text
Tactical Breach Wizards/                 <- game root folder
├── Tactical Breach Wizards.exe
├── winhttp.dll                          <- must sit directly here (no extra wrapper folder)
├── doorstop_config.ini
└── BepInEx/
    ├── config/
    │   └── BepInEx.cfg                  <- edit this file in Step 3
    ├── core/
    └── plugins/
        └── TBWSimplifiedChinese/        <- localization plugin lives here
            ├── TBWSimplifiedChinese.dll
            ├── fonts/
            └── translations/
```

### Step 5: Launch the game

Launch normally via Steam — the game defaults to **Simplified Chinese (`简体中文`)**.

- **Toggle EN ↔ ZH anytime:** Press **`F9`**, or open **设置 → 游戏设置 → 语言：简体中文** (**Options → Gameplay Options → Language: English**).
- **Switch dialogue font:** In **设置 → 游戏设置**, switch live between **打字机** (*LXGW Marker Gothic*) and **普通** (*Sarasa UI SC*).

---

## Updating & Uninstalling

- **Update:** Download the newer `TBWSimplifiedChinese-v*.zip` and extract it into the game root folder, overwriting `BepInEx\plugins\TBWSimplifiedChinese\`. No need to reinstall BepInEx or re-edit `BepInEx.cfg`; save data is unaffected.
- **Remove only this mod:** Delete `BepInEx\plugins\TBWSimplifiedChinese` from the game root folder.
- **Full uninstall (including BepInEx):** Delete `winhttp.dll`, `doorstop_config.ini`, `.doorstop_version`, `changelog.txt`, and the `BepInEx` folder from the game root folder.

---

## FAQ

<details>
<summary><strong>1. There is no <code>config</code> folder or <code>BepInEx.cfg</code> inside <code>BepInEx</code>.</strong></summary>

Check these four common causes:
1. **Extra wrapper folder:** Verify `winhttp.dll` is directly next to `Tactical Breach Wizards.exe`, not nested inside `BepInEx_win_x64_xxx\`.
2. **Haven't launched the game yet:** Run the game once to the main menu and exit so BepInEx generates `config\BepInEx.cfg`.
3. **Wrong BepInEx build:** Make sure you installed **BepInEx 5.4.x `win_x64`**, not `BepInEx 6` or `x86`.
4. **Linux / Steam Deck:** Make sure Steam Launch Options includes `WINEDLLOVERRIDES="winhttp=n,b" %command%`.

</details>

<details>
<summary><strong>2. I opened a file, but there is no <code>[Chainloader]</code> or <code>HideManagerGameObject</code>.</strong></summary>

A genuine **BepInEx 5.4.x** `BepInEx.cfg` always generates `[Chainloader]` near the top (lines 9–17). If you don't see it:
1. **Wrong file:** Check that you did not open `doorstop_config.ini` (contains `[General]` / `[UnityMono]`) or `com.tbw.simplifiedchinese.cfg` (contains `[General]` / `[Diagnostics]`).
2. **Bracket/search mismatch:** Search using plain ASCII `[Chainloader]` or `HideManagerGameObject` (not full-width brackets like `【Chainloader】`).
3. **Wrong BepInEx version:** Confirm the archive from Step 2 is `BepInEx_win_x64_5.4.x.zip`.

</details>

<details>
<summary><strong>3. Double-clicking <code>BepInEx.cfg</code> doesn't open it, or I can't see <code>.cfg</code>.</strong></summary>

- `.cfg` files are plain text: **right-click → Open with → Notepad** (or pick "Choose another app" → Notepad).
- Windows hides known file extensions by default; inside `BepInEx\config\`, the file named `BepInEx` is `BepInEx.cfg`.

</details>

<details>
<summary><strong>4. The game is still in English / partially untranslated / <code>F9</code> does nothing.</strong></summary>

1. Re-open `BepInEx\config\BepInEx.cfg` and verify `HideManagerGameObject = true` was saved (`Ctrl+S`).
2. Make sure Step 4 used `TBWSimplifiedChinese-v*.zip` (not GitHub's `Source code` archive) and that `BepInEx\plugins\TBWSimplifiedChinese\` contains `TBWSimplifiedChinese.dll`, `fonts\`, and `translations\`.
3. To report missing lines, temporarily enable `LogUntranslated = true` under [Plugin Configuration](#plugin-configuration-advanced) and attach `untranslated.log` to an issue.

</details>

<details>
<summary><strong>5. Does this touch save files or Steam achievements?</strong></summary>

No. It does not modify game `.exe` binaries, `.assets` files, or saves, and does not interfere with Steam achievement logic. Removing it restores the unmodified game.

</details>

---

## Previews

- **Main Menu (Bold UI + Terminal Sans):**  
  ![Main Menu Preview](screenshots/main_menu.png)
- **Dialogue — Typewriter Font (*LXGW Marker Gothic Regular*):**  
  ![Typewriter Dialogue Preview](screenshots/dialogue_typewriter.png)
- **Dialogue — Plain Font (*Sarasa UI SC SemiBold*):**  
  ![Plain Dialogue Preview](screenshots/dialogue_plain.png)
- **Tactical Combat HUD (abilities, cost badges, tooltips, turn phase guide):**  
  ![Combat HUD Preview](screenshots/combat_hud.png)
- **Level End Summary (zone-clear banner, objectives, and stats):**  
  ![Level End Summary Preview](screenshots/level_end.png)
- **Gameplay Options (live `语言：简体中文` & `对话字体` toggles):**  
  ![Gameplay Options Preview](screenshots/gameplay_options.png)

---

## Highlights

- **Complete Coverage:** All **149 Ink dialogue scripts** (`3,171` dialogue and choice segments), **3,115 static entries** (UI, abilities, perks, statuses, tutorials, developer commentary, polaroids, and levels), and **522 ordered dynamic regex rules** (HUD, tooltips, combat logs, procedural enemy names, and objectives).
- **Role-Matched Bundled Chinese Fonts:** Bundles 4 **SIL OFL 1.1** Simplified Chinese typefaces (*Glow Sans SC Condensed/Normal Bold*, *LXGW Marker Gothic Regular*, *Sarasa UI SC SemiBold*) matched to the game's original typography, with live in-game dialogue font switching.
- **CJK Typewriter Cadence:** Reveals Simplified Chinese character-by-character inside `SpeechBubble` and `WordByWordText` with punctuation pauses, balanced typing audio, and zero stray ASCII spaces.
- **In-Place Ending Credits Overlays:** Renders procedural feathered gradient patches and native `TextMeshProUGUI` Chinese text over the 8 narrative ending illustrations whose English text is baked into `Texture2D` artwork — zero original game artwork redistributed, with live `F9` toggle.
- **Layout & Alignment Polish:** Normalizes CJK display font baselines to prevent `Outfits` header overlap and dynamically anchors conspiracy board bio stickers to their matching Chinese phrases.
- **Live Language Toggle:** Switch EN ↔ ZH anytime via **Options → Gameplay Options** or **`F9`**.

---

## Developer & Build Info

This section is for contributors editing translations, inspecting the architecture, or building from source.

### Plugin Configuration (Advanced)

Stored in `<GameDir>\BepInEx\config\com.tbw.simplifiedchinese.cfg` (separate from `BepInEx.cfg` edited in Step 3):

```ini
[General]
Language = zh-CN
ToggleHotkey = F9

[Diagnostics]
LogUntranslated = false
```

Set `LogUntranslated = true` temporarily to log unseen (`[MISS]`) or partially translated (`[PARTIAL]`) active-UI English strings to `<GameDir>\BepInEx\plugins\TBWSimplifiedChinese\untranslated.log` (merged across sessions without wiping prior entries).

<details>
<summary><strong>Technical Specs, Font Roles & Architecture</strong></summary>

- **Target Runtime:** *Tactical Breach Wizards* (Unity `2019.4.41f1` x64 Mono), C# 5.0 / BepInEx 5 / Harmony.
- **Translation Payload:**
  - `translations/ink/`: **149** Ink JSON scripts (`3,171` dialogue and choice segments).
  - `translations/strings.json`: **3,115** static entries (`3,144` runtime exact keys after `\r\n`/`\r` normalization; `0` case-insensitive collisions).
  - `translations/patterns.json`: **522** ordered `.NET` regex rules (paired with compositional outer-tag/speaker peeling and depth-limited recursive capture translation).
  - `src/CreditsImageOverlay.cs`: **55** procedural feathered bilinear-gradient patches and **3** clipped circular annuli across the **8** narrative ending sprites (`credits_rion_reactor`, `credits_rion_chapel`, `credits_dall_front`, `credits_dall_leader`, `credits_jen_agency`, `credits_jenBanks_agency`, `credits_banks_deathcare`, `credits_jen_search`), with `preserveAspect` rect fitting, `CanvasGroup.alpha` sync, and `_` glyph preloading for TMP 2.x `<s>` strikethroughs.
- **Bundled Font Roles (`fonts/`, see `fonts/LICENSE.txt`):** Built as `72pt` (`8px` padding) `SDFAA` dynamic `2048x2048` multi-atlas `TMP_FontAsset`s (with Windows OS fallbacks and legacy `UnityEngine.UI.Text` fallback):
  - **BoldUI (`theboldfont*` / `The Bold Font*`):** `tbw_ui_bold.otf` — *Glow Sans SC Condensed Bold v0.93* (`0.90x`)
  - **HeavyDisplay (`Archivo-Black*`):** `tbw_display_heavy.otf` — *Glow Sans SC Normal Bold v0.93* (`0.94x`)
  - **Typewriter (`atwriter*`, `Sitka*`):** `tbw_typewriter.ttf` — *LXGW Marker Gothic Regular v1.012* (`1.02x`)
  - **TacticalSans (`Bahnschrift*`, `OpenSansRegular`, `LiberationSans`, global fallback):** `tbw_tactical_sans.ttf` — *Sarasa UI SC SemiBold v1.0.44*
  - Configures `FilterMode.Bilinear`, `anisoLevel = 4`, and per-role fallback material caps (`_FaceDilate`, `_WeightBold`, `_Sharpness`, `UNDERLAY_ON`, `OUTLINE_ON`, `GLOW_ON`) via `TMP_MaterialManager.GetFallbackMaterial`.
- **CJK Typewriter:** 1-character tokenization in `SpeechBubble` and `WordByWordText`, `0.56x` per-character delay, punctuation pauses (`，；。！？：……`), every-2nd-character audio throttling, and `<alpha=#00>` hidden-tail tag stripping.
- See [`docs/ARCHITECTURE.md`](docs/ARCHITECTURE.md), [`docs/CONTRIBUTING.md`](docs/CONTRIBUTING.md), and [`GLOSSARY.md`](GLOSSARY.md) for full details.

</details>

<details>
<summary><strong>Repository Layout</strong></summary>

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
│   ├── ARCHITECTURE.md          # Plugin hooks, font fallback, overlays & Ink/UI design
│   └── CONTRIBUTING.md          # Editing translations & updating after game patches
├── fonts/                       # Bundled SIL OFL 1.1 Simplified Chinese fonts
│   ├── LICENSE.txt              # Font credits and SIL OFL 1.1 license text
│   ├── tbw_ui_bold.otf          # Glow Sans SC Condensed Bold
│   ├── tbw_display_heavy.otf    # Glow Sans SC Normal Bold
│   ├── tbw_typewriter.ttf       # LXGW Marker Gothic Regular
│   └── tbw_tactical_sans.ttf    # Sarasa UI SC SemiBold
├── screenshots/                 # Project preview screenshots
├── src/                         # C# 5.0 BepInEx/Harmony plugin source
│   ├── Plugin.cs
│   ├── FontPatch.cs
│   ├── TranslationManager.cs
│   ├── TextAndInkPatches.cs
│   ├── OptionsUiPatch.cs
│   └── CreditsImageOverlay.cs   # Runtime procedural overlays for 8 ending illustrations
├── scripts/                     # Build, validation, audit, extraction, and assembly tools
│   ├── build_plugin.ps1
│   ├── package_release.ps1
│   ├── validate_ink.ps1
│   ├── audit_coverage.ps1       # Real-DLL coverage & reflection audit (591 checks)
│   ├── extract_assets.py
│   ├── extract_code_strings.ps1
│   ├── build_and_validate_translations.py
│   └── translate_workflow.py
├── translated/                  # Chunked source translations (Ink & UI/data)
│   ├── ink_chunks/
│   └── ui_chunks/
└── translations/                # Runtime translation assets deployed with the DLL
    ├── strings.json
    ├── patterns.json
    └── ink/
```

</details>

<details>
<summary><strong>Build, Validate & Package (From Source)</strong></summary>

Requires:
- Steam installation of *Tactical Breach Wizards* (with `BepInEx 5`)
- Windows .NET Framework 4.x `csc.exe` (`C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`)
- PowerShell 5.1+
- Python 3.8+ (standard library only for extraction/assembly scripts)

Run from the repository root:

```powershell
# Compile and deploy (optional: -GameDir "<path>", -SkipDeploy for build\ only)
powershell -ExecutionPolicy Bypass -File .\scripts\build_plugin.ps1

# Validate 149 Ink scripts, 3,115 static strings (0 CI collisions), and 522 .NET regexes
powershell -ExecutionPolicy Bypass -File .\scripts\validate_ink.ps1

# Run exhaustive real-DLL coverage and reflection audit (591 checks)
powershell -ExecutionPolicy Bypass -File .\scripts\audit_coverage.ps1

# Build, validate, and package a drop-in archive (build\TBWSimplifiedChinese-v<version>.zip + .sha256)
powershell -ExecutionPolicy Bypass -File .\scripts\package_release.ps1
```

</details>

---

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
