#!/usr/bin/env python3
"""
MistERA OCG Meta Database & Scraper (Tools/OcgMetaDb/ocg_meta_db.py).

Collects and caches (without re-scraping existing records):
  1. Historical OCG & TCG banlists (DawnbrandBots/yaml-yugi-limit-regulation)
  2. GENESYS & OCG-GENESYS cost tables (DawnbrandBots/yaml-yugi-limit-regulation)
  3. Tournament player decks with trackable classification metadata (YGOPRODeck API)
  4. Konami ID <-> 8-digit passcode translation table (YGOPRODeck API v7, cached once)

Bridges into MistERA:
  - union-cards: computes unique 8-digit card IDs needed by collected decks
  - auto-import: calls Tools/OcgCardImporter.py to import missing cards into one module
  - export-game-decks: exports 100%-playable tournament decks to Mods/OcgScripts/Presets/TournamentDecks/
"""

import argparse
import collections
import datetime
import html
import json
import os
import re
import sqlite3
import subprocess
import sys
import time
import urllib.parse
import urllib.request

if hasattr(sys.stdout, "reconfigure"):
    sys.stdout.reconfigure(encoding="utf-8")
if hasattr(sys.stderr, "reconfigure"):
    sys.stderr.reconfigure(encoding="utf-8")

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
PROJECT_ROOT = os.path.abspath(os.path.join(SCRIPT_DIR, "..", ".."))
DEFAULT_DB_PATH = os.path.join(SCRIPT_DIR, "ocg_meta.sqlite")
DEFAULT_EXPORT_DIR = os.path.join(PROJECT_ROOT, "Mods", "OcgScripts", "Presets", "TournamentDecks")
IMPORTER_PATH = os.path.join(PROJECT_ROOT, "Tools", "OcgCardImporter.py")
USER_AGENT = "MistEra-OcgMetaDb/1.0"

sys.path.insert(0, os.path.join(PROJECT_ROOT, "Tools"))
import OcgCardImporter as importer  # noqa: E402


def utc_now() -> str:
    return datetime.datetime.now(datetime.timezone.utc).replace(microsecond=0).isoformat()


def http_get_json(url: str, timeout: int = 25):
    req = urllib.request.Request(url, headers={"User-Agent": USER_AGENT, "Accept": "application/json"})
    with urllib.request.urlopen(req, timeout=timeout) as resp:
        return json.loads(resp.read().decode("utf-8"))


def init_db(db_path: str) -> sqlite3.Connection:
    os.makedirs(os.path.dirname(os.path.abspath(db_path)), exist_ok=True)
    conn = sqlite3.connect(db_path)
    conn.execute("PRAGMA journal_mode=WAL")
    conn.executescript(
        """
        CREATE TABLE IF NOT EXISTS fetch_log (
            source_key TEXT PRIMARY KEY,
            url TEXT NOT NULL,
            fetched_at TEXT NOT NULL,
            status TEXT NOT NULL,
            note TEXT
        );

        CREATE TABLE IF NOT EXISTS card_id_map (
            passcode INTEGER PRIMARY KEY,
            konami_id INTEGER,
            name TEXT
        );
        CREATE INDEX IF NOT EXISTS idx_card_id_map_konami ON card_id_map(konami_id);

        CREATE TABLE IF NOT EXISTS banlists (
            id TEXT PRIMARY KEY,
            format TEXT NOT NULL,
            effective_date TEXT NOT NULL,
            source TEXT NOT NULL,
            entry_count INTEGER NOT NULL DEFAULT 0
        );

        CREATE TABLE IF NOT EXISTS banlist_entries (
            banlist_id TEXT NOT NULL,
            konami_id INTEGER NOT NULL,
            card_id INTEGER,
            status_or_cost INTEGER NOT NULL,
            PRIMARY KEY (banlist_id, konami_id),
            FOREIGN KEY (banlist_id) REFERENCES banlists(id)
        );
        CREATE INDEX IF NOT EXISTS idx_banlist_entries_card ON banlist_entries(card_id);

        CREATE TABLE IF NOT EXISTS tournaments (
            id TEXT PRIMARY KEY,
            name TEXT NOT NULL,
            format TEXT NOT NULL,
            event_date TEXT,
            banlist_id TEXT,
            player_count INTEGER
        );

        CREATE TABLE IF NOT EXISTS decks (
            deck_num INTEGER PRIMARY KEY,
            tournament_id TEXT,
            deck_name TEXT NOT NULL,
            player_name TEXT,
            placement TEXT,
            format TEXT NOT NULL,
            archetype TEXT,
            submit_date TEXT,
            pretty_url TEXT,
            source_url TEXT,
            fetched_at TEXT NOT NULL,
            FOREIGN KEY (tournament_id) REFERENCES tournaments(id)
        );

        CREATE TABLE IF NOT EXISTS deck_cards (
            deck_num INTEGER NOT NULL,
            section TEXT NOT NULL,
            card_id INTEGER NOT NULL,
            quantity INTEGER NOT NULL,
            PRIMARY KEY (deck_num, section, card_id),
            FOREIGN KEY (deck_num) REFERENCES decks(deck_num)
        );
        CREATE INDEX IF NOT EXISTS idx_deck_cards_card ON deck_cards(card_id);
        """
    )
    conn.commit()
    return conn


