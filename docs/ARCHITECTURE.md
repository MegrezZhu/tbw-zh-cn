# Architecture Overview

*Tactical Breach Wizards* runs on **Unity 2019.4.41f1 (x64 Mono)** (`Assembly-CSharp.dll`). Its UI and dialogue text are rendered almost exclusively through **TextMeshPro (`TMPro.TextMeshProUGUI` / `TMPro.TextMeshPro`)**, with 148 TMP fields vs. 1 legacy `UnityEngine.UI.Text` field in `Assembly-CSharp.dll`. Narrative dialogue uses **Ink (`Ink-Libraries.dll`, `inkVersion: 20`)** stored as 149 JSON `TextAsset`s inside `sharedassets0.assets`.

## 1. Bootstrap & BepInEx Lifecycle (`Plugin.cs`)

- **Plugin Identity:** `com.tbw.simplifiedchinese` (`BaseUnityPlugin`).
- **`HideManagerGameObject = true`:** Because the game uses Unity's New Input System (`InputSystem..cctor`), BepInEx initializes early before Scene 0 finishes loading. Setting `HideManagerGameObject = true` in `BepInEx.cfg` preserves the `BepInEx_Manager` GameObject so `Start()`, `Update()`, `SceneManager.sceneLoaded`, and coroutines (`DeferredSceneRefresh`) run reliably.
- **Live Switching:** `Plugin.ToggleLanguage()` flips `LanguageConfig` between `zh-CN` and `en`, saves `com.tbw.simplifiedchinese.cfg`, and invokes `RefreshAllActiveText()` + `OptionsUiPatch.RefreshAllPanels()`.

## 2. Role-Matched Dynamic CJK Font Fallback (`FontPatch.cs`)

The bundled TMP SDF fonts (`atwriter SDF`, `OpenSansRegular SDF`, `Archivo-Black SDF`, `Bahnschrift-Regular SDF`, `theboldfont SDF`, `Sitka SDF`, `LiberationSans SDF`, plus shadowed/outlined/embossed variants) only contain Latin glyphs. Rather than overwriting them (which would break inline `<sprite=...>` tags and numeric/icon formatting), `FontPatch` builds persistent dynamic multi-atlas SDF fallback fonts for four distinct visual roles (`FontRole`):

1. **Role Routing & Bundled Font Discovery (`fonts/`):**
   - **`HeavyDisplay`** (`Archivo-Black*`): `fonts/tbw_display_heavy.otf` (*Glow Sans SC Condensed Heavy*), fallback chain `[HeavyDisplay, BoldUI, TacticalSans]`.
   - **`BoldUI`** (`theboldfont*` / `The Bold Font*`): `fonts/tbw_ui_bold.otf` (*Glow Sans SC Condensed ExtraBold*), fallback chain `[BoldUI, TacticalSans]`.
   - **`Typewriter`** (`atwriter*`, `Sitka*`): `fonts/tbw_typewriter.ttf` (*Xiangcui Dazijiti W35*, `1.04x` face scale), fallback chain `[Typewriter, TacticalSans]`.
   - **`TacticalSans`** (`Bahnschrift*`, `OpenSansRegular SDF`, `LiberationSans SDF`, and global fallback): `fonts/tbw_tactical_sans.ttf` (*Sarasa UI SC SemiBold*), chain `[TacticalSans]`.
   - Falls back to OS fonts via `Font.GetPathsToOSFonts()`, `%WINDIR%\Fonts`, and `Font.CreateDynamicFontFromOSFont(...)` if any bundled file is missing or rejected.
2. **Tiered Creation (`HideFlags.HideAndDontSave`):**
   - **Tier 1:** `new Font(path)` → `TMP_FontAsset.CreateFontAsset(font, 54, 6, GlyphRenderMode.SDFAA, 1024, 1024, AtlasPopulationMode.Dynamic, true)`.
   - **Tier 2:** `Font.CreateDynamicFontFromOSFont(...)` combined with Harmony prefixes on `UnityEngine.TextCore.LowLevel.FontEngine.LoadFontFace` redirecting each tracked sentinel `Font` to its corresponding font file via `Dictionary<Font, string>`.
