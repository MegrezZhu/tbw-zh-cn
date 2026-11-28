import os
import re
import json
import glob
import struct
from collections import OrderedDict

DATA_DIR = os.environ.get(
    "TBW_DATA_DIR",
    r"C:\Program Files (x86)\Steam\steamapps\common\Tactical Breach Wizards\Tactical Breach Wizards_Data",
)
REPO_ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT_DIR = os.path.join(REPO_ROOT, "extracted")

ABILITY_CLASSES = {
    "AbilitySO", "_Abilities.HeavyGunnerShot", "Abduct", "AbsorbMildfire", "AbstractThrowDrone",
    "BeamAttack", "BlinkOutPrologue", "BlinkOutSurvive", "BreachDoor", "Broom",
    "CastMildfire", "CastMildfireInstant", "CenserSmash", "ChainPull", "ChapelMortar",
    "Charge", "ChaseMelee", "ConditionBeam", "ConeOverwatch", "CorrosionVine",
    "CrushHour", "CustomChainLightning", "DeathsDoor", "DeathsFloor",
    "DogBecomeHuman", "DogIntelBite", "DogPounce", "DruidAcidDart", "FalseProphet",
    "GhostShot", "HellClamp", "Incinerate", "LaunchMissiles", "LeaveCover",
    "LivChainShock", "LivQuickshot", "LivSwap", "MedicBeam", "MeleeOverwatch",
    "Move", "Overwatch", "PlantBomb", "PredictedAbilitySO", "PredictedCone",
    "PredictedDamageZone", "PredictedDroneActions", "PredictedMedicAttack",
    "PredictedMeleeAttack", "PredictedShootFromCover", "PredictedShootWizard",
    "PredictedThrowInstantGrenade", "PullAttack", "Reposition", "Resurrect",
    "RocketShot", "SayALine", "SealDoor", "SeerOverwatch", "SeerShot",
    "ShootWizard", "ShotgunDash", "SoundAlarm", "SpectralKevlar", "StealMana",
    "StormSpell", "StunShot", "Swap", "TakeCover", "ThrowCorpseGrenade",
    "ThrowCover", "ThrowCrowdGrenade", "ThrowDrone", "ThrowGrenade",
    "ThrowInstantGrenade", "ThrowPrologueGrenade", "ThrowProximityGrenade",
    "ThrowShieldDrone", "ThrowTapePlayer", "ThrowThrowable", "TimeBoost",
    "ToggleCoverHeight", "Transference", "TwitchShootWizard", "UseIntel",
    "UseInteractibleSO", "UseObjective", "WandShot", "WitchPunch", "WizardPreciseAbility",
}

PERK_CLASSES = {
    "Wizards.Perks.AbilityPerk", "Wizards.Perks.ArmourBoostPerk", "Wizards.Perks.HealthBoostPerk",
    "Wizards.Perks.IncreaseAbilityDamage", "Wizards.Perks.IncreaseAbilityKnockback",
    "Wizards.Perks.IncreaseAbilityUsesPerk", "Wizards.Perks.ProgressAddAbilityPerk",
    "Wizards.Perks.ProgressKnockbackPerk", "Wizards.Perks.PurchasableAbilityPerk",
    "Wizards.Perks.PurchasableCharacterPerk", "Wizards.Perks.RemoveAbilityManaCostPerk",
    "Wizards.Perks.SingleLevelAbilityPerk", "Wizards.Perks.SingleLevelAddAbilityPerk",
    "Wizards.Perks.SingleLevelCharacterPerk", "Wizards.Perks.SingleLevelKnockbackPerk",
    "Wizards.Perks.SpecialCharacterPerk", "Wizards.Perks.SpecialPerk",
    "Wizards.Perks.SpecialProgressPerk", "Wizards.Perks.StartingManaPerk",
}

