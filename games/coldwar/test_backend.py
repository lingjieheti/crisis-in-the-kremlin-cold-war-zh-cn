"""Offline checks for Cold War's portable path discovery and font rebuild sources."""
from pathlib import Path
from argparse import Namespace
from collections import Counter
from contextlib import ExitStack
import hashlib
import importlib.util
import json
import os
import shutil
import sys
import tempfile
import unittest
from unittest.mock import patch as mock

sys.dont_write_bytecode = True
HERE = Path(__file__).resolve().parent
sys.path.insert(0, str(HERE))
import game_paths
import font_patch
import patch
import audit


class PortableBackendTests(unittest.TestCase):
    def test_regions_generation_selects_compatible_workshop_and_receipt(self):
        with tempfile.TemporaryDirectory() as temp:
            profile = Path(temp)
            (profile / "mods" / patch.MOD).mkdir(parents=True)
            receipt = profile / ".zhcn-coldwar-install.json"
            for build, digest in patch.OUTPUT_XML.items():
                with self.subTest(build=build):
                    receipt.write_bytes(patch.json_bytes({"format": 1, "files": {"text.xml": digest}}))
                    self.assertTrue(patch.has_local_base(profile, build))
                    self.assertEqual(patch.has_local_base(profile, patch.BUILD), build == patch.BUILD)
                    expected = patch.XML_HASH if build == patch.BUILD else patch.ARCHIVE_XML_HASH
                    self.assertEqual(patch.base_hash(build), expected)
            receipt.write_bytes(patch.json_bytes({"format": 1, "files": {"text.xml": "unknown"}}))
            self.assertFalse(patch.has_local_base(profile, patch.BUILD))
            receipt.write_bytes(patch.json_bytes({"format": 1, "files": {"text.xml": patch.V1220_REGIONS_XML}}))
            self.assertTrue(patch.has_local_base(profile, patch.BUILD))

    @unittest.skipUnless(os.environ.get("COLDWAR_TEST_REGIONS_GAME") and os.environ.get("COLDWAR_TEST_REGIONS_BASE"),
                         "requires current licensed game and workshop files")
    def test_regions_source_output_reinstall_and_gdp(self):
        game = Path(os.environ["COLDWAR_TEST_REGIONS_GAME"])
        base = Path(os.environ["COLDWAR_TEST_REGIONS_BASE"])
        build, english = patch.language_data(game)
        self.assertEqual(build, patch.BUILD)
        target = patch.render(base, build, english)["text.xml"]
        self.assertEqual(patch.sha(target), patch.OUTPUT_XML[build])
        self.assertEqual(patch.render_text(target, build), target)
        en, zh = audit.leaves(english), audit.leaves(target)
        reviewed = patch.read_json(HERE / "build27532544.zh-CN.json")
        self.assertTrue(en.keys() <= zh.keys())
        for key, text in reviewed.items():
            self.assertEqual(zh[key], (text, en[key][1]))
        for key, text in patch.read_json(HERE / "build27532544-vote.zh-CN.json").items():
            self.assertEqual(zh[key], (text, en[key][1]))
            self.assertEqual(Counter(audit.FORMAT.findall(text)), Counter(audit.FORMAT.findall(en[key][0])))
        self.assertIn("预算先支付进口支出", zh["/statistic_values_descs/GDP"][0])
        self.assertIn("逐渐接近上限", zh["/statistic_values_descs/GDP"][0])
        with self.assertRaisesRegex(ValueError, "工坊"):
            patch.render_text(b"incorrect workshop payload", build, english)

    def test_doctrine_vote_labels_distinguish_individual_vote_and_costs(self):
        labels = patch.read_json(HERE / "build27532544-vote.zh-CN.json")
        root = patch.ET.Element("loc")
        votes = patch.ET.SubElement(root, "doctrines_window")
        patch.ET.SubElement(root, "uow")
        for key in labels:
            section, name = key[1:].split("/")
            patch.ET.SubElement(root.find(section), name).text = "原译文"
        patch.ET.SubElement(votes, "untouched", color="red").text = "原提示"
        result = patch.ET.fromstring(patch.review_doctrine_vote_labels(patch.ET.tostring(root)))
        self.assertEqual(result.findtext("doctrines_window/vote_points_total"),
                         "该人物得分约 {0}（实际超过 {1} 才投赞成票）")
        self.assertIn("{0:0}", result.findtext("doctrines_window/negotiate_vote_flips"))
        self.assertEqual(result.findtext("doctrines_window/bribe_popup_header"), "贿赂该人物，争取其支持该类政策")
        self.assertEqual(result.findtext("doctrines_window/stance_price_pp"), "政治资本成本 {0:+0;-0}%")
        self.assertEqual(result.findtext("doctrines_window/stance_price_money"), "资金成本 {0:+0;-0}%")
        self.assertIn("+{2}（仅此选项）", result.findtext("uow/politicConvincedToVoteForDoctrineVariant"))
        untouched = result.find("doctrines_window/untouched")
        self.assertEqual((untouched.text, untouched.attrib), ("原提示", {"color": "red"}))

    def test_budget_detail_links_have_independent_title_and_body(self):
        source = """<loc><expense_type><expense_type26>服务业投入</expense_type26></expense_type>
        <expense_desc><expense_type26_b>旧摘要</expense_type26_b></expense_desc>
        <statistic_values_names/><statistic_values_descs/></loc>""".encode()
        result = patch.review_detail_tooltips(source, patch.NOV28_BUILD)
        self.assertEqual(result, patch.review_detail_tooltips(result, patch.NOV28_BUILD))
        doc = patch.ET.fromstring(result)
        title = patch.BUDGET_DETAIL_KEY + "26"
        link = doc.findtext("expense_desc/expense_type26_b")
        self.assertIn("<link=stat." + title + ">", link)
        self.assertIn("旧摘要", link)
        self.assertEqual(doc.findtext("statistic_values_names/" + title), "服务业投入 · 完整效果")
        body = doc.findtext("statistic_values_descs/" + title)
        self.assertIn("中点 60", body)
        self.assertIn("−1.1", body)
        self.assertIn("<nobr><b><size=108%>−1.1</size></b></nobr>", body)
        self.assertIn("</line-height></align>", body)
        previous = result.replace("固定后悬停".encode(), "固定后将鼠标移到链接上".encode())
        self.assertEqual(patch.review_detail_tooltips(previous, patch.NOV28_BUILD), result)

    def test_tooltip_values_keep_signs_percentages_and_units_together(self):
        template = '<color=#A11325>到 1985-03-01，投入 60 点时 −1.1，成效 +7.5%。</color> 每 {0} 个月，数值 -0.2。'
        shaped = patch.style_tooltip_values(template)
        self.assertEqual(shaped, '<color=#A11325>到 1985-03-01，投入 <nobr>60 点</nobr>时 '
                                '<nobr><b><size=108%>−1.1</size></b></nobr>，成效 '
                                '<nobr><b><size=108%>+7.5%</size></b></nobr>。</color> '
                                '每 {0} 个月，数值 <nobr><b><size=108%>−0.2</size></b></nobr>。')

    def test_economy_tooltip_preserves_placeholders_and_adds_service_rule_once(self):
        source = """<loc><expense_type><expense_type19>法律和秩序</expense_type19>
        <expense_type26>服务业</expense_type26></expense_type>
        <expense_desc><expense_type_min_share>{0} {1}</expense_type_min_share>
        <expense_type19_a>原有附注</expense_type19_a></expense_desc>
        <expense_effects><below>{0} {1}</below></expense_effects>
        <statistic_values_descs><SpecialServicesLoyalty autoNewLine="true">
        特勤部队忠诚度低于70</SpecialServicesLoyalty></statistic_values_descs></loc>""".encode()
        result = patch.review_economy_tooltips(source)
        self.assertEqual(result, patch.review_economy_tooltips(result))
        root = patch.ET.fromstring(result)
        for name in ("expense_desc/expense_type_min_share", "expense_effects/below"):
            self.assertEqual(audit.FORMAT.findall(root.findtext(name)), ["{0}", "{1}"])
        self.assertIn("60 点", root.findtext("expense_desc/expense_type26"))
        self.assertIn("+1.1", root.findtext("expense_desc/expense_type26"))
        self.assertIn("−1.1", root.findtext("expense_desc/expense_type26"))
        self.assertIn("超过 70", root.findtext("expense_desc/expense_type19_b"))
        self.assertEqual(root.findtext("expense_desc/expense_type19_a"), "原有附注")
        self.assertIn("服务业效能", root.findtext("expense_desc/expense_type26_b"))
        services = root.find("statistic_values_descs/SpecialServicesLoyalty")
        self.assertEqual(services.get("autoNewLine"), "true")
        self.assertIn("高于70", services.text)

    def test_mixed_steam_depots_fail_before_patching(self):
        data = b"current font bytes"
        with tempfile.TemporaryDirectory() as directory:
            asset = Path(directory) / "sharedassets0.assets"
            asset.write_bytes(data)
            current = font_patch.CURRENT._replace(original=patch.sha(data))
            with mock.object(font_patch,"CURRENT",current):
                patch.check_font_build(asset,patch.NOV28_BUILD)
                with self.assertRaisesRegex(ValueError,"不同 Steam 构建"):
                    patch.check_font_build(asset,patch.PLANETARIUM_BUILD)
            self.assertEqual(asset.read_bytes(),data)

    def test_hotfix_offline_and_direct_paths_have_identical_bytes(self):
        legacy = b"<t><ui><old>old</old><apply>apply</apply></ui></t>"
        interim = b"<t build='7'><ui><old>old</old><apply>apply</apply><planet>new</planet></ui></t>"
        latest = b"<t build='8'><ui><new>hint</new><planet>new</planet><old>old</old></ui></t>"
        updates7 = {"/ui/apply":"应用","/ui/planet":"天体"}
        updates8 = {"/ui/new":"新提示"}
        chinese7 = patch.merge_language(interim, legacy, updates7)
        chinese8 = patch.merge_language(latest, chinese7, updates8)
        legacy_sha, interim_sha, latest_sha = (patch.sha(blob) for blob in (legacy, chinese7, chinese8))
        hashes = {patch.LEGACY_BUILD:legacy_sha, patch.PLANETARIUM_BUILD:interim_sha, patch.ECONOMY_BUILD:latest_sha}
        def load(path):
            return (updates7 if path.name == "game1257.zh-CN.json" else updates8).copy()
        with mock.object(patch,"OUTPUT_XML",hashes), mock.object(patch,"PLANETARIUM_XML",interim_sha), \
                mock.object(patch,"GENERATIONS",(legacy_sha,interim_sha,latest_sha)), \
                mock.object(patch,"legacy_text",return_value=legacy), mock.object(patch,"release_edits",side_effect=lambda raw:raw), \
                mock.object(patch,"review_detail_tooltips",side_effect=lambda raw, build:raw), \
                mock.object(patch,"read_json",side_effect=load):
            self.assertEqual(patch.render_text(legacy,patch.PLANETARIUM_BUILD,interim),chinese7)
            for source in (legacy,chinese7,chinese8):
                self.assertEqual(patch.render_text(source,patch.ECONOMY_BUILD,latest),chinese8)
            self.assertEqual(audit.tree_layout(chinese8),audit.tree_layout(latest))
            with self.assertRaisesRegex(ValueError,"还原汉化"):
                patch.render_text(chinese8,patch.PLANETARIUM_BUILD,interim)

    def test_latest_hotfix_from_previous_release_or_original(self):
        base = b"<root><section><name>base</name></section></root>"
        old = b"<root><section><name>previous</name></section></root>"
        new_source = b"<root><section><name>name</name><added>added</added></section></root>"
        edits = {"/section/name":"新译", "/section/added":"新增"}
        expected = patch.merge_language(new_source,old,edits)
        old_sha,new_sha = patch.sha(old),patch.sha(expected)
        def read(path):
            return edits.copy() if path.name == "build26977018.zh-CN.json" else {}
        with mock.object(patch,"read_json",side_effect=read), mock.object(patch,"ECONOMY_XML",old_sha), \
                mock.object(patch,"GENERATIONS",(old_sha,new_sha)), mock.dict(patch.OUTPUT_XML,{patch.NOV28_BUILD:new_sha}), \
                mock.object(patch, "review_achievements_settings", side_effect=lambda xml, build: xml), \
                mock.object(patch,"legacy_text",return_value=base), mock.object(patch,"release_edits",side_effect=lambda xml:xml):
            for source in (base,old,expected):
                self.assertEqual(patch.render_text(source,patch.NOV28_BUILD,new_source),expected)

    def test_condition_arguments_and_other_names_survive_country_cleanup(self):
        source = """<t><player_country_desc><union>联盟-U</union><compound>立陶宛－白俄罗斯-LBR</compound>
        <republic_of_country>{0}-REP</republic_of_country></player_country_desc>
        <conditions><religionModif0>国教{0}</religionModif0><state_religion>国教</state_religion></conditions></t>""".encode()
        for build in (patch.LEGACY_BUILD, patch.NOV26_BUILD, patch.NOV28_BUILD):
            output = patch.ET.fromstring(patch.review_condition_labels(source, build))
            suffixes = build == patch.LEGACY_BUILD
            self.assertEqual(output.findtext("player_country_desc/union"), "联盟-U" if suffixes else "联盟")
            self.assertEqual(output.findtext("player_country_desc/compound"), "立陶宛－白俄罗斯-LBR" if suffixes else "立陶宛－白俄罗斯")
            self.assertEqual(output.findtext("player_country_desc/republic_of_country"), "{0}-REP" if suffixes else "{0}")
            self.assertEqual(output.findtext("conditions/religionModif0"), "主导信仰为{0}")
            self.assertEqual(output.findtext("conditions/state_religion"), "国教")

    def test_compact_header_and_settings_preserve_their_builds(self):
        source = "<t><achievements_window><session_no_game>旧说明</session_no_game></achievements_window><settings><language>语言（English 为中文）</language><modif_level_table>旧设置</modif_level_table></settings></t>".encode()
        for build in (patch.NOV26_BUILD, patch.NOV28_BUILD):
            result = patch.review_achievements_settings(source, build)
            self.assertEqual(result, patch.review_achievements_settings(result, build))
            tree = patch.ET.fromstring(result)
            self.assertEqual(tree.findtext("achievements_window/session_no_game"), "进入对局可查看已满足的条件")
            self.assertEqual(tree.findtext("settings/modif_level_table"),
                             "显示各级修正效果说明" if build == patch.NOV28_BUILD else "旧设置")

    def test_merge_uses_current_tree_indexed_leaves_and_new_attributes(self):
        old = b'<t><s><slot id="old">a</slot><slot>b</slot><obsolete>x</obsolete></s></t>'
        english = b'<t build="new"><s><slot id="new">A</slot><added>C</added><slot>B</slot></s></t>'
        edits = {"/s/added":"新增","/s/slot[1]":"第二项"}
        result = patch.merge_language(english, old, edits)
        self.assertEqual(audit.tree_layout(result), audit.tree_layout(english))
        self.assertEqual(audit.leaves(result), {
            "/s/slot[0]":("a",{"id":"new"}), "/s/added":("新增",{}), "/s/slot[1]":("第二项",{})})
        with self.assertRaisesRegex(ValueError, "缺少 1 个"):
            patch.merge_language(english, old, {})
        with self.assertRaisesRegex(ValueError, "不存在的键"):
            patch.merge_language(english, old, {**edits,"/s/obsolete":"x"})

    def test_current_and_legacy_languages_must_match_a_known_source(self):
        with tempfile.TemporaryDirectory() as directory:
            root = Path(directory)
            asset = root / patch.RESOURCE
            asset.parent.mkdir()
            layouts = {tag:{"en":(off, len(buf), patch.sha(buf))} for tag, off, buf in
                       ((patch.NOV28_BUILD, 4,b'new'), (patch.LEGACY_BUILD, 0,b'old'))}
            with mock.object(patch,'LANGUAGES',layouts):
                for tag, raw, english in ((patch.NOV28_BUILD,b'xxxxnew',b'new'),
                                          (patch.LEGACY_BUILD,b'old',b'old')):
                    asset.write_bytes(raw)
                    self.assertEqual(patch.language_data(root), (tag,english))
                asset.write_bytes(b'xxxxNEW')
                with self.assertRaisesRegex(ValueError, "不支持"):
                    patch.language_data(root)

    def test_controller_markers_and_keyboard_keys(self):
        self.assertEqual(audit.FORMAT.findall("{pad:ls} / {0} / {pad:rclick} / {pad:ls}"),
                         ["{pad:ls}", "{0}", "{pad:rclick}", "{pad:ls}"])
        self.assertEqual(audit.missing_shortcuts('/ui/event_answers_eye_hint', '', '按 E 显示，空格键确认'), [])
        self.assertEqual(audit.missing_shortcuts('/ui/event_answers_eye_hint', '', 'SELECT，空格确认'), ['E'])

    def test_photo_attribution_preserves_community_credits_after_retry(self):
        photos = ['example by '+author+' (commons.wikimedia.org/wiki/File:test.jpg)' for author in
                  ('Retro Lenses, CC BY 4.0','Mikhail Semin, CC BY 4.0','Frank Kovalchek, CC BY 2.0')]
        source = '|'.join(['Original credit','','Planetarium art: examples',*photos,'','Font license'])
        old = '旧有鸣谢||本作使用Noto字体，许可如下||原许可'
        expected = '|'.join(['旧有鸣谢','','天象馆说明',*photos,'','本作使用Noto字体，许可如下','','原许可'])
        self.assertEqual(patch.planetarium_credits(source, old, '天象馆说明'), expected)
        self.assertEqual(patch.planetarium_credits(source, expected, '天象馆说明'), expected)
        with self.assertRaisesRegex(ValueError, '许可或链接'):
            patch.planetarium_credits(source.replace('CC BY 2.0','CC BY 4.0'), old, '天象馆说明')

    def test_manifest_and_separate_workshop_library(self):
        with tempfile.TemporaryDirectory() as name:
            root = Path(name)
            client = root/'Steam'
            games = root/'游戏库'
            workshop = root/'工坊库'
            for lib in (client, games, workshop):
                (lib/'steamapps').mkdir(parents=True)
            config = '\n'.join('"path" "' + str(lib).replace('\\','\\\\') + '"' for lib in (games,workshop))
            (client/'steamapps/libraryfolders.vdf').write_text(config,'utf-8')
            manifest = games/f'steamapps/appmanifest_{game_paths.APP_ID}.acf'
            manifest.write_text('"installdir" "Custom folder"','utf-8')
            game = games/'steamapps/common/Custom folder'
            asset = game/font_patch.FILE
            asset.parent.mkdir(parents=True)
            asset.touch()
            item = Path('steamapps/workshop/content')/game_paths.APP_ID/game_paths.ITEM_ID
            for lib,data in ((games,b'stale'),(workshop,b'expected')):
                (lib/item).mkdir(parents=True)
                (lib/item/'text.xml').write_bytes(data)
            with mock.object(game_paths,'steam_root',return_value=client):
                self.assertEqual(font_patch.asset_location(None),asset)
                self.assertEqual(font_patch.asset_location(game),asset)
                self.assertEqual(game_paths.workshop(game,hashlib.sha256(b'expected').hexdigest()),workshop/item)

    def test_redirected_user_data_and_explicit_override(self):
        with tempfile.TemporaryDirectory() as name:
            root = Path(name)
            profile = root/'profile'
            low = root/'redirected'
            override = root/'explicit'
            with mock.dict(os.environ,{'USERPROFILE':str(profile)}), mock.object(game_paths,'local_low',return_value=low):
                self.assertEqual(game_paths.user_data(),low/game_paths.DATA_FOLDER)
                self.assertEqual(game_paths.user_data(override),override)

    def test_local_rebuild_materials(self):
        source = HERE/'font-source'
        expected = '5e0db897530eb471208c18ab3af96fe964a6c8887ebded8af95c10850b5d2b6f'
        self.assertEqual(hashlib.sha256((source/'KremlinDonorSC-Regular.ttf').read_bytes()).hexdigest(),expected)
        for name in ('OFL.txt','OFL-Latin.txt'):
            self.assertIn('SIL OPEN FONT LICENSE',(source/name).read_text('utf-8-sig'))
        self.assertEqual(hashlib.sha256((HERE/'font.bsdiff').read_bytes()).hexdigest(),font_patch.DELTA_SHA)

    def test_workshop_needed_until_previous_activation_finishes(self):
        with tempfile.TemporaryDirectory() as name:
            root = Path(name)
            folder = root / "mods" / patch.MOD
            folder.mkdir(parents=True)
            manifest = root / ".zhcn-coldwar-install.json"
            self.assertFalse(patch.has_local_base(root))
            state = {"format": 1, "files": {"text.xml": patch.V1_2_XML}, "pending_activation": True}
            manifest.write_bytes(patch.json_bytes(state))
            self.assertFalse(patch.has_local_base(root))
            del state["pending_activation"]
            manifest.write_bytes(patch.json_bytes(state))
            self.assertTrue(patch.has_local_base(root))

    def test_interrupted_upgrade_allows_only_a_known_later_xml(self):
        with tempfile.TemporaryDirectory() as name:
            folder = Path(name)
            for filename in patch.OWN_FILES:
                (folder / filename).write_bytes(filename.encode())
            files = {name: patch.sha((folder / name).read_bytes()) for name in patch.OWN_FILES}
            versions = tuple(patch.sha(value) for value in (b"one", b"two", b"three"))
            with mock.object(patch, "GENERATIONS", versions):
                files["text.xml"] = versions[1]
                xml = folder / "text.xml"
                xml.write_bytes(b"three")
                patch.verify_generation(folder, files)
                for other in (b"one", b"custom"):
                    xml.write_bytes(other)
                    with self.assertRaises(ValueError):
                        patch.verify_generation(folder, files)
                xml.write_bytes(b"two")
                (folder / "icon.png").write_bytes(b"custom icon")
                with self.assertRaises(ValueError):
                    patch.verify_generation(folder, files)


