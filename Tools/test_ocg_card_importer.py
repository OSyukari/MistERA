"""Run from the project root with python -B -m unittest Tools.test_ocg_card_importer."""

import json
import unittest
from types import SimpleNamespace
from unittest.mock import Mock, mock_open, patch

from Tools import OcgCardImporter as importer


ROW = (1, 0, 0, 0, 0x11, 1000, 500, 3, 1, 1, 0)


def card(previous=None, source=None, overrides=None, era_info=(59775, None)):
    return importer.build_catalog_card(1, ROW, "Example", {}, "", era_info, [], [],
                                       previous, source, overrides)


class CatalogTypeTests(unittest.TestCase):
    def test_monster_types_and_ritual_spell(self):
        for flags, expected in ((0xA1, "Ritual Monster"), (0x81, "Ritual Monster"),
                                (0x21, "Effect Monster"), (0x82, "Spell Card")):
            with self.subTest(flags=hex(flags)):
                row = ROW[:4] + (flags,) + ROW[5:]
                exported = importer.build_catalog_card(1, row, "Example", {}, "", None, [], [])
                self.assertEqual(exported["type"], expected)
                if flags == 0x82:
                    self.assertEqual(exported["race"], "Ritual")


class EraSourceLinkTests(unittest.TestCase):
    def test_reimport_preserves_era_keywords_including_registered_tags(self):
        previous = {"tags": ["Shaddoll", "Ariel", "Flip"]}
        updated = importer.build_catalog_card(
            1, ROW, "Example", {0xE4A: "Ariel"}, "Shaddoll", None, [], [], previous)
        self.assertEqual(updated["tags"], ["Shaddoll", "Ariel", "Flip"])

    def test_authored_links_and_art_are_independent(self):
        authored = {"eraCharacter": "era_duel_1881", "eraLinks": [1881],
                    "eraArtCharacterId": 1883, "eraVariantArtHost": True}
        first = card(source={59775: [1880, 1884]}, overrides=authored)
        updated = card(first, {59775: [1884, 1880]})
        for key, value in authored.items():
            self.assertEqual(first[key], value)
            self.assertEqual(updated[key], value)
        self.assertEqual(first["eraSourceLinks"], [1880, 1884])
        self.assertEqual(updated["eraSourceLinks"], [1884, 1880])

    def test_missing_declaration_preserves_links_until_source_changes(self):
        previous = {"eraocgId": 59775, "eraSourceLinks": [1880], "eraLinks": [],
                    "eraVariantArtHost": False}
        restored = card(previous, {}, era_info=None)
        for key, value in previous.items():
            self.assertEqual(restored[key], value)
        self.assertNotIn("eraSourceLinks", card(previous, {59775: [59775]}))
        self.assertNotIn("eraSourceLinks", card(previous, {}, era_info=(59776, None)))
        self.assertNotIn("eraLinks", card(source={59775: [1880]}))

    @patch.object(importer.subprocess, "run")
    def test_optional_reader(self, run):
        warnings = []
        self.assertEqual(importer.load_era_source_links("", warnings), {})
        run.assert_not_called()
        run.side_effect = [FileNotFoundError("pwsh"), Mock(stdout='{"59775":[true]}')]
        for _ in range(2):
            self.assertEqual(importer.load_era_source_links(".", warnings), {})
        self.assertEqual(len(warnings), 2)

    def test_batch_export_reads_once_and_inspect_never_reads(self):
        args = SimpleNamespace(ids="1,2", eraocg=".", mdpro3="", mdpro4="", module="Example",
                               existing_mode="skip", dry_run=True, setcodes_json="",
                               card_overrides_json='{"1":{"eraLinks":[99]}}')
        dictionary = json.dumps({"Dictionary": {"Entries": {"zh-cn": {}, "en-us": {}}}})
        inputs = dict(
            resolve_mdpro_dirs=[], open_cdbs={"zh-CN": []}, load_alt_art_maps=({}, {}),
            load_existing_ocg_cards=({}, 0, []), load_core_card_ids=set(),
            load_archetype_map=({}, {}), load_mdpro_setnames={}, query_datas={1: ROW, 2: ROW},
            query_texts={"en-US": {}, "zh-CN": {}, "ja-JP": {1: ("名", ""), 2: ("名", "")}},
            query_token_ids=set(), load_eraocg_index={"名": [59775, None]},
            detect_generated_tokens=[], find_preview_art_path="", extract_needed_scripts=([], []),
        )
        cards = []
        build = importer.build_catalog_card

        def capture(*args, **kwargs):
            cards.append(build(*args, **kwargs))
            return cards[-1]

        with patch.multiple(importer, **{k: Mock(return_value=v) for k, v in inputs.items()}), \
                patch.object(importer, "ScriptSourceIndex"), patch("builtins.print"), \
                patch("builtins.open", mock_open(read_data=dictionary)), \
                patch.object(importer, "build_catalog_card", capture), \
                patch.object(importer.subprocess, "run", return_value=Mock(stdout='{"59775":[8,4]}')) as run:
            importer.cmd_inspect(args)
            run.assert_not_called()
            importer.cmd_export(args)
            run.assert_called_once()
        self.assertEqual([c["eraSourceLinks"] for c in cards], [[8, 4], [8, 4]])
        self.assertEqual(cards[0]["eraLinks"], [99])
        self.assertNotIn("eraLinks", cards[1])


if __name__ == "__main__":
    unittest.main()