TEXT_MB_CLASSES = ABILITY_CLASSES | PERK_CLASSES | {
    "StatusData", "Wizards.People.ClassData", "Wizards.TileSprite.TileSpriteConfig",
    "Wizards.SaveSystem.UnlockableChat", "Wizards.SaveSystem.UnlockableMission",
    "Wizards.SaveSystem.UnlockableCostume", "Wizards.SaveSystem.UnlockableFeature",
    "Wizards.SaveSystem.UnlockableCharacter", "Costume",
    "Wizards.Stages.StageListSO", "Wizards.Stages.LoadableStage",
    "Wizards.UI.MainMenuButton", "Wizards.UI.MetaMenuButton", "Wizards.UI.MainMenuPanel",
    "Wizards.UI.QuickPerksPanel", "QuickPerksButton", "WordByWordText",
    "CommitButton", "DialogueEndButton", "FailureTextSwitcher",
    "DragFillProgress", "MiniConfPanelRow", "ClockTicker",
    "Wizards.UI.TutorialBox", "Wizards.UI.TutorialBoxControls", "Wizards.UI.TutorialPopup",
    "Tutorial", "InstructionPanel", "InstructionPanelEntry", "TipsManager",
    "MapConnection", "MapConnectionDependency", "MapDialogueBubble", "MapItem", "MapManager",
    "Wizards.Interactive.ActiveObject", "Wizards.Interactive.DangerWall",
    "Wizards.Interactive.ExplosiveBarrel", "Wizards.Interactive.Grenade",
    "Wizards.Interactive.Interactible", "Wizards.Interactive.NeutraliserField",
    "Wizards.Interactive.StunCoffin", "ThrowableCoverTarget",
    "Wizards.UI.TitleCardButton", "Wizards.UI.ChapterSelectLevelButton",
    "Wizards.UI.MissionSelectLevelButton", "Wizards.UI.OutfitCostumeEntry",
    "Wizards.UI.DialogChoiceButton", "DialogChoiceButton",
    "Wizards.UI.OptionsPanel", "Wizards.UI.GameplayOptionsPanel",
    "Wizards.UI.ControlOptionsPanel", "Wizards.UI.DifficultyOptionsPanel",
}


def read_cstr(d, pos):
    end = d.index(b"\x00", pos)
    return d[pos:end].decode("utf-8", "ignore"), end + 1


def align4(pos):
    return (pos + 3) & ~3


def read_ustr(d, pos, bo="<"):
    if pos + 4 > len(d):
        return None, pos
    n = struct.unpack(bo + "i", d[pos:pos + 4])[0]
    pos += 4
    if n < 0 or pos + n > len(d):
        return None, pos
    return d[pos:pos + n].decode("utf-8", "ignore"), align4(pos + n)


def parse_serialized_file(fp):
    with open(fp, "rb") as f:
        d = f.read()
    if len(d) < 32:
        return None
    meta_sz, file_sz, ver, data_off = struct.unpack(">IIII", d[:16])
    if ver != 21 or file_sz != len(d):
        return None
    bo = "<" if d[16] == 0 else ">"
    pos = 20
    _, pos = read_cstr(d, pos)
    pos += 5  # target_platform + enable_type_tree
    tc = struct.unpack(bo + "i", d[pos:pos + 4])[0]
    pos += 4
    types = []
    for _ in range(tc):
        cid = struct.unpack(bo + "i", d[pos:pos + 4])[0]
        pos += 7  # class_id(4) + is_stripped(1) + script_type_index(2)
        if cid == 114:
            pos += 16
        pos += 16
        types.append(cid)
    oc = struct.unpack(bo + "i", d[pos:pos + 4])[0]
    pos += 4
    objs = []
    for _ in range(oc):
        pos = align4(pos)
        pid = struct.unpack(bo + "q", d[pos:pos + 8])[0]
        bs = struct.unpack(bo + "I", d[pos + 8:pos + 12])[0]
        sz = struct.unpack(bo + "I", d[pos + 12:pos + 16])[0]
        tid = struct.unpack(bo + "i", d[pos + 16:pos + 20])[0]
        pos += 20
        objs.append((pid, data_off + bs, sz, types[tid]))
    sc = struct.unpack(bo + "i", d[pos:pos + 4])[0]
    pos += 4
    for _ in range(sc):
        pos += 4
        pos = align4(pos)
        pos += 8
    ec = struct.unpack(bo + "i", d[pos:pos + 4])[0]
    pos += 4
    exts = []
    for _ in range(ec):
        _, pos = read_cstr(d, pos)
        pos += 20
        ep, pos = read_cstr(d, pos)
        exts.append(ep)
    return d, bo, objs, exts