def already_fetched(conn: sqlite3.Connection, source_key: str) -> bool:
    row = conn.execute("SELECT 1 FROM fetch_log WHERE source_key = ?", (source_key,)).fetchone()
    return row is not None


def record_fetch(conn: sqlite3.Connection, source_key: str, url: str, status: str = "ok", note: str = ""):
    conn.execute(
        "INSERT OR REPLACE INTO fetch_log (source_key, url, fetched_at, status, note) VALUES (?, ?, ?, ?, ?)",
        (source_key, url, utc_now(), status, note),
    )


def cmd_sync_id_map(args):
    conn = init_db(args.db)
    key = "ygoprodeck:id_map"
    if not args.force and already_fetched(conn, key):
        count = conn.execute("SELECT COUNT(*) FROM card_id_map").fetchone()[0]
        print(f"[skip] card_id_map already cached ({count} cards). Use --force to refresh.")
        return

    url = "https://db.ygoprodeck.com/api/v7/cardinfo.php?misc=yes"
    print(f"[fetch] {url}")
    payload = http_get_json(url, timeout=40)
    rows = []
    for card in payload.get("data", []):
        cid = int(card["id"])
        name = card.get("name") or ""
        misc = card.get("misc_info") or []
        konami_id = None
        if isinstance(misc, list) and misc and isinstance(misc[0], dict):
            raw_k = misc[0].get("konami_id")
            if raw_k is not None:
                try:
                    konami_id = int(raw_k)
                except (ValueError, TypeError):
                    konami_id = None
        rows.append((cid, konami_id, name))

    conn.executemany(
        "INSERT OR REPLACE INTO card_id_map (passcode, konami_id, name) VALUES (?, ?, ?)",
        rows,
    )
    record_fetch(conn, key, url, "ok", f"{len(rows)} cards")
    conn.commit()
    mapped = conn.execute("SELECT COUNT(*) FROM card_id_map WHERE konami_id IS NOT NULL").fetchone()[0]
    print(f"[ok] Cached {len(rows)} cards ({mapped} with konami_id).")


def load_konami_to_passcode(conn: sqlite3.Connection) -> dict:
    return {
        k: p
        for p, k in conn.execute(
            "SELECT passcode, konami_id FROM card_id_map WHERE konami_id IS NOT NULL"
        ).fetchall()
    }


