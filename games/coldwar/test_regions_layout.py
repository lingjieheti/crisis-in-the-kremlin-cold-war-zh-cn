"""Run against a licensed local copy of the Regions update when available."""
import os
from pathlib import Path
import shutil
import tempfile
import unittest

import display_layout
import font_patch
import newgame_layout
import regions_layout


@unittest.skipUnless(os.environ.get("COLDWAR_TEST_REGIONS_GAME"), "requires the Regions game files")
class RegionsLayout(unittest.TestCase):
    def test_install_repeat_restore_and_preflight(self):
        source = Path(os.environ["COLDWAR_TEST_REGIONS_GAME"])
        profiles = {
            display_layout.TOOLTIP_FILE: regions_layout.TOOLTIP[1:],
            display_layout.FILE: regions_layout.RESOLUTION[1:],
            newgame_layout.FILE: regions_layout.NEW_GAME,
            display_layout.SAVE_FILE: regions_layout.SAVES[1:],
            display_layout.CARD_FILE: regions_layout.ACHIEVEMENT[1:],
        }
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            for name in profiles:
                dest = root / name
                dest.parent.mkdir(exist_ok=True, parents=True)
                shutil.copyfile(source / name, dest)

            def check_profiles(index):
                for name, digests in profiles.items():
                    with self.subTest(scene=name):
                        self.assertEqual(font_patch.digest((root / name).read_bytes()), digests[index])

            for action, index in (("restore", 0), ("preflight", 0), ("install", 1),
                                  ("verify", 1), ("install", 1), ("restore", 0), ("restore", 0)):
                display_layout.manage(root, "27532544", action)
                check_profiles(index)

            final_scene = display_layout.CARD_FILE
            (root / final_scene).write_bytes(b"unknown scene version")
            with self.assertRaises(ValueError):
                display_layout.manage(root, "27532544", "install")
            for name, digests in profiles.items():
                if name != final_scene:
                    self.assertEqual(font_patch.digest((root / name).read_bytes()), digests[0])
            self.assertEqual((root / final_scene).read_bytes(), b"unknown scene version")


if __name__ == "__main__":
    unittest.main()
