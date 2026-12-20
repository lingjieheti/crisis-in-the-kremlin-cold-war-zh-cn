"""Fit localized text in the Unity scenes that control its layout."""

from pathlib import Path
import struct

import font_patch
import newgame_layout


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

SAVE_FILE = "CrisisInTheKremlin2_Data/level8"
SAVE_SCENES = {
    "26995703": (0, "8c30010c4c011babf850199701a6c3c13e5b158018f709a461326d93ddaa0f6e",
                 "8036ee785013641ecbd41659d6f4a9327be7c470cd722c6f09fa3a19d42b43d3"),
    "26977018": (0, "a98ff607248d4593a6e651b20b02c74683a8a8930d4151f3f06da7f7c9f348a5",
                 "20a4146c6ff5cf404c3abb1835f79a16bd1fe1c04a9de32996a8af5ceb2b392b"),
}
TOOLTIP_FILE = "CrisisInTheKremlin2_Data/level0"
TOOLTIP_SCENES = {
    "26243566": (-1488, "63bace83fe48776611d47d7d2d10d1d38c10c4bb2bbb01aa3011864e12db00af",
                        "5a573ffe035a51f031cd266d4ff664de86eb5a3b6af9b6532ab5bc9a29e24661"),
    "26891377": (0, "ecac23838b731a7e597c0d8cf062e6046c28d2412013ff235f5546448f4e9283",
                   "6e2dea46bed1b12c2fcac73268a8f5a4e868fc38b6a61e1c39a8d33f10defb36"),
    "26955082": (0, "1d48ddbc5a2ce5c103a6b26cd99fd6fcccd549c9c1704b0c942d2b128ba19e39",
                   "b1338cf48f142fbc179113964810a12513dd06e76cd13c131a24dae155e3d7e2"),
    "26977018": (0, "1c6fbf5cb95a0802af75a1b339da082a9c05dc39b8867e422b16644f71a8ba17",
                   "e9c3736051ec1333a156b65858c02d244450c765c42621c60656174e6f8a9566"),
    "26995703": (0, "c7882f1d9906eed050a3753ece29ea2c489599a1a0a20e29e21a4e9ec8420323",
                   "28ad2c0237b02f5f0eb7424db4acadd92ae86eba7b2142862c06c17c46f023c1"),
}
TOOLTIP_PREVIOUS = {
    "26243566": "77e89884d71c7ab18f0f26af1d6421529fccca467ff78cf762f3f38c264962ee",
    "26891377": "42de9954d6b0f20b09d2669a5b30f8b8f681fffbec6e18ab72df4954c4c1c37c",
    "26955082": "80d154f5f72d20592c97646a0e6f943a7587799f068fc7c44103023ff988d4f4",
    "26977018": "641d061638d411be23fd78c8f328d71358464bae3de1fe6355af19f076567242",
    "26995703": "6c6b08fa5452768fdee7a151a457144da92473d988df465318809c3c0e578083",
}
# PopUpWindowManager's titled and titleless body templates. Pinned windows clone
# these. Match Liberation Sans with its own atlas material, and retain Oswald
# for the headings. The stock scene keeps the upper bytes of the reference IDs.
TOOLTIP_FIELDS = ((55308, 3, 11), (55480, 25., 27.), (55500, 25., 27.),
                  (55508, 2, 1), (55520, 0., 1.5), (55528, -20., 0.),
                  (55640, 15., 21.), (55648, 15., 21.),
                  (57864, 3, 11), (58036, 25., 28.), (58056, 25., 28.),
                  (58076, 0., 1.5), (58084, -20., 0.))
TOOLTIP_FONT_LOW_BYTES = {"26243566": 823 & 255, "26891377": 870 & 255,
                          "26955082": 881 & 255, "26977018": 881 & 255, "26995703": 881 & 255}
# Both builds serialize the same table prefab. Columns use centered RectTransforms.
# Each tuple contains the header and row anchoredPosition.x offsets, their original
# center and widths, and the new center and width. sizeDelta.x follows 8 bytes later.
SAVE_COLUMNS = (
    (35672, 40652, -316., 201., 201., -296., 292.),  # save name
    (44704, 37716, -160., 126., 124., -98., 94.),    # game date
    (43152, 38148, 2., 191., 191., 56., 204.),       # leader
    (43032, 37828, 155., 130., 115., 207., 88.),     # difficulty
    (41168, 45036, 304., 144., 144., 305., 96.),     # save date/time
)