def cmd_sync_banlists(args):
    conn = init_db(args.db)
    formats = [f.strip().lower() for f in args.formats.split(",") if f.strip()]
    konami_map = load_konami_to_passcode(conn)
    if not konami_map:
        print("[warn] card_id_map is empty; run sync-id-map first to map Konami IDs to 8-digit passcodes.")

    added_lists = 0
    skipped_lists = 0
    for fmt in formats:
        list_url = f"https://api.github.com/repos/DawnbrandBots/yaml-yugi-limit-regulation/contents/data/{fmt}"
        print(f"[list] {fmt}: {list_url}")
        items = http_get_json(list_url)
        vector_files = sorted(
            [
                it["name"]
                for it in items
                if isinstance(it, dict)
                and it.get("name", "").endswith(".vector.json")
                and it["name"] != "current.vector.json"
            ]
        )
        selected = vector_files[-args.recent :] if args.recent > 0 else vector_files
        for fname in selected:
            eff_date = fname[: -len(".vector.json")]
            banlist_id = f"{fmt}:{eff_date}"
            source_key = f"yaml-yugi:{banlist_id}"
            if not args.force and already_fetched(conn, source_key):
                skipped_lists += 1
                continue

            raw_url = (
                f"https://raw.githubusercontent.com/DawnbrandBots/yaml-yugi-limit-regulation/master/data/{fmt}/{fname}"
            )
            print(f"  [fetch] {banlist_id}")
            data = http_get_json(raw_url)
            reg = data.get("regulation", {}) if isinstance(data, dict) else {}
            actual_date = data.get("date", eff_date) if isinstance(data, dict) else eff_date

            entries = []
            for k_str, val in reg.items():
                try:
                    kid = int(k_str)
                    status_or_cost = int(val)
                except (ValueError, TypeError):
                    continue
                entries.append((banlist_id, kid, konami_map.get(kid), status_or_cost))

            conn.execute(
                "INSERT OR REPLACE INTO banlists (id, format, effective_date, source, entry_count) VALUES (?, ?, ?, ?, ?)",
                (banlist_id, fmt, actual_date, "yaml-yugi-limit-regulation", len(entries)),
            )
            conn.execute("DELETE FROM banlist_entries WHERE banlist_id = ?", (banlist_id,))
            conn.executemany(
                "INSERT OR REPLACE INTO banlist_entries (banlist_id, konami_id, card_id, status_or_cost) VALUES (?, ?, ?, ?)",
                entries,
            )
            record_fetch(conn, source_key, raw_url, "ok", f"{len(entries)} entries")
            conn.commit()
            added_lists += 1
            time.sleep(0.2)

    print(f"[ok] Banlists synced: {added_lists} added, {skipped_lists} skipped (already cached).")


def infer_deck_format(item: dict, requested_format: str) -> str:
    desc = html.unescape(item.get("deck_description") or "")
    m = re.search(r"Category:\s*Tournament Meta Decks\s*\(([^)]+)\)", desc, re.IGNORECASE)
    if m:
        return m.group(1).strip().upper()
    raw_fmt = (item.get("format") or requested_format or "").lower()
    if "genesys" in raw_fmt:
        return "GENESYS"
    if "ocg" in raw_fmt:
        return "OCG"
    return "TCG"


def parse_event_date(tournament_name: str) -> str:
    if not tournament_name:
        return ""
    text = html.unescape(tournament_name)
    # Match e.g. "December 13th 2026" or "Nov 8, 2026" or "2026-12-13"
    iso_m = re.search(r"(\d{4}-\d{2}-\d{2})", text)
    if iso_m:
        return iso_m.group(1)
    m = re.search(
        r"(January|February|March|April|May|June|July|August|September|October|November|December)\s+(\d{1,2})(?:st|nd|rd|th)?,?\s+(\d{4})",
        text,
        re.IGNORECASE,
    )
    if m:
        try:
            dt = datetime.datetime.strptime(f"{m.group(1)} {m.group(2)} {m.group(3)}", "%B %d %Y")
            return dt.strftime("%Y-%m-%d")
        except ValueError:
            pass
    return ""


def parse_deck_card_list(raw) -> collections.Counter:
    counts = collections.Counter()
    if not raw:
        return counts
    if isinstance(raw, str):
        try:
            arr = json.loads(raw)
        except Exception:
            arr = []
    elif isinstance(raw, list):
        arr = raw
    else:
        arr = []
    for tok in arr:
        try:
            cid = int(str(tok).strip())
            if cid > 0:
                counts[cid] += 1
        except (ValueError, TypeError):
            continue
    return counts


def pick_latest_banlist(conn: sqlite3.Connection, fmt: str, event_date: str) -> str:
    fmt_key = fmt.lower()
    if event_date:
        row = conn.execute(
            "SELECT id FROM banlists WHERE format = ? AND effective_date <= ? ORDER BY effective_date DESC LIMIT 1",
            (fmt_key, event_date),
        ).fetchone()
        if row:
            return row[0]
    row = conn.execute(
        "SELECT id FROM banlists WHERE format = ? ORDER BY effective_date DESC LIMIT 1",
        (fmt_key,),
    ).fetchone()
    return row[0] if row else ""


def slugify(text: str, max_len: int = 48) -> str:
    s = re.sub(r"[^A-Za-z0-9]+", "_", (text or "").strip()).strip("_")
    return (s or "deck")[:max_len]


