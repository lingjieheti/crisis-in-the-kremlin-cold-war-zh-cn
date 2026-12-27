"""Build a local-only Chinese translation from the player's Workshop copy."""
import argparse
import base64
from contextlib import contextmanager
from collections import Counter
import hashlib
import json
import os
from pathlib import Path
import re

import stat
import subprocess
import sys
import tempfile
import xml.etree.ElementTree as ET

HERE = Path(__file__).resolve().parent
sys.dont_write_bytecode = True
# Windows' embedded runtime can omit the executed script's folder from sys.path.
sys.path.insert(0, str(HERE))
import font_patch
import game_paths
import display_layout
import runtime_ui
import controller_text
import achievement_language

MOD = "zhcn-coldwar-local"
ORIGINAL_ID = "114514"
ITEM = "3523398274"
GAME = "1922740"
BUILD = "27532544"
NOV28_BUILD = "26995703"
NOV26_BUILD = "26977018"
ECONOMY_BUILD = "26955082"
PLANETARIUM_BUILD = "26891377"
LEGACY_BUILD = "26243566"
RESOURCE = Path("CrisisInTheKremlin2_Data/resources.assets")
LANGUAGES = {
    BUILD: {
        "en": (8077908, 4150541, "3f86abf5f60e4b30e7e55bb8111ab6ca09e9226be742a972d331b1b70e735ca2"),
        "ru": (1169308, 6466133, "91038ea56a2add9606e1fe31ccf1ee7e27881d69d029604c2f387a7e8e0f2aff"),
    },
    NOV28_BUILD: {
        "en": (8212652, 4054034, "76cb8140dd4604e74c14770a1a21ea8d51f93d10ffeaea186b978a53b85f17d6"),
        "ru": (1351596, 6320820, "d85e74b594a8081c54f643dd0dd833ec772c1a182400d6a7bd389a73995e4a28"),
    },
    NOV26_BUILD: {
        "en": (8212652, 4054034, "67e4382b30ab5853e491c511601158d44589c15e1a776fb942f28a844b9b91d2"),
        "ru": (1351596, 6320819, "b12dcf10aedff377921f0869e981ba688c2576c8277f3c6d14e03d1a1f4da74f"),
    },
    ECONOMY_BUILD: {
        "en": (8211228, 4053021, "b4f7363fa7af7e91aed306fd429cb4760dbd6ad9002c9e1bb91cddd7f452009f"),
        "ru": (1351596, 6319392, "8f815a0a80e0eece31c7521b5f3f702cefb54cbccf9a91eecb457dcb198234cb"),
    },
    PLANETARIUM_BUILD: {
        "en": (8140652, 4006556, "86519454bbba7244f57119522470ddcb31e756ec6019616f19e84868b7d2e90d"),
        "ru": (1350236, 6250177, "8e60cf4a059d129447fff556b23c06000b330626c6b13682a9e546aa61950642"),
    },
    LEGACY_BUILD: {
        "en": (7702580, 3803613, "2c0187ea472425ea3fff62d0d12ba40e37fa030ca8726fe79308d1cc361eabd0"),
        "ru": (1257820, 5939182, "0ed08d09f1ad61a8a4777584a2bfd6368d58b26d6c9dcf1017886e64c4da0736"),
    },
}
XML_HASH = "512aeb5ce5adc1f80682d5cc9c0fc6a8005e1bb057ae16d3080576b3e020ef61"
ARCHIVE_XML_HASH = "d4aa3fa9c02d761a11e70dabb7dcd5dd643af5d772ea1b4307403935cce17061"
V1_XML = "ea80a26f85d54e6f1c7ca3e83ba607a41502d7f903e5cb7047e22048e5aa8314"
V1_2_XML = "1936bf8b50353cbf81bd7b64616bc372e259465bbbc9fcc73e02d2719ede31aa"
V122_OUTPUT = {
    LEGACY_BUILD: "9b52edb3378c45b98beab0cfdc2ec45cc43d59bf332bd3cceb10d30fcc4bf2a1",
    PLANETARIUM_BUILD: "8c16176ddc23fcd38b02c675c52db9751b020d6433a8d056a8ff0bad2249f99b",
    ECONOMY_BUILD: "4ee66202a495c8fd187f5c410267fe1f2fe7f3c701ac2127d48cb0358bdc4596",
}
V123_OUTPUT = {
    LEGACY_BUILD: "725cd507a6bbade071a71cd110893abe0153a6cfd22cd40c0f7d5021be8aaded",
    PLANETARIUM_BUILD: "49b3fc76a698bf3724cc6dacf05e2f7f7ceb7af892f7ac2d400a2482e51edbb3",
    ECONOMY_BUILD: "0547e7b6eabbe6d5c9b1cf90d6ad19ab140178e3d8b4e23bd632bfb5ce7618d5",
}
LEGACY_XML = "35d22fb940414f1b27c14734684f030c93d9b1b4f60a4bf344d82699586c8a5e"
PLANETARIUM_XML = "26920b91549bf9d8f025c7da05a26c6d6a7d8a118b886d9c306c55df9ed2cda1"
V125_XML = "18648adc8d6f4c405a8320cc89efe78bad3f1e702dafadcef830462d50bcf820"
V126_XML = "527f148b428758c0de0f6e4218e998d1971488cb41c20eb88508c4352c59c37f"
ECONOMY_XML = "bcd572c7a596ff388840336d6cadc59e8afff44bb970b70acb77cd7925919dce"
LEGACY_REVIEWED = "49b1fb060a15a1645c6ae62388ced2ada55da8b7cb6af80d2a912aa83779dfd1"
PLANETARIUM_CLEAN = "7d882098f34176be6e4780e25bfe1ab90996695793deaa3005b309e51b735993"
ECONOMY_CLEAN = "2e15a7bc4c6487150aeecb6f842b8f69e0ff09c2c74986a8453104ee23f22619"
NOV26_XML = "76a61af6ed6edc34e00b5662c490dc297605613bfe5cf3caed7849cd9be50616"
V127_OUTPUT = {LEGACY_BUILD: LEGACY_REVIEWED, PLANETARIUM_BUILD: PLANETARIUM_CLEAN,
             ECONOMY_BUILD: ECONOMY_CLEAN, NOV26_BUILD: NOV26_XML,
             NOV28_BUILD: "1f67f385ebabe93dc432d787f27e78788c481835867430744265033a3907009b"}
