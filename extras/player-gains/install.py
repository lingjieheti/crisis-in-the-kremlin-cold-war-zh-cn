#!/usr/bin/env python3
"""Install or verify the Cold War player-gain mod without changing Steam files."""

import argparse
import ctypes
from contextlib import contextmanager
import json
import os
from pathlib import Path
import re
import stat
import subprocess
import sys
import tempfile
from uuid import UUID


MOD_ID = "coldwar-player-gains"
PREF_NAME = "modsPrefsList_h752420768"
REG_KEY = r"Software\Nostalgames\CrisisInTheKremlin2"
DATA_SUBDIR = Path("Nostalgames/CrisisInTheKremlin2")
EXE_NAME = "CrisisInTheKremlin2.exe"
STEAM_APP = "1922740"
REQUIRED = {"info.json", "code.dll", "0Harmony.dll"}
OPTIONAL = {"text.xml", "icon.png", "README.md"}
LICENSES = {"LICENSE", "LICENSE.txt", "LICENSE-Harmony.txt", "LICENSE.Harmony.txt", "Harmony.LICENSE", "Harmony.LICENSE.txt"}


def local_low():
    guid = (ctypes.c_ubyte * 16).from_buffer_copy(UUID("A520A1A4-1780-4FF6-BD18-167343C5AF16").bytes_le)
    value = ctypes.c_void_p()
    get_path = ctypes.windll.shell32.SHGetKnownFolderPath
    get_path.argtypes = [ctypes.c_void_p, ctypes.c_uint32, ctypes.c_void_p, ctypes.POINTER(ctypes.c_void_p)]
    get_path.restype = ctypes.c_long
    try:
        if get_path(ctypes.byref(guid), 0x4000, None, ctypes.byref(value)) == 0 and value.value:
            return Path(ctypes.wstring_at(value))
    finally:
        if value.value:
            ctypes.windll.ole32.CoTaskMemFree(value)
    return Path(os.environ.get("USERPROFILE", Path.home())) / "AppData/LocalLow"


def checked_path(path, directory=False, optional=False):
    try:
        info = path.lstat()
    except FileNotFoundError:
        if optional:
            return False
        raise
    if (stat.S_ISLNK(info.st_mode) or getattr(info, "st_file_attributes", 0) & 0x400 or
            not (stat.S_ISDIR(info.st_mode) if directory else stat.S_ISREG(info.st_mode))):
        raise ValueError(f"不是普通{'目录' if directory else '文件'}：{path}")
    return True


def validated_info(content):
    info = json.loads(content.decode("utf-8-sig"))
    if not isinstance(info, dict) or info.get("id") != MOD_ID:
        raise ValueError("info.json 的模组 ID 与指定目标不符。")
    mode = info.get("modType")
    if not (type(mode) is int and mode == 1 or isinstance(mode, str) and mode.casefold() == "csharp"):
        raise ValueError("info.json 未声明官方 C# 模组类型。")


def read_package(folder):
    checked_path(folder, directory=True)
    names = {item.name for item in folder.iterdir()}
    if not REQUIRED <= names or not LICENSES & names:
        raise ValueError("模组包缺少 info.json、code.dll、0Harmony.dll 或许可证。")
    payload = {}
    for name in sorted(names & (REQUIRED | OPTIONAL | LICENSES)):
        path = folder / name
        checked_path(path)
        payload[name] = path.read_bytes()
    validated_info(payload["info.json"])
    for name in ("code.dll", "0Harmony.dll"):
        if not payload[name].startswith(b"MZ"):
            raise ValueError(f"{name} 不是可识别的 Windows 程序集。")
    if not all(payload[name].strip() for name in LICENSES & payload.keys()):
        raise ValueError("模组包中的许可证为空。")
    return payload


def activate(prefs):
    rows = json.loads((prefs or b"").rstrip(b"\0").decode("utf-8-sig") or "[]")
    if not isinstance(rows, list) or any(
        not isinstance(row, dict) or not isinstance(row.get("id"), str) or type(row.get("isLoaded")) is not bool
        for row in rows
    ):
        raise ValueError("现有模组启用记录格式无法识别。")
    matched = [row for row in rows if row["id"] == MOD_ID]
    if len(matched) > 1:
        raise ValueError("发现重复的倍率模组启用记录。")
    if matched and matched[0]["isLoaded"]:
        return prefs
    if matched:
        matched[0]["isLoaded"] = True
    else:
        rows.append({"id": MOD_ID, "isLoaded": True})
    return json.dumps(rows, ensure_ascii=False, separators=(",", ":"), allow_nan=False).encode("utf-8") + b"\0"