def cmd_sync_decks(args):
    conn = init_db(args.db)
    fmt_param = args.format
    limit = max(1, args.limit)
    offset = max(0, args.offset)

    page_size = min(20, limit)
    fetched = 0
    added = 0
    skipped = 0

    while fetched < limit:
        batch = min(page_size, limit - fetched)
        qs = urllib.parse.urlencode({"format": fmt_param, "num": batch, "offset": offset + fetched})
        url = f"https://ygoprodeck.com/api/decks/getDecks.php?{qs}"
        print(f"[fetch] {url}")
        items = http_get_json(url, timeout=25)
        if not isinstance(items, list) or not items:
            break

        for item in items:
            if fetched >= limit:
                break
            fetched += 1
            deck_num = int(item.get("deckNum") or 0)
            if deck_num <= 0:
                continue

            if not args.force:
                exists = conn.execute("SELECT 1 FROM decks WHERE deck_num = ?", (deck_num,)).fetchone()
                if exists:
                    skipped += 1
                    continue

            deck_name = html.unescape((item.get("deck_name") or "").strip()) or f"Deck {deck_num}"
            player_name = html.unescape((item.get("tournamentPlayerName") or "").strip())
            if not player_name:
                desc = html.unescape(item.get("deck_description") or "")
                cm = re.search(r"Creator:\s*([^<\r\n]+)", desc)
                if cm:
                    player_name = cm.group(1).strip()
            tournament_name = html.unescape((item.get("tournamentName") or "").strip())
            placement = html.unescape((item.get("tournamentPlacement") or "").strip())
            fmt = infer_deck_format(item, fmt_param)
            event_date = parse_event_date(tournament_name)
            banlist_id = pick_latest_banlist(conn, fmt, event_date)

            tournament_id = None
            if tournament_name:
                tournament_id = f"{fmt.lower()}:{slugify(tournament_name, 64)}"
                pcount = item.get("tournamentPlayerCount")
                try:
                    pcount = int(pcount) if pcount is not None else None
                except (ValueError, TypeError):
                    pcount = None
                conn.execute(
                    """
                    INSERT OR REPLACE INTO tournaments (id, name, format, event_date, banlist_id, player_count)
                    VALUES (?, ?, ?, ?, ?, ?)
                    """,
                    (tournament_id, tournament_name, fmt, event_date, banlist_id, pcount),
                )

            pretty_url = (item.get("pretty_url") or "").strip()
            source_url = f"https://ygoprodeck.com/deck/{pretty_url}" if pretty_url else url
            submit_date = (item.get("submit_date") or "").strip()

            conn.execute(
                """
                INSERT OR REPLACE INTO decks
                    (deck_num, tournament_id, deck_name, player_name, placement, format, archetype, submit_date, pretty_url, source_url, fetched_at)
                VALUES (?, ?, ?, ?, ?, ?, ?, ?, ?, ?, ?)
                """,
                (
                    deck_num,
                    tournament_id,
                    deck_name,
                    player_name,
                    placement,
                    fmt,
                    deck_name,
                    submit_date,
                    pretty_url,
                    source_url,
                    utc_now(),
                ),
            )
            conn.execute("DELETE FROM deck_cards WHERE deck_num = ?", (deck_num,))
            card_rows = []
            for section, field in (("main", "main_deck"), ("extra", "extra_deck"), ("side", "side_deck")):
                counts = parse_deck_card_list(item.get(field))
                for cid, qty in counts.items():
                    card_rows.append((deck_num, section, cid, qty))
            conn.executemany(
                "INSERT OR REPLACE INTO deck_cards (deck_num, section, card_id, quantity) VALUES (?, ?, ?, ?)",
                card_rows,
            )
            added += 1

        conn.commit()
        if len(items) < batch:
            break
        time.sleep(0.5)

    print(f"[ok] Tournament decks synced: {added} added, {skipped} skipped (already cached).")