V128_OUTPUT = {
    LEGACY_BUILD: "94faa0e9ca10697ddfbc409638bd72913c0db6ac307a99f4b47da0d867c6185c",
    PLANETARIUM_BUILD: "c24962beea9e1d0e23fee3a97ae7ce9409e9516dc43c959c8b7def876c98a28a",
    ECONOMY_BUILD: "8cade2887c6bea2853fb8545b8fee92dd69c27250c5524c527efc72bd09fb4df",
    NOV26_BUILD: "294ee15d4a8d01d0d95f8496536c34d65464290fa5c7e6dd8328bec33faa87b6",
    NOV28_BUILD: "f6fa86ed289c0563c846807247f30191b00f328d50b3cb45dfdc4ba2f78f2dae",
}
V129_XML = "c86c52b128585cd0bcea806223e7844f06e617889591e6bab2b96895f18b30d0"
V129_OUTPUT = {
    LEGACY_BUILD: "8ce4adeeb8ea0eb0f8a663fae1f0076d284eb10c4115b26c5b38196ee4395210",
    PLANETARIUM_BUILD: "48b4506c010501a6eb8c695e29c877ca7b1792a0eb57032998de40350059a19f",
    ECONOMY_BUILD: "5665b20a88c6596b2b96e99bd4030ff8d1e27e0f2b21ec12116b4b8f33384247",
    NOV26_BUILD: "7d70970ae87d85d7618eb0ca16072341f5e8be044bae87f4339beda8dfe32d07",
    NOV28_BUILD: V129_XML,
}
V1210_XML = "5fe1cf0c7dc5a2f284574ff5978b28d0cdc1e9d89a6b9de3487fcf422665dc68"
V1210_OUTPUT = {
    LEGACY_BUILD: "3f6f5ebf552df755c110c668f51be7c0d258739c3cadebe52b7059edbe211f4c",
    PLANETARIUM_BUILD: "df72219c6ef5363c85fb876eb503b9c54143acbee06812a5bcc66636108820cd",
    ECONOMY_BUILD: "8f2a9de4d7dc47cf9e370514cb44d8a702ff2294fc116409734df526b0c828ef",
    NOV26_BUILD: "271c71c6876261582a7d039419d9de94cd9e0660d645774400e5385ba5695de5",
    NOV28_BUILD: V1210_XML,
}
V1211_XML = "a638adf4fbe85d95d72661a1ea01fe034a8f0b3d4aa96f28784d60ad8610e658"
V1211_OUTPUT = {
    LEGACY_BUILD: "25a7887d773dcc2374aaad8b87ef3b8face9f6da3737604343edba8add98a6b7",
    PLANETARIUM_BUILD: "42ae8ee02f3639b8c39b016151e347bcb9909e046586fe11ddef82447e06becb",
    ECONOMY_BUILD: "54999c08b0183ef942d501a2cb4cbce4392893619ec9e2c2500ea421aaf744cb",
    NOV26_BUILD: "a9768c2500a84e1a434b73737f268a23c25df69daa7b0732e0e6190703779aeb",
    NOV28_BUILD: V1211_XML,
}
V1212_XML = "fdbdbb53ef18a48b970dfe0b52afb9266f917ab0a4df5db8ae34443a5e66e928"
V1212_OUTPUT = {
    LEGACY_BUILD: "e73f896b4022692bdff91bb4c109d0b1896896eb6691af1fc6e86a6e803e114e",
    PLANETARIUM_BUILD: "ebd4612ff113f3e88f1a0ce29de46f2ea4ce2d8c5e5191ea3fcb119f23429f85",
    ECONOMY_BUILD: "a1effd43f89bdf537d8a22efdf41d4937f27f5edd0361d226716e55dc274b59f",
    NOV26_BUILD: "4c7af9b039d91c0f4e9124f153e7e9c09d3d072c0a03050fe2e8d0d2644a423c",
    NOV28_BUILD: V1212_XML,
}
V1213_XML = "ce55cacf21c346f8d0cd392de1bf22ccf95f0ce0b0cfa7836e10d29260b1c36a"
V1213_OUTPUT = {
    LEGACY_BUILD: "dc45e5643be700f44d04dee2f5ebaa75f35ed46497eeed904f9fec051f1d879f",
    PLANETARIUM_BUILD: "efc7d14643c218732559abf3af6d1d0e1599eeed39c2c90f384aebed4bdfa976",
    ECONOMY_BUILD: "0cfcb8381c364acd011604e33fd2ac93b1893567e0f93423ebb3eba9ee44d8d9",
    NOV26_BUILD: "44d1f083e93dfb14e58a361e126002f7c0acd3fc946ba427b4537d34a8ca3738",
    NOV28_BUILD: V1213_XML,
}
V1214_XML = "e7c57e88dcb2cd4d428594f3d6aa7dad54312c743fbe42d8a02d0bf6001e4358"
V1214_OUTPUT = {
    LEGACY_BUILD: "3c9da24d3c8a7d66f96b42bed827c9e8803d1235e3a9546635cc5b0ab92222cf",
    PLANETARIUM_BUILD: "d4995fded97cac7c1f4c48b043325823b6b4abe4da1f58028293479b10350826",
    ECONOMY_BUILD: "2b2837dd704d0af8cae1ecbd21879e24121ca481ec458ee336551e651e1d4a16",
    NOV26_BUILD: "03de7cff13209f2691d1784631b7a38fafb5eef184c85a86cfd56d4cbc4e4bde",
    NOV28_BUILD: V1214_XML,
}
V1215_XML = "af898a44d49fab818aae296e04daa07af7bfb04b67e11ada559c8e48e34606f3"
V1215_OUTPUT = {
    LEGACY_BUILD: "596bef57b02a955351da42458437840af1277b40aaf8cb52bb6c0d19089d18d0",
    PLANETARIUM_BUILD: "d902fc140c0f49183fce1d6b7cd55fdb499c6aade67870f50b68c35d953c1055",
    ECONOMY_BUILD: "d67e780596fab173845949e149e5d21f848681a5cf302438b870ad5a9aa9407b",
    NOV26_BUILD: "91087e283dc7c6540cd5f44f0e1dfc1a9342927463eca4857388230338985d08",
    NOV28_BUILD: V1215_XML,
}
V1216_XML = "19879da9b6142e1a03bd1eea9269bad648bb24e7e7498b7888cd25b584ff9f82"
V1216_OUTPUT = {
    LEGACY_BUILD: "c13599561324a6a25ec3cbb7341baa643e0fd9334046a18d06ff5eedc37d051c",
    PLANETARIUM_BUILD: "e08717be71f670eaf155e51cfbf5c00ba24f432c40ef6046a7323346bcfa1528",
    ECONOMY_BUILD: "bee819241b6d9209c04d0326d5e50646fee62914b3276b58958df8e6136c7436",
    NOV26_BUILD: "5eee7c112d581e4186b432581d465f5aa8fcc872711bdd16ff709b5d673e345c",
    NOV28_BUILD: V1216_XML,
}
V1217_XML = "e50fb804ece46a376836e0870b52a5b56db39583ea65e3f66785fe1ff793f421"
V1217_OUTPUT = {
    LEGACY_BUILD: "390ae002a204383c51c80809e67ac658678e8bd5839914c206d9692c8ae83830",
    PLANETARIUM_BUILD: "96e2c3698112c12f772f4f843384bbe5fef0dda3909cf9abcf9d89f958d6c1a0",
    ECONOMY_BUILD: "04c41788760d5a6354c53e4f06240ad32ddeba521cf7cda4960b60620ee24606",
    NOV26_BUILD: "48bb0534323665004d5eff47bee187c62d310f49641f6055b0dfb3695487338e",
    NOV28_BUILD: V1217_XML,
}
V1218_XML = "8facfe105e8985edddb811a1b76dcb3907e350a1a34e4080af5ac55772e24b8d"
V1218_OUTPUT = {
    LEGACY_BUILD: "590f0568cb115236280a712e83053230bb605d2df7fdd94837347dab6058a622",
    PLANETARIUM_BUILD: "964a3c96081526996bf6ae4118acee17b82ff5671ba1ad5b2c6679cbed3e6ffa",
    ECONOMY_BUILD: "52eb9e3634f4dbaebb7ffca90482c690072f9d530ab206f9a71680299f0f00ff",
    NOV26_BUILD: "d6aaf9bd7f2a0a06bd2f36f3370fe7b15919e9892c2b842cfa83863416fab920",
    NOV28_BUILD: V1218_XML,
}
RELEASE_XML = "7bdf45456af5556be53fbd3f0aea25ec5ed6bbd3ffc6a70a6f0813feec1db0c5"
V1220_REGIONS_XML = "8b6687d0d5bbb841ef539e6114465f6ac506c69fb03544da9f877bff839eab83"
OUTPUT_XML = {
    BUILD: "e18c0ec8300c428ebf9f080ccdb0a17a6b8bf0d9a91c595a00af8416bf7da548",
    LEGACY_BUILD: "9ab7953eedc3a2309902145f1202f83684ad657bb34c4a5516e14802fab5c82f",
    PLANETARIUM_BUILD: "c03ae13cee0c24a4f9ce233c5e3933936b5e8f2bce38108b2e9c29beba7d51c8",
    ECONOMY_BUILD: "67ab76f261483f8ce7b792292d1212f63c5edbd4b6ad180bf21c22c67d6878ba",
    NOV26_BUILD: "d4adca4fc8b54a7a9e6645ef74e6ae72318996ac5fb48a000fcd36f64f74e561",
    NOV28_BUILD: RELEASE_XML,
}
GENERATIONS = (V1_XML, V1_2_XML, V122_OUTPUT[LEGACY_BUILD], V123_OUTPUT[LEGACY_BUILD], LEGACY_XML, LEGACY_REVIEWED,
               V128_OUTPUT[LEGACY_BUILD], V129_OUTPUT[LEGACY_BUILD], V1210_OUTPUT[LEGACY_BUILD], V1211_OUTPUT[LEGACY_BUILD], V1212_OUTPUT[LEGACY_BUILD], V1213_OUTPUT[LEGACY_BUILD], V1214_OUTPUT[LEGACY_BUILD], V1215_OUTPUT[LEGACY_BUILD], V1216_OUTPUT[LEGACY_BUILD], V1217_OUTPUT[LEGACY_BUILD], V1218_OUTPUT[LEGACY_BUILD], OUTPUT_XML[LEGACY_BUILD], V122_OUTPUT[PLANETARIUM_BUILD], V123_OUTPUT[PLANETARIUM_BUILD],
               PLANETARIUM_XML, PLANETARIUM_CLEAN, V128_OUTPUT[PLANETARIUM_BUILD], V129_OUTPUT[PLANETARIUM_BUILD], V1210_OUTPUT[PLANETARIUM_BUILD], V1211_OUTPUT[PLANETARIUM_BUILD], V1212_OUTPUT[PLANETARIUM_BUILD], V1213_OUTPUT[PLANETARIUM_BUILD], V1214_OUTPUT[PLANETARIUM_BUILD], V1215_OUTPUT[PLANETARIUM_BUILD], V1216_OUTPUT[PLANETARIUM_BUILD], V1217_OUTPUT[PLANETARIUM_BUILD], V1218_OUTPUT[PLANETARIUM_BUILD], OUTPUT_XML[PLANETARIUM_BUILD],
               V122_OUTPUT[ECONOMY_BUILD], V123_OUTPUT[ECONOMY_BUILD], ECONOMY_XML, ECONOMY_CLEAN,
               V128_OUTPUT[ECONOMY_BUILD], V129_OUTPUT[ECONOMY_BUILD], V1210_OUTPUT[ECONOMY_BUILD], V1211_OUTPUT[ECONOMY_BUILD], V1212_OUTPUT[ECONOMY_BUILD], V1213_OUTPUT[ECONOMY_BUILD], V1214_OUTPUT[ECONOMY_BUILD], V1215_OUTPUT[ECONOMY_BUILD], V1216_OUTPUT[ECONOMY_BUILD], V1217_OUTPUT[ECONOMY_BUILD], V1218_OUTPUT[ECONOMY_BUILD], OUTPUT_XML[ECONOMY_BUILD], V125_XML, V126_XML, NOV26_XML,
               V128_OUTPUT[NOV26_BUILD], V129_OUTPUT[NOV26_BUILD], V1210_OUTPUT[NOV26_BUILD], V1211_OUTPUT[NOV26_BUILD], V1212_OUTPUT[NOV26_BUILD], V1213_OUTPUT[NOV26_BUILD], V1214_OUTPUT[NOV26_BUILD], V1215_OUTPUT[NOV26_BUILD], V1216_OUTPUT[NOV26_BUILD], V1217_OUTPUT[NOV26_BUILD], V1218_OUTPUT[NOV26_BUILD], OUTPUT_XML[NOV26_BUILD], V127_OUTPUT[NOV28_BUILD], V128_OUTPUT[NOV28_BUILD], V129_XML, V1210_XML, V1211_XML, V1212_XML, V1213_XML, V1214_XML, V1215_XML, V1216_XML, V1217_XML, V1218_XML, RELEASE_XML, V1220_REGIONS_XML, OUTPUT_XML[BUILD])