class Preferences:
    def __init__(self, fixture=None):
        self.fixture = fixture

    def read(self):
        if self.fixture is not None:
            return self.fixture.read_bytes() if checked_path(self.fixture, optional=True) else None
        import winreg

        try:
            with winreg.OpenKey(winreg.HKEY_CURRENT_USER, REG_KEY) as key:
                data, kind = winreg.QueryValueEx(key, PREF_NAME)
        except FileNotFoundError:
            return None
        if kind != winreg.REG_BINARY:
            raise ValueError("游戏模组启用记录的注册表类型不符。")
        return data

    def write(self, data):
        if self.fixture is not None:
            checked_path(self.fixture, optional=True)
            if data is None:
                self.fixture.unlink(missing_ok=True)
            else:
                with tempfile.NamedTemporaryFile(dir=self.fixture.parent, delete=False) as stream:
                    temporary = Path(stream.name)
                    stream.write(data)
                try:
                    os.replace(temporary, self.fixture)
                finally:
                    temporary.unlink(missing_ok=True)
            return
        import winreg

        if data is None:
            try:
                with winreg.OpenKey(winreg.HKEY_CURRENT_USER, REG_KEY, access=winreg.KEY_SET_VALUE) as key:
                    winreg.DeleteValue(key, PREF_NAME)
            except FileNotFoundError:
                pass
        else:
            with winreg.CreateKeyEx(winreg.HKEY_CURRENT_USER, REG_KEY, access=winreg.KEY_SET_VALUE) as key:
                winreg.SetValueEx(key, PREF_NAME, 0, winreg.REG_BINARY, data)


def installed_steam_game(override):
    import winreg

    if override is None:
        with winreg.OpenKey(winreg.HKEY_CURRENT_USER, r"Software\Valve\Steam") as key:
            steam = Path(winreg.QueryValueEx(key, "SteamPath")[0])
        libs = {steam}
        library_file = steam / "steamapps/libraryfolders.vdf"
        if library_file.is_file():
            for value in re.findall(r'"path"\s*"([^"\r\n]+)"', library_file.read_text("utf-8-sig"), re.I):
                lib = Path(value.replace("\\\\", "\\"))
                if lib.is_absolute():
                    libs.add(lib)
        manifests = [lib / "steamapps" / f"appmanifest_{STEAM_APP}.acf" for lib in libs]
    else:
        manifests = [override.resolve().parent.parent / f"appmanifest_{STEAM_APP}.acf"]
    for manifest in manifests:
        if not manifest.is_file():
            continue
        metadata = manifest.read_text("utf-8-sig")
        app = re.search(r'"appid"\s*"(\d+)"', metadata, re.I)
        name = re.search(r'"installdir"\s*"([^"\r\n]+)"', metadata, re.I)
        if not app or app[1] != STEAM_APP or not name or Path(name[1]).name != name[1] or name[1] in (".", ".."):
            continue
        folder = (manifest.parent / "common" / name[1]).resolve()
        exe = folder / EXE_NAME
        if (override is None or folder == override.resolve()) and exe.is_file():
            return exe
    raise ValueError("无法在 Steam 安装清单中确认正式游戏路径。")


def ensure_game_closed(exe):
    if exe is None:
        return
    if exe.name != EXE_NAME:
        raise ValueError("无法核对正式游戏进程。")
    script = (
        "$ErrorActionPreference='Stop'; [Console]::OutputEncoding=[Text.UTF8Encoding]::new($false); "
        "$p=@(Get-CimInstance Win32_Process -Filter \"Name = 'CrisisInTheKremlin2.exe'\" "
        "| Select-Object ExecutablePath); ConvertTo-Json -InputObject $p -Compress"
    )
    command = Path(os.environ.get("SystemRoot", r"C:\Windows")) / "System32/WindowsPowerShell/v1.0/powershell.exe"
    result = subprocess.run([str(command), "-NoProfile", "-NonInteractive", "-Command", script],
                            capture_output=True, encoding="utf-8", check=True, timeout=15,
                            creationflags=subprocess.CREATE_NO_WINDOW)
    for process in json.loads(result.stdout):
        path = process.get("ExecutablePath")
        if not path:
            raise ValueError("有同名进程的路径不可读，暂时无法确认正式游戏已经退出。")
        if Path(path).resolve() == exe.resolve():
            raise ValueError("正式 Steam 游戏正在运行，请退出后再安装。")


@contextmanager
def installation_lock(root):
    import hashlib

    scope = hashlib.sha256(str(root).casefold().encode("utf-8")).hexdigest()
    kernel = ctypes.WinDLL("kernel32", use_last_error=True)
    kernel.CreateMutexW.argtypes = [ctypes.c_void_p, ctypes.c_int, ctypes.c_wchar_p]
    kernel.CreateMutexW.restype = ctypes.c_void_p
    kernel.CloseHandle.argtypes = [ctypes.c_void_p]
    handle = kernel.CreateMutexW(None, False, f"Local\\ColdWarPlayerGains-{scope}")
    code = ctypes.get_last_error()
    if not handle:
        raise ctypes.WinError(code)
    try:
        if code == 183:
            raise ValueError("另一个倍率模组安装器正在操作此游戏数据。")
        yield
    finally:
        kernel.CloseHandle(handle)


