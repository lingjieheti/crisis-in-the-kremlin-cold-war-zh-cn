"""Chinese UI scene layouts for the Regions update (Steam build 27532544)."""
from bisect import bisect_right
from pathlib import Path

import font_patch
import newgame_layout


# Old and new controls were matched by their full hierarchy, component index and
# serialized type. For save-table fields, Unity moved groups by different amounts.
SAVE_GROUPS = (
    (32444, 1824), (35672, 2048), (37716, 2248), (39476, 2360),
    (41168, 2368), (42908, 2480), (44704, 2592), (46452, 2816),
    (50752, 4264), (68136, 61328), (82784, 61864), (89880, 62256),
    (93432, 62520), (98288, 62912),
)
TOOLTIP = (752, '3f171edb56895876234de36bb50c12f1e80f28946b0f08d95c38acc0d1f0357c',
           'e724cf37d7ff77c972ce0797cf8ca0c5bfecefea1a93206c3da19c2360696018')
RESOLUTION = (358464, '76f732c44435ed7f73cfa69fbf3352abee97eddf6919262a98e81a45c1606a71',
              '44e6faff48ca7877c0cb0aafcc43415ec4c95d5b4e4884b4c61acafeee3f3e73')
SAVES = (0, '2ca42f6088b408057a85ce1776ef632ffc3429ee63bd745ad38a2dd9cf156be4',
         'd127b5aada611fe4f15fea30cf8d9afd29f5f39a113f734621a05e0c66a55878')
ACHIEVEMENT = (31968, 'dc681f7468dbf0be1c253a122265a84df3dfab01871fbfbc9b54952c217edf8f',
               '5ffec5c4cd09255720162acc3914eaeb32bea6afe58bf50a148782ba5a79075e')
NEW_GAME = ('11919eb05bb97d20a1958e9c50d40f7bf7b368aa53651f1eb779c96cb539e131',
            '5d38a2ab8b999c7b31fc20783354b94abf3a140a232170b5aac3f075f8863750')
LAST_HERO = newgame_layout.Layout(1944, 1948, 43, 860, 657, 656, 150)


def save_fields(source):
    starts = [start for start, _ in SAVE_GROUPS]
    for pos, before, after in source:
        group = bisect_right(starts, pos) - 1
        if group < 0:
            raise ValueError("存档布局包含未知字段。")
        yield pos + SAVE_GROUPS[group][1], before, after


def manage_new_game(path, action):
    source = path.read_bytes()
    checksum = font_patch.digest(source)
    if checksum not in NEW_GAME:
        raise ValueError("新游戏界面与地区更新的 Steam 构建不符。")
    if action == 'verify' and checksum != NEW_GAME[1]:
        raise ValueError("请先安装新游戏界面修订。")
    if action in ('preflight', 'verify'):
        return
    restoring = action == 'restore'
    target = NEW_GAME[0] if restoring else NEW_GAME[1]
    if checksum != target:
        result = newgame_layout.rebuild(source, LAST_HERO, restoring)
        if font_patch.digest(result) != target:
            raise ValueError("新游戏界面写入前校验失败。")
        font_patch.replace_atomic(path, result)


def manage(game, action):
    import display_layout as layout
    if action not in ('install', 'preflight', 'restore', 'verify'):
        raise ValueError("无法识别显示设置布局操作。")
    if action in ('install', 'restore'):
        manage(game, 'preflight')
    game = Path(game)
    # sharedassets0: Oswald SDF (1306) and LiberationSans SDF (1308).
    # Materials still use IDs 3 and 11. The pin limit moved with the manager,
    # separately from the MainWindow and AlterWindow TMP body templates.
    tooltip_fields = layout.TOOLTIP_FIELDS + (
        (55296, 1306 & 255, 1308 & 255), (57852, 1306 & 255, 1308 & 255),
        (85116 - TOOLTIP[0], .8, .72),
    )
    layout.apply(game / layout.TOOLTIP_FILE, TOOLTIP, tooltip_fields, action, '悬停提示')
    layout.apply(game / layout.FILE, RESOLUTION, layout.FIELDS, action, '分辨率')
    manage_new_game(game / newgame_layout.FILE, action)
    layout.apply(game / layout.SAVE_FILE, SAVES, save_fields(layout.save_fields()), action, '存读档')
    layout.apply(game / layout.CARD_FILE, ACHIEVEMENT, layout.CARD_FIELDS, action, '成就卡')