HOTFIX_REMOVED = {"/system/save_resolution_question", "/ui/apply"}
REGKEY = r"Software\Nostalgames\CrisisInTheKremlin2"
PREF = "modsPrefsList_h752420768"
OWN_FILES = {"text.xml", "info.json", "icon.png"}
BUDGET_DETAIL_KEY = "ZhCNBudgetDetail"

def sha(data):
    return hashlib.sha256(data).hexdigest()

def json_bytes(value):
    return (json.dumps(value, ensure_ascii=False, indent=2) + "\n").encode("utf-8")

def read_json(path):
    return json.loads(path.read_text("utf-8-sig"))

def ensure(ok, message):
    if not ok:
        raise ValueError(message)

def game_running():
    executable = Path(os.environ["SystemRoot"]) / "System32/tasklist.exe"
    listing = subprocess.check_output([str(executable), "/fi", "imagename eq CrisisInTheKremlin2.exe", "/fo", "csv", "/nh"], creationflags=subprocess.CREATE_NO_WINDOW)
    return b"crisisinthekremlin2.exe" in listing.lower()

def base_hash(build):
    return XML_HASH if build == BUILD else ARCHIVE_XML_HASH


def discover(game=None):
    build, _ = language_data(game)
    return game_paths.workshop(game, base_hash(build))

def language_data(game=None, language="en"):
    folder = game if game is not None else game_paths.game_dir(RESOURCE)
    with (folder / RESOURCE).open("rb") as stream:
        for build, locations in LANGUAGES.items():
            offset, length, expected = locations[language]
            stream.seek(offset)
            xml = stream.read(length)
            if sha(xml) == expected:
                return build, xml
    raise ValueError("不支持此版本的游戏语言资源。支持的 Steam 构建为 " + " 和 ".join(LANGUAGES) + "。")

def check_font_build(asset, build):
    expected = {BUILD:font_patch.REGIONS, LEGACY_BUILD:font_patch.PREVIOUS, PLANETARIUM_BUILD:font_patch.INTERIM,
                ECONOMY_BUILD:font_patch.ECONOMY, NOV26_BUILD:font_patch.NOV26, NOV28_BUILD:font_patch.CURRENT}
    with asset.open("rb") as stream:
        digest = hashlib.file_digest(stream, "sha256").hexdigest()
    ensure(font_patch.asset_layout(digest) == expected[build],
           "游戏语言与字体属于不同 Steam 构建。请等待 Steam 更新完成，或在游戏属性中验证文件后再试。")

def leaf_nodes(root):
    def walk(node, path):
        if not len(node):
            yield path, node
        counts = Counter(child.tag for child in node)
        seen = Counter()
        for child in node:
            name = child.tag
            suffix = f"[{seen[name]}]" if counts[name] > 1 else ""
            seen[name] += 1
            yield from walk(child, f"{path}/{name}{suffix}")
    return dict(walk(root, ""))

def legacy_text(xml):
    root = ET.fromstring(xml)
    patch = read_json(HERE / "patch.json")
    links = read_json(HERE / "wiki_zh.json")
    for path, url in links.items():
        ensure(re.fullmatch(r"/(char_wiki_links|decision_wiki_links|doctrine_wiki_links|positions_wiki)/\w+", path)
               and re.fullmatch(r"https://zh\.wikipedia\.org/wiki/[A-Za-z0-9%._~()-]+", url)
               and path not in patch, "百科链接差分无效。")
    patch.update(links)
    # All paths in this patch have exactly one section and one unique leaf.
    for path, translation in patch.items():
        ensure(re.fullmatch(r"/[\w]+/[\w]+", path), f"无效键名 {path}")
        nodes = root.findall("." + path)
        ensure(len(nodes) == 1 and len(nodes[0]) == 0 and isinstance(translation, str), f"键无法唯一匹配 {path}")
        nodes[0].text = translation
    result = ET.tostring(root, encoding="utf-8", xml_declaration=True)
    checked = ET.fromstring(result)
    ensure(sum(1 for node in checked.iter() if not len(node)) == 18133, "文本项数校验失败。")
    ensure(all(checked.findtext("." + k) == v for k, v in patch.items()), "中文回读校验失败。")
    ensure(sha(result) == V122_OUTPUT[LEGACY_BUILD], "旧版基础译文的指纹与版本不符。")
    return result

def planetarium_credits(english, previous, introduction):
    source = english.split("|")
    starts = [i for i, line in enumerate(source) if line.startswith("Planetarium art:")]
    ensure(len(starts) == 1, "官方天象馆图片署名起点不符。")
    start = starts[0]
    photos = source[start + 1:start + 4]
    authors = ("Retro Lenses, CC BY 4.0", "Mikhail Semin, CC BY 4.0", "Frank Kovalchek, CC BY 2.0")
    ensure(len(photos) == 3 and all(author in line and "commons.wikimedia.org/wiki/File:" in line
               for author,line in zip(authors,photos)) and source[start + 4:start + 5] == [""],
           "官方图片署名、许可或链接有变。")
    lines = previous.split("|")
    fonts = [i for i,line in enumerate(lines) if line.startswith("本作使用Noto字体")]
    ensure(len(fonts) == 1, "原中文字体鸣谢位置不符。")
    at = fonts[0]
    group = [introduction, *photos, ""]
    if lines[max(0,at-len(group)):at] != group:
        ensure(not any(photo in lines for photo in photos), "已有的图片署名不完整。")
        lines[at:at] = group
    return "|".join(lines)

def merge_language(english, base, updates):
    tree = ET.fromstring(english)
    target = leaf_nodes(tree)
    previous = leaf_nodes(ET.fromstring(base))
    ensure(target.keys() >= updates.keys(), "本版中文含有游戏中不存在的键。")
    missing = target.keys() - previous.keys() - updates.keys()
    ensure(not missing, f"新版本缺少 {len(missing)} 个中文条目。")
    for key, element in target.items():
        if key in updates:
            value = updates[key]
            ensure(isinstance(value, str), f"无效译文：{key}")
            if key == "/credits/text":
                element.text = planetarium_credits(element.text, previous[key].text, value)
            else:
                element.text = value
        else:
            element.text = previous[key].text
        if key in ("/events/events121Result0var0_0", "/events/events121Result0var0_1"):
            # A literal, unpaired brace after the heading breaks the event's String.Format call.
            element.text = (element.text or "").replace("</align>}|", "</align>|", 1)
    return ET.tostring(tree, encoding="utf-8", xml_declaration=True)

