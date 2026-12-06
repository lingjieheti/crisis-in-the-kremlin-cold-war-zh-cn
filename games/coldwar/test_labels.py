"""Regression checks for the resource-only release and verified original recovery."""
from pathlib import Path
import tempfile
import unittest
from unittest.mock import patch as mock
import xml.etree.ElementTree as ET

import patch
import runtime_ui


class DisplayLabels(unittest.TestCase):
    def test_chinese_patchnote_headers_are_recognized_by_both_game_counters(self):
        xml = """<root><patchnotes><sections>新增内容,问题修复</sections>
            <text>新增内容|&lt;b&gt;&lt;/b&gt;正文A||问题修复|&lt;b&gt;&lt;/b&gt;正文B</text>
            <patch_1_2_5_8_text>问题修复|&lt;b&gt;&lt;/b&gt;正文C</patch_1_2_5_8_text></patchnotes></root>"""
        fixed = patch.review_play_labels(xml.encode("utf-8"))
        root = ET.fromstring(fixed).find("patchnotes")
        sections = root.findtext("sections").split(",")
        for field, count in (("text", 2), ("patch_1_2_5_8_text", 1)):
            lines = [s for s in root.findtext(field).split("|") if s]
            header = lambda s: any(c.isupper() for c in s) and not any(c.islower() for c in s)
            self.assertEqual([s for s in lines if header(s)], [s for s in lines if s in sections])
            self.assertEqual(sum(not header(s) for s in lines), count)
        self.assertEqual(patch.review_play_labels(fixed), fixed)
        # A Steam update can merge unmarked newer entries into a previously tagged section list.
        partial = ET.fromstring(fixed)
        partial.find("patchnotes/patch_1_2_5_8_text").text = "问题修复|<b></b>正文C"
        self.assertEqual(patch.review_play_labels(ET.tostring(partial, encoding="utf-8")), fixed)


    def test_polish_strike_resolutions_and_actor_names(self):
        node = ET.Element("root")
        events = ET.SubElement(node, "events")
        for suffix in ("Title", "Strength", "Desc", "Result0", "Result3var0", "Result3var1"):
            ET.SubElement(events, "events480" + suffix)
        for group in ("foreign_party_names", "foreign_party_desc"):
            ET.SubElement(ET.SubElement(node,group), "Poland_PopulistConservativeParty_3").text = "团结工会-80"
        xml = patch.review_play_labels(ET.tostring(node, encoding="utf-8"))
        self.assertEqual(patch.review_play_labels(xml), xml)
        result = ET.fromstring(xml)
        self.assertIn("生产定额", result.findtext("events/events480Result3var0"))
        self.assertIn("新订单", result.findtext("events/events480Result3var0"))
        self.assertIn("上台", result.findtext("events/events480Result3var1").format(*range(7)))
        self.assertIn("尤尔奇克", result.findtext("events/events480Result0"))
        self.assertIn("莫斯科不介入时，达到2点", result.findtext("events/events480Strength").format(1, 2))
        for group in ("foreign_party_names", "foreign_party_desc"):
            self.assertEqual(result.findtext(group+"/Poland_PopulistConservativeParty_3"), "团结工会80")

    def test_ministry_signs_and_report_period_match_the_values_supplied_by_the_game(self):
        xml = b"""<root><politics_window><optimization_tooltip_char/><optimization_tooltip_trait/>
              <optimization_tooltip_gain/></politics_window><icon_desc><icon44/><icon45/></icon_desc></root>"""
        root = ET.fromstring(patch.review_play_labels(xml))
        row = root.find("politics_window")
        self.assertEqual(row.findtext("optimization_tooltip_char").format("1.85"), "人物属性加成：+1.85")
        for value in ("+2.5", "-1"):
            self.assertEqual(row.findtext("optimization_tooltip_trait").format(value), f"人物特质修正：{value}")
        self.assertEqual(row.findtext("optimization_tooltip_gain").format("0"), "上月实际增量：+0")
        self.assertIn("该加盟共和国上缴的税收：-50%", root.findtext("icon_desc/icon44"))
        effect = root.findtext("icon_desc/icon45").format("苏联", 6, 20)
        for term in ("不高于20", "6个月后", "苏联势力范围"):
            self.assertIn(term, effect)

    def test_exchange_names_ukraine_and_keeps_the_destination_dynamic(self):
        xml = b"<root><events><events167Answer4var0/></events></root>"
        translated = ET.fromstring(patch.review_play_labels(xml)).findtext("events/events167Answer4var0")
        self.assertEqual(translated.format("苏联"), "用德涅斯特河沿岸与乌克兰交换克里米亚，加告兹加入苏联")
        self.assertEqual(translated.format("摩尔多瓦").split("，")[-1], "加告兹加入摩尔多瓦")

    def test_territorial_previews_keep_the_localized_or_custom_country_name(self):
        xml = b"""<root><conditions><CountryEnterCountry/><CountryEnterCountry_selected/>
                  <ChangeRegion0/><NowRegion/></conditions></root>"""
        root = ET.fromstring(patch.review_play_labels(xml))
        for state in ("苏维埃社会主义共和国联盟", "乌克兰", "玩家自定-共和国"):
            self.assertEqual(root.findtext("conditions/CountryEnterCountry").format("加告兹", state),
                             f"加告兹将成为{state}的一部分")
            self.assertEqual(root.findtext("conditions/CountryEnterCountry_selected").format("", state),
                             f"所选国家将成为{state}的一部分")
        self.assertEqual(root.findtext("conditions/ChangeRegion0"), "将获得")
        self.assertEqual(root.findtext("conditions/NowRegion"), "当前所属国家")

    def test_event_categories_and_save_filters_survive_repeated_review(self):
        xml = b"""<root><conditions><RelationsCountry/><liberalizationAlliance/></conditions>
          <country_names><ZoneRelations1/><ZoneRelations2>untouched</ZoneRelations2></country_names>
          <save_load_menu><filter_compatible/><filter_lasthero/></save_load_menu>
          <gamestart><last_hero_desc/></gamestart></root>"""
        revised = patch.review_play_labels(xml)
        self.assertEqual(patch.review_play_labels(revised), revised)
        root = ET.fromstring(revised)
        self.assertEqual(root.findtext("conditions/RelationsCountry"), "【双边关系】")
        self.assertEqual(root.findtext("conditions/liberalizationAlliance"), "【成员国自由化程度】")
        self.assertEqual(root.findtext("country_names/ZoneRelations2"), "untouched")
        self.assertEqual(root.findtext("save_load_menu/filter_compatible"), "其他版本")
        self.assertEqual(root.findtext("save_load_menu/filter_lasthero"), "最后的英雄")
        self.assertEqual(root.findtext("gamestart/last_hero_desc"), "每局只保留一份存档。手动或自动保存都会覆盖本局旧档。")

    def test_reviewed_semantics(self):
        edits = patch.read_json(patch.HERE/"review-1.2.3.zh-CN.json")
        for suffix in ("0","1"):
            value = edits["/achievement_conditions/a29_"+suffix]
            self.assertIn("年满80岁",value)
            self.assertNotIn("超过",value)
        for key in ("var0","var2"):
            body, quote = edits["/doctrine_variant_descs/"+key].split("|",1)
            self.assertTrue(body and quote.startswith("“"))
        self.assertIn("。|<color=",edits["/statistic_values_descs/HousingLevel"])
        for n,amount in enumerate(("2000万","2000万","5000万"),1):
            value = edits[f"/modif_desc/modif62var{n}"]
            self.assertIn(amount+"卢布",value)
            self.assertEqual(value.count("{0}"),int(n<3))
        crisis = edits["/events/events362Adds2"]
        self.assertIn("50%、33%和25%",crisis)
        self.assertIn("贸易封锁",crisis)
        for key in ("/events/events199Adds0","/events/events200Adds2"):
            self.assertIn("每月",edits[key])
        icon = edits["/custom_images/custom_images_notification"]
        for part in ("{0}","125 × 120","512 KB","PNG"):
            self.assertIn(part,icon)

    def test_removes_retired_marker_and_preserves_translated_content(self):
        source = b"<text><!--zhcn-coldwar-local:ui--><settings><name>EN</name><language>Language</language></settings></text>"
        with mock.object(patch, "read_json", side_effect=lambda p: {} if p.name.startswith("proofread") else {"/settings/name":"中文"}):
            result = patch.release_edits(source)
            self.assertEqual(patch.release_edits(result),result)
        self.assertNotIn(b"<!--",result)
        nodes = patch.leaf_nodes(ET.fromstring(result))
        self.assertEqual(nodes["/settings/language"].text,"语言（English 为中文）")
        self.assertEqual(nodes["/settings/name"].text,"中文")

    def test_sparse_corrections_are_authenticated_and_repeatable(self):
        before = "𠀀价格降到到50%，名称的的变化。"
        after = "𠀀价格降到50%，名称的变化。"
        change = {"source": patch.sha(before.encode()), "result": patch.sha(after.encode()),
                  "edits": [[before.index("到到"),"到",""],[before.index("的的"),"的",""]]}
        self.assertEqual(patch.proofread(before,change),after)
        self.assertEqual(patch.proofread(after,change),after)
        with self.assertRaisesRegex(ValueError,"原句不符"):
            patch.proofread("第三方译本",change)

    def test_refuses_unrecognized_assembly_before_writing(self):
        with tempfile.TemporaryDirectory() as temp:
            game = Path(temp)/"game"
            assembly = game/runtime_ui.FILE
            assembly.parent.mkdir(parents=True)
            assembly.write_bytes(b"third-party modification")
            for action in ("preflight","install","verify","restore"):
                with self.assertRaisesRegex(ValueError,"构建不符"):
                    runtime_ui.manage(game,Path(temp),patch.BUILD,action)
            self.assertEqual(assembly.read_bytes(),b"third-party modification")

    def test_restores_only_known_previous_build_and_preserves_other_files(self):
        reference = b"official fixture"
        retired = b"released v1.2.3 fixture"
        checks = (patch.sha(reference), patch.sha(retired))
        for build in patch.V123_OUTPUT:
            with self.subTest(build=build), tempfile.TemporaryDirectory() as tmp, mock.dict(runtime_ui.ASSEMBLIES,{build:checks}), \
                    mock.dict(runtime_ui.SIGNATURES,{build:patch.sha(b"unaltered signature sentinel")}):
                profile = Path(tmp)
                game = profile/"game"
                path = game/runtime_ui.FILE
                path.parent.mkdir(parents=True)
                path.write_bytes(retired)
                backup = profile/(".zhcn-original-assembly-"+build+".dll")
                sig=game/runtime_ui.SIGNATURE
                sig.parent.mkdir(parents=True)
                sig.write_bytes(b"unaltered signature sentinel")
                for bad in (None,b"modified backup"):
                    if bad:backup.write_bytes(bad)
                    with self.assertRaisesRegex(ValueError,"Steam"):
                        runtime_ui.manage(game,profile,build,"install")
                    self.assertEqual(path.read_bytes(),retired)
                backup.write_bytes(reference)
                with self.assertRaisesRegex(ValueError,"install"):
                    runtime_ui.manage(game,profile,build,"verify")
                runtime_ui.manage(game,profile,build,"install")
                self.assertFalse(backup.exists())
                self.assertEqual(path.read_bytes(),reference)
                stamp=path.stat().st_mtime_ns
                for action in ("verify","install","restore"):
                    runtime_ui.manage(game,profile,build,action)
                self.assertEqual(path.stat().st_mtime_ns,stamp)
                self.assertEqual(sig.read_bytes(),b"unaltered signature sentinel")
                backup.write_bytes(b"unknown user backup")
                runtime_ui.manage(game,profile,build,"install")
                self.assertEqual(backup.read_bytes(),b"unknown user backup")

    def test_new_build_requires_both_official_files_and_writes_neither(self):
        build = patch.BUILD
        with tempfile.TemporaryDirectory() as tmp, mock.dict(runtime_ui.ASSEMBLIES,{build:(patch.sha(b"official"),None)}), \
                mock.dict(runtime_ui.SIGNATURES,{build:patch.sha(b"signature")}):
            profile = Path(tmp)
            assembly, signature = profile/runtime_ui.FILE, profile/runtime_ui.SIGNATURE
            for file,value in ((assembly,b"official"),(signature,b"unexpected")):
                file.parent.mkdir(parents=True,exist_ok=True)
                file.write_bytes(value)
            for action in ("preflight","install","verify","restore"):
                with self.assertRaisesRegex(ValueError,"签名"):
                    runtime_ui.manage(profile,profile,build,action)
            self.assertEqual(signature.read_bytes(),b"unexpected")
            signature.write_bytes(b"signature")
            times = [p.stat().st_mtime_ns for p in (assembly,signature)]
            for action in ("install","verify","restore"):
                runtime_ui.manage(profile,profile,build,action)
            self.assertEqual(times,[p.stat().st_mtime_ns for p in (assembly,signature)])

if __name__ == "__main__":
    unittest.main()
