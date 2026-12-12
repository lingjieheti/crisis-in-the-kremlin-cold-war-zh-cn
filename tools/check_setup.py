"""Exercise the distributed Windows installer against a temporary Steam manifest."""
from pathlib import Path
import os
import subprocess
import sys
import tempfile

HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
from steam_game import APP_ID, ASSET, EXECUTABLE


def run(exe, args, cwd, expected, message):
    # Only the bundled interpreter is available to the installer.
    env = {k: v for k, v in os.environ.items() if k.upper() not in ("PYTHONHOME", "PYTHONPATH", "VIRTUAL_ENV")}
    env["PATH"] = str(Path(os.environ["SystemRoot"]) / "System32")
    result = subprocess.run([str(exe), *map(str, args)], cwd=cwd, env=env, capture_output=True,
                            encoding="utf-8", errors="replace", timeout=120)
    output = result.stdout if expected == 0 else result.stderr
    if result.returncode != expected or message not in output or "Traceback" in result.stderr:
        raise AssertionError((args[0], result.returncode, output))


def check(exe):
    with tempfile.TemporaryDirectory(prefix="汉化 检查 ") as tmp:
        root = Path(tmp)
        run(exe, ["--locate", root], root, 1, "Steam")
        apps = root / "steamapps"
        game = apps / "common/测试版本"
        for name in (EXECUTABLE, ASSET):
            file = game / name
            file.parent.mkdir(exist_ok=True, parents=True)
            file.touch()
        run(exe, ["--inspect", root], root, 1, "Steam")
        run(exe, ["--inspect", game], root, 0, str(game.resolve()) + "\tunknown")
        run(exe, ["--build", game], root, 0, "unknown")
        acf = apps / ("appmanifest_" + APP_ID + ".acf")
        acf.write_text(f'"appid" "{APP_ID}"\n"installdir" "{game.name}"\n"buildid" "246810"\n', encoding="utf-8")
        run(exe, ["--inspect", game], root, 0, str(game.resolve()) + "\t246810")
        run(exe, ["--build", game], root, 0, "246810")
        run(exe, ["--locate", game], root, 0, str(game.resolve()))
        run(exe, ["--inspect", "."], game, 0, str(game.resolve()) + "\t246810")
        run(exe, ["--build", game.relative_to(root)], root, 0, "246810")
        alias = game.with_name("测试~目录")
        for name in (EXECUTABLE, ASSET):
            file = alias / name
            file.parent.mkdir(exist_ok=True, parents=True)
            file.touch()
        run(exe, ["--inspect", "."], alias, 0, str(alias.resolve()) + "\tunknown")
        # Re-read every time. Never attribute one game's build to another directory.
        for app, folder in [("0", game.name), (APP_ID, "other"), (APP_ID, "../测试版本")]:
            acf.write_text(f'"appid" "{app}"\n"installdir" "{folder}"\n"buildid" "112"\n', "utf-8-sig")
            run(exe, ["--inspect", game], root, 0, str(game.resolve()) + "\tunknown")
        acf.write_text(f'"AppId" "{APP_ID}"\n"InstallDir" "{game.name}"\n"BuildId" "9001"', "utf-8-sig")
        run(exe, ["--inspect", str(game) + "\\"], root, 0, str(game.resolve()) + "\t9001")
        (game / ASSET).unlink()
        run(exe, ["--inspect", game], root, 1, "Steam")
    print("Packaged EXE passed directory validation and Steam build checks.")


if __name__ == "__main__":
    check(Path(sys.argv[1]).resolve() if len(sys.argv) > 1 else next((HERE.parent / "dist").glob("*-Setup.exe")))