def proofread(text, change):
    """Apply small local edits to the authenticated source, in Unicode code points."""
    current = sha(text.encode("utf-8"))
    if current == change["result"]:
        return text
    ensure(current == change["source"], "文字勘误与原句不符。")
    limit = len(text)
    for offset, before, after in reversed(change["edits"]):
        ensure(0 <= offset <= limit - len(before) and text[offset:offset+len(before)] == before,
               "文字勘误的片段与位置不符。")
        text = text[:offset] + after + text[offset+len(before):]
        limit = offset
    ensure(sha(text.encode("utf-8")) == change["result"], "文字勘误结果的指纹不符。")
    return text

def release_edits(xml):
    root = ET.fromstring(xml)
    nodes = leaf_nodes(root)
    for key, value in read_json(HERE / "review-1.2.3.zh-CN.json").items():
        ensure(key in nodes and isinstance(value, str), f"无效的 1.2.3 校订项：{key}")
        nodes[key].text = value
    for key, change in read_json(HERE / "proofread-1.2.3.json").items():
        ensure(key in nodes, f"未找到文字勘误条目：{key}")
        nodes[key].text = proofread(nodes[key].text,change)
    nodes["/settings/language"].text = "语言（English 为中文）"
    return ET.tostring(root, encoding="utf-8", xml_declaration=True)

def render_text(xml, build=LEGACY_BUILD, english=None):
    expected = OUTPUT_XML[build]
    current = sha(xml)
    if current == expected:
        return xml
    if build == BUILD:
        if current != V1220_REGIONS_XML:
            ensure(current == XML_HASH and english is not None,
                   "此构建需要新版工坊中文底包。请订阅 3523398274 并等待 Steam 下载完成。")
            xml = render_modern(xml, english)
        result = review_doctrine_vote_labels(xml)
        ensure(sha(result) == expected, "新构建中文资源指纹不符。")
        return result
    if current in GENERATIONS:
        ensure(GENERATIONS.index(current) < GENERATIONS.index(expected),
               "这是较新游戏构建的汉化；切回旧版游戏时，请先还原汉化，再安装对应版本。")
    if current in (V1215_OUTPUT[build], V1216_OUTPUT[build], V1217_OUTPUT[build], V1218_OUTPUT[build]):
        result = review_detail_tooltips(xml, build)
        ensure(sha(result) == expected, "旧补丁升级后的效果提示指纹不符。")
        return result
    if current in (V1213_OUTPUT[build], V1214_OUTPUT[build]):
        result = review_detail_tooltips(review_economy_tooltips(xml), build)
        ensure(sha(result) == expected, "旧补丁升级后的经济提示指纹不符。")
        return result
    if current in (V127_OUTPUT[build], V128_OUTPUT[build], V129_OUTPUT[build], V1210_OUTPUT[build], V1211_OUTPUT[build], V1212_OUTPUT[build]):
        result = review_detail_tooltips(review_economy_tooltips(review_play_labels(xml)), build)
        ensure(sha(result) == expected, "旧补丁升级后的中文指纹不符。")
        return result
    # Preserve label revisions when upgrading offline from a preceding depot.
    for earlier_build, digest in OUTPUT_XML.items():
        if earlier_build == BUILD:
            continue
        if current in (digest, V1218_OUTPUT[earlier_build], V1217_OUTPUT[earlier_build], V1216_OUTPUT[earlier_build], V1215_OUTPUT[earlier_build], V1214_OUTPUT[earlier_build], V1213_OUTPUT[earlier_build], V1212_OUTPUT[earlier_build], V1211_OUTPUT[earlier_build], V1210_OUTPUT[earlier_build], V129_OUTPUT[earlier_build], V128_OUTPUT[earlier_build]):
            current = V127_OUTPUT[earlier_build]
            break
    # Later depots reuse the published preceding generation as their base. Country labels
    # already corrected there can be carried forward without reintroducing their old suffixes.
    current = {LEGACY_REVIEWED: LEGACY_XML, PLANETARIUM_CLEAN: PLANETARIUM_XML, ECONOMY_CLEAN: ECONOMY_XML,
               NOV26_XML: V126_XML}.get(current, current)
    same_depot_release = ((build == LEGACY_BUILD and current == LEGACY_XML)
                          or (build == PLANETARIUM_BUILD and current == PLANETARIUM_XML)
                          or (build == ECONOMY_BUILD and current == ECONOMY_XML))
    recent = build in (NOV26_BUILD, NOV28_BUILD)
    if same_depot_release or (recent and current in (V125_XML, V126_XML)):
        result = xml
    elif current in (V122_OUTPUT.get(build), V123_OUTPUT.get(build)):
        result = xml
    elif build == LEGACY_BUILD:
        result = legacy_text(xml)
    else:
        ensure(english is not None, "缺少当前构建的英文语言资源。")
        from_economy = current in (V122_OUTPUT[ECONOMY_BUILD], V123_OUTPUT[ECONOMY_BUILD], ECONOMY_XML)
        if from_economy or current in (V122_OUTPUT[PLANETARIUM_BUILD], V123_OUTPUT[PLANETARIUM_BUILD], PLANETARIUM_XML):
            source = xml
            updates = {}
        else:
            source = xml if current in (V123_OUTPUT[LEGACY_BUILD], LEGACY_XML) else legacy_text(xml)
            updates = read_json(HERE / "game1257.zh-CN.json")
        if build in (ECONOMY_BUILD, NOV26_BUILD, NOV28_BUILD) and not from_economy:
            for key in HOTFIX_REMOVED:
                updates.pop(key, None)
            updates.update(read_json(HERE / "game1258.zh-CN.json"))
        if recent:
            latest = read_json(HERE / "build26977018.zh-CN.json")
            key = "/patchnotes/patch_1_2_5_7_text"
            correction = latest.get(key)
            if isinstance(correction, dict):
                original_notes = read_json(HERE / "game1258.zh-CN.json")[key].split("|")
                line = correction["remove_line"]
                ensure(original_notes.count(line) == 1, "历史更新说明的待删条目不唯一。")
                original_notes.remove(line)
                latest[key] = "|".join(original_notes)
            updates.update(latest)
        result = merge_language(english, source, updates)
    if current not in (V125_XML, V126_XML, NOV26_XML):
        result = release_edits(result)
    if recent:
        if current not in (V126_XML, NOV26_XML):
            result = review_current(result, english)
        result = review_achievements_settings(result, build)
    result = review_economy_tooltips(review_play_labels(review_condition_labels(result, build)))
    result = review_detail_tooltips(result, build)
    ensure(sha(result) == expected, "生成的本版中文指纹不符。")
    return result


def render_modern(workshop, english):
    root = ET.fromstring(english)
    original = leaf_nodes(root)
    official_text = {key: node.text for key, node in original.items()}
    community = leaf_nodes(ET.fromstring(workshop))
    for key, node in original.items():
        if key in community:
            node.text = community[key].text
    xml = ET.tostring(root, encoding="utf-8", xml_declaration=True)
    xml = review_detail_tooltips(review_economy_tooltips(review_play_labels(xml)), BUILD)
    root = ET.fromstring(xml)
    nodes = leaf_nodes(root)
    carry = read_json(HERE / "build27532544-carry.json")
    for filename, keys in carry["tables"].items():
        source = read_json(HERE / filename)
        for key in keys:
            nodes[key].text = source[key]
    for key in carry["english"]:
        nodes[key].text = official_text[key]
    for key, replacements in carry["edits"].items():
        text = nodes[key].text or ""
        for start, end, replacement in reversed(replacements):
            text = text[:start] + replacement + text[end:]
        nodes[key].text = text
    for key, translation in read_json(HERE / "build27532544.zh-CN.json").items():
        nodes[key].text = translation
    return ET.tostring(root, encoding="utf-8", xml_declaration=True)


def review_doctrine_vote_labels(xml):
    root = ET.fromstring(xml)
    nodes = leaf_nodes(root)
    for key, value in read_json(HERE / "build27532544-vote.zh-CN.json").items():
        nodes[key].text = value
    return ET.tostring(root, encoding="utf-8", xml_declaration=True)


