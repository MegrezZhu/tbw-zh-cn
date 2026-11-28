# Contributing & Updating Translations

## Editing Existing Translations

- **Terminology:** Follow [`GLOSSARY.md`](../GLOSSARY.md) for all character names, factions, mechanics, and formatting conventions.
- **Formatting Rules:**
  - Preserve every Unity/TMP/Ink tag verbatim: `<color=...>`, `</color>`, `<i>`, `</i>`, `<b>`, `</b>`, `<br>`, `<sprite=...>`, `<alpha=...>`, `NewLine`, `\n`, `{0}`, `{1}`.
  - Keep intentional leading/trailing spaces on UI fragments (e.g., `" to spend"`, `"Costs "`).
  - Keep Ink JSON string entries free of leading `^` prefixes in chunk files (`translated/ink_chunks/*.json`); the assembly script adds `^` back automatically when building `translations/ink/*.json`.

### Quick Edit (Runtime Dictionaries)

- **UI / Static Strings:** Edit `translations/strings.json` directly (or edit `translated/ui_chunks/ui_chunk_*.json` and run `python scripts/build_and_validate_translations.py` if `extracted/` is present).
- **Dynamic Regex Rules:** Edit `translations/patterns.json` (ordered most-specific to most-general; uses `.NET` `$1`, `$2` capture groups).
- **Ink Dialogue:** Edit `translations/ink/<ScriptName>.json` directly (or edit `translated/ink_chunks/chunk_*.json` when `extracted/` is available).

After any edit, run validation and deploy:

```powershell
powershell -ExecutionPolicy Bypass -File .\scripts\validate_ink.ps1
powershell -ExecutionPolicy Bypass -File .\scripts\build_plugin.ps1
```

## Updating After a Game Patch

1. **Extract updated strings from the patched game:**
   ```powershell
   powershell -ExecutionPolicy Bypass -File .\scripts\extract_code_strings.ps1
   python .\scripts\extract_assets.py
   ```
   This populates `extracted/` (gitignored) with `ink_raw/`, `ink_strings.json`, `ink_chunks/`, `ui_chunks/`, `code_static_strings.json`, and `code_format_candidates.json`.
2. **Translate new or changed entries** in `translated/ink_chunks/`, `translated/ui_chunks/`, and `translations/patterns.json` (you can automate via `scripts/translate_workflow.py` or edit manually).
3. **Reassemble & validate:**
   ```powershell
   python .\scripts\build_and_validate_translations.py
   powershell -ExecutionPolicy Bypass -File .\scripts\validate_ink.ps1
   ```
4. **Build & deploy:**
   ```powershell
   powershell -ExecutionPolicy Bypass -File .\scripts\build_plugin.ps1
   ```
5. **Check missed runtime strings:** Temporarily set `LogUntranslated = true` in `<GameDir>\BepInEx\config\com.tbw.simplifiedchinese.cfg`, launch the game through the new menus/levels, and inspect `<GameDir>\BepInEx\plugins\TBWSimplifiedChinese\untranslated.log`.

## Licensing of Contributions

By submitting a pull request or contribution to this repository, you agree to license your changes under the applicable license for the files you modify (see the root [`LICENSE`](../LICENSE)):

- **Code & Tooling (`src/`, `scripts/`):** [MIT License](../LICENSES/MIT.txt)
- **Translations, Glossary & Documentation (`translations/`, `translated/`, `GLOSSARY.md`, `docs/`):** [Creative Commons Attribution-NonCommercial-ShareAlike 4.0 International (CC BY-NC-SA 4.0)](../LICENSES/CC-BY-NC-SA-4.0.txt)
