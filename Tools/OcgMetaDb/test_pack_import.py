"""Run from the project root with python -B Tools/OcgMetaDb/test_pack_import.py."""

import io
import unittest

if __package__:
    from . import pack_import as packs
else:
    import pack_import as packs


class PackImportTests(unittest.TestCase):
    def setUp(self):
        self.rows = [
            dict(id="a", card="raye", suffix="029", rarity="common"),
            dict(id="b", card="raye", suffix="029", rarity="commonparallel"),
            dict(id="c", card="future", suffix="030", rarity="ultra"),
            dict(id="d", card="unknown", suffix="031", rarity="secret"),
        ]
        self.product = dict(
            id="dark", name=dict(en="Dark Saviors", ja="ダーク・セイヴァーズ"),
            locales=dict(jp=dict(formats=["ocg"], prefix="DBDS-JP", date="2018-02-24",
                                 image="https://example.org/DBDS-BoosterJP.png")),
            contents=[dict(locales=["kr"], cards=[dict(self.rows[0], id="kr")]),
                      dict(locales=["jp"], cards=self.rows)],
        )
        self.cards = [dict(id="raye", passwords=["26077387"]), dict(id="future", passwords=["00000420"])]

    def test_preserves_printings_even_when_roster_is_empty(self):
        data, issues, duplicates = packs.convert([self.product], self.cards, {})
        self.assertEqual(["Unknown source card unknown"], issues)
        self.assertEqual(0, duplicates)
        product, = data["products"]
        self.assertEqual("ダーク・セイヴァーズ", product["ja"])
        self.assertEqual(["common", "commonparallel", "ultra", "secret"],
                         [p["rarity"] for p in product["printings"]])
        self.assertEqual([26077387, 26077387, 420, 0], [p["cardId"] for p in product["printings"]])
        self.assertEqual("DBDS-JP029", product["printings"][1]["number"])
        for roster, expected in [(set(), "0/3"), ({26077387}, "1/3"), ({26077387, 420}, "2/3")]:
            audit = io.StringIO()
            packs.report(data, roster, issues, duplicates, audit)
            self.assertIn(expected + " cards", audit.getvalue())
            self.assertIn("1 unresolved", audit.getvalue())
        self.assertEqual(4, len(product["printings"]))

    def test_duplicate_edition_and_conflict(self):
        self.product["contents"].append(dict(locales=["jp"], cards=[self.rows[0].copy()]))
        data, _, duplicates = packs.convert([self.product], self.cards, {})
        self.assertEqual(1, duplicates)
        self.assertEqual(4, len(data["products"][0]["printings"]))
        self.product["contents"][-1]["cards"][0]["rarity"] = "rare"
        with self.assertRaisesRegex(ValueError, "Conflicting printing"):
            packs.convert([self.product], self.cards, {})

    def test_filters_promos_and_regions_and_handles_unnumbered_sets(self):
        jp = self.product["locales"]["jp"]
        promo = dict(self.product, locales=dict(jp=dict(jp, image="DBDS-PromoJP.png")))
        tcg = dict(self.product, locales=dict(jp=dict(jp, formats=["tcg"])))
        data, _, _ = packs.convert([promo, tcg, self.product], self.cards, {}, "DBDS-JP")
        self.assertEqual(1, len(data["products"]))
        del jp["prefix"]
        del self.rows[0]["suffix"]
        with self.assertRaisesRegex(ValueError, "No Japanese"):
            packs.convert([self.product], self.cards, {}, "DBDS-JP")
        data, _, _ = packs.convert([self.product], self.cards, {})
        self.assertEqual("", data["products"][0]["printings"][0]["number"])

    def test_identity_resolution_does_not_use_installed_count(self):
        issues = []
        dark = dict(id="dark", passwords=["46986420", "46986414"],
                    externalIDs=dict(yamlyugiID=46986414, ygoprodeck=dict(id=46986420)))
        self.assertEqual(46986414, packs.card_code(dark, {}, issues))
        card = dict(id="card", passwords=["00123", "123<!-- note -->"],
                    externalIDs=dict(dbID=1, ygoprodeck=dict(id=123)))
        self.assertEqual(123, packs.card_code(card, {1: {456}}, issues))
        self.assertEqual(1, len(issues))
        card["passwords"] = []
        self.assertEqual(123, packs.card_code(card, {}, issues))
        del card["externalIDs"]["ygoprodeck"]
        self.assertEqual(456, packs.card_code(card, {1: {456}}, issues))
        self.assertEqual(0, packs.card_code(card, {1: {456, 789}}, issues))
        card["passwords"] = ["123", "234"]
        self.assertEqual(0, packs.card_code(card, {}, issues))
        self.assertEqual(3, len(issues))


if __name__ == "__main__":
    unittest.main()