def compute_union_report(conn: sqlite3.Connection, mdpro4: str, mdpro3: str, include_side: bool = False):
    sections = ("main", "extra", "side") if include_side else ("main", "extra")
    placeholders = ",".join("?" for _ in sections)
    raw_ids = [
        r[0]
        for r in conn.execute(
            f"SELECT DISTINCT card_id FROM deck_cards WHERE section IN ({placeholders}) ORDER BY card_id",
            sections,
        ).fetchall()
    ]

    mdpro_dirs = importer.resolve_mdpro_dirs(mdpro4, mdpro3)
    cdbs = importer.open_cdbs(mdpro_dirs)
    base_conns = importer.get_base_conns(cdbs)
    alt_to_root, _ = importer.load_alt_art_maps(base_conns)
    id_to_mod, _, _ = importer.load_existing_ocg_cards()
    token_ids_in_cdb = importer.query_token_ids(base_conns)
    script_index = importer.ScriptSourceIndex(mdpro_dirs)

    try:
        base_ids, collapsed = importer.collapse_ids(raw_ids, alt_to_root)
        datas = importer.query_datas(base_conns, base_ids)

        already_imported = []
        importable = []
        missing_cdb = []
        missing_script = []
        extra_tokens = set()

        for cid in base_ids:
            if cid in id_to_mod:
                already_imported.append(cid)
                continue
            row = datas.get(cid)
            if not row:
                missing_cdb.append(cid)
                continue
            ctype = row[4]
            is_token = (ctype & 0x4000) != 0
            is_vanilla = (ctype & 0x10) != 0 and (ctype & 0x1000000) == 0
            lua_local = os.path.exists(os.path.join(importer.OCG_SCRIPTS_DIR, f"c{cid}.lua"))
            has_script = is_token or is_vanilla or lua_local or script_index.has_source(cid)
            if not has_script:
                missing_script.append(cid)
                continue
            importable.append(cid)
            for tid in importer.detect_generated_tokens(cid, token_ids_in_cdb, script_index):
                if tid not in id_to_mod and tid not in base_ids:
                    extra_tokens.add(tid)

        importable_with_tokens = sorted(set(importable) | extra_tokens)
        return {
            "rawUniqueCount": len(raw_ids),
            "baseUniqueCount": len(base_ids),
            "collapsedAltArts": len(collapsed),
            "alreadyImportedCount": len(already_imported),
            "importableCount": len(importable),
            "extraTokensCount": len(extra_tokens),
            "importableIds": importable_with_tokens,
            "missingInCdb": missing_cdb,
            "missingScript": missing_script,
        }
    finally:
        script_index.close()


def cmd_union_cards(args):
    conn = init_db(args.db)
    report = compute_union_report(conn, args.mdpro4, args.mdpro3, include_side=args.include_side)
    summary = {k: v for k, v in report.items() if k != "importableIds"}
    summary["totalToImport"] = len(report["importableIds"])
    print(json.dumps(summary, indent=2, ensure_ascii=False))


def cmd_auto_import(args):
    conn = init_db(args.db)
    report = compute_union_report(conn, args.mdpro4, args.mdpro3, include_side=args.include_side)
    ids = report["importableIds"]
    print(
        f"[union] unique={report['baseUniqueCount']} already={report['alreadyImportedCount']} "
        f"to_import={len(ids)} (incl {report['extraTokensCount']} tokens) "
        f"missing_cdb={len(report['missingInCdb'])} missing_script={len(report['missingScript'])}"
    )
    if not ids:
        print("[ok] Nothing new to import.")
        return

    cmd = [
        sys.executable,
        IMPORTER_PATH,
        "export",
        "--module",
        args.module,
        "--ids",
        ",".join(str(x) for x in ids),
        "--existing-mode",
        "skip",
        "--mdpro4",
        args.mdpro4,
        "--mdpro3",
        args.mdpro3,
        "--eraocg",
        args.eraocg,
    ]
    if args.update_counts:
        cmd.append("--update-counts")
    if args.dry_run:
        cmd.append("--dry-run")

    print(f"[run] OcgCardImporter.py export --module {args.module} ({len(ids)} ids)")
    res = subprocess.run(cmd, capture_output=True, text=True, encoding="utf-8")
    if res.stdout:
        print(res.stdout)
    if res.stderr:
        print(res.stderr, file=sys.stderr)
    if res.returncode != 0:
        sys.exit(res.returncode)


def is_card_playable_in_game(cid: int, id_to_mod: dict, datas: dict) -> bool:
    if cid not in id_to_mod:
        return False
    row = datas.get(cid)
    if row is not None:
        ctype = row[4]
        is_vanilla = (ctype & 0x10) != 0 and (ctype & 0x1000000) == 0
        if is_vanilla:
            return True
    return os.path.exists(os.path.join(importer.OCG_SCRIPTS_DIR, f"c{cid}.lua"))