def review_play_labels(xml):
    root = ET.fromstring(xml)
    # The game appends the country/alliance after the label. Each free-standing
    # category must also read correctly when used as a grouped requirement.
    labels = {
        # The document places its address at 88% of the line, splitting the
        # Chinese address between opposite margins. Keep the native date anchor.
        "event_document_desc/Moscow": "<pos=72%>莫斯科，克里姆林宫",
        "events/events264Desc": "@1991年6月25日，斯洛文尼亚和克罗地亚同时宣布独立。南斯拉夫政府随即派南斯拉夫人民军进入斯洛文尼亚，试图夺回边境控制权。斯洛文尼亚国土防卫部队早有准备，组织抵抗。|@主要战斗发生在边境、布尔尼克机场附近和战略公路沿线。南斯拉夫人民军士气低落，又面临国际压力，战事仅持续十天。7月7日，双方签署《布里奥尼协议》。按照协议，人民军撤军，斯洛文尼亚宣布暂缓实施独立宣言。|@实际上，克罗地亚和斯洛文尼亚都已脱离贝尔格莱德的控制。战火逐渐转向克罗地亚境内，南斯拉夫人民军准备在以塞尔维亚人为主的克拉伊纳地区发动攻势。",
        "events/events480Title": "“团结工会80”发起罢工",
        "events/events480Desc": "@马里安·尤尔奇克曾领导1980年8月的什切青罢工，并签署《什切青协议》。他始终不接受圆桌会议达成的协议。不满莱赫·瓦文萨与当局妥协的工会人士聚集在他领导的“团结工会80”旗下，号召什切青和格但斯克的造船厂以及西里西亚的矿工罢工。罢工委员会要求圆桌会议后成立的{6}政府辞职。|@华沙征求我们的意见。我国驻波大使馆建议政府与尤尔奇克谈判，在工资问题上让步。克格勃准备协同波兰安全部门拘捕罢工委员会成员。瓦文萨在1981年的团结工会主席选举中击败过尤尔奇克；只要我们出资，他就愿意争取工人脱离“团结工会80”。外交部建议由波兰人自行解决。|@莫斯科要介入波兰工人与政府的争端吗？",
        "events/events480Answer0": "建议波兰政府与尤尔奇克达成协议",
        "events/events480Answer1": "动用克格勃镇压罢工",
        "events/events480Answer2": "资助瓦文萨对抗尤尔奇克",
        "events/events480Strength": "“团结工会80”实力：{0}。莫斯科不介入时，达到{1}点即可执政。",
        "events/events480StrengthAnswers": "此前选择的影响（“工作组”、强硬派第一书记、“无产阶级”）",
        "events/events480StrengthLiberalization": "波兰自由化程度不高于40",
        "events/events480Outcome0": "罢工平息",
        "events/events480Result0": "@政府与罢工委员会在什切青签署协议。造船厂工人和矿工获加薪，“团结工会80”登记为合法工会，并在物价委员会取得代表席位。|@罢工随之结束。如今，尤尔奇克在工厂集会上已经能与部长平起平坐。波兰部长们向我国大使抱怨，莫斯科建议的让步削弱了他们的威信。",
        "events/events480Result1": "@在我国顾问协助下，波兰安全部门拘捕了什切青和格但斯克的罢工委员会成员，马里安·尤尔奇克遭到软禁。造船厂和矿山在警察看守下复工，支持罢工的独立报刊被查封。克格勃为这次行动投入了大量人力和精力。|@波兰政府感谢我们的援助。西方报刊称之为“第二次戒严”，西方各国政府要求释放被捕者。",
        "events/events480Result2": "@经格但斯克中间人转交的资金，使团结工会地区委员会能给罢工者比尤尔奇克承诺的更多补助。莱赫·瓦文萨走访沿海造船厂，呼吁工人不要让“团结工会80”造成分裂。各地委员会相继回到瓦文萨一方，尤尔奇克在什切青只剩少数支持者。|@政府承认瓦文萨领导的团结工会是物价谈判的伙伴。我们与华沙的关系也有所改善。",
        "events/events480Result3var0": "@“团结工会80”的罢工没有蔓延到什切青以外。格但斯克造船工人和西里西亚矿工没有响应尤尔奇克。什切青罢工委员会只争取到重新审议生产定额的承诺，便结束了罢工。|@政府承诺给什切青的造船厂下新订单。华沙赞赏我们的克制，双方关系略有改善。",
        "events/events480Result3var1": "@“团结工会80”的罢工蔓延到波兰沿海地区和西里西亚，{6}政府辞职。马里安·尤尔奇克组建新内阁，宣布波兰是“劳动与信仰之国”，并禁止向外国人出售工厂。|@尤尔奇克不欠我们人情，但沿海造船厂离不开我们的石油和市场。新政府重申波兰的同盟义务，一开始就和莫斯科保持良好关系。西方各国政府对尤尔奇克上台反应冷淡，波兰自由派转入反对派阵营。",
        "politics_window/optimization_tooltip_char": "人物属性加成：+{0}",
        "politics_window/optimization_tooltip_trait": "人物特质修正：{0}",
        "politics_window/optimization_tooltip_gain": "上月实际增量：+{0}",
        "icon_desc/icon44": "该加盟共和国上缴的税收：-50%",
        "icon_desc/icon45": "若该国的外交倾向不高于{2}，将在{1}个月后获得“{0}势力范围”修正",
        "events/events167Answer4var0": "用德涅斯特河沿岸与乌克兰交换克里米亚，加告兹加入{0}",
        "conditions/CountryEnterCountry": "{0}将成为{1}的一部分",
        "conditions/CountryEnterCountry_selected": "所选国家将成为{1}的一部分",
        "conditions/ChangeRegion0": "将获得",
        "conditions/NowRegion": "当前所属国家",
        "conditions/RelationsCountry": "【双边关系】",
        "conditions/liberalizationAlliance": "【成员国自由化程度】",
        "country_names/ZoneRelations1": "与西欧各国的关系",
        "save_load_menu/filter_compatible": "其他版本",
        "save_load_menu/filter_lasthero": "最后的英雄",
        "gamestart/last_hero_desc": "每局只保留一份存档。手动或自动保存都会覆盖本局旧档。",
    }
    for path, value in labels.items():
        node = root.find(path)
        if node is not None:
            node.text = value
    # The preceding Polish event and the government party card name the same union.
    for path in ("events/events479Result3", "foreign_party_desc/Poland_PopulistConservativeParty_3",
                 "foreign_party_names/Poland_PopulistConservativeParty_3"):
        item = root.find(path)
        if item is not None and item.text:
            item.text = item.text.replace("团结工会-80", "团结工会80")
    notes = root.find("patchnotes")
    if notes is not None and notes.findtext("sections"):
        # The card counter receives no section list. It recognizes uppercase
        # letters, while the detailed page matches the full section name.
        marker = "<B></B>"
        sections = notes.find("sections")
        names = {name.removeprefix(marker): marker + name.removeprefix(marker)
                 for name in sections.text.split(",")}
        sections.text = ",".join(names.get(name, name) for name in sections.text.split(","))
        for node in notes:
            if (node.tag == "text" or node.tag.endswith("_text")) and node.text:
                node.text = "|".join(names.get(line, line) for line in node.text.split("|"))
    return ET.tostring(root, encoding="utf-8", xml_declaration=True)


def review_condition_labels(xml, build):
    root = ET.fromstring(xml)
    # These suffixes were added to localized player-country components by this patch.
    # On the four newer depots the game picks only the Latin fragment as the name.
    # The oldest depot cannot display an all-Chinese short form.
    if build != LEGACY_BUILD:
        for node in root.findall("player_country_desc/*"):
            if node.text:
                node.text = re.sub(r"-[A-Z][A-Z0-9]{0,6}$", "", node.text)
    for path, value in {
        "conditions/hasCountryLeft0": "左翼执政（{0}）",
        "conditions/hasCountryLeft1": "非左翼执政（{0}）",
        "conditions/religionModif0": "主导信仰为{0}",
        "conditions/religionModif1": "主导信仰并非{0}",
        "conditions/groupReligion0": "主导信仰",
        "modif_names/modif68": "主导信仰",
        "modif_desc/modif0var5": "来自主导信仰",
        "modif_desc/modif68": "主导信仰状态：",
        "modif_desc/modif68var5": "斯拉夫本土信仰",
    }.items():
        node = root.find(path)
        if node is not None:
            node.text = value
    return ET.tostring(root, encoding="utf-8", xml_declaration=True)


