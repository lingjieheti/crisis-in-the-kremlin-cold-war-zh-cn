"""Exercise this game's achievement preference without using the player's registry."""
import json
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch

import achievement_language as language


class AchievementLanguage(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        self.game = self.root / "steamapps/common/Cold War"
        self.game.mkdir(parents=True)
        self.cache = self.root / "achievements_cache/catalog.json"
        self.cache.parent.mkdir()
        self.receipt = self.root / "receipt.json"
        self.slot = "en\0"
        self.state = {"format": 1}
        read = patch.object(language, "read_slot", side_effect=lambda k: self.slot)
        write = patch.object(language, "write_slot", side_effect=self.write)
        read.start()
        write.start()
        self.addCleanup(read.stop)
        self.addCleanup(write.stop)
        self.manifest("english")

    def write(self, key, value):
        self.assertEqual(key, "private-test")
        self.slot = value

    def manifest(self, choice, mounted=None, build="26995703"):
        manifest = self.game.parent.parent / "appmanifest_1922740.acf"
        manifest.write_text(f'"AppState" {{ "appid" "1922740" "buildid" "{build}" "installdir" "Cold War"'
                            f' "UserConfig" {{ "language" "{choice}" }}'
                            f' "MountedConfig" {{ "language" "{mounted or choice}" }} }}', "utf-8")

    def run_action(self, action="install", build="26995703"):
        if self.receipt.exists():
            self.state = json.loads(self.receipt.read_bytes())
        language.manage(action, self.game, self.root, build, "private-test", self.receipt, self.state)

    def test_english_catalog_and_reinstall_restore_exact_binary(self):
        self.cache.write_text('{"language":"english","records":[{}]}')
        for original in ("en", "en\0", None):
            with self.subTest(original=original):
                self.state = {}
                self.receipt.unlink(missing_ok=True)
                self.slot = original
                self.run_action()
                self.assertEqual(self.slot, "ru\0")
                self.run_action()
                self.run_action("restore")
                self.assertEqual(self.slot, original)

    def test_russian_and_cache_before_first_sync(self):
        self.manifest("russian")
        self.cache.write_text('{"language":"","records":[]}')
        self.slot = "ru\0"
        self.run_action()
        self.assertEqual(self.slot, "en\0")
        self.run_action("restore")
        self.assertEqual(self.slot, "ru\0")

    def test_player_choice_wins_after_initial_change_or_when_initially_compatible(self):
        for original in ("ru", "en\0"):
            with self.subTest(original=original):
                self.receipt.unlink(missing_ok=True)
                self.state = {}
                self.slot = original
                self.run_action()
                self.slot = "en"
                self.run_action()
                self.assertTrue(self.state[language.FIELD]["player_changed"])
                self.run_action("restore")
                self.assertEqual(self.slot, "en")

    def test_recognizes_steam_language_change_while_keeping_the_original(self):
        self.slot = None
        self.run_action()
        self.manifest("russian")
        self.run_action()
        self.assertEqual(self.slot,"en\0")
        self.run_action("restore")
        self.assertIsNone(self.slot)

    def test_detects_player_edit_when_restoring_directly(self):
        self.run_action()
        self.slot = "en"
        self.run_action("restore")
        self.assertEqual(self.slot, "en")

    def test_unsupported_game_and_unrecognized_or_conflicting_sources(self):
        self.run_action(build="26955082")
        self.assertEqual(self.slot,"en\0")
        for wanted, mounted, cache in [
            ("french", "french", '{}'), ("english", "russian", '{}'),
            ("english", "english", '{"language":"russian","records":[{}]}'),
            ("english", "english", '['), ("english","english","[]")
        ]:
            with self.subTest(wanted=wanted, mounted=mounted, cache=cache):
                self.manifest(wanted,mounted)
                self.cache.write_text(cache)
                self.run_action()
                self.assertNotIn(language.FIELD,self.state)
                self.assertEqual(self.slot, "en\0")
        self.cache.unlink()
        self.slot = language.UNKNOWN
        self.run_action()
        self.assertNotIn(language.FIELD,self.state)

    def test_interrupted_registry_write_and_receipt_updates(self):
        with patch.object(language, "write_slot", side_effect=OSError("simulated interruption")):
            with self.assertRaises(OSError):
                self.run_action()
        self.assertIn("from",json.loads(self.receipt.read_bytes())[language.FIELD])
        self.run_action()
        self.assertEqual(self.slot,"ru\0")
        self.assertNotIn("from",self.state[language.FIELD])
        self.run_action("restore")
        self.assertEqual(self.slot,"en\0")


if __name__ == "__main__":
    unittest.main()