def cmd_export_game_decks(args):
    conn = init_db(args.db)
    mdpro_dirs = importer.resolve_mdpro_dirs(args.mdpro4, args.mdpro3)
    cdbs = importer.open_cdbs(mdpro_dirs)
    base_conns = importer.get_base_conns(cdbs)
    alt_to_root, _ = importer.load_alt_art_maps(base_conns)
    id_to_mod, _, _ = importer.load_existing_ocg_cards()

    all_deck_card_ids = [
        alt_to_root.get(r[0], r[0])
        for r in conn.execute("SELECT DISTINCT card_id FROM deck_cards").fetchall()
    ]
    datas = importer.query_datas(base_conns, sorted(set(all_deck_card_ids)))

    os.makedirs(args.out, exist_ok=True)
    # Clean previous exported tournament deck files so manifest stays exact
    for fn in os.listdir(args.out):
        if fn.endswith(".json"):
            os.remove(os.path.join(args.out, fn))

    rows = conn.execute(
        """
        SELECT d.deck_num, d.deck_name, d.player_name, d.placement, d.format, d.archetype,
               d.submit_date, d.source_url, t.name, t.event_date, t.banlist_id
        FROM decks d
        LEFT JOIN tournaments t ON d.tournament_id = t.id
        ORDER BY d.deck_num DESC
        """
    ).fetchall()

    manifest = []
    skipped = []

    for row in rows:
        (
            deck_num,
            deck_name,
            player_name,
            placement,
            fmt,
            archetype,
            submit_date,
            source_url,
            tournament_name,
            event_date,
            banlist_id,
        ) = row
        cards = conn.execute(
            "SELECT section, card_id, quantity FROM deck_cards WHERE deck_num = ? ORDER BY section, card_id",
            (deck_num,),
        ).fetchall()

        main_list = []
        extra_list = []
        side_list = []
        unsupported = []

        for section, raw_cid, qty in cards:
            base_cid = alt_to_root.get(raw_cid, raw_cid)
            if section in ("main", "extra") and not is_card_playable_in_game(base_cid, id_to_mod, datas):
                unsupported.append(base_cid)
            target = main_list if section == "main" else extra_list if section == "extra" else side_list
            for _ in range(qty):
                target.append(base_cid)

        if unsupported or len(main_list) < 40 or len(main_list) > 60 or len(extra_list) > 15:
            skipped.append(
                {
                    "deckNum": deck_num,
                    "deckName": deck_name,
                    "playerName": player_name or "",
                    "mainCount": len(main_list),
                    "extraCount": len(extra_list),
                    "unsupported": sorted(set(unsupported)),
                }
            )
            continue

        file_stem = f"T_{deck_num}_{slugify(deck_name, 32)}"
        file_name = f"{file_stem}.json"
        out_path = os.path.join(args.out, file_name)

        deck_obj = {
            "deckNum": deck_num,
            "name": deck_name,
            "playerName": player_name or "",
            "tournament": tournament_name or "",
            "eventDate": event_date or "",
            "placement": placement or "",
            "format": fmt or "TCG",
            "banlist": banlist_id or "",
            "archetype": archetype or deck_name,
            "sourceUrl": source_url or "",
            "main": main_list,
            "extra": extra_list,
            "side": side_list,
        }
        with open(out_path, "w", encoding="utf-8") as f:
            json.dump(deck_obj, f, indent=2, ensure_ascii=False)
            f.write("\n")

        manifest.append(
            {
                "deckNum": deck_num,
                "file": file_name,
                "name": deck_name,
                "playerName": player_name or "",
                "tournament": tournament_name or "",
                "eventDate": event_date or "",
                "placement": placement or "",
                "format": fmt or "TCG",
                "banlist": banlist_id or "",
                "archetype": archetype or deck_name,
                "mainCount": len(main_list),
                "extraCount": len(extra_list),
                "sideCount": len(side_list),
            }
        )

    manifest_path = os.path.join(args.out, "manifest.json")
    with open(manifest_path, "w", encoding="utf-8") as f:
        json.dump(
            {
                "version": 1,
                "generatedAt": utc_now(),
                "deckCount": len(manifest),
                "decks": manifest,
            },
            f,
            indent=2,
            ensure_ascii=False,
        )
        f.write("\n")

    print(f"[ok] Exported {len(manifest)} playable tournament decks to {args.out} ({len(skipped)} skipped).")
    if skipped:
        for s in skipped[:10]:
            print(f"  [skip] #{s['deckNum']} {s['deckName']} ({s['playerName']}): unsupported={s['unsupported']}")