def review_economy_tooltips(xml):
    root = ET.fromstring(xml)
    labels = {
        "expense_type/expense_type1": "士兵给养",
        "expense_type/expense_type26": "服务业投入",
        "expense_type/expense_type32": "债务利息",
        "statistic_values_names/ServicesEffectiveness": "服务业效能",
        "expense_desc/expense_type17": "<color=#691899>工资最低为社会支出的 25%。</color>",
        "expense_desc/expense_type_min_share":
            "<color=#691899>低于预算的 {0}%（最低 {1}）时，部分增益减半。另扣减就业和自我实现，增强激进反对派。</color>",
        "economic_window/monthly_header": "当前投入的月度效果",
        "economic_window/monthly_also": "其他月度变动：{0}",
        "expense_effects/header_numeric": "每增加 10 点投入",
        "expense_effects/header_thresholds": "部分投入档位",
        "expense_effects/above": "超出 {0} 的部分，每增加 10 点：{1}",
        "expense_effects/below": "低于 {0} 的部分，每少 10 点：{1}",
        "statistic_values_descs/ServicesEffectiveness":
            "服务业效能（%）|<color=#006907>提高</color>　竞争力、奢侈品可及性、农业实力"
            "|<color=#FF0000>降低</color>　生态"
            "|<color=#691899>视数值而定</color>　就业、自我实现、必需品可及性"
            "|服务业投入的腐败效果可在预算页查看。",
        "statistic_values_descs/CorruptionLevel":
            "固定这张提示后，展开「经济」可查上月各预算项的实际贡献。"
            "|治安、特勤、教育水平和普及程度、公民自由和活跃度、社会共识可以抑制腐败。"
            "|虚报超过 80 会推高腐败，转型经济的地下经济也会推高腐败。"
            "|降低教育及医疗可及性、竞争力、自我实现和部分收入，并削弱服务业效能的月度加成。"
            "|腐败低于 30 时，军方高层与特勤忠诚也会下降。腐败还会影响公民自由与激进反对派。"
            "|腐败会带来政治点数。计划经济下还压低军队忠诚、特勤力量、奢侈品和公共服务，推高公民活跃度。",
        "statistic_values_descs/ForgeryLevel":
            "计划经济下压低五个行业的效能上限。"
            "|其他经济下压低医疗、教育的水平与可及性，也压低生态、秩序、公共服务和就业的上限。"
            "|每月上限为 100 减虚报率。政治点数每月按虚报率的整数部分扣减。"
            "|<color=#FF0000>虚报超过 80</color> 时，超出部分每 15 点使腐败增加 1 点。"
            "|也会影响加盟共和国平均忠诚度。",
        "statistic_values_descs/OrderLevel":
            "公民安全程度。秩序越高，对腐败的抑制越强。"
            "|以 50 为中点，秩序提高会增加自我实现和特勤力量，削弱激进反对派。"
            "|秩序超过 70 会压低公民活跃度。也会影响加盟共和国平均忠诚度。",
        "statistic_values_descs/EducationAccess":
            "教育普及程度。提高可及性会抑制腐败，高于 70 还会提升教育水平。"
            "|以 50 为中点影响公民活跃度、激进反对派。还会影响自我实现、加盟共和国平均忠诚度和人口。",
        "statistic_values_descs/IPI":
            "工业绩效指数。综合重工业、轻工业、军工、农业和服务业效能。腐败和虚报越高，指数越低。",
        "doctrines_window/economySwitchConfirm": "确定切换经济体制吗？",
        "doctrines_window/inflationP": "——计划定价，需求过剩会表现为商品短缺",
        "doctrines_window/inflationM": "——价格浮动，通胀会降低预算的实际购买力",
        "doctrines_window/corruptionP": "——多数收入承受的腐败扣减减半。腐败仍会压低公共服务和部分商品供应",
        "doctrines_window/corruptionM": "——多数收入承受全额的腐败扣减",
        "doctrines_window/forgeryP": "——虚报压低五个行业的效能上限",
        "doctrines_window/forgeryM": "——虚报压低多项社会指标的上限",
        "doctrines_window/importP": "——进口总额不得超过出口额",
        "doctrines_window/importM": "——可设置再融资利率，进口上限随经济类型而定",
        "decision_desc/decision161":
            "强化当前五年计划的重点。效果最长持续 12 个月，也会在本期计划结束时终止。"
            "费用按生效月数折算，重复使用会提高费用。",
    }
    for key, old, new in (
        ("IntelligentsiaLoyalty", "影响以下数值：</color>特勤", "影响以下数值：</color>教育水平、特勤"),
        ("SpecialServicesLoyalty", "特勤部队忠诚度低于70", "特勤部队忠诚度高于70"),
        ("LiberalizationLevel", ">Decreases:</color>", ">降低：</color>"),
    ):
        node = root.find("statistic_values_descs/" + key)
        if node is not None:
            node.text = node.text.replace(old, new)
    for path, value in labels.items():
        node = root.find(path)
        if node is not None:
            node.text = value
    for node in root.findall("statistic_values_descs/*"):
        if node.text:
            node.text = node.text.replace("服务业（力量）", "服务业效能")
    expenses = root.find("expense_desc")
    if expenses is not None:
        # GetExpenseDescription reads this optional line before its dynamic summary.
        service = expenses.find("expense_type26")
        if service is None:
            service = ET.SubElement(expenses, "expense_type26")
        service.text = ("<b>服务业投入对腐败的影响</b><br>结算时按物价折算，实际投入 60 点时无影响。"
                        "<br>每多 30 点：<color=#FF0000>+1.1</color> 点／月"
                        "　每少 30 点：<color=#006400>−1.1</color> 点／月")
        budgets = root.find("expense_type")
        if budgets is not None:
            for number, lines in read_json(HERE / "budget-effects.zh-CN.json").items():
                if budgets.find("expense_type" + number) is None:
                    continue
                # Keep original descriptions and conditions in the native primary and _a slots.
                if number == "26":
                    service.text += "<br>" + lines[1]
                    lines = lines[2:]
                    title = []
                else:
                    title = ["<b>月度结算要点</b>"]
                supplement = expenses.find("expense_type" + number + "_b")
                if supplement is None:
                    supplement = ET.SubElement(expenses, "expense_type" + number + "_b")
                supplement.text = "<br>".join(title + lines)
    return ET.tostring(root, encoding="utf-8", xml_declaration=True)


TOOLTIP_QUANTITY = re.compile(
    r"(?P<signed>(?<![\w.×÷])[+−-][0-9]+(?:\.[0-9]+)?(?: *(?:个百分点|个月|点|[%％]))?)"
    r"|(?<![A-Za-z0-9_.])[0-9]+(?:\.[0-9]+)? *(?:个百分点|个月|点|[%％])"
)


def style_tooltip_values(text):
    def format_value(match):
        value = match.group()
        if match.group("signed"):
            value = "<b><size=108%>" + value.replace("-", "−", 1) + "</size></b>"
        return "<nobr>" + value + "</nobr>"

    # Do not interpret text formatting or the game's argument names as numbers.
    parts = re.split(r"(<[^<>]+>|\{[^{}]+\})", text)
    for index in range(0, len(parts), 2):
        parts[index] = TOOLTIP_QUANTITY.sub(format_value, parts[index])
    return "".join(parts)


def review_election_results(root):
    events = root.find("events")
    if events is None:
        return
    events.find("events154Desc").text = (
        "@{1}选举结束，{0}中央选举委员会刚刚公布了正式结果。"
        "{3}获得{4}{5}，席位数居首，得票率为{6}%。|@其他政党的选举结果如下：{2}"
    )
    events.find("events154Desc2").text = "议会共{1}席，组阁需要{0}席。我党（{2}）仅获{3}席，须与其他政党联合组阁。"
    events.find("events154Desc5").text = "未获席位的派别中，以下人士退出政坛：{0}。这些派别的政治局委员和其他在任官员继续留任。"
    events.find("events154Adds0").text = "下次选举将在两年后举行。|一年后即可宣布提前选举。"
    for suffix in ("one", "few", "many"):
        events.find("events154Mandates_" + suffix).text = "席"