def extract_ink_from_json(script_name, data_obj):
    entries = []
    unexpected_dict_carets = []

    def find_sibling_tag(lst, start_idx):
        for j in range(start_idx + 1, min(len(lst), start_idx + 6)):
            it = lst[j]
            if isinstance(it, dict) and "#" in it and isinstance(it["#"], str):
                return it["#"]
            if it == "\n":
                continue
            if isinstance(it, str) and it.startswith("^"):
                break
        return ""

    def walk(node, path, in_ev=False, in_str=False, in_dict_key=None):
        if isinstance(node, list):
            ev = in_ev
            st = in_str
            for i, item in enumerate(node):
                if item == "ev":
                    ev = True
                elif item == "/ev":
                    ev = False
                elif item == "str":
                    st = True
                elif item == "/str":
                    st = False
                elif isinstance(item, str) and item.startswith("^"):
                    if not ev or st:
                        raw_text = item[1:]
                        if raw_text.strip():
                            tag = find_sibling_tag(node, i)
                            entries.append({
                                "id": f"{script_name}::{len(entries):04d}",
                                "script": script_name,
                                "path": path + [i],
                                "tag": tag,
                                "is_choice": bool(ev and st),
                                "text": raw_text,
                            })
                    else:
                        unexpected_dict_carets.append((script_name, path + [i], item))
                elif isinstance(item, (list, dict)):
                    walk(item, path + [i], ev, st, in_dict_key)
        elif isinstance(node, dict):
            for k, v in node.items():
                if k in ("#", "^->", "^var", "temp=", "VAR=", "VAR?", "CNT?", "inkVersion", "listDefs"):
                    continue
                if isinstance(v, str) and v.startswith("^"):
                    unexpected_dict_carets.append((script_name, path + [k], v))
                elif isinstance(v, (list, dict)):
                    walk(v, path + [k], in_ev, in_str, k)

    walk(data_obj, [])
    return entries, unexpected_dict_carets


def scan_clean_strings(blob, start_off=28, min_len=2):
    out = []
    i = start_off
    blen = len(blob)
    while i + 4 <= blen:
        n = struct.unpack("<i", blob[i:i + 4])[0]
        if min_len <= n <= 8000 and i + 4 + n <= blen:
            end = i + 4 + n
            pad = (4 - (n % 4)) % 4
            if end + pad <= blen and all(b == 0 for b in blob[end:end + pad]):
                raw = blob[i + 4:end]
                try:
                    s = raw.decode("utf-8")
                    if all((ord(c) >= 32 or c in "\n\r\t") for c in s):
                        out.append((i, s))
                        i = end + pad
                        continue
                except UnicodeDecodeError:
                    pass
        i += 4
    return out


def extract_tmp_text(blob):
    # Skip m_GameObject(12), m_Enabled(4), m_Script(12), m_Name(str)
    _, p = read_ustr(blob, 28, "<")
    # Standard offsets after m_Name:
    # TMP: Material(12)+Color(16)+RaycastTarget(4)+OnCullStateChanged(4)+Maskable?(4?) -> probe exact UTF-8 m_text
    for probe in (32, 36, 40, 44):
        q = p + probe
        if q + 4 <= len(blob):
            n = struct.unpack("<i", blob[q:q + 4])[0]
            if 0 < n < 10000 and q + 4 + n <= len(blob):
                end = q + 4 + n
                pad = (4 - (n % 4)) % 4
                if end + pad <= len(blob) and all(b == 0 for b in blob[end:end + pad]):
                    try:
                        s = blob[q + 4:end].decode("utf-8")
                        if s and all((ord(c) >= 32 or c in "\n\r\t") for c in s):
                            nxt = end + pad
                            if nxt + 4 <= len(blob) and blob[nxt] in (0, 1) and blob[nxt + 1] == 0:
                                return s
                    except UnicodeDecodeError:
                        pass
    # Fallback scan if m_OnCullStateChanged had persistent calls (>0)
    cands = scan_clean_strings(blob, start_off=p, min_len=2)
    for off, s in cands:
        if any(c.isalpha() for c in s):
            return s
    return None