def save_fields():
    for header, row, old_x, header_width, row_width, x, width in SAVE_COLUMNS:
        yield header, old_x, x
        yield row, old_x, x
        yield header + 8, header_width, width
        yield row + 8, row_width, width
    # Filter label left edges stay fixed. Two pixels between adjacent click targets.
    for pos, x in ((42212, -403.), (33060, -281.), (33628, -159.), (39476, -37.), (42908, 85.)):
        yield pos, x, x - 2.
        yield pos + 8, 90., 86.
    # TextMeshPro: enable auto-sizing, set the size range, turn off wrapping.
    # The table retains native ellipsis for exceptionally long names and save IDs.
    for minimum, maximum, offsets in (
        (16., 22., (54332, 52296, 53308, 52804, 61248)),
        (14., 19., (50752, 60232, 59204, 58684, 54852)),
        (14., 18., (57652, 47192, 48716, 53820, 58160)),
    ):
        for offset in offsets:
            yield offset, 0, 1
            yield offset + 4, 18., minimum
            yield offset + 8, 72., maximum
            yield offset + 52, 1, 0
    # Leave room after each four-character date header for the active sort arrow.
    for margin in (55008, 60388):
        yield margin, 0., 24.
    for anchor in (32444, 46452):
        yield anchor, .5, .2
        yield anchor + 8, .5, .2
        yield anchor + 24, 14., 10.
    # The words beside the five checkboxes are sibling TMP objects. Extend the
    # checkbox Image's right raycast edge beneath the label without resizing its art.
    for padding in (93432, 98288, 82784, 68136, 89880):
        yield padding, 0., -90.


def manage(game_dir, build, action):
    build = str(build)
    if build == "27532544":
        import regions_layout
        if game_dir is None:
            import game_paths
            game_dir = game_paths.game_dir(FILE)
        regions_layout.manage(Path(game_dir), action)
        return
    if build not in newgame_layout.SCENES:
        raise ValueError("此游戏构建没有经过校验的显示设置布局。")
    if action not in ("install", "preflight", "restore", "verify"):
        raise ValueError("无法识别显示设置布局操作。")
    if game_dir is None:
        import game_paths
        game_dir = game_paths.game_dir(FILE)
    newgame_layout.manage(Path(game_dir), build, action)
    tooltip_profile = TOOLTIP_SCENES[build]
    font_id = TOOLTIP_FONT_LOW_BYTES[build]
    pin_limit = 76508 if build == "26243566" else 78636
    tooltip_fields = TOOLTIP_FIELDS + ((55296, font_id, font_id + 2), (57852, font_id, font_id + 2),
                                      (pin_limit - tooltip_profile[0], .8, .72))
    apply(Path(game_dir) / TOOLTIP_FILE, tooltip_profile, tooltip_fields, action, "悬停提示",
          previous=TOOLTIP_PREVIOUS[build])
    if build == "26243566":
        return
    apply(Path(game_dir) / FILE, SCENES[build], FIELDS, action, "分辨率")
    if str(build) in CARD_SCENES:
        apply(Path(game_dir) / CARD_FILE, CARD_SCENES[str(build)], CARD_FIELDS, action, "成就卡")
    if str(build) in SAVE_SCENES:
        apply(Path(game_dir) / SAVE_FILE, SAVE_SCENES[str(build)], save_fields(), action, "存读档")


def apply(path, profile, fields, action, label, previous=None):
    source = path.read_bytes()
    start, original, localized = profile
    checksum = font_patch.digest(source)
    if checksum not in (original, localized, previous):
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
        value = before if restoring else after
        struct.pack_into("<f" if isinstance(value, float) else "<B", result, start + relative, value)
    if font_patch.digest(result) != target:
        raise ValueError(f"{label}场景的写入前校验未通过。")
    font_patch.replace_atomic(path, result)