def inspect_target(target):
    if not checked_path(target, directory=True, optional=True):
        return False
    info = target / "info.json"
    checked_path(info)
    validated_info(info.read_bytes())
    for item in target.iterdir():
        if item.name not in REQUIRED | OPTIONAL | LICENSES:
            raise ValueError(f"目标模组目录含有未知文件，保留现状：{item.name}")
        checked_path(item)
    return True


def matches(target, payload):
    return ({item.name for item in target.iterdir()} == payload.keys() and
            all((target / name).read_bytes() == data for name, data in payload.items()))


def clean_tree(path):
    # Both moved mod directories are checked flat and owned before this function is used.
    if checked_path(path, directory=True, optional=True):
        for item in path.iterdir():
            checked_path(item)
            item.unlink()
        path.rmdir()


def apply(root, payload, prefs, exe):
    ensure_game_closed(exe)
    checked_path(root, directory=True, optional=True)
    root.mkdir(parents=True, exist_ok=True)
    with installation_lock(root):
        mods = root / "mods"
        checked_path(mods, directory=True, optional=True)
        mods.mkdir(exist_ok=True)
        target = mods / MOD_ID
        exists = inspect_target(target)
        original = prefs.read()
        desired = activate(original)
        if exists and matches(target, payload) and original == desired:
            return False

        workspace = Path(tempfile.mkdtemp(prefix=f".{MOD_ID}-", dir=root))
        stage = workspace / "next"
        previous = workspace / "previous"
        moved = False
        installed = False
        try:
            stage.mkdir()
            for name, data in payload.items():
                (stage / name).write_bytes(data)
            ensure_game_closed(exe)
            if prefs.read() != original:
                raise ValueError("模组启用记录在安装期间发生变化，请重新运行。")
            if exists:
                os.replace(target, previous)
                moved = True
            os.replace(stage, target)
            installed = True
            if desired != original:
                prefs.write(desired)
            if prefs.read() != desired or not matches(target, payload):
                raise ValueError("倍率模组或启用记录回读核对失败。")
        except Exception:
            try:
                if desired != original and prefs.read() == desired:
                    prefs.write(original)
                if installed:
                    os.replace(target, stage)
                if moved:
                    os.replace(previous, target)
            except Exception as recovery:
                raise RuntimeError(f"无法回滚安装。已保留安装前的文件：{workspace}") from recovery
            clean_tree(stage)
            workspace.rmdir()
            raise
        clean_tree(previous)
        workspace.rmdir()
        return True


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("mod_folder", nargs="?", type=Path, help="包含 info.json、code.dll 等文件的模组包")
    parser.add_argument("--mod-folder", dest="folder_option", type=Path, help=argparse.SUPPRESS)
    parser.add_argument("--data-dir", type=Path, help="隔离测试目录。模组设置使用本地文件且不访问注册表")
    parser.add_argument("--game-dir", type=Path, help="指定有 Steam 安装清单的正式游戏目录")
    parser.add_argument("--verify", action="store_true", help="仅核对文件和启用状态")
    args = parser.parse_args()
    if args.mod_folder and args.folder_option:
        parser.error("请只指定一次模组包路径。")
    try:
        source = args.folder_option or args.mod_folder or Path(__file__).with_name("mod")
        payload = read_package(source)
        real_data = (local_low() / DATA_SUBDIR).resolve() if os.name == "nt" else None
        if args.data_dir is not None:
            root = args.data_dir.resolve()
            if root.parent == root or root == real_data or real_data is not None and real_data in root.parents:
                raise ValueError("--data-dir 必须指向与正式游戏数据隔离的测试目录。")
            prefs, exe = Preferences(root / f"{PREF_NAME}.bin"), None
        else:
            root = real_data
            prefs = Preferences()
            exe = None if args.verify else installed_steam_game(args.game_dir)
        if root is None:
            raise ValueError("此安装器的正式安装仅支持 Windows。")
        target = root / "mods" / MOD_ID
        if args.verify:
            checked_path(root, directory=True)
            checked_path(target.parent, directory=True)
            current = prefs.read()
            if not inspect_target(target) or not matches(target, payload) or current != activate(current):
                raise ValueError("倍率模组文件或启用状态与安装包不符。")
            print(f"已核验倍率模组与启用状态：{target}")
        else:
            changed = apply(root, payload, prefs, exe)
            print(f"{'已安装并启用' if changed else '已核验现有安装'}倍率模组：{target}")
        return 0
    except (OSError, ValueError, RuntimeError, subprocess.SubprocessError) as error:
        print(f"倍率模组安装器：{error}", file=sys.stderr)
        return 1


if __name__ == "__main__":
    sys.exit(main())