def review_detail_tooltips(xml, build):
    root = ET.fromstring(xml)
    review_election_results(root)
    updates = read_json(HERE / "action-tooltips.zh-CN.json")
    if build == LEGACY_BUILD:
        updates.update(read_json(HERE / "action-tooltips-26243566.zh-CN.json"))
    for path, text in updates.items():
        node = root.find(path)
        if node is not None:
            if path.startswith(("decision_desc/", "science_descs/", "modif_desc/", "pseudoModificator/")):
                text = style_tooltip_values(text)
            node.text = text
    multi_select = root.find("map_left_panel_ui/multi_select_hint")
    if multi_select is not None:
        multi_select.text = "可同时对多国执行。<br>按住 Ctrl 用鼠标左键点选，或按住 Shift 框选。"
    expenses = root.find("expense_desc")
    names = root.find("statistic_values_names")
    descriptions = root.find("statistic_values_descs")
    if expenses is None or names is None or descriptions is None:
        return ET.tostring(root, encoding="utf-8", xml_declaration=True)
    for number, lines in read_json(HERE / "budget-detail.zh-CN.json").items():
        tag = "expense_type" + number
        budget_name = root.findtext("expense_type/" + tag)
        if budget_name is None:
            continue
        key = BUDGET_DETAIL_KEY + number
        title = names.find(key)
        if title is None:
            title = ET.SubElement(names, key)
        title.text = budget_name + " · 完整效果"
        body = descriptions.find(key)
        if body is None:
            body = ET.SubElement(descriptions, key)
        body.text = ("<align=left><line-height=110%>" + style_tooltip_values("<br>".join(lines))
                     + "</line-height></align>")
        note = expenses.find(tag + "_b")
        if note is None:
            note = ET.SubElement(expenses, tag + "_b")
        # The native link tooltip opens the paired description once this card is pinned.
        link = f'<link=stat.{key}><u>完整效果</u></link>（固定后悬停）'
        text = note.text or ""
        previous_link = link.replace("固定后悬停", "固定后将鼠标移到链接上")
        if text.startswith(previous_link):
            text = link + text[len(previous_link):]
        if not text.startswith(link):
            text = link + ("<br>" + text if text else "")
        if number == "9":
            text = text.replace(
                "<br>公民活跃度、共识统一、军队忠诚度、军方高层忠诚"
                "<br>特勤部队忠诚度、知识分子忠诚度、腐败水平"
                "<br>激进反对派力量、自我实现、精神满足、公民自由<br>政治点数",
                "<br>公民活跃度、共识统一、公民自由"
                "<br>军队忠诚度、军方高层忠诚"
                "<br>特勤部队忠诚度、知识分子忠诚度"
                "<br>激进反对派力量、自我实现、精神满足",
            )
        note.text = text
    return ET.tostring(root, encoding="utf-8", xml_declaration=True)


def review_achievements_settings(xml, build):
    root = ET.fromstring(xml)
    root.find("achievements_window/session_no_game").text = "进入对局可查看已满足的条件"
    root.find("settings/language").text = "游戏语言"
    if build == NOV28_BUILD:
        root.find("settings/modif_level_table").text = "显示各级修正效果说明"
    return ET.tostring(root, encoding="utf-8", xml_declaration=True)


ENCYCLOPEDIA = {"positions_wiki", "char_wiki_links", "decision_wiki_links", "doctrine_wiki_links"}


def review_current(xml, english):
    ensure(english is not None, "缺少当前构建的英文语言资源。")
    root = ET.fromstring(xml)
    nodes = leaf_nodes(root)
    for key, change in read_json(HERE / "proofread-1.2.6.json").items():
        nodes[key].text = proofread(nodes[key].text, change)
    # A missing Chinese article should not remove the game's own reference button.
    for key, source in leaf_nodes(ET.fromstring(english)).items():
        if key.split("/")[1] in ENCYCLOPEDIA and not nodes[key].text and source.text:
            ensure(source.text.startswith(("https://", "http://")), f"百科来源格式无效：{key}")
            nodes[key].text = source.text
    return ET.tostring(root, encoding="utf-8", xml_declaration=True)

def render(base, build=LEGACY_BUILD, english=None):
    info = read_json(base / "info.json")
    ensure(info.get("id") == ORIGINAL_ID and info.get("modType") == "Translation", "所选目录不是支持的社区中文翻译。")
    xml = (base / "text.xml").read_bytes()
    ensure(sha(xml) == base_hash(build), "社区中文基包版本不同，已停止，以免覆盖新译文。")
    # The local translation mod uses no technology definitions.
    info.pop("baseTechnologies", None)
    info["id"] = MOD
    info.pop("steamPublishedFileId", None)
    info["displayedName"] = "社区中文翻译 · 本地校订"
    info["description"] = "使用本机 Steam 社区中文翻译生成。" + info["description"]
    return {"text.xml": render_text(xml, build, english), "info.json": json_bytes(info), "icon.png": (base / "icon.png").read_bytes()}

def read_pref():
    import winreg
    try:
        with winreg.OpenKey(winreg.HKEY_CURRENT_USER, REGKEY) as key:
            data, kind = winreg.QueryValueEx(key, PREF)
    except FileNotFoundError:
        return None, []
    ensure(kind == winreg.REG_BINARY, "游戏模组配置的注册表类型与预期不同。")
    values = json.loads(data.rstrip(b"\0").decode("utf-8-sig") or "[]")
    ensure(isinstance(values, list) and all(isinstance(x, dict) and isinstance(x.get("id"), str) and isinstance(x.get("isLoaded"), bool) for x in values), "无法识别现有模组配置。")
    return data, values

def write_pref(data):
    import winreg
    if data is None:
        try:
            with winreg.OpenKey(winreg.HKEY_CURRENT_USER, REGKEY, 0, winreg.KEY_SET_VALUE) as key:
                winreg.DeleteValue(key, PREF)
        except FileNotFoundError:
            pass
    else:
        with winreg.CreateKeyEx(winreg.HKEY_CURRENT_USER, REGKEY, access=winreg.KEY_SET_VALUE) as key:
            winreg.SetValueEx(key, PREF, 0, winreg.REG_BINARY, data)

def encoded(rows):
    return json.dumps(rows, ensure_ascii=False, separators=(",", ":")).encode("utf-8") + b"\0"

def activate(rows):
    result = [dict(row) for row in rows if row["id"] != MOD]
    for row in result:
        if row["id"] == ORIGINAL_ID:
            row["isLoaded"] = False
    result.append({"id": MOD, "isLoaded": True})
    return result

def b64(data):
    return base64.b64encode(data).decode("ascii") if data is not None else None

def source_bytes(value):
    return base64.b64decode(value) if value is not None else None

def reparse(path):
    return bool(getattr(os.lstat(path), "st_file_attributes", 0) & stat.FILE_ATTRIBUTE_REPARSE_POINT)

def verify_files(folder, hashes):
    ensure(folder.is_dir() and not reparse(folder), "找不到本补丁目录或路径已重定向。")
    entries = list(folder.iterdir())
    ensure({x.name for x in entries} == OWN_FILES and set(hashes) == OWN_FILES, "补丁目录有其他文件，请先将其移出后再操作。")
    for file in entries:
        ensure(file.is_file() and not reparse(file) and sha(file.read_bytes()) == hashes[file.name], f"{file.name} 已被修改，请先保存个人改动。")

def verify_generation(folder, hashes):
    # Only the generated XML changed since v1. An interrupted atomic replacement can
    # leave the fully written new XML next to the old installation record.
    expected = hashes.copy()
    text = folder / "text.xml"
    recorded = hashes.get("text.xml")
    if recorded in GENERATIONS and text.is_file() and not reparse(text):
        actual = sha(text.read_bytes())
        if actual in GENERATIONS[GENERATIONS.index(recorded):]:
            expected["text.xml"] = actual
    verify_files(folder, expected)

def has_local_base(data_dir=None, build=None):
    """A settled installation can supply the base. The backend verifies it under its lock."""
    root = game_paths.user_data(data_dir)
    manifest = root / ".zhcn-coldwar-install.json"
    if not manifest.exists():
        return False
    ensure(manifest.is_file() and not reparse(manifest), "安装记录已被重定向。")
    state = read_json(manifest)
    return (state.get("format") == 1 and not state.get("pending_activation")
            and state.get("files", {}).get("text.xml") in (
                (V1220_REGIONS_XML, OUTPUT_XML[BUILD]) if build == BUILD else GENERATIONS)
            and (root / "mods" / MOD).is_dir())

def upgrade(folder, state_file, state, payload, hashes):
    old = state["files"]
    next_xml = hashes["text.xml"]
    ensure(next_xml in OUTPUT_XML.values() and old.get("text.xml") in GENERATIONS[:GENERATIONS.index(next_xml)]
           and old == {**hashes, "text.xml": old["text.xml"]},
           "当前安装记录与支持的旧版不符，请先核对原先的基包和个人改动。")
    verify_generation(folder, old)
    target = folder / "text.xml"
    if sha(target.read_bytes()) != next_xml:
        font_patch.replace_atomic(target, payload["text.xml"], staging_dir=state_file.parent)
    verify_files(folder, hashes)
    # Keep the v1 preference snapshot for eventual restoration. Later mod toggles
    # belong to the player, including temporarily disabling this translation.
    state["files"] = hashes
    font_patch.replace_atomic(state_file, json_bytes(state))

