# Architecture Overview

*Tactical Breach Wizards* runs on **Unity 2019.4.41f1 (x64 Mono)** (`Assembly-CSharp.dll`). Its UI and dialogue text are rendered almost exclusively through **TextMeshPro (`TMPro.TextMeshProUGUI` / `TMPro.TextMeshPro`)**, with 148 TMP fields vs. 1 legacy `UnityEngine.UI.Text` field in `Assembly-CSharp.dll`. Narrative dialogue uses **Ink (`Ink-Libraries.dll`, `inkVersion: 20`)** stored as 149 JSON `TextAsset`s inside `sharedassets0.assets`.

## 1. Bootstrap & BepInEx Lifecycle (`Plugin.cs`)

- **Plugin Identity:** `com.tbw.simplifiedchinese` (`BaseUnityPlugin`).
- **`HideManagerGameObject = true`:** Because the game uses Unity's New Input System (`InputSystem..cctor`), BepInEx initializes early before Scene 0 finishes loading. Setting `HideManagerGameObject = true` in `BepInEx.cfg` preserves the `BepInEx_Manager` GameObject so `Start()`, `Update()`, `SceneManager.sceneLoaded`, and coroutines (`DeferredSceneRefresh`) run reliably.
- **Live Switching:** `Plugin.ToggleLanguage()` flips `LanguageConfig` between `zh-CN` and `en`, saves `com.tbw.simplifiedchinese.cfg`, and invokes `RefreshAllActiveText()` + `OptionsUiPatch.RefreshAllPanels()`.

## 2. Role-Matched Dynamic CJK Font Fallback (`FontPatch.cs`)

The bundled TMP SDF fonts (`atwriter SDF`, `OpenSansRegular SDF`, `Archivo-Black SDF`, `Bahnschrift-Regular SDF`, `theboldfont SDF`, `Sitka SDF`, `LiberationSans SDF`, plus shadowed/outlined/embossed variants) only contain Latin glyphs. Rather than overwriting them (which would break inline `<sprite=...>` tags and numeric/icon formatting), `FontPatch` builds persistent dynamic multi-atlas SDF fallback fonts for four distinct visual roles (`FontRole`):

1. **Role Routing & Bundled Font Discovery (`fonts/`):**
   - **`HeavyDisplay`** (`Archivo-Black*`): `fonts/tbw_display_heavy.otf` (*Glow Sans SC Normal Bold* v0.93, `boldStyle = 0.04`, `boldSpacing = 2.0`), fallback chain `[HeavyDisplay, BoldUI, TacticalSans]`.
   - **`BoldUI`** (`theboldfont*` / `The Bold Font*`): `fonts/tbw_ui_bold.otf` (*Glow Sans SC Condensed Bold* v0.93, `boldStyle = 0.04`, `boldSpacing = 2.0`), fallback chain `[BoldUI, TacticalSans]`.
   - **`Typewriter`** (`atwriter*`, `Sitka*`): `fonts/tbw_typewriter.ttf` (*LXGW Marker Gothic Regular* v1.012, `1.02x` face scale, `boldStyle = 0.22`, `boldSpacing = 3.0`), fallback chain `[Typewriter, TacticalSans]`.
   - **`TacticalSans`** (`Bahnschrift*`, `OpenSansRegular SDF`, `LiberationSans SDF`, and global fallback): `fonts/tbw_tactical_sans.ttf` (*Sarasa UI SC SemiBold* v1.0.44, `boldStyle = 0.22`, `boldSpacing = 3.0`), chain `[TacticalSans]`.
   - Falls back to OS fonts via `Font.GetPathsToOSFonts()`, `%WINDIR%\Fonts`, and `Font.CreateDynamicFontFromOSFont(...)` if any bundled file is missing or rejected.
2. **Tiered Creation (`HideFlags.HideAndDontSave`):**
   - **Tier 1:** `new Font(path)` → `TMP_FontAsset.CreateFontAsset(font, 72, 8, GlyphRenderMode.SDFAA, 2048, 2048, AtlasPopulationMode.Dynamic, true)` (`GradientScale = 9`, `FilterMode.Bilinear`, `TextureWrapMode.Clamp`, `anisoLevel = 4`).
   - **Tier 2:** `Font.CreateDynamicFontFromOSFont(...)` combined with Harmony prefixes on `UnityEngine.TextCore.LowLevel.FontEngine.LoadFontFace` redirecting each tracked sentinel `Font` to its corresponding font file via `Dictionary<Font, string>`.
