"""Let the translated achievement titles take precedence over Steam's English/Russian titles."""
import json
from pathlib import Path
import re

import font_patch
import game_paths


PREF = "language_h1730749655"
FIELD = "achievement_language"
SUPPORTED = {"26977018", "26995703", "27532544"}
SLOT = {"english": "ru", "russian": "en"}
UNKNOWN = object()
MANUAL = ("成就卡仍显示外文时，可在游戏主菜单的设置里切换语言并重启游戏。"
          "Steam 游戏语言为 English 时选 Русский，为 Русский 时选 English。")


def steam_language(game, root, build):
    """Require this installed app's mounted language to agree with its requested language."""
    game = Path(game).resolve()
    apps = game.parent.parent
    if game.parent.name.lower() != "common" or apps.name.lower() != "steamapps":
        return None
    try:
        manifest = (apps / "appmanifest_1922740.acf").read_text("utf-8-sig")
        def field(text, key):
            matches = re.findall(r'"' + key + r'"\s*"([^"\r\n]+)"', text, re.I)
            return matches[0] if len(matches) == 1 else None
        if (field(manifest, "appid") != game_paths.APP_ID or field(manifest, "buildid") != build
                or (field(manifest, "installdir") or "").casefold() != game.name.casefold()):
            return None
        selected = []
        for section in ("UserConfig", "MountedConfig"):
            blocks = re.findall(r'"' + section + r'"\s*\{([^{}]*)\}', manifest, re.I)
            selected.append(field(blocks[0], "language") if len(blocks) == 1 else None)
        requested, mounted = selected
        if requested not in SLOT or requested != mounted:
            return None
        try:
            catalog = json.loads((root / "achievements_cache" / "catalog.json").read_bytes())
        except FileNotFoundError:
            return mounted
        if not isinstance(catalog, dict):
            return None
        cached = catalog.get("language")
        if cached == mounted or (not cached and not catalog.get("records")):
            return mounted
    except (OSError, UnicodeError, ValueError):
        pass
    return None


def read_slot(regkey):
    import winreg
    try:
        with winreg.OpenKey(winreg.HKEY_CURRENT_USER, regkey) as key:
            data, kind = winreg.QueryValueEx(key, PREF)
    except FileNotFoundError:
        return None
    if kind == winreg.REG_BINARY and data in (b"en", b"ru", b"en\0", b"ru\0"):
        return data.decode("ascii")
    return UNKNOWN


def write_slot(regkey, slot):
    import winreg
    if slot is None:
        try:
            with winreg.OpenKey(winreg.HKEY_CURRENT_USER, regkey, 0, winreg.KEY_SET_VALUE) as key:
                winreg.DeleteValue(key, PREF)
        except FileNotFoundError:
            pass
    else:
        with winreg.CreateKeyEx(winreg.HKEY_CURRENT_USER, regkey, access=winreg.KEY_SET_VALUE) as key:
            winreg.SetValueEx(key, PREF, 0, winreg.REG_BINARY, slot.encode("ascii"))


def save(state_file, state):
    data = (json.dumps(state, ensure_ascii=False, indent=2) + "\n").encode("utf-8")
    font_patch.replace_atomic(state_file, data)


def manage(action, game, root, build, regkey, state_file, state):
    record = state.get(FIELD)
    allowed = (None, "en", "ru", "en\0", "ru\0")
    if record is not None:
        if (not isinstance(record, dict) or "original" not in record or record["original"] not in allowed
                or record.get("applied") not in allowed[1:]
                or ("from" in record and record["from"] not in allowed)):
            raise ValueError("无法识别成就语言备份，请保留当前安装记录。")
    if action == "restore":
        if record and not record.get("player_changed"):
            current = read_slot(regkey)
            if current == record["applied"] or ("from" in record and current == record["from"]):
                write_slot(regkey, record["original"])
        return
    if build not in SUPPORTED or (record and record.get("player_changed")):
        return
    current = read_slot(regkey)
    if record and current != record["applied"] and not ("from" in record and current == record["from"]):
        record["player_changed"] = True
        save(state_file, state)
        return
    detected = steam_language(game, root, build)
    if detected is None or current is UNKNOWN:
        print(MANUAL)
        return
    wanted = SLOT[detected]
    if current is not None and current.rstrip("\0") == wanted:
        if record and "from" in record:
            # A previous run may already have succeeded before clearing this marker.
            del record["from"]
            record["applied"] = current
            save(state_file, state)
        elif record is None:
            # Observe a pre-existing compatible player choice so later edits win on reinstallation.
            state[FIELD] = {"original": current, "applied": current}
            save(state_file, state)
        return
    target = wanted + "\0"
    if record is None:
        record = {"original": current}
        state[FIELD] = record
    record.update({"from": current, "applied": target})
    save(state_file, state)
    write_slot(regkey, target)
    del record["from"]
    save(state_file, state)