def restore_pref(state):
    old = source_bytes(state["previous"])
    current, rows = read_pref()
    if b64(current) == state["applied"] or current == old:
        return old
    original = json.loads(old.rstrip(b"\0").decode("utf-8-sig") or "[]") if old else []
    source = {x["id"]: x for x in original}
    merged = [dict(x) for x in rows if x["id"] != MOD]
    for row in merged:
        if row["id"] == ORIGINAL_ID and ORIGINAL_ID in source:
            row["isLoaded"] = source[ORIGINAL_ID]["isLoaded"]
    return encoded(merged) if merged else (None if old is None else encoded([]))

def find_conflicting(base, mods, rows):
    active = {r["id"] for r in rows if r["isLoaded"]} - {ORIGINAL_ID, MOD}
    if not active:
        return
    for parent in {mods, base.parent}:
        for filename in parent.glob("*/info.json"):
            try:
                info = read_json(filename)
            except (OSError, ValueError):
                continue
            ensure(info.get("id") not in active or info.get("modType") != "Translation", "请先在游戏中关闭另一份已启用的翻译模组。")

@contextmanager
def locked(root):
    # Windows releases a byte-range lock even when the process is interrupted.
    import msvcrt
    root.mkdir(parents=True, exist_ok=True)
    with (root / ".zhcn-coldwar.lock").open("a+b") as lock:
        lock.seek(0)
        msvcrt.locking(lock.fileno(), msvcrt.LK_NBLCK, 1)
        try:
            yield
        finally:
            lock.seek(0)
            msvcrt.locking(lock.fileno(), msvcrt.LK_UNLCK, 1)

def write_new(path, data):
    with path.open("xb") as stream:
        stream.write(data)

def run(args):
    if args.action == "build":
        ensure(args.output is not None and not args.output.exists(), "请用 --output 指定一个尚不存在的输出目录。")
        build, english = language_data(args.game_dir)
        payload = render(args.base or discover(args.game_dir), build, english)
        args.output.mkdir(parents=True)
        for name, data in payload.items():
            write_new(args.output / name, data)
        return
    ensure(os.name == "nt", "安装和回退仅支持 Windows。")
    root = game_paths.user_data(getattr(args, "data_dir", None))
    folder = root / "mods" / MOD
    state_file = root / ".zhcn-coldwar-install.json"
    if args.action in ("verify", "restore"):
        ensure(state_file.is_file(), "本补丁尚未安装。")
    with locked(root):
        if args.action != "verify":
            ensure(not game_running(), "请先退出游戏。")
        if state_file.exists():
            ensure(state_file.is_file() and not reparse(state_file), "安装记录已被重定向。")
        build, english = language_data(args.game_dir)
        asset = font_patch.asset_location(args.game_dir)
        if args.action == "install":
            # Restore an authenticated v1.2.3 file before processing any mod data.
            runtime_ui.manage(args.game_dir, root, build, "install")
        check_font_build(asset, build)
        if args.action in ("install","restore"):
            controller_text.manage(args.game_dir, build, "preflight")
            font_patch.manage(asset, root, "preflight")
            display_layout.manage(args.game_dir, build, "preflight")
            if args.action == "restore":
                runtime_ui.manage(args.game_dir, root, build, "preflight")
        if args.action == "restore":
            ensure(state_file.exists(), "找不到本补丁的安装记录。")
            state = read_json(state_file)
            ensure(state.get("format") == 1, "不能识别安装记录。")
            if folder.exists():
                verify_generation(folder, state["files"])
            runtime_ui.manage(args.game_dir, root, build, "restore")
            controller_text.manage(args.game_dir, build, "restore")
            display_layout.manage(args.game_dir, build, "restore")
            font_patch.manage(asset, root, "restore")
            write_pref(restore_pref(state))
            achievement_language.manage("restore", args.game_dir, root, build, REGKEY, state_file, state)
            if folder.exists():
                for name in OWN_FILES:
                    (folder / name).unlink()
                folder.rmdir()
            state_file.unlink()
            return
        if args.action == "verify":
            ensure(state_file.is_file(), "本补丁尚未安装。")
            state = read_json(state_file)
            expected = OUTPUT_XML[build]
            ensure(state.get("format") == 1 and state["files"].get("text.xml") == expected,
                   "请先运行本版本的 install 完成更新。")
            verify_files(folder, state["files"])
            font_patch.manage(asset, root, "verify")
            display_layout.manage(args.game_dir, build, "verify")
            controller_text.manage(args.game_dir, build, "verify")
            runtime_ui.manage(args.game_dir, root, build, "verify")
            _, active = read_pref()
            ensure(any(x["id"] == MOD and x["isLoaded"] for x in active), "本地校订模组未启用。")
            return
        mods = folder.parent
        mods.mkdir(exist_ok=True)
        ensure(not reparse(mods), "模组目录是重定向路径，请手动安装。")
        state = read_json(state_file) if state_file.exists() else None
        if state is not None:
            ensure(state.get("format") == 1, "不能识别安装记录。")
        base = args.base
        if base is None and has_local_base(root, build):
            verify_generation(folder, state["files"])
            payload = {name: (folder / name).read_bytes() for name in OWN_FILES}
            payload["text.xml"] = render_text(payload["text.xml"], build, english)
        else:
            base = base or discover(args.game_dir)
            payload = render(base, build, english)
        hashes = {name: sha(data) for name, data in payload.items()}
        current, rows = read_pref()
        if state is not None:
            if state["files"] != hashes:
                if state.get("pending_activation") and not folder.exists():
                    old = state["files"]
                    ensure(old.get("text.xml") in GENERATIONS[:GENERATIONS.index(hashes["text.xml"])]
                           and old == {**hashes, "text.xml": old["text.xml"]}, "首次安装记录与基包不符。")
                    state["files"] = hashes
                    font_patch.replace_atomic(state_file, json_bytes(state))
                else:
                    upgrade(folder, state_file, state, payload, hashes)
            if folder.exists():
                verify_files(folder, hashes)

        else:
            ensure(args.action == "install", "本补丁尚未安装。")
            ensure(not folder.exists() and not any(r["id"] == MOD for r in rows), "相同名称的模组已经存在。")
            find_conflicting(base, mods, rows)
            changed = encoded(activate(rows))
            state = {"format": 1, "files": hashes, "previous": b64(current), "applied": b64(changed), "pending_activation": True}
            font_patch.replace_atomic(state_file, json_bytes(state))
        if not folder.exists():
            with tempfile.TemporaryDirectory(dir=mods) as staging:
                staged = Path(staging) / MOD
                staged.mkdir()
                for name, data in payload.items():
                    write_new(staged / name, data)
                verify_files(staged, hashes)
                os.rename(staged, folder)
        verify_files(folder, hashes)
        font_patch.manage(asset, root, "install")
        display_layout.manage(args.game_dir, build, "install")
        controller_text.manage(args.game_dir, build, "install")
        runtime_ui.manage(args.game_dir, root, build, "verify")
        if state.get("pending_activation"):
            find_conflicting(base, mods, rows)
            desired = activate(rows)
            if rows != desired:
                write_pref(encoded(desired))
            del state["pending_activation"]
            font_patch.replace_atomic(state_file, json_bytes(state))
        _, active = read_pref()
        if any(row["id"] == MOD and row["isLoaded"] for row in active):
            game = args.game_dir or game_paths.game_dir(RESOURCE)
            achievement_language.manage("install", game, root, build, REGKEY, state_file, state)

if __name__ == "__main__":
    argp = argparse.ArgumentParser(description=__doc__)
    argp.add_argument("action", choices=["build", "install", "restore", "verify"])
    argp.add_argument("--game-dir", type=Path, help="Steam game directory (auto-detected by default)")
    argp.add_argument("--data-dir", type=Path, help="Unity player data folder (defaults to current user LocalLow)")
    argp.add_argument("--base", type=Path, help="Steam Workshop item 3523398274 folder")
    argp.add_argument("--output", type=Path, help="new output directory for build")
    try:
        run(argp.parse_args())
        print("完成。")
    except (OSError, ValueError, KeyError) as error:
        argp.exit(1, f"{error}\n")
