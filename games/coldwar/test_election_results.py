"""Election totals, deadlines and incumbents in event 154."""
import re
import unittest
from xml.etree import ElementTree as ET

import patch


class ElectionReports(unittest.TestCase):
    def setUp(self):
        self.root = ET.Element("localization")
        self.events = ET.SubElement(self.root, "events")
        for name in ("Desc", "Desc2", "Desc5", "Adds0", "Mandates_one", "Mandates_few", "Mandates_many"):
            ET.SubElement(self.events, "events154" + name).text = "旧译"
        self.neighbor = ET.SubElement(self.events, "events154Desc1")
        self.neighbor.text = "其他政党"
        patch.review_election_results(self.root)

    def text(self, name):
        return self.events.findtext("events154" + name)

    def test_winner_has_seats_vote_share_and_nested_other_parties(self):
        template = self.text("Desc")
        self.assertEqual(sorted(re.findall(r"\{(\d+)\}", template)), list("0123456"))
        for number, suffix in ((1, "one"), (2, "few"), (104, "many")):
            with self.subTest(number=number):
                unit = self.text("Mandates_" + suffix)
                message = template.format("苏联", "最高苏维埃", "第二党另获98席", "甲党", number, unit, "25.9")
                self.assertIn(f"甲党获得{number}席，席位数居首，得票率为25.9%", message)
                self.assertIn("第二党另获98席", message)

    def test_actual_coalition_threshold_incumbents_and_earliest_election(self):
        self.assertEqual(self.text("Desc2").format(264, 400, "甲党", 27),
                         "议会共400席，组阁需要264席。我党（甲党）仅获27席，须与其他政党联合组阁。")
        self.assertIn("这些派别的政治局委员和其他在任官员继续留任", self.text("Desc5").format("甲、乙"))
        self.assertEqual(self.text("Adds0").split("|"), ["下次选举将在两年后举行。", "一年后即可宣布提前选举。"])
        before = ET.tostring(self.root)
        patch.review_election_results(self.root)
        self.assertEqual(ET.tostring(self.root), before)
        self.assertEqual(self.neighbor.text, "其他政党")
