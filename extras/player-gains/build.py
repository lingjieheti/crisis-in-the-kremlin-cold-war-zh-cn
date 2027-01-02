import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import zipfile


HERE = Path(__file__).resolve().parent
ASSEMBLY_SHAS = {
    "33efdcf647c4fab3a180722a5fb8f41576fbb92e4b901b18c7de54bbe514c3f3",
    "6f4528de2063c45f5d7def2ecc6bb15bc9775a417440e5757bd6e0e04654608b",
    "4c4733e37a3a54557171c863190c1fe358f326aacb7b5a0a321567c48f7cddb4",
}
HARMONY_SHA = "f07af11a0d62447e7e1b6e3fcf1e28fc75d9f8d1abf2d6ee79aabcdc4db43e88"
MOD_ID = "coldwar-player-gains"


def digest(file):
    with file.open("rb") as stream:
        return hashlib.file_digest(stream, "sha256").hexdigest()


def build(game, destination, harmony, license_file):
    managed = game / "CrisisInTheKremlin2_Data/Managed"
    if digest(managed / "Assembly-CSharp.dll") not in ASSEMBLY_SHAS:
        raise ValueError("Unsupported Cold War game assembly")
    if digest(harmony) != HARMONY_SHA:
        raise ValueError("Harmony release does not match its published SHA-256")
    folder = destination / MOD_ID
    folder.mkdir(parents=True, exist_ok=True)
    library = folder / "0Harmony.dll"
    with zipfile.ZipFile(harmony) as package:
        reference = next(name for name in package.namelist()
                         if name.replace("\\", "/").endswith("net472/0Harmony.dll"))
        library.write_bytes(package.read(reference))
    shutil.copyfile(license_file, folder / "LICENSE-Harmony.txt")

    compiler = Path(os.environ["SystemRoot"]) / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
    references = [managed / (name + ".dll") for name in (
        "mscorlib", "System", "System.Core", "netstandard", "Assembly-CSharp", "UnityEngine.CoreModule",
        "UnityEngine.UI", "UnityEngine.UIModule", "UnityEngine.TextRenderingModule", "Unity.TextMeshPro"
    )]
    subprocess.run([str(compiler), "/nologo", "/noconfig", "/nostdlib+", "/codepage:65001", "/target:library",
                    "/optimize+", "/out:" + str(folder / "code.dll"),
                    *("/r:" + str(path) for path in [*references, library]),
                    str(HERE / "ColdWarPlayerGains.cs"), str(HERE / "ColdWarPlayerGainMenu.cs"),
                    str(HERE / "ColdWarBudgetIncome.cs"), str(HERE / "ColdWarInflation.cs"),
                    str(HERE / "ColdWarLawBribes.cs"),
                    str(HERE / "ColdWarLawBribeButton.cs"), str(HERE / "ColdWarLawBribeText.cs"),
                    str(HERE / "ColdWarFactionConspiracies.cs"), str(HERE / "ColdWarMassBribe.cs"),
                    str(HERE / "ColdWarDirectFaction.cs"), str(HERE / "ColdWarBatchFaction.cs"),
                    str(HERE / "ColdWarUnban.cs"), str(HERE / "ColdWarBatchDiplomacy.cs")], check=True)
    manifest = dict(
        modType="CSharp", displayedName="玩家收益倍率", id=MOD_ID, minVersion="1.2.5", maxVersion="1.2.5",
        description="开局可选 2–10 倍月收入、政治资本、科研和人物初始点数。转型和市场经济适配通胀。法律页支持一键贿赂，政治家页支持补满全员好感、单人改派、按筛选批量改派和解禁党派。地图国家面板的经济页可一键贸易、批量援助、投资或提供政治支持。",
        electionsInDemocracies=True, ordinaryEvents=True, dialogEvents=True, newspaperEvents=True,
        superEvents=True, crisisEvents=True, scienceDecisions=True, startDecisions=True, otherDecisions=True,
        scienceModificators=True, startModificators=True, otherModificators=True, disabledEvents=[],
        dependencies=[], loadAfter=[]
    )
    (folder / "info.json").write_text(json.dumps(manifest, indent=2, ensure_ascii=False) + "\n", "utf-8")
    print(folder)
    print("code.dll SHA-256", digest(folder / "code.dll"))
    print("0Harmony.dll SHA-256", digest(library))


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("game", type=Path)
    parser.add_argument("destination", type=Path)
    parser.add_argument("harmony", type=Path)
    parser.add_argument("license", type=Path)
    args = parser.parse_args()
    build(*(value.resolve() for value in (args.game, args.destination, args.harmony, args.license)))
