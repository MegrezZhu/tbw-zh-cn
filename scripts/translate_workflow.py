import os
import json
import glob

WS = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
GLOSSARY = os.path.join(WS, "GLOSSARY.md")
INK_IN_DIR = os.path.join(WS, "extracted", "ink_chunks")
INK_OUT_DIR = os.path.join(WS, "translated", "ink_chunks")
UI_IN_DIR = os.path.join(WS, "extracted", "ui_chunks")
UI_OUT_DIR = os.path.join(WS, "translated", "ui_chunks")
FORMAT_IN = os.path.join(WS, "extracted", "code_format_candidates.json")
PATTERNS_OUT = os.path.join(WS, "translations", "patterns.json")

os.makedirs(INK_OUT_DIR, exist_ok=True)
os.makedirs(UI_OUT_DIR, exist_ok=True)


def is_valid_ink_output(in_path, out_path):
    if not os.path.exists(out_path):
        return False
    try:
        src = json.load(open(in_path, "r", encoding="utf-8"))
        dst = json.load(open(out_path, "r", encoding="utf-8"))
        if not isinstance(dst, dict):
            return False
        return all(item["id"] in dst and isinstance(dst[item["id"]], str) and len(dst[item["id"]].strip()) > 0 for item in src)
    except Exception:
        return False


def is_valid_ui_output(in_path, out_path):
    if not os.path.exists(out_path):
        return False
    try:
        src = json.load(open(in_path, "r", encoding="utf-8"))
        dst = json.load(open(out_path, "r", encoding="utf-8"))
        if not isinstance(dst, dict):
            return False
        return all(item["text"] in dst and isinstance(dst[item["text"]], str) and len(dst[item["text"]]) > 0 for item in src)
    except Exception:
        return False


def build_ink_prompt(in_path, out_path):
    name = os.path.basename(in_path)
    return f"""Translate Ink dialogue chunk {name} into Simplified Chinese.

1. Read `{GLOSSARY}` and `{in_path}` using `read_file`.
2. For each item in `{in_path}` (`id`, `script`, `tag`, `is_choice`, `text`):
   - Translate `text` into natural, witty, idiomatic Simplified Chinese matching Tactical Breach Wizards' dry tactical-comedy tone and following `{GLOSSARY}` strictly.
   - Use `tag` (speaker tag like `zan`, `jen`, `necro`, `priest`, `druid`, `liv`, `dog`, `stage`, `radio`) and `script` name for speaker voice and context (`is_choice=true` means a player dialogue choice button, keep concise and punchy).
   - STRICTLY preserve all markup/control tags verbatim: `<i>`, `</i>`, `<b>`, `</b>`, `<br>`, `<color=...>`, `</color>`, `<sprite=...>`, `NewLine`, `\\n`, etc. Do NOT prepend `^`.
   - Use Simplified Chinese full-width punctuation (`，。！？：；……“”（）`).
   - Do NOT skip any `id` or leave English prose untranslated (except deliberate acronyms/proper terms like `DSR` if appropriate, or `<i>Boff.</i>` style dog barks translated naturally e.g. `<i>汪。</i>` followed by translated parenthetical).
3. Write a single UTF-8 JSON object mapping each `id` to its translated string (`{{"id": "译文", ...}}`) to `{out_path}` using `write_file`.
4. Run a quick python validation command to verify `{out_path}` is valid UTF-8 JSON containing 100% of `id`s from `{in_path}` with non-empty string values and balanced `<i>`/`<b>`/`<color>` tags. Fix any issue before finishing.
5. Call `finish` with a brief status summary."""