3. **Styled Material Parity & Attachment:**
   - Validates `TryAddCharacters(...)` at startup, attaches `TacticalSans` to `TMP_Settings.fallbackFontAssets`, and attaches role-ordered fallback chains to `TMP_Settings.defaultFontAsset` and every loaded `TMP_FontAsset`.
   - `BuildMaterialStyleKey` + `CopyEffectProperties` mirror `UNDERLAY_ON`, `OUTLINE_ON` (including `_OutlineWidth > 0.001f`), and `GLOW_ON` parameters onto cached per-role styled fallback variants so shadows, outlines, and glows match the host font.
   - Hooks `FontManager.Awake`, `TextMeshFontAssigner.AssignFont` (calling `tm.ForceMeshUpdate(true, true)` in Chinese mode so toggling `对话字体：打字机` ↔ `普通` updates live bubbles immediately), `TMP_Text` setters, `OnEnable`, and `SceneManager.sceneLoaded`.
4. **Legacy UI:** Creates a dynamic `UnityEngine.Font` fallback (`Microsoft YaHei` / `DengXian` / `SimHei` / `SimSun`) for `UnityEngine.UI.Text`.

## 3. Translation Lookup & Original-Text Retention (`TranslationManager.cs`)

- **Lookup Pipeline (`TryLookupSingle`, depth-limited `MaxLookupDepth = 2`):**
  1. Exact match (`strings.json`, `StringComparer.Ordinal`) and `\r\n` → `\n` normalized match.
  2. Leading/trailing whitespace trimming with whitespace restoration (`_exactMap` / `_ciMap`).
  3. Case-insensitive match (`StringComparer.OrdinalIgnoreCase`).
  4. Ordered `.NET` compiled regex rules (`patterns.json`) using `ApplyPatternWithCaptureTranslation` to recursively translate matched capture groups (`depth + 1`), while skipping hex colors, CSS/TMP color names (`_skipCaptureTokens`), tag-only tokens, and build date stamps (`^20\d\d-\d\d-\d\d`).
  5. Outer rich-text tag peeling (`_outerTagRegex`) and trailing-space skill label peeling (`_taggedLabelWithSpaceRegex`, preserving `<color=...>` and trailing `<space=...>` affixes on `AbilityButton` labels) followed by recursive lookup on the inner text.
  6. Multi-line line-by-line fallback when `\n` is present.
- **Re-entrancy & Live EN/ZH Restoration:**
  - `[ThreadStatic] SuppressHook` prevents recursion during refreshes.
  - `ConditionalWeakTable<UnityEngine.Object, string>` caches each text component's original English string so pressing `F9` or toggling in Gameplay Options cleanly restores original English text without scene reload.
  - Strings containing `<alpha=#00>` (used internally by `SpeechBubble` progressive character fade) or lacking ASCII letters are skipped immediately.

## 4. Ink Dialogue, Universal Text & Typewriter Patches (`TextAndInkPatches.cs`)

- **Ink Swapping:**
  - `ConversationManager.StartDialog` Prefix temporarily substitutes `ConversationManager.dialogJSON` with a transient `TextAsset` holding the translated Ink JSON from `translations/ink/<name>.json` (restoring the original asset in Postfix).
  - `Ink.Runtime.Story(string)` constructor Prefix acts as a secondary safeguard when loading from `dialogFileName`.
- **CJK Typewriter Cadence:**
  - `SpeechBubble.SetText` Postfix re-tokenizes CJK text (`TokenizeCjkForTypewriter`) into 1–2 Chinese character groups + trailing punctuation while preserving rich-text tags and `NewLine`. `SpeechBubble.GenerateText` Prefix builds the revealed text without appending ASCII `" "` spaces between CJK tokens.
  - `WordByWordText.Initialise` translates `eventualText`, normalizes `linebreakPlaceholder` (`" <br> "`), tokenizes CJK cleanly, and `WordByWordText.Update` Postfix strips the trailing `" "` appended after non-ASCII tokens.
- **UI & Tooltips:** Hooks `TMP_Text.text` setter, `TMP_Text.SetText` overloads, `TextMeshProUGUI.OnEnable`, `TextMeshPro.OnEnable`, `UnityEngine.UI.Text.text` setter / `OnEnable`, and `MainMenuButton.ContextMessage` / `MetaMenuButton.ContextMessage` getters.

## 5. In-Game Options Integration (`OptionsUiPatch.cs`)

- `GameplayOptionsPanel.Awake` Postfix clones `readableFontButton` into `LanguageToggleButton` inside the panel's `VerticalLayoutGroup` (with `RectTransform` shifting fallback if no `LayoutGroup` exists), binds `Plugin.ToggleLanguage()` + `UpdatePanel()`, and updates label (`语言：简体中文` / `Language: English`) and hover context tooltip in `GameplayOptionsPanel.UpdatePanel` Postfix.