def is_translatable_ui_or_data_string(s, source_kind="asset"):
    t = s.strip()
    if len(t) <= 1:
        return False
    # Exclude pure numbers, coords, punctuation, hex codes
    if re.match(r"^[0-9\.\-:,/\\+_=\*\[\]\(\)<>\|%$#@!?;'\"\s]+$", t):
        return False
    if not any(c.isalpha() for c in t):
        return False
    # Exclude paths, URLs, extensions, shader/unity internal strings
    if t.startswith(("http://", "https://", "Assets/", "StreamingAssets", "Packages/", "Unity", "TMP_", "m_", "Shader")):
        return False
    if t.endswith((".txt", ".lvl", ".json", ".perks", ".png", ".jpg", ".wav", ".ogg", ".mat", ".prefab", ".asset", ".cs", ".dll", ".shader")):
        return False
    if re.match(r"^#[0-9A-Fa-f]{6,8}$", t):
        return False
    # Exclude obvious placeholder / test strings
    low = t.lower()
    if "speech bubble 3" in low or "saturating fire testing" in low:
        return False
    # Exclude internal IDs without spaces
    if " " not in t and "\n" not in t:
        if "_" in t:
            return False
        if re.match(r"^[a-z][a-zA-Z0-9]*$", t):  # camelCase
            return False
        # Multi-humped PascalCase internal IDs (e.g. WitchBoltAbility, NavySeer, UnlockChainShock)
        uppers = sum(1 for c in t if c.isupper())
        if uppers >= 2 and re.match(r"^[A-Za-z0-9]+$", t) and not t.isupper():
            return False
        # Internal level/scene names
        if source_kind == "data" and re.match(r"^(Level|Stage|Dream|Perk|Scene|Mission)\d*", t):
            return False
    if source_kind == "data":
        # Filter internal SO asset m_Names / scene references like "Dialogue Scene - ..." or "Game_..." or "* Class"
        if t.startswith(("Dialogue Scene -", "Game_", "Unlock ", "Boss Enemy ", "Level ")):
            return False
        if t.endswith((" Class", " Perk", " Ability", " Unlock")) and len(t.split()) <= 4:
            return False
    if source_kind == "code":
        # Extra filtering for Assembly-CSharp strings
        debug_prefixes = (
            "Tried to ", "Failed to ", "Cannot ", "Unable to ", "Missing ", "Error", "Exception",
            "Null ", "Could not ", "Invalid ", "No ", "Not ", "Checking ", "Found ", "Looking ",
            "Setting ", "Creating ", "Loading ", "Saving ", "Adding ", "Removing ", "Updating ",
            "Warning:", "DEBUG:", "DEV:", "TODO", "Managers.", "Transform", "GameObject",
            "Component", "Prefab", "Coroutine", "Animator", "Collider", "RectTransform",
        )
        if any(t.startswith(p) for p in debug_prefixes) and not t.endswith((".", "!", "?")):
            # keep user-facing messages that are short UI labels or full sentences, skip obvious dev logs
            pass
    return True