def cmd_stats(args):
    conn = init_db(args.db)
    stats = {
        "cardIdMapCount": conn.execute("SELECT COUNT(*) FROM card_id_map").fetchone()[0],
        "banlists": dict(conn.execute("SELECT format, COUNT(*) FROM banlists GROUP BY format").fetchall()),
        "tournaments": conn.execute("SELECT COUNT(*) FROM tournaments").fetchone()[0],
        "decks": conn.execute("SELECT COUNT(*) FROM decks").fetchone()[0],
        "decksWithPlayerName": conn.execute(
            "SELECT COUNT(*) FROM decks WHERE player_name IS NOT NULL AND TRIM(player_name) != ''"
        ).fetchone()[0],
        "uniqueMainExtraCards": conn.execute(
            "SELECT COUNT(DISTINCT card_id) FROM deck_cards WHERE section IN ('main', 'extra')"
        ).fetchone()[0],
    }
    print(json.dumps(stats, indent=2, ensure_ascii=False))


def main():
    p = argparse.ArgumentParser(description="MistERA OCG Meta DB & Tournament Deck Importer")
    p.add_argument("--db", default=DEFAULT_DB_PATH, help="SQLite DB path")
    sub = p.add_subparsers(dest="cmd", required=True)

    p_id = sub.add_parser("sync-id-map", help="Cache Konami ID <-> 8-digit passcode mapping once")
    p_id.add_argument("--force", action="store_true")
    p_id.set_defaults(func=cmd_sync_id_map)

    p_ban = sub.add_parser("sync-banlists", help="Sync recent OCG/TCG/GENESYS banlists & point tables")
    p_ban.add_argument("--formats", default="ocg,tcg,genesys,ocg-genesys")
    p_ban.add_argument("--recent", type=int, default=4, help="Number of most recent snapshots per format (0 = all)")
    p_ban.add_argument("--force", action="store_true")
    p_ban.set_defaults(func=cmd_sync_banlists)

    p_decks = sub.add_parser("sync-decks", help="Sync recent tournament decks from YGOPRODeck")
    p_decks.add_argument("--format", default="Tournament Meta Decks")
    p_decks.add_argument("--limit", type=int, default=20)
    p_decks.add_argument("--offset", type=int, default=0)
    p_decks.add_argument("--force", action="store_true")
    p_decks.set_defaults(func=cmd_sync_decks)

    p_union = sub.add_parser("union-cards", help="Compute card union across stored decks")
    p_union.add_argument("--include-side", action="store_true")
    p_union.add_argument("--mdpro4", default=importer.DEFAULT_MDPRO4_DIR)
    p_union.add_argument("--mdpro3", default=importer.DEFAULT_MDPRO3_DIR)
    p_union.set_defaults(func=cmd_union_cards)

    p_imp = sub.add_parser("auto-import", help="Auto-import missing union cards into one OCG module")
    p_imp.add_argument("--module", default="TournamentPool")
    p_imp.add_argument("--include-side", action="store_true")
    p_imp.add_argument("--update-counts", action="store_true", default=True)
    p_imp.add_argument("--dry-run", action="store_true")
    p_imp.add_argument("--mdpro4", default=importer.DEFAULT_MDPRO4_DIR)
    p_imp.add_argument("--mdpro3", default=importer.DEFAULT_MDPRO3_DIR)
    p_imp.add_argument("--eraocg", default=importer.DEFAULT_ERAOCG_DIR)
    p_imp.set_defaults(func=cmd_auto_import)

    p_exp = sub.add_parser("export-game-decks", help="Export fully playable tournament decks to MistERA")
    p_exp.add_argument("--out", default=DEFAULT_EXPORT_DIR)
    p_exp.add_argument("--mdpro4", default=importer.DEFAULT_MDPRO4_DIR)
    p_exp.add_argument("--mdpro3", default=importer.DEFAULT_MDPRO3_DIR)
    p_exp.set_defaults(func=cmd_export_game_decks)

    p_stats = sub.add_parser("stats", help="Print DB summary stats")
    p_stats.set_defaults(func=cmd_stats)

    args = p.parse_args()
    args.func(args)


if __name__ == "__main__":
    main()
