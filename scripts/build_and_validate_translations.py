import os
import re
import json
import glob
from collections import OrderedDict

WS = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
INK_RAW_DIR = os.path.join(WS, "extracted", "ink_raw")
INK_STRINGS_PATH = os.path.join(WS, "extracted", "ink_strings.json")
INK_TRANS_DIR = os.path.join(WS, "translated", "ink_chunks")
UI_TRANS_DIR = os.path.join(WS, "translated", "ui_chunks")
PATTERNS_IN = os.path.join(WS, "translations", "patterns.json")

DEPLOY_DIR = os.path.join(WS, "translations")
DEPLOY_INK_DIR = os.path.join(DEPLOY_DIR, "ink")
os.makedirs(DEPLOY_INK_DIR, exist_ok=True)


def set_by_path(root, path, value):
    cur = root
    for p in path[:-1]:
        cur = cur[p]
    cur[path[-1]] = value


def check_tags_balanced(s):
    for tag in ("i", "b"):
        if s.count(f"<{tag}>") != s.count(f"</{tag}>"):
            return False, f"unbalanced <{tag}>"
    # Note: TBW occasionally uses uppercase <COLOR=...> or <color=...>
    opens = len(re.findall(r"<color\s*=", s, re.I))
    closes = len(re.findall(r"</color>", s, re.I))
    if opens != closes:
        return False, f"unbalanced <color> ({opens} vs {closes})"
    return True, ""