def build_ui_prompt(in_path, out_path):
    name = os.path.basename(in_path)
    return f"""Translate UI/Gameplay/Data chunk {name} into Simplified Chinese.

1. Read `{GLOSSARY}` and `{in_path}` using `read_file`.
2. For each item in `{in_path}` (`text`, `sources`):
   - Translate `text` into concise, accurate Simplified Chinese following `{GLOSSARY}`.
   - Pay attention to `sources` (e.g. `TextMeshProUGUI`, `AbilitySO`, `StatusData`, `ClassData`, `CharacterPerk`, `TileSpriteConfig`, `StreamingAssets`, `Code:...`).
   - Keep UI labels, button captions, status names, and tooltips concise so they fit cleanly in UI boxes without clipping.
   - STRICTLY preserve all tags and placeholders verbatim: `<color=...>`, `</color>`, `<COLOR=...>`, `<i>`, `</i>`, `<b>`, `</b>`, `<br>`, `<sprite=...>`, `\\n`, `\\r`, `{{0}}`, `{{1}}`. Preserve meaningful leading/trailing spaces (e.g., `"Gameplay UI: "`, `" to spend"`).
   - If an entry is clearly an internal code/asset identifier that has no player-facing meaning (e.g., `user.Alive()`, `dir set to null`, `PoliceOfficeTileset`, a single code symbol or regex), keep its original string unchanged as the value so nothing breaks. Translate ALL player-facing UI, abilities, perks, statuses, objectives, tips, level/mission titles, map labels, tutorials, credits headers, and patch-note/feedback text.
3. Write a single UTF-8 JSON object mapping each exact original `"text"` key to its translated string value (`{{"original": "译文", ...}}`) to `{out_path}` using `write_file`.
4. Run a quick python validation command to verify `{out_path}` is valid UTF-8 JSON and contains 100% of `"text"` keys from `{in_path}` as non-empty strings. Fix any issue before finishing.
5. Call `finish` with a brief status summary."""


def build_patterns_prompt():
    return rf"""Author dynamic regex translation rules in `{PATTERNS_OUT}` for Tactical Breach Wizards.

1. Read `{GLOSSARY}` and `{FORMAT_IN}` (all 407 dynamic format/concat code references) using `read_file`. (If `{FORMAT_IN}` is slightly long, read it in two slices `1-220` and `221-410`.)
2. Create an ordered JSON array of `.NET System.Text.RegularExpressions.Regex` rules (`[{{"pattern": "...", "replacement": "..."}}, ...]`) covering EVERY player-facing dynamic string pattern formed by `string.Format`, `String.Concat`, or `StringBuilder` in `{FORMAT_IN}`!
   Important rules:
   - Order rules from MOST SPECIFIC to MOST GENERAL!
   - Use `^` and `$` anchors where appropriate; use `\s*` or `\r?\n` flexibly where multiline text occurs.
   - Use `.NET` capture replacement syntax (`$1`, `$2`, `$3`, NOT `\1`).
   - Remember `TranslationManager` runs regex rules AFTER exact dictionary lookup, and on captured sub-arguments (`$1`, etc.) we can also match specific words or translate common suffixes/prefixes cleanly.
   - Make sure to include ALL Options & HUD dynamic strings:
     - `Screenshake: enabled` / `disabled`
     - `Laser sights: red` / `white`
     - `Dialog font: typewriter` / `plain`
     - `Gameplay UI: auto` / `recommended` / `large`
     - `Developer Commentary: enabled` / `disabled` (note IL had both `: ` and ` : `)
     - `Confirm End Turn: Yes` / `No`, `Confirm Skip Dialog: Yes` / `No`
     - `Difficulty: ...`, `Version ...`, `turn <color=white>(\d+)</color>`
     - `Your team has\n<color=#00E37D>(\d+)</color> unused (.+)`
     - `Costs ...`, `UsesPerTurn`, `UsesPerLevel`, `(\d+)/(\d+) Perks`, `(\d+) / (\d+) XP`, `Level (\d+)`
     - `<color=white>Refund Perk</color> (\d+) available`
     - `Defenestrate at least (\d+)% of the hostiles you take out`, `currently (\d+)%`, `Extinguish at least (\d+) signal flares \((\d+) done\)`, and ALL `ConfidenceGoal` / `LevelObjective` dynamic format strings in `{FORMAT_IN}`!
     - `MapConnectionCountButton`, `MapManager` (`<color=green>X</color> Connection(s) left to make`, `item(s) unread`), `CommentaryPlayerBox` (`Commentary: ...`, `... Remaining`, `... Image ...`), `DialogSettingsPanel` (`Auto-Advance ...`, `<color=white>Speed</color> ...`), `SaveSlotsPanel` (`Delete ... save slot?`), `MainMenuButton` (`(.+) - Confirm\?`), `AbilitySO` (`... >NEW!</color>`), `Deploy ...`, `Act (\d+)`, `Remaining`, etc.
   - Do NOT write overly broad catch-all patterns that could corrupt unrelated strings or numbers.
3. Write `{PATTERNS_OUT}` using `write_file`.
4. Run a python script AND a quick PowerShell `[regex]::new($p)` check to verify:
   - `{PATTERNS_OUT}` is valid UTF-8 JSON array of `{{"pattern", "replacement"}}` objects.
   - Every regex compiles cleanly in `.NET System.Text.RegularExpressions.Regex`.
   - Test sample inputs (`"Gameplay UI: auto"`, `"Dialog font: typewriter"`, `"Version 2025-04-24-Grapefruit"`, `"Defenestrate at least 50% of the hostiles you take out"`) against the .NET regexes.
5. Call `finish` with the rule count and validation result."""


