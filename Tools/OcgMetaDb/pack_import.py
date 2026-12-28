"""Convert YGOJSON Japanese OCG booster candidates to MistERA products.

Run python -B Tools/OcgMetaDb/pack_import.py [aggregate.zip] [--product DBDS-JP].
Without an archive, read the official YGOJSON release in memory. Product JSON goes
to stdout and the audit goes to stderr. The installed roster is for the audit
only. Never freeze today's roster into the printing list.
"""

import argparse
from collections import Counter, defaultdict
from contextlib import closing
import io
import json
from pathlib import Path
import re
import sqlite3
import sys
import urllib.request
import zipfile


ARCHIVE = "https://github.com/iconmaster5326/YGOJSON/releases/download/v1/aggregate.zip"
HERE = Path(__file__).resolve().parent
ROSTER = HERE.parents[1] / "Mods/OcgScripts/Cards/OCG"


def load_id_map(path):
    ids = defaultdict(set)
    with closing(sqlite3.connect(path.resolve().as_uri() + "?mode=ro&immutable=1", uri=True)) as db:
        for cid, code in db.execute("SELECT konami_id, passcode FROM card_id_map WHERE konami_id > 0"):
            ids[cid].add(code)
    return ids


def load_roster(folder):
    if not folder.is_dir():
        raise FileNotFoundError(folder)
    installed = set()
    for path in folder.glob("*.json"):
        data = json.loads(path.read_text(encoding="utf-8-sig"))
        for module in data.get("Cards", {}).get("modules", {}).values():
            installed.update(c["id"] for c in module.get("data", []) if c.get("type") != "Token")
    return installed


def numeric(value):
    return int(value) if re.fullmatch(r"[0-9]{1,9}", str(value)) else 0


def card_code(card, konami, issues):
    # Some records contain markup next to a password or list alternative art.
    passwords = {numeric(p) for p in card.get("passwords", [])} - {0}
    external = card.get("externalIDs", {})
    canonical = numeric(external.get("yamlyugiID"))
    ygopro = numeric(external.get("ygoprodeck", {}).get("id"))
    fallback = konami.get(external.get("dbID"), set())
    candidates = passwords or ({ygopro} if ygopro else fallback)
    if len(candidates) == 1:
        code = next(iter(candidates))
    elif canonical in passwords:
        # A YGOPRODeck ID may refer to alternate artwork, e.g. Dark Magician.
        code = canonical
    elif ygopro in candidates:
        code = ygopro
    elif len(candidates & fallback) == 1:
        code = next(iter(candidates & fallback))
    else:
        code = 0
    if ((len(candidates) > 1 and not code) or (ygopro and passwords and ygopro not in passwords)
            or (fallback and not candidates.intersection(fallback))):
        issues.append(f"{card['id']} passwords={sorted(passwords)} ygopro={ygopro} "
                      f"konami={sorted(fallback)} selected={code}")
    return code


def convert(sets, cards, konami, prefix=None):
    by_id = {c["id"]: c for c in cards}
    if len(by_id) != len(cards):
        raise ValueError("Duplicate YGOJSON card UUID")
    codes, products, issues = {}, {}, []
    duplicates = 0
    for product in sets:
        jp = product.get("locales", {}).get("jp", {})
        # YGOJSON also has promos and fixed decks. This release identifies
        # candidate booster products by their Japanese product image filenames.
        if "ocg" not in jp.get("formats", []) or not re.search(r"-BoosterJP\.(png|jpg)$", jp.get("image", "")):
            continue
        code = jp.get("prefix", "")
        if prefix is not None and code != prefix:
            continue
        key = product["id"]
        if not key or key in products:
            raise ValueError(f"Invalid or duplicate product ID {key!r}")
        printings = {}
        for content in product["contents"]:
            if "jp" not in content.get("locales", []):
                continue
            for row in content["cards"]:
                source, uid = row["card"], row["id"]
                if not source or not uid or not row["rarity"]:
                    raise ValueError(f"Missing printing identity or rarity in {key}")
                if source not in codes:
                    if source not in by_id:
                        issues.append(f"Unknown source card {source}")
                        codes[source] = 0
                    else:
                        codes[source] = card_code(by_id[source], konami, issues)
                printing = dict(id=uid, cardId=codes[source], source=source,
                                number=code + row.get("suffix", ""), rarity=row["rarity"])
                # Several regional lists repeat printings across editions.
                if uid in printings:
                    if printings[uid] != printing:
                        raise ValueError(f"Conflicting printing {uid} in {key}")
                    duplicates += 1
                else:
                    printings[uid] = printing
        if not printings:
            raise ValueError(f"No Japanese printings in {key}")
        names = product["name"]
        products[key] = dict(id=key, name=names.get("en") or names["ja"], ja=names.get("ja", ""),
                             prefix=code, date=jp.get("date", ""), printings=list(printings.values()))
    if not products:
        raise ValueError(f"No Japanese booster candidates for {prefix or 'archive'}")
    return {"products": list(products.values())}, issues, duplicates


def report(data, installed, issues, duplicates, out):
    covered, unresolved, counts, rarities = set(), set(), Counter(), Counter()
    products = data["products"]
    for product in products:
        sources, matched = set(), set()
        for p in product["printings"]:
            rarities[p["rarity"]] += 1
            sources.add(p["source"])
            if not p["cardId"]:
                unresolved.add(p["source"])
            elif p["cardId"] in installed:
                covered.add(p["cardId"])
                matched.add(p["source"])
        counts["complete" if matched == sources else "partial" if matched else "empty"] += 1
        if len(products) == 1:
            print(f"{product['prefix']} {len(matched)}/{len(sources)} cards", file=out)
    print(f"{len(products)} products ({counts['complete']} complete, {counts['partial']} partial, "
          f"{counts['empty']} empty by local card ID), {sum(rarities.values())} printings, "
          f"{len(rarities)} rarities, {len(covered)}/{len(installed)} installed IDs represented, "
          f"{duplicates} duplicate rows removed, {len(unresolved)} unresolved source IDs retained "
          f"with cardId=0, {len(issues)} mapping warnings", file=out)
    for issue in issues:
        print(issue, file=out)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("archive", nargs="?", type=Path)
    parser.add_argument("--product", help="Filter Japanese products by exact prefix, e.g. DBDS-JP")
    args = parser.parse_args()
    archive = args.archive
    if archive is None:
        with urllib.request.urlopen(ARCHIVE, timeout=60) as response:
            archive = io.BytesIO(response.read())
    with zipfile.ZipFile(archive) as source:
        data, issues, duplicates = convert(json.loads(source.read("sets.json")),
                                            json.loads(source.read("cards.json")),
                                            load_id_map(HERE / "ocg_meta.sqlite"), args.product)
    report(data, load_roster(ROSTER), issues, duplicates, sys.stderr)
    print(json.dumps(data, ensure_ascii=True, separators=(",", ":")))


if __name__ == "__main__":
    main()