def main():
    # 1. Load all translated Ink chunks
    ink_map = {}
    for ch_path in sorted(glob.glob(os.path.join(INK_TRANS_DIR, "chunk_*.json"))):
        with open(ch_path, "r", encoding="utf-8") as fh:
            d = json.load(fh)
            ink_map.update(d)

    with open(INK_STRINGS_PATH, "r", encoding="utf-8") as fh:
        ink_entries = json.load(fh)

    by_script = {}
    missing_ink = []
    tag_warnings = []
    for e in ink_entries:
        eid = e["id"]
        if eid not in ink_map:
            missing_ink.append(eid)
        else:
            zh = ink_map[eid]
            # Strip accidental leading ^ if translator left one
            if zh.startswith("^") and not e["text"].startswith("^"):
                zh = zh[1:]
            ok_src, _ = check_tags_balanced(e["text"])
            ok_zh, reason = check_tags_balanced(zh)
            if ok_src and not ok_zh:
                tag_warnings.append((eid, reason, e["text"], zh))
            by_script.setdefault(e["script"], []).append((e["path"], "^" + zh))

    if missing_ink:
        raise RuntimeError(f"Missing {len(missing_ink)} Ink translations! First 10: {missing_ink[:10]}")

    raw_files = sorted(glob.glob(os.path.join(INK_RAW_DIR, "*.json")))
    assembled_count = 0
    for rf in raw_files:
        sname = os.path.splitext(os.path.basename(rf))[0]
        with open(rf, "r", encoding="utf-8") as fh:
            ink_json = json.load(fh)
        for path, val in by_script.get(sname, []):
            set_by_path(ink_json, path, val)
        out_path = os.path.join(DEPLOY_INK_DIR, f"{sname}.json")
        with open(out_path, "w", encoding="utf-8", newline="\n") as fh:
            json.dump(ink_json, fh, ensure_ascii=False, separators=(",", ":"))
        assembled_count += 1

    # 2. Merge UI chunks + supplemental dictionary
    strings_out = OrderedDict()
    ui_files = sorted(glob.glob(os.path.join(UI_TRANS_DIR, "ui_chunk_*.json")))
    supplemental_path = os.path.join(UI_TRANS_DIR, "ui_supplemental.json")
    if os.path.exists(supplemental_path):
        ui_files.append(supplemental_path)
    for ch_path in ui_files:
        with open(ch_path, "r", encoding="utf-8") as fh:
            d = json.load(fh)
        for k, v in d.items():
            if not isinstance(v, str) or not v:
                continue
            # Keep entries that actually change or differ from English, or keep all non-identical
            if v != k:
                strings_out[k] = v

    # Ensure critical UI/Options strings are always present with clean Chinese
    critical_overrides = {
        "Continue": "继续",
        "New Game": "新游戏",
        "Jump to Stage": "跳转关卡",
        "Options": "设置",
        "Gameplay Options": "游戏设置",
        "Controls": "控制设置",
        "Video Options": "视频设置",
        "Video Settings": "视频设置",
        "Back": "返回",
        "Resume": "继续",
        "Quit": "退出",
        "End Turn": "结束回合",
        "Done": "完成",
        "Done!": "完成！",
        "Skip": "跳过",
        "Rewind": "回溯",
        "Yes": "是",
        "No": "否",
        "Cancel": "取消",
        "Delete": "删除",
        "Developer Commentary": "开发者解说",
        "wishlist": "愿望单",
        "credits": "制作人员",
        "difficulty": "难度",
        "normal": "普通",
        "small": "小",
        "sound": "音效",
        "confirm": "确认",
        "accept": "接受",
        "hint": "提示",
        "launch": "启动",
        "disconnect": "断开连接",
        "doubled": "翻倍",
        "halved": "减半",
        "increased": "提高",
        "advance": "推进",
        "start": "开始",
        "team": "团队",
        "keyboard": "键盘",
        "attunements": "调谐",
        "counterheist": "反劫案",
        "resistance": "抵抗组织",
        "minimise": "最小化",
        "funny": "好笑",
        "confusing": "费解",
        "thanks": "致谢",
        "TEAM": "团队",
        "Team": "团队",
        "ASSETS": "素材",
        "Assets": "素材",
        "Time": "用时",
        "Fast!": "神速！",
        "Turns": "回合数",
        "Hostiles Unconscious": "敌方已昏迷",
        "Defenestrations": "窗杀数",
        "Reinforcements Blocked": "已阻挡增援",
        "Clean!": "干净利落！",
        "Efficient!": "高效！",
        "Complete": "完成",
        "Incomplete": "未完成",
        "Nope": "没达成",
        "Knock out all enemies": "击倒所有敌人",
        "Knock Out All Enemies": "击倒所有敌人",
        "Use Laptop": "使用笔记本电脑",
        "Opens security doors.": "打开安全门。",
        "Door Control Terminal": "门控终端",
        "Laptop": "笔记本电脑",
        "Move here to access the laptop.": "移动到此处以使用笔记本电脑。",
        "Damage": "伤害",
        "Health": "生命值",
        "Mana": "法力",
        "Knockback": "击退",
        "Action": "行动点",
        "Extractor": "萃取者",
        "Big": "大体型",
        "Chaser": "追猎者",
        "End of enemy turn": "敌方回合结束",
        "Player ended their turn, starting enemy turn": "玩家结束了回合，敌方回合开始",
        "Outfits": "装扮",
        "OUTFITS": "装扮",
        "outfits": "装扮",
        "Chats": "闲聊",
        "CHATS": "闲聊",
        "chats": "闲聊",
        "Briefing": "简报",
        "BRIEFING": "简报",
        "Storm Witch": "风暴女巫",
        "Riot Priest": "防暴牧师",
        "Rebel Riot Priest": "叛军防暴牧师",
        "Equipped": "已装备",
        "Locked": "未解锁",
        "Max Level": "满级",
        "Easy": "简单",
        "Difficulty: easy": "难度：简单",
        "\n\n<color=yellow>Press Space so we know you've read this.</color>": "\n\n<color=yellow>按空格键确认你已阅读此提示。</color>",
    }
    for k, v in critical_overrides.items():
        strings_out[k] = v

    # Validate zero case-insensitive collisions in strings.json (exact CI and CR-normalized CI)
    ci_groups = {}
    for k, v in strings_out.items():
        lk = k.replace("\r\n", "\n").replace("\r", "").lower()
        nv = v.replace("\r\n", "\n").replace("\r", "")
        ci_groups.setdefault(lk, []).append((k, nv))
    ci_collisions = []
    for lk, items in sorted(ci_groups.items()):
        distinct_vals = sorted(set(nv for _, nv in items))
        if len(distinct_vals) > 1:
            ci_collisions.append((lk, items))
    if ci_collisions:
        details = "\n".join(
            f"  CI collision for {lk!r}: " + ", ".join(f"{k!r}->{v!r}" for k, v in items)
            for lk, items in ci_collisions[:20]
        )
        raise RuntimeError(f"Found {len(ci_collisions)} case-insensitive collision(s) in strings.json:\n{details}")

    with open(os.path.join(DEPLOY_DIR, "strings.json"), "w", encoding="utf-8", newline="\n") as fh:
        json.dump(strings_out, fh, ensure_ascii=False, indent=2)

    # 3. Validate patterns.json
    with open(PATTERNS_IN, "r", encoding="utf-8") as fh:
        patterns = json.load(fh)
    assert isinstance(patterns, list) and len(patterns) > 0, "patterns.json must be non-empty list"
    seen_patterns = {}
    dup_patterns = []
    regex_errors = []
    for idx, p in enumerate(patterns):
        assert "pattern" in p and "replacement" in p, f"pattern entry {idx} missing pattern/replacement"
        pat = p["pattern"]
        rep = p["replacement"]
        if pat in seen_patterns:
            dup_patterns.append((seen_patterns[pat], idx, pat))
        else:
            seen_patterns[pat] = idx
        # Python 3.11+ requires global inline flags like (?i) at pattern start; normalize .NET leading ^(?i)
        py_pat = pat
        if py_pat.startswith("^(?i)"):
            py_pat = "(?i)^" + py_pat[5:]
        try:
            rx = re.compile(py_pat, re.DOTALL)
        except re.error as ex:
            regex_errors.append(f"  [{idx}] compile error ({ex}): {pat!r}")
            continue
        for gm in re.finditer(r"(?<!\$)\$(\d+)", rep):
            gnum = int(gm.group(1))
            if gnum > rx.groups:
                regex_errors.append(
                    f"  [{idx}] invalid group ref ${gnum} (only {rx.groups} capture groups): {pat!r} => {rep!r}"
                )
    if dup_patterns:
        details = "\n".join(f"  dup [{i1}] & [{i2}]: {pat!r}" for i1, i2, pat in dup_patterns[:20])
        raise RuntimeError(f"Found {len(dup_patterns)} duplicate pattern(s) in patterns.json:\n{details}")
    if regex_errors:
        raise RuntimeError(f"Found {len(regex_errors)} invalid regex rule(s) in patterns.json:\n" + "\n".join(regex_errors[:20]))
    out_pat_path = os.path.join(DEPLOY_DIR, "patterns.json")
    if os.path.abspath(PATTERNS_IN) != os.path.abspath(out_pat_path):
        with open(out_pat_path, "w", encoding="utf-8", newline="\n") as fh:
            json.dump(patterns, fh, ensure_ascii=False, indent=2)

    print(f"Assembled Ink scripts: {assembled_count}/{len(raw_files)}")
    print(f"Total Ink lines substituted: {len(ink_entries)}")
    print(f"Tag balance warnings: {len(tag_warnings)}")
    for w in tag_warnings[:15]:
        print("  WARN:", w)
    print(f"Translated strings.json entries: {len(strings_out)}")
    print(f"Dynamic patterns.json rules: {len(patterns)}")


if __name__ == "__main__":
    main()