@unittest.skipUnless(all(os.environ.get(k) for k in ("COLDWAR_TEST_GAME", "COLDWAR_TEST_BASE", "COLDWAR_OLD_PATCH",
                                                     "COLDWAR_TEST_OLD_FONT")),
                     "Requires a current game, Workshop base, released prior source and stock 26243566 font asset")
class RealUpgradeTests(unittest.TestCase):
    def test_older_release_offline_upgrade_after_steam_update_and_restore(self):
        game = Path(os.environ["COLDWAR_TEST_GAME"])
        workshop = Path(os.environ["COLDWAR_TEST_BASE"])
        old_patch = Path(os.environ["COLDWAR_OLD_PATCH"]) / "patch.py"
        spec = importlib.util.spec_from_file_location("previous_coldwar_patch", old_patch)
        previous = importlib.util.module_from_spec(spec)
        spec.loader.exec_module(previous)
        font_spec = importlib.util.spec_from_file_location("previous_coldwar_font", old_patch.with_name("font_patch.py"))
        previous.font_patch = importlib.util.module_from_spec(font_spec)
        font_spec.loader.exec_module(previous.font_patch)
        self.assertIn(previous.RELEASE_XML, (patch.V1_2_XML, patch.V122_OUTPUT[patch.LEGACY_BUILD]))
        original = (game / font_patch.FILE).read_bytes()
        if patch.sha(original) == font_patch.PATCHED_SHA:
            backup = game_paths.user_data() / font_patch.CURRENT.backup
            original = backup.read_bytes()
        self.assertEqual(patch.sha(original), font_patch.ASSET_SHA)
        old_font = Path(os.environ["COLDWAR_TEST_OLD_FONT"]).read_bytes()
        self.assertEqual(patch.sha(old_font), previous.font_patch.ASSET_SHA)
        with tempfile.TemporaryDirectory() as name, ExitStack() as mocks:
            sandbox = Path(name)
            # Some released installers locate LocalLow from USERPROFILE and
            # predate --data-dir. Both APIs must resolve inside the same fixture.
            mocks.enter_context(mock.dict(os.environ, {"USERPROFILE": str(sandbox)}))
            profile = sandbox / "AppData/LocalLow/Nostalgames/CrisisInTheKremlin2"
            game_copy = sandbox / "game"
            asset = game_copy / font_patch.FILE
            asset.parent.mkdir(parents=True)
            asset.write_bytes(old_font)
            pref = [None]
            def read_pref():
                rows = json.loads(pref[0].rstrip(b"\0")) if pref[0] else []
                return pref[0], rows
            for module in (previous, patch):
                mocks.enter_context(mock.object(module, "game_running", return_value=False))
                mocks.enter_context(mock.object(module, "read_pref", read_pref))
                mocks.enter_context(mock.object(module, "write_pref", lambda value: pref.__setitem__(0, value)))
            args = Namespace(action="install", game_dir=game_copy, data_dir=profile, output=None, base=workshop)
            self.assertFalse(patch.has_local_base(profile))
            previous.run(args)
            folder = profile / "mods" / patch.MOD
            self.assertEqual(patch.sha((folder / "text.xml").read_bytes()), previous.RELEASE_XML)
            first_backup = profile / ".zhcn-original-sharedassets0.assets"
            stamp = first_backup.stat().st_mtime_ns
            self.assertTrue(patch.has_local_base(profile))
            args.base = None
            rows = read_pref()[1] + [{"id": "another-player-mod", "isLoaded": True}]
            pref[0] = patch.encoded(rows)
            original_pref = pref[0]
            mocks.enter_context(mock.object(patch, "discover", side_effect=AssertionError("Workshop access")))
            # Steam replaces the game assets. The user profile, mod, receipt and original backup stay.
            asset.write_bytes(original)
            (game_copy / patch.RESOURCE).write_bytes((game / patch.RESOURCE).read_bytes())
            level = patch.RESOURCE.with_name("level3")
            (game_copy/level).write_bytes((game/level).read_bytes())
            card_scene = patch.display_layout.CARD_FILE
            shutil.copyfile(game/card_scene, game_copy/card_scene)
            save_scene = patch.display_layout.SAVE_FILE
            shutil.copyfile(game/save_scene, game_copy/save_scene)
            tooltip_scene = patch.display_layout.TOOLTIP_FILE
            shutil.copyfile(game/tooltip_scene, game_copy/tooltip_scene)
            new_game = patch.display_layout.newgame_layout.FILE
            shutil.copyfile(game / new_game, game_copy / new_game)
            managed = patch.runtime_ui.FILE.parent
            shutil.copytree(game/managed,game_copy/managed)
            signature = patch.runtime_ui.SIGNATURE
            (game_copy/signature).parent.mkdir(parents=True,exist_ok=True)
            shutil.copyfile(game/signature,game_copy/signature)
            # The local player might already have v1.2.3. Start the fixture from
            # the player's verified stock backup if that is the case.
            assembly = game_copy/patch.runtime_ui.FILE
            if patch.sha(assembly.read_bytes()) == patch.runtime_ui.ASSEMBLIES[patch.NOV28_BUILD][1]:
                backup = game_paths.user_data()/(".zhcn-original-assembly-"+patch.NOV28_BUILD+".dll")
                shutil.copyfile(backup,assembly)
            patch.display_layout.manage(game_copy,patch.NOV28_BUILD,"restore")
            patch.run(args)
            args.action = "verify"
            patch.run(args)
            self.assertEqual(patch.sha((folder / "text.xml").read_bytes()), patch.RELEASE_XML)
            self.assertEqual(pref[0], original_pref)
            self.assertEqual(first_backup.stat().st_mtime_ns, stamp)
            updated = (folder / "text.xml").stat().st_mtime_ns
            args.action = "install"
            patch.run(args)
            self.assertEqual((folder / "text.xml").stat().st_mtime_ns, updated)
            args.action = "restore"
            patch.run(args)
            self.assertEqual(asset.read_bytes(), original)
            self.assertEqual(first_backup.read_bytes(),old_font)
            self.assertFalse((profile / font_patch.CURRENT.backup).exists())
            self.assertEqual(read_pref()[1], [rows[-1]])


if __name__=='__main__':
    unittest.main()