def main():
    os.makedirs(OUT_DIR, exist_ok=True)
    for sub in ("ink_raw", "ink_chunks", "ui_chunks"):
        os.makedirs(os.path.join(OUT_DIR, sub), exist_ok=True)
    scripts_by_file = {}
    parsed_meta = {}
    file_bytes_cache = {}

    all_files = [
        fn for fn in sorted(os.listdir(DATA_DIR))
        if os.path.isfile(os.path.join(DATA_DIR, fn))
        and not fn.endswith((".resS", ".resource", ".info", ".config"))
    ]

    for fn in all_files:
        fp = os.path.join(DATA_DIR, fn)
        res = parse_serialized_file(fp)
        if not res:
            continue
        d, bo, objs, exts = res
        parsed_meta[fn] = (bo, objs, exts)
        file_bytes_cache[fn] = d
        smap = {}
        for pid, start, sz, cid in objs:
            if cid == 115:
                _, p = read_ustr(d, start, bo)
                p += 20
                cls, p = read_ustr(d, p, bo)
                ns, p = read_ustr(d, p, bo)
                smap[pid] = f"{ns}.{cls}" if ns else cls
        scripts_by_file[fn.lower()] = smap

    ink_scripts = {}
    ink_entries_all = []
    unexpected_ink_carets = []

    tmp_strings = OrderedDict()
    data_strings = OrderedDict()

    for fn, (bo, objs, exts) in parsed_meta.items():
        d = file_bytes_cache[fn]
        for pid, start, sz, cid in objs:
            if cid == 49:  # TextAsset
                tname, p = read_ustr(d, start, bo)
                tscript, _ = read_ustr(d, p, bo)
                if tscript and '"inkVersion"' in tscript[:64]:
                    raw_path = os.path.join(OUT_DIR, "ink_raw", f"{tname}.json")
                    with open(raw_path, "w", encoding="utf-8", newline="\n") as fh:
                        fh.write(tscript.lstrip("\ufeff"))
                    parsed_ink = json.loads(tscript.lstrip("\ufeff"))
                    entries, unexp = extract_ink_from_json(tname, parsed_ink)
                    ink_scripts[tname] = {
                        "file": fn,
                        "entries_count": len(entries),
                        "words": sum(len(e["text"].split()) for e in entries),
                    }
                    ink_entries_all.extend(entries)
                    unexpected_ink_carets.extend(unexp)
            elif cid == 114:  # MonoBehaviour
                s_fid = struct.unpack("<i", d[start + 16:start + 20])[0]
                s_pid = struct.unpack("<q", d[start + 20:start + 28])[0]
                if s_fid == 0:
                    cname = scripts_by_file.get(fn.lower(), {}).get(s_pid, "")
                elif 1 <= s_fid <= len(exts):
                    ef = os.path.basename(exts[s_fid - 1]).lower()
                    cname = scripts_by_file.get(ef, {}).get(s_pid, "")
                else:
                    cname = ""

                if cname in ("TMPro.TextMeshProUGUI", "TMPro.TextMeshPro"):
                    txt = extract_tmp_text(d[start:start + sz])
                    if txt and is_translatable_ui_or_data_string(txt, "tmp"):
                        tmp_strings.setdefault(txt, set()).add(f"{fn}:{cname}")
                elif cname == "UnityEngine.UI.Text":
                    cands = scan_clean_strings(d[start:start + sz], start_off=28, min_len=2)
                    for off, s in cands:
                        if off > 40 and is_translatable_ui_or_data_string(s, "tmp"):
                            tmp_strings.setdefault(s, set()).add(f"{fn}:{cname}")
                elif cname in TEXT_MB_CLASSES or "Speech" in cname or "Goal" in cname or "Objective" in cname or "Perk" in cname:
                    blob = d[start:start + sz]
                    m_name, p = read_ustr(blob, 28, "<")
                    cands = scan_clean_strings(blob, start_off=p, min_len=2)
                    for _, s in cands:
                        if is_translatable_ui_or_data_string(s, "data"):
                            data_strings.setdefault(s, set()).add(f"{fn}:{cname}")

    # StreamingAssets extraction
    streaming_strings = OrderedDict()
    sa_dir = os.path.join(DATA_DIR, "StreamingAssets")
    for mfile in glob.glob(os.path.join(sa_dir, "Levels", "*", "mission.txt")):
        with open(mfile, "r", encoding="utf-8", errors="ignore") as fh:
            for line in fh:
                s = line.strip()
                if s.startswith(("title =", "description =")):
                    val = s.split("=", 1)[1].strip()
                    if val and is_translatable_ui_or_data_string(val, "streaming"):
                        streaming_strings.setdefault(val, set()).add(os.path.relpath(mfile, sa_dir))

    for lfile in glob.glob(os.path.join(sa_dir, "Levels", "**", "*.lvl"), recursive=True):
        in_tips = False
        with open(lfile, "r", encoding="utf-8", errors="ignore") as fh:
            for line in fh:
                s = line.strip()
                if s == "<Tips>":
                    in_tips = True
                    continue
                elif s == "</Tips>":
                    in_tips = False
                    continue
                if in_tips and s:
                    streaming_strings.setdefault(s, set()).add(os.path.relpath(lfile, sa_dir) + ":Tips")
                elif s.startswith(("name =", "description =")):
                    val = s.split("=", 1)[1].strip()
                    if val and is_translatable_ui_or_data_string(val, "streaming"):
                        streaming_strings.setdefault(val, set()).add(os.path.relpath(lfile, sa_dir))

    for msfile in glob.glob(os.path.join(sa_dir, "MapStates", "*.txt")):
        with open(msfile, "r", encoding="utf-8", errors="ignore") as fh:
            for line in fh:
                s = line.strip()
                if "labelText =" in s:
                    val = s.split("=", 1)[1].strip()
                    if val and is_translatable_ui_or_data_string(val, "streaming"):
                        streaming_strings.setdefault(val, set()).add(os.path.relpath(msfile, sa_dir))

    # Save Ink master index & balanced chunks (keeping whole scripts together)
    with open(os.path.join(OUT_DIR, "ink_strings.json"), "w", encoding="utf-8") as fh:
        json.dump(ink_entries_all, fh, ensure_ascii=False, indent=2)

    by_script = OrderedDict()
    for e in ink_entries_all:
        by_script.setdefault(e["script"], []).append(e)

    # Clear old chunks
    for old in glob.glob(os.path.join(OUT_DIR, "ink_chunks", "*.json")):
        os.remove(old)

    ink_chunks = []
    cur_chunk = []
    cur_count = 0
    TARGET_PER_INK_CHUNK = 165
    for sname, items in by_script.items():
        if cur_count > 0 and cur_count + len(items) > 210:
            ink_chunks.append(cur_chunk)
            cur_chunk = []
            cur_count = 0
        cur_chunk.extend(items)
        cur_count += len(items)
    if cur_chunk:
        ink_chunks.append(cur_chunk)

    for idx, ch in enumerate(ink_chunks):
        cpath = os.path.join(OUT_DIR, "ink_chunks", f"chunk_{idx:02d}.json")
        with open(cpath, "w", encoding="utf-8") as fh:
            json.dump(ch, fh, ensure_ascii=False, indent=2)

    # Merge TMP + Data + Streaming + Code Static strings
    code_path = os.path.join(OUT_DIR, "code_static_strings.json")
    code_map = {}
    if os.path.exists(code_path):
        with open(code_path, "r", encoding="utf-8") as fh:
            code_map = json.load(fh)

    merged_ui = OrderedDict()

    def add_ui(s, src):
        if s not in merged_ui:
            merged_ui[s] = {"text": s, "sources": []}
        if len(merged_ui[s]["sources"]) < 4 and src not in merged_ui[s]["sources"]:
            merged_ui[s]["sources"].append(src)

    for s, srcs in tmp_strings.items():
        add_ui(s, sorted(srcs)[0])
    for s, srcs in data_strings.items():
        add_ui(s, sorted(srcs)[0])
    for s, srcs in streaming_strings.items():
        add_ui(s, "StreamingAssets:" + sorted(srcs)[0])
    for s, refs in code_map.items():
        if is_translatable_ui_or_data_string(s, "code"):
            add_ui(s, "Code:" + refs[0])

    # Remove strings that look purely like Unity patch-note changelogs if very long? Wait: keep everything under 2000 chars or translate them cleanly too!
    ui_list = list(merged_ui.values())
    with open(os.path.join(OUT_DIR, "ui_all.json"), "w", encoding="utf-8") as fh:
        json.dump(ui_list, fh, ensure_ascii=False, indent=2)

    for old in glob.glob(os.path.join(OUT_DIR, "ui_chunks", "*.json")):
        os.remove(old)

    CHUNK_SZ = 200
    ui_chunk_count = 0
    for i in range(0, len(ui_list), CHUNK_SZ):
        ch = ui_list[i:i + CHUNK_SZ]
        cpath = os.path.join(OUT_DIR, "ui_chunks", f"ui_chunk_{ui_chunk_count:02d}.json")
        with open(cpath, "w", encoding="utf-8") as fh:
            json.dump(ch, fh, ensure_ascii=False, indent=2)
        ui_chunk_count += 1

    report = (
        f"Ink scripts extracted: {len(ink_scripts)}\n"
        f"Ink dialogue/choice entries: {len(ink_entries_all)}\n"
        f"Unexpected Ink ^ strings skipped: {len(unexpected_ink_carets)}\n"
        f"Ink chunks created: {len(ink_chunks)}\n"
        f"Unique TMP/UI.Text strings: {len(tmp_strings)}\n"
        f"Unique SO/Gameplay MB strings: {len(data_strings)}\n"
        f"Unique StreamingAssets strings: {len(streaming_strings)}\n"
        f"Merged unique non-Ink UI/Data/Code strings: {len(ui_list)}\n"
        f"UI chunks created: {ui_chunk_count}\n"
    )
    with open(os.path.join(OUT_DIR, "extraction_report.txt"), "w", encoding="utf-8") as fh:
        fh.write(report)
    print(report)
    if unexpected_ink_carets:
        print("Unexpected Ink carets sample:", unexpected_ink_carets[:5])


if __name__ == "__main__":
    main()