3. **Styled Material Parity, Atlas Filtering & Attachment:**
   - Validates `TryAddCharacters(...)` at startup, attaches `TacticalSans` to `TMP_Settings.fallbackFontAssets`, and attaches role-ordered fallback chains to `TMP_Settings.defaultFontAsset` and every loaded `TMP_FontAsset`.
   - `TMP_FontAsset.SetupNewAtlasTexture` postfix configures `FilterMode.Bilinear`, `TextureWrapMode.Clamp`, and `anisoLevel = 4` on every dynamically generated multi-atlas page.
   - When `TMP_Settings.matchMaterialPreset` is enabled (the game default), `TMP_MaterialManager.GetFallbackMaterial` postfixes (both 2-arg and 3-arg overloads) copy atlas metrics and invoke `TuneMaterialForRole`: zeroing `_WeightNormal`, applying role-safe `_WeightBold`, clamping `_FaceDilate` (`[-0.01, 0.03]` for `Typewriter` to keep Marker Gothic's strokes crisp; `[-0.02, 0.02]` for `HeavyDisplay`; `[-0.02, 0.03]` for `BoldUI`; `[-0.01, 0.03]` for `TacticalSans`), capping `_Sharpness <= 0`, `_UnderlayDilate <= 0.50–0.55`, and `_OutlineWidth <= 0.12–0.14`. When `matchMaterialPreset` is disabled, `BuildMaterialStyleKey` + `CopyEffectProperties` mirror `UNDERLAY_ON`, `OUTLINE_ON`, and `GLOW_ON` onto cached per-role styled fallback variants.
   - Hooks `FontManager.Awake`, `TextMeshFontAssigner.AssignFont` (calling `tm.ForceMeshUpdate(true, true)` in Chinese mode so toggling `对话字体：打字机` ↔ `普通` updates live bubbles immediately), and `SceneManager.sceneLoaded`.
4. **Legacy UI:** Creates a dynamic `UnityEngine.Font` fallback (`Microsoft YaHei` / `DengXian` / `SimHei` / `SimSun`) for `UnityEngine.UI.Text`.

## 3. Translation Lookup & Original-Text Retention (`TranslationManager.cs`)

- **Lookup Pipeline (`TryLookupSingle` & `TryTranslateMixedCjk`, `MaxLookupDepth = 6`):**
  1. Exact match (`strings.json`, `StringComparer.Ordinal`) plus `\r\n` → `\n` and standalone `\r` normalized keys.
  2. Leading/trailing whitespace trimming with whitespace restoration (`_exactMap` / `_ciMap`).
  3. Case-insensitive match (`StringComparer.OrdinalIgnoreCase`).
  4. Ordered `.NET` compiled regex rules (`patterns.json`) using `ApplyPatternWithCaptureTranslation` to recursively translate matched capture groups (`depth + 1`), while skipping hex colors, CSS/TMP color names (`_skipCaptureTokens`), tag-only tokens, build date stamps (`^20\d\d-\d\d-\d\d`), and self-referential captures (`raw == norm`).
  5. Decoration & compound handling (`TryTranslateStatusVerbosePair`, `TryTranslateWithDecorations`): balanced outer rich-text tag peeling (`TryStripBalancedOuterTag`), horizontal multi-`<sprite>` stat bar splitting (`TryTranslateMultiSpriteRow`, before `_taggedLabelWithSpaceRegex`), trailing-space skill label peeling (`_taggedLabelWithSpaceRegex` capped at `[^<>]*$`), comma-separated `AbilityButton` cost/gain clause splitting (`TryLookupCostClauseList`), and leading inline `<sprite>`/`<space>`/`<voffset>`/`<pos>` tag peeling (`_leadingInlineTagRegex`).
  6. Multi-line line-by-line fallback (`TryTranslateMultiline` with `TryTranslateLineWithDanglingTags` peeling newline-split `<color>`/`<b>`/etc. tags on Perks cards) when `\n` is present.
  7. Mixed CJK + English handling (`TryTranslateMixedCjk`): cleanly translates appended suffixes (`" [move on]"` → `" [继续]"`, `": done"`, `": N left"`), mixed `Costs`/`消耗` & `Gain`/`获得` badges, `StatusItem` `verboseFormat` pairs, and mixed multiline blocks without recording prose containing `"Mac-10"`/`"HUD"` as untranslated.
- **Re-entrancy & Live EN/ZH Restoration:**
  - `[ThreadStatic] SuppressHook` prevents recursion during refreshes.
  - `ConditionalWeakTable<UnityEngine.Object, string>` caches each text component's original English string so pressing `F9` or toggling in Gameplay Options cleanly restores original English text without scene reload.
  - Strings containing `<alpha=#00>` (used internally by `SpeechBubble` progressive character fade) or lacking ASCII letters outside tags (`HasAsciiLettersOutsideTags`) are skipped immediately.

## 4. Ink Dialogue, Universal Text & Typewriter Patches (`TextAndInkPatches.cs`)

- **Ink Swapping:**
  - `ConversationManager.StartDialog` Prefix temporarily substitutes `ConversationManager.dialogJSON` with a transient `TextAsset` holding the translated Ink JSON from `translations/ink/<name>.json` (restoring the original asset in Postfix).
  - `Ink.Runtime.Story(string)` constructor Prefix acts as a secondary safeguard when loading from `dialogFileName`.
- **CJK Typewriter Cadence:**
  - `SpeechBubble.SetText` Postfix re-tokenizes CJK text (`TokenizeCjkForTypewriter`) into single Chinese characters (preserving opening/closing quotes, pairs like `——`/`……`, trailing punctuation, rich-text tags via a `pending` prefix buffer, and `NewLine`/`<br>`) without appending ASCII `" "` spaces in `SpeechBubble.GenerateText` and stripping `<color>`/`<alpha>` tags from the hidden tail after `<alpha=#00>`.
  - `SpeechBubble.Update` Prefix/Postfix & `SoundManager.PlaySound` Prefix throttle typing audio to every 2nd character (~10 blips/s), scale per-character delay by `0.56x` to match English total line duration (~17.8 CJK tokens vs ~10.0 EN words), and add Chinese punctuation pauses (`……`/`。！？：` and `，；`).
  - `WordByWordText.Initialise`/`Update`/`GetApproximateDuration` use public+nonpublic reflection (`AnyInstance`) so public `WordByWordText` fields (`words`, `text`, `eventualText`, `timeBetweenWords`) resolve reliably, normalize `linebreakPlaceholder` vs `\n`, strip synthetic trailing `" "` separators, apply the same 1-char cadence and punctuation pause timing, and scale `GetApproximateDuration` accordingly.
- **UI, Tooltips & Nested SubMesh Isolation:**
  - Hooks `TMP_Text.text` setter, `TMP_Text.SetText` overloads, `TextMeshProUGUI.Awake`/`OnEnable`, `TextMeshPro.Awake`/`OnEnable`, `UnityEngine.UI.Text.text` setter / `OnEnable`, and `MainMenuButton.ContextMessage` / `MetaMenuButton.ContextMessage` getters.
  - `SanitizeSubMeshArray<TSub>` runs on `Awake`, `OnEnable`, and `RefreshTmpText` for both `TextMeshProUGUI` (`TMP_SubMeshUI`) and `TextMeshPro` (`TMP_SubMesh`) to strip foreign submesh references stolen from nested child `TMP_Text` components (e.g. `LevelEndStatItem.nameText` claiming `valueText`/`badgeText` submeshes, which previously wiped CJK fallback meshes during `AppearanceRoutine` activation).

## 5. In-Game Options Integration (`OptionsUiPatch.cs`)

- `GameplayOptionsPanel.Awake` Postfix clones `readableFontButton` into `LanguageToggleButton` inside the panel's `VerticalLayoutGroup` (with `RectTransform` shifting fallback if no `LayoutGroup` exists), binds `Plugin.ToggleLanguage()` + `UpdatePanel()`, and updates label (`语言：简体中文` / `Language: English`) and hover context tooltip in `GameplayOptionsPanel.UpdatePanel` Postfix.
