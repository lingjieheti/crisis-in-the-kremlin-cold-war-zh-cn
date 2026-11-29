"""Make the Last Hero label clickable and show the game's own mode description."""

import struct
from typing import NamedTuple

import font_patch


FILE = "CrisisInTheKremlin2_Data/level4"
SCENES = {
    "26243566": ("3cabf54cf6af6522bd082b40a103a5c0d2f426af317d634d449d4d08619a46ff",
                 "a4d61011882f10a300d9fca4d9d0acda32ecfad11300c3243533362d63c8c639"),
    "26891377": ("f305431533c15de5f2eeee781328802604eec490375606c48532a8225cdb77c6",
                 "18f26e68ad0245d89bba920dbf83b1f25eb112b627ebc1597fa4e2c928f4b9fd"),
    "26955082": ("f751c334941577797099fa058971616135c23a178e6ff9a4961d69466826a3c1",
                 "e57ab5bb16688fc05bbbca61cd6a23b088fc652590a718908fe287151d89f956"),
    "26977018": ("c9222efcdf90aede3f671d274d7b1559891dd338df2dac0a713681a7cea8aa32",
                 "193f6c51675bc16be4963c41036d32a8797ad0ed410461e5e51d091075da0e7c"),
    "26995703": ("5b660472e73eabffdce09b558069249280c91f8f3dcecd68e2073f122e9d5a14",
                 "285df63be162c509b4e8cea53d7ebcbf9a277d3d7e460c14b37abb3229a9943a"),
}


class Layout(NamedTuple):
    count_offset: int
    table_offset: int
    label: int
    checkbox_button: int
    difficulty_tooltip: int
    difficulty_trigger: int
    anchor: int


# Scene-local IDs for LastHeroOption, the unchecked checkbox's Button, and the
# difficulty row's native SimplePopUpShower and pointer enter/exit EventTrigger.
EARLY = Layout(1710, 1716, 38, 811, 622, 621, 141)
RECENT = Layout(1788, 1792, 41, 847, 648, 647, 148)
ENTRY = struct.Struct("<qQIi")
POINTER = struct.Struct("<iq")


def unity_string(text):
    encoded = text.encode("utf-8")
    return struct.pack("<I", len(encoded)) + encoded + bytes(-len(encoded) % 4)


def attach_controls(layout, objects):
    label = objects[layout.label][1]
    component_count, = struct.unpack_from("<I", label)
    end = 4 + component_count * POINTER.size
    next_id = len(objects) + 1
    label[end:end] = b"".join(POINTER.pack(0, next_id + index) for index in range(3))
    struct.pack_into("<I", label, 0, component_count + 3)

    def copy_component(source):
        type_id, data = objects[source]
        result = bytearray(data)
        POINTER.pack_into(result, 0, 0, layout.label)
        objects[len(objects) + 1] = (type_id, result)
        return result

    # The label's own Button uses the same left-click callback as both checkboxes.
    # Its source has Navigation.None. Disable sprite swapping on the text label.
    button = copy_component(layout.checkbox_button)
    struct.pack_into("<I", button, 88, 0)
    POINTER.pack_into(button, 296, 0, 0)

    popup = copy_component(layout.difficulty_tooltip)
    start = popup.index(unity_string("diff9desc"))
    popup[start:] = (unity_string("last_hero_desc") + unity_string("gamestart") +
                     unity_string("last_hero") + POINTER.pack(0, layout.anchor))
    # The native pointer-enter/exit events reach the label from either child.
    trigger = copy_component(layout.difficulty_trigger)
    for offset in (44, 216):
        POINTER.pack_into(trigger, offset, 0, next_id + 1)


def rebuild(source, layout, restoring):
    metadata_size, _, data_start = struct.unpack_from(">IQQ", source, 20)
    count, = struct.unpack_from("<I", source, layout.count_offset)
    table_end = layout.table_offset + count * ENTRY.size
    objects = {}
    for path_id, offset, length, type_id in ENTRY.iter_unpack(source[layout.table_offset:table_end]):
        start = data_start + offset
        objects[path_id] = (type_id, bytearray(source[start:start + length]))

    if restoring:
        for path_id in range(count - 2, count + 1):
            del objects[path_id]
        label = objects[layout.label][1]
        components, = struct.unpack_from("<I", label)
        del label[4 + (components - 3) * POINTER.size:4 + components * POINTER.size]
        struct.pack_into("<I", label, 0, components - 3)
    else:
        attach_controls(layout, objects)

    header = bytearray(source[:layout.table_offset])
    struct.pack_into("<I", header, layout.count_offset, len(objects))
    payload = bytearray()
    for path_id, (type_id, data) in objects.items():
        payload.extend(bytes(-len(payload) % 8))
        header.extend(ENTRY.pack(path_id, len(payload), len(data), type_id))
        payload.extend(data)
    # Preserve the rest of the Unity v22 metadata (script and external references).
    header.extend(source[table_end:48 + metadata_size])
    metadata_size = len(header) - 48
    header.extend(bytes(-len(header) % 16))
    if not restoring:
        payload.extend(bytes(-len(payload) % 8))
    struct.pack_into(">IQQ", header, 20, metadata_size, len(header) + len(payload), len(header))
    return header + payload


def manage(game_dir, build, action):
    path = game_dir / FILE
    source = path.read_bytes()
    stock, patched = SCENES[build]
    checksum = font_patch.digest(source)
    if checksum not in (stock, patched):
        raise ValueError("新游戏界面的校验值与此 Steam 构建不符。")
    if action == "verify" and checksum != patched:
        raise ValueError("请先安装新游戏界面修订。")
    if action in ("preflight", "verify"):
        return
    restoring = action == "restore"
    target = stock if restoring else patched
    if checksum != target:
        result = rebuild(source, EARLY if build == "26243566" else RECENT, restoring)
        if font_patch.digest(result) != target:
            raise ValueError("新游戏界面写入前校验失败。")
        font_patch.replace_atomic(path, result)