phase("Phase 1: Translate 18 Ink dialogue chunks")
ink_files = sorted(glob.glob(os.path.join(INK_IN_DIR, "chunk_*.json")))
pending_ink = [
    p for p in ink_files
    if not is_valid_ink_output(p, os.path.join(INK_OUT_DIR, os.path.basename(p)))
]
log(f"Ink chunks total={len(ink_files)}, pending={len(pending_ink)}")

BATCH = 6
for i in range(0, len(pending_ink), BATCH):
    batch = pending_ink[i:i + BATCH]
    await parallel(batch, lambda p: agent(
        build_ink_prompt(p, os.path.join(INK_OUT_DIR, os.path.basename(p))),
        schema={"type": "string"},
        role=f"Translate {os.path.basename(p)}",
        model="flash",
    ))

phase("Phase 2: Translate 17 UI/Gameplay/Data chunks")
ui_files = sorted(glob.glob(os.path.join(UI_IN_DIR, "ui_chunk_*.json")))
pending_ui = [
    p for p in ui_files
    if not is_valid_ui_output(p, os.path.join(UI_OUT_DIR, os.path.basename(p)))
]
log(f"UI chunks total={len(ui_files)}, pending={len(pending_ui)}")

for i in range(0, len(pending_ui), BATCH):
    batch = pending_ui[i:i + BATCH]
    await parallel(batch, lambda p: agent(
        build_ui_prompt(p, os.path.join(UI_OUT_DIR, os.path.basename(p))),
        schema={"type": "string"},
        role=f"Translate {os.path.basename(p)}",
        model="flash",
    ))

phase("Phase 3: Author dynamic regex patterns.json")
if not os.path.exists(PATTERNS_OUT):
    res_pat = await agent(
        build_patterns_prompt(),
        schema={"type": "string"},
        role="Author dynamic regex patterns",
        model="flash",
    )
    log("Patterns result:", res_pat)

done_ink = sum(1 for p in ink_files if is_valid_ink_output(p, os.path.join(INK_OUT_DIR, os.path.basename(p))))
done_ui = sum(1 for p in ui_files if is_valid_ui_output(p, os.path.join(UI_OUT_DIR, os.path.basename(p))))
log(f"Translation workflow complete: Ink {done_ink}/{len(ink_files)}, UI {done_ui}/{len(ui_files)}, patterns={os.path.exists(PATTERNS_OUT)}")
