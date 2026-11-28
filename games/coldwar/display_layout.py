"""Fit the resolution selector and the achievement card title in their Unity scenes."""

from pathlib import Path

import font_patch


FILE = "CrisisInTheKremlin2_Data/level3"
# Canvas/Back/ScreenSettings/Scroll View/Viewport/Content/Text (0)/Selector/Selected.
# Unity serializes the same TMP fields at the same local offsets in the supported releases below.
SCENES = {
    "26995703": (178744,
                 "de956beb5529b1485736c089b078dc13cf22e5114db76fd04b80046f0652e348",
                 "f8d11c6db80673c991dd0dbd5a4994c8ac0740067e20c900251143fe0e21a179"),
    "26977018": (178744,
                 "d9b62f856f40986b4fd3d29ad2e88158a034b39125a451247f919c1bf48e99ab",
                 "0d2f069df5c2af07441208e2cee74b99d891fca3e4834e429e19adef7ecfd8bd"),
    "26891377": (174008,
                 "667080c08a37f81e423a90322cc427d4ab91a8e88178e53882e385632630ee94",
                 "e9a7127bf38b563811dc01f787133b77d0e91b81b5452b9677b513dc9faec822"),
    "26955082": (178744,
                 "7b989187422ff1dbf353e5b4153a93f6685fcb9de153a693fd1c7dba193693bf",
                 "3bf2cdd9e1e721fd820cf131f4a1e32172ed4efafbc1a15f29fccb790956718b"),
}
# Enable auto-sizing from 24 to 50, disable wrapping and leave 20 units by each arrow.
FIELDS = ((304, 0, 1), (310, 144, 192), (314, 144, 72), (356, 1, 0),
          (454, 0, 160), (455, 0, 65), (462, 0, 160), (463, 0, 65))

CARD_FILE = "CrisisInTheKremlin2_Data/level22"
CARD_SCENES = {
    "26995703": (31328, "40dacdd1ff8bec16dfeda2326c3b5ae2744f617ad2399ed17cbcb47d7ca4d443",
                 "5ccfb3cf2dea43a0f71e60705975cf93214273cd9f399b29799be1bd8ac0b959"),
    "26977018": (31328, "5be59e349570dde6703da50fdf8a5fd0f76fe35de79b8d17f653fe0900cd1294",
                 "1c279c47da03d16553db17a3bc5b6be00949f450b45496cf3f40938d55bf951a"),
}
# AchievementCard/Name, RectTransform id 172. anchoredPosition.y: -4 -> -1.5;
# sizeDelta.y: 38 -> 43. The center and the gap above the description stay legible at 115%.
CARD_FIELDS = ((90, 128, 192), (91, 192, 191), (98, 24, 44))


def manage(game_dir, build, action):
    if str(build) == "26243566":
        return
    profile = SCENES.get(str(build))
    if profile is None:
        raise ValueError("此游戏构建没有经过校验的显示设置布局。")
    if action not in ("install", "preflight", "restore", "verify"):
        raise ValueError("无法识别显示设置布局操作。")
    if game_dir is None:
        import game_paths
        game_dir = game_paths.game_dir(FILE)
    apply(Path(game_dir) / FILE, profile, FIELDS, action, "分辨率")
    if str(build) in CARD_SCENES:
        apply(Path(game_dir) / CARD_FILE, CARD_SCENES[str(build)], CARD_FIELDS, action, "成就卡")


def apply(path, profile, fields, action, label):
    source = path.read_bytes()
    start, original, localized = profile
    checksum = font_patch.digest(source)
    if checksum not in (original, localized):
        raise ValueError(f"{label}场景的校验值与当前 Steam 构建不符。")
    if action == "verify":
        if checksum != localized:
            raise ValueError(f"请先安装本版本的{label}排版修订。")
        return
    if action == "preflight":
        return
    restoring = action == "restore"
    target = original if restoring else localized
    if checksum == target:
        return
    result = bytearray(source)
    for relative, before, after in fields:
        result[start + relative] = before if restoring else after
    if font_patch.digest(result) != target:
        raise ValueError(f"{label}场景的写入前校验未通过。")
    font_patch.replace_atomic(path, result)
