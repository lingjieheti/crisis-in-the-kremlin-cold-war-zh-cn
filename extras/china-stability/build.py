"""Build the optional Cold War mod from the local game and Lib.Harmony 2.4.3."""

import argparse
import hashlib
import os
from pathlib import Path
import subprocess
import tempfile
from zipfile import ZipFile, ZIP_DEFLATED

HERE = Path(__file__).resolve().parent
MOD = "local-china-stability-zero"
GAME_SHA = "4c4733e37a3a54557171c863190c1fe358f326aacb7b5a0a321567c48f7cddb4"
HARMONY_SHA = "8ac54fdf0fab257148d68bc744d67609b74554ee72a4f3452e32030eaad009c6"


def build(game: Path, harmony: Path, output: Path):
    if (HERE / "scope.txt").read_text("utf-8-sig").strip() != "all":
        raise ValueError("The release must default to all campaigns")
    if f'const string GameSha = "{GAME_SHA}";' not in (HERE / "ChinaStability.cs").read_text("utf-8"):
        raise ValueError("Runtime and build checks must target the same game assembly")
    managed = game / "CrisisInTheKremlin2_Data/Managed"
    if hashlib.sha256((managed / "Assembly-CSharp.dll").read_bytes()).hexdigest() != GAME_SHA:
        raise ValueError("Expected the Windows game build 27532544")
    if harmony.suffix.lower() == ".nupkg":
        with ZipFile(harmony) as package:
            library = package.read("lib/net472/0Harmony.dll")
    else:
        library = harmony.read_bytes()
    if hashlib.sha256(library).hexdigest() != HARMONY_SHA:
        raise ValueError("Expected Lib.Harmony 2.4.3 for net472")

    compiler = Path(os.environ["SystemRoot"]) / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
    assemblies = ["mscorlib", "System", "System.Core", "netstandard", "UnityEngine.CoreModule", "Assembly-CSharp"]
    output.mkdir(parents=True, exist_ok=True)
    archive = output / "coldwar-china-stability.zip"
    with tempfile.TemporaryDirectory() as folder:
        temp = Path(folder)
        lib = temp / "0Harmony.dll"
        lib.write_bytes(library)
        dll = temp / "ColdWarChinaStability.dll"
        subprocess.run([
            str(compiler), "/nologo", "/noconfig", "/nostdlib+", "/codepage:65001", "/target:library",
            "/optimize+", "/out:" + str(dll), "/r:" + str(lib),
            *("/r:" + str(managed / (name + ".dll")) for name in assemblies),
            str(HERE / "ChinaStability.cs")
        ], check=True)
        with ZipFile(archive, "w", compression=ZIP_DEFLATED, compresslevel=9) as bundle:
            bundle.write(dll, MOD + "/code.dll")
            bundle.write(lib, MOD + "/0Harmony.dll")
            bundle.write(HERE.parent / "player-gains/LICENSE-Harmony.txt", MOD + "/LICENSE-Harmony.txt")
            for name in ("info.json", "icon.png", "scope.txt"):
                bundle.write(HERE / name, MOD + "/" + name)
            for name in ("Set-ChinaStability.cmd", "Set-ChinaStability.ps1", "README.md"):
                bundle.write(HERE / name, name)
    print(archive)
    print("SHA-256", hashlib.sha256(archive.read_bytes()).hexdigest())


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("game", type=Path)
    parser.add_argument("harmony", type=Path)
    parser.add_argument("--output", type=Path, default=HERE / "dist")
    args = parser.parse_args()
    build(args.game, args.harmony, args.output)
