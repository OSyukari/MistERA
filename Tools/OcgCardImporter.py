#!/usr/bin/env python3
"""
MistERA OCG Card Importer backend (used by Assets/Editor/OcgCardImporterWindow.cs and CLI).

Subcommands:
  search        --query <text> [--limit 100] [--mdpro4 <dir>] [--mdpro3 <dir>]
  inspect       --ids <id1,id2,...> [--mdpro4 <dir>] [--mdpro3 <dir>] [--eraocg <dir>]
  export        --module <ModuleName> --ids <id1,id2,...> [--setcodes-json <json>]
                [--card-overrides-json <json>] [--existing-mode skip|update-in-place|move]
                [--mdpro4 <dir>] [--mdpro3 <dir>] [--eraocg <dir>] [--update-counts] [--dry-run]
  prune-scripts [--keep-test-scripts | --no-keep-test-scripts] [--dry-run]
"""

import argparse
import glob
import hashlib
import json
import os
import re
import sqlite3
import subprocess
import sys
import tempfile
import unicodedata
import zipfile

if hasattr(sys.stdout, "reconfigure"):
    sys.stdout.reconfigure(encoding="utf-8")
if hasattr(sys.stderr, "reconfigure"):
    sys.stderr.reconfigure(encoding="utf-8")

PROJECT_ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
OCG_CARDS_DIR = os.path.join(PROJECT_ROOT, "Mods", "OcgScripts", "Cards", "OCG")
OCG_LOC_PATH = os.path.join(OCG_CARDS_DIR, "Localization", "duel_cards_loc.json")
OCG_SCRIPTS_DIR = os.path.join(PROJECT_ROOT, "Mods", "OcgScripts", "OcgScripts")
ERA_CARDS_DIR = os.path.join(PROJECT_ROOT, "Mods", "OcgScriptsEra", "Cards")
ERA_SCRIPTS_DIR = os.path.join(PROJECT_ROOT, "Mods", "OcgScriptsEra", "OcgScriptsEra")
OCG_PRESETS_DIR = os.path.join(PROJECT_ROOT, "Mods", "OcgScripts", "Presets")
ERA_PRESETS_DIR = os.path.join(PROJECT_ROOT, "Mods", "OcgScriptsEra", "Presets")
LOCAL_DUEL_ART_CARDS_DIR = os.path.join(PROJECT_ROOT, "Mods", "Assetpacks", "_DuelArt", "Cards")
EDITOR_DIR = os.path.join(PROJECT_ROOT, "Assets", "Editor")
CORE_CARDS_JSON = os.path.join(PROJECT_ROOT, "Data", "OcgCards", "cards.json")
CORE_LUA_KEEP_FILES = {"constant.lua", "procedure.lua", "utility.lua", "LICENSE"}
DEFAULT_MDPRO4_DIR = r"D:\Games\MDPro4"
DEFAULT_MDPRO3_DIR = r"D:\Game\MDPro3"
DEFAULT_ERAOCG_DIR = r"D:\Era Repository\[本体]eraOCG2"
ERA_ARCHETYPES_PATH = os.path.join(PROJECT_ROOT, "Data", "OcgCards", "era_archetypes.json")
ERA_LUA_PATH = os.path.join(PROJECT_ROOT, "Mods", "OcgScriptsEra", "OcgScriptsEra", "era.lua")
DUEL_BUILDER_DICT_PATH = os.path.join(PROJECT_ROOT, "Data", "Dictionary_UI", "dictionary_DuelBuilder.json")
DUEL_NAME_CHECKS_PATH = os.path.join(PROJECT_ROOT, "Assets", "Editor", "DuelNameChecks.cs")

RACES = {
    0x1: "Warrior", 0x2: "Spellcaster", 0x4: "Fairy", 0x8: "Fiend", 0x10: "Zombie",
    0x20: "Machine", 0x40: "Aqua", 0x80: "Pyro", 0x100: "Rock", 0x200: "Winged Beast",
    0x400: "Plant", 0x800: "Insect", 0x1000: "Thunder", 0x2000: "Dragon", 0x4000: "Beast",
    0x8000: "Beast-Warrior", 0x10000: "Dinosaur", 0x20000: "Fish", 0x40000: "Sea Serpent",
    0x80000: "Reptile", 0x100000: "Psychic", 0x200000: "Divine-Beast", 0x400000: "Creator God",
    0x800000: "Wyrm", 0x1000000: "Cyberse", 0x2000000: "Illusion",
}
ATTRS = {
    0x1: "EARTH", 0x2: "WATER", 0x4: "FIRE", 0x8: "WIND",
    0x10: "LIGHT", 0x20: "DARK", 0x40: "DIVINE",
}
GENDER_MAP = {"牝性": "Female", "雄性": "Male", "ふたなり": "Futanari"}


def norm_jp(s: str) -> str:
    s = unicodedata.normalize("NFKC", s or "")
    return re.sub(r"[\s・\-－‐―「」『』～~]", "", s)


def unpack_setcodes(sc: int):
    res = []
    while sc > 0:
        v = sc & 0xFFFF
        if v:
            res.append(v)
        sc >>= 16
    return res


def load_existing_ocg_cards():
    """Returns (id_to_module, max_order, existing_modules)."""
    id_to_mod = {}
    max_order = 800
    modules = []
    if not os.path.isdir(OCG_CARDS_DIR):
        return id_to_mod, max_order, modules
    for p in sorted(glob.glob(os.path.join(OCG_CARDS_DIR, "*.json"))):
        try:
            d = json.load(open(p, encoding="utf-8"))
        except Exception:
            continue
        for mod, info in d.get("Cards", {}).get("modules", {}).items():
            modules.append(mod)
            order = info.get("order", 0)
            if isinstance(order, int) and order > max_order:
                max_order = order
            for c in info.get("data", []):
                id_to_mod[c["id"]] = mod
    return id_to_mod, max_order, sorted(set(modules))


def load_core_card_ids():
    if not os.path.exists(CORE_CARDS_JSON):
        return set()
    d = json.load(open(CORE_CARDS_JSON, encoding="utf-8"))
    return {r[0] for r in d.get("cards", [])}


def load_archetype_map():
    """Returns (hex_int -> tag_name, tag_name -> hex_str)."""
    if not os.path.exists(ERA_ARCHETYPES_PATH):
        return {}, {}
    d = json.load(open(ERA_ARCHETYPES_PATH, encoding="utf-8"))
    sc_map = d.get("setcodes", {})
    by_int = {}
    for tag, hx in sc_map.items():
        try:
            val = int(hx, 16)
            if val not in by_int:
                by_int[val] = tag
        except ValueError:
            pass
    return by_int, sc_map


def resolve_mdpro_dirs(mdpro4_dir: str = "", mdpro3_dir: str = ""):
    """Returns ordered, deduplicated list of valid MDPro directories (MDPro4 first, then MDPro3)."""
    dirs = []
    seen = set()
    for raw in (mdpro4_dir, mdpro3_dir):
        if not raw or not os.path.isdir(raw):
            continue
        norm = os.path.normcase(os.path.abspath(raw))
        if norm not in seen:
            seen.add(norm)
            dirs.append(os.path.abspath(raw))
    return dirs


def load_mdpro_setnames(mdpro_dirs):
    """Reads !setname 0x<hex> <name> from MDPro4/MDPro3 zh-CN and en-US strings.conf (earlier dirs take precedence)."""
    out = {"zh-CN": {}, "en-US": {}}
    # Iterate in reverse priority so earlier dirs (MDPro4) overwrite later dirs (MDPro3).
    for mdpro_dir in reversed(mdpro_dirs):
        for loc in ("zh-CN", "en-US"):
            p = os.path.join(mdpro_dir, "Data", "locales", loc, "strings.conf")
            if not os.path.exists(p):
                continue
            with open(p, encoding="utf-8", errors="replace") as f:
                for line in f:
                    if not line.startswith("!setname "):
                        continue
                    parts = line.strip().split(None, 2)
                    if len(parts) < 3:
                        continue
                    try:
                        val = int(parts[1], 16)
                    except ValueError:
                        continue
                    name = parts[2].split("\t", 1)[0].strip()
                    if name:
                        out[loc][val] = name
    return out


def make_ascii_tag(en_name: str, hex_val: int) -> str:
    """Converts an EN setname like 'Blue-Eyes' or 'Ally of Justice' to an English ASCII PascalCase tag."""
    norm = unicodedata.normalize("NFKD", en_name or "").encode("ascii", "ignore").decode("ascii")
    words = re.findall(r"[A-Za-z0-9]+", norm)
    if not words:
        return f"Set_{hex_val:X}"
    return "".join(w[0].upper() + w[1:] if len(w) > 1 else w.upper() for w in words)


def _connect_sqlite_ro(path: str):
    try:
        uri = "file:" + path.replace("\\", "/") + "?mode=ro"
        return sqlite3.connect(uri, uri=True)
    except Exception:
        return sqlite3.connect(path)


def open_cdbs(mdpro_dirs):
    """Returns dict[loc, list[sqlite3.Connection]] ordered by priority (MDPro4 first, MDPro3 fallback)."""
    locs = {}
    for loc in ("zh-CN", "en-US", "ja-JP"):
        conns = []
        for mdpro_dir in mdpro_dirs:
            p = os.path.join(mdpro_dir, "Data", "locales", loc, "cards.cdb")
            if os.path.exists(p):
                conns.append(_connect_sqlite_ro(p))
        if conns:
            locs[loc] = conns
    if not locs:
        checked = ", ".join(mdpro_dirs) if mdpro_dirs else "(none configured)"
        raise FileNotFoundError(f"No cards.cdb found under Data\\locales\\* in: {checked}")
    return locs


def get_base_conns(cdbs):
    return cdbs.get("zh-CN") or next(iter(cdbs.values()))


def load_alt_art_maps(base_conns):
    """
    Matches alternate artwork rule: datas.alias != 0 pointing to a card with the exact same name.
    Merges across all base connections (earlier connections take precedence).
    Returns (alt_to_root: dict[int, int], root_to_alts: dict[int, list[int]]).
    """
    alt_to_root = {}
    root_to_alts = {}
    for conn in reversed(base_conns):
        rows = conn.execute(
            "SELECT d.id, d.alias, t.name, a.name FROM datas d "
            "LEFT JOIN texts t ON t.id = d.id LEFT JOIN texts a ON a.id = d.alias"
        ).fetchall()
        for cid, alias, nm, anm in rows:
            if alias and nm is not None and nm == anm:
                alt_to_root[cid] = alias
                root_to_alts.setdefault(alias, []).append(cid)
    for k in root_to_alts:
        root_to_alts[k] = sorted(set(root_to_alts[k]))
    return alt_to_root, root_to_alts


def query_datas(base_conns, ids):
    if not ids:
        return {}
    placeholders = ",".join("?" for _ in ids)
    datas = {}
    for conn in reversed(base_conns):
        for r in conn.execute(
            f"SELECT id, ot, alias, setcode, type, atk, def, level, race, attribute, category FROM datas WHERE id IN ({placeholders})",
            ids,
        ).fetchall():
            datas[r[0]] = r
    return datas


def query_texts(cdbs, ids):
    texts = {loc: {} for loc in ("zh-CN", "en-US", "ja-JP")}
    if not ids:
        return texts
    placeholders = ",".join("?" for _ in ids)
    for loc, conns in cdbs.items():
        for conn in reversed(conns):
            for cid, nm, ds in conn.execute(
                f"SELECT id, name, desc FROM texts WHERE id IN ({placeholders})", ids
            ).fetchall():
                texts[loc][cid] = (nm, (ds or "").replace("\r\n", "\n"))
    return texts


def query_token_ids(base_conns):
    token_ids = set()
    for conn in base_conns:
        for (cid,) in conn.execute("SELECT id FROM datas WHERE (type & 16384) != 0").fetchall():
            token_ids.add(cid)
    return token_ids


def find_preview_art_path(cid: int, mdpro_dirs):
    """Finds an existing still image for previewing in the inspector (local _DuelArt -> MDPro4 -> MDPro3)."""
    search_dirs = [LOCAL_DUEL_ART_CARDS_DIR] + [os.path.join(d, "Picture", "Art") for d in mdpro_dirs]
    for folder in search_dirs:
        if not os.path.isdir(folder):
            continue
        for ext in (".jpg", ".png"):
            p = os.path.join(folder, f"{cid}{ext}")
            if os.path.exists(p):
                return p
    return ""


class ScriptSourceIndex:
    """
    Lazily indexes c<id>.lua scripts across MDPro4 / MDPro3 sources in priority order:
      1. <dir>/script/c<id>.lua (loose)
      2. <dir>/Expansions/*.ypk (zip archives)
      3. <dir>/Data/script.zip
    """

    def __init__(self, mdpro_dirs):
        self.mdpro_dirs = mdpro_dirs
        self._loaded = False
        # cid -> (kind, source_path, member_name, label)
        self._entries = {}
        self._zips = {}

    def _ensure_loaded(self):
        if self._loaded:
            return
        self._loaded = True
        lua_pat = re.compile(r"(?:^|/)c(\d+)\.lua$", re.IGNORECASE)
        for mdpro_dir in self.mdpro_dirs:
            dir_label = os.path.basename(mdpro_dir.rstrip("\\/")) or mdpro_dir
            # 1. Loose script/ folder
            loose_dir = os.path.join(mdpro_dir, "script")
            if os.path.isdir(loose_dir):
                try:
                    for entry in os.scandir(loose_dir):
                        if not entry.is_file():
                            continue
                        m = lua_pat.search(entry.name)
                        if m:
                            cid = int(m.group(1))
                            if cid not in self._entries:
                                self._entries[cid] = ("file", entry.path, None, f"{dir_label}/script")
                except Exception:
                    pass

            # 2. Expansions/*.ypk (newer pre-release / expansion scripts)
            exp_dir = os.path.join(mdpro_dir, "Expansions")
            if os.path.isdir(exp_dir):
                for ypk in sorted(glob.glob(os.path.join(exp_dir, "*.ypk"))):
                    self._index_zip(ypk, lua_pat, f"{dir_label}/Expansions/{os.path.basename(ypk)}")

            # 3. Data/script.zip
            script_zip = os.path.join(mdpro_dir, "Data", "script.zip")
            if os.path.isfile(script_zip):
                self._index_zip(script_zip, lua_pat, f"{dir_label}/Data/script.zip")

    def _index_zip(self, zip_path: str, lua_pat, label: str):
        try:
            zf = zipfile.ZipFile(zip_path, "r")
        except Exception:
            return
        self._zips[zip_path] = zf
        for name in zf.namelist():
            m = lua_pat.search(name)
            if m:
                cid = int(m.group(1))
                if cid not in self._entries:
                    self._entries[cid] = ("zip", zip_path, name, label)

    def close(self):
        for zf in self._zips.values():
            try:
                zf.close()
            except Exception:
                pass
        self._zips.clear()

    def has_source(self, cid: int) -> bool:
        self._ensure_loaded()
        return cid in self._entries

    def read_bytes(self, cid: int):
        local_path = os.path.join(OCG_SCRIPTS_DIR, f"c{cid}.lua")
        if os.path.exists(local_path):
            try:
                with open(local_path, "rb") as f:
                    return f.read()
            except Exception:
                pass
        self._ensure_loaded()
        entry = self._entries.get(cid)
        if not entry:
            return None
        kind, src_path, member, _ = entry
        try:
            if kind == "file":
                with open(src_path, "rb") as f:
                    return f.read()
            zf = self._zips.get(src_path)
            if zf is not None:
                return zf.read(member)
        except Exception:
            return None
        return None

    def read_text(self, cid: int) -> str:
        raw = self.read_bytes(cid)
        return raw.decode("utf-8", errors="replace") if raw is not None else ""

    def extract_if_missing(self, cid: int, dest_dir: str = OCG_SCRIPTS_DIR):
        """Extracts c<id>.lua to dest_dir if not already present. Returns (extracted: bool, source_label: str)."""
        dest_path = os.path.join(dest_dir, f"c{cid}.lua")
        if os.path.exists(dest_path):
            return False, "existing"
        self._ensure_loaded()
        entry = self._entries.get(cid)
        if not entry:
            return False, "missing"
        kind, src_path, member, label = entry
        if kind == "file":
            with open(src_path, "rb") as f:
                data = f.read()
        else:
            zf = self._zips.get(src_path)
            if zf is None:
                return False, "missing"
            data = zf.read(member)
        os.makedirs(dest_dir, exist_ok=True)
        with open(dest_path, "wb") as f:
            f.write(data)
        return True, label


def format_type(ctype: int) -> str:
    if ctype & 0x2:
        if ctype & 0x80000: return "Field Spell"
        if ctype & 0x40000: return "Equip Spell"
        if ctype & 0x20000: return "Continuous Spell"
        if ctype & 0x10000: return "Quick-Play Spell"
        if ctype & 0x80: return "Ritual Spell"
        return "Normal Spell"
    if ctype & 0x4:
        if ctype & 0x20000: return "Continuous Trap"
        if ctype & 0x100000: return "Counter Trap"
        return "Normal Trap"
    if ctype & 0x4000: return "Token"
    if ctype & 0x40: return "Fusion Monster"
    if ctype & 0x2000: return "Synchro Monster"
    if ctype & 0x800000: return "XYZ Monster"
    if ctype & 0x4000000: return "Link Monster"
    if ctype & 0x1000000: return "Pendulum Effect Monster"
    if ctype & 0x80: return "Ritual Monster"
    if ctype & 0x10: return "Normal Monster"
    return "Effect Monster"


def load_eraocg_index(eraocg_dir: str):
    """
    Caches dict[norm_jp_name] = [eraocgId, eraGender] in %TEMP% for fast previews.
    """
    if not eraocg_dir:
        return {}
    cards_root = os.path.join(eraocg_dir, "ERB", "10.デュエル関連", "02.CARDS")
    if not os.path.isdir(cards_root):
        return {}

    key = hashlib.md5(os.path.normcase(os.path.abspath(cards_root)).encode("utf-8")).hexdigest()[:12]
    cache_path = os.path.join(tempfile.gettempdir(), f"mistera_eraocg_jp_index_{key}.json")

    # Lightweight signature: count + max mtime of top-level subdirs
    sig_parts = [str(int(os.path.getmtime(cards_root)))]
    try:
        for entry in sorted(os.scandir(cards_root), key=lambda e: e.name):
            if entry.is_dir() and entry.name not in ("99.E R Aカード", "00.調整中カード"):
                sig_parts.append(f"{entry.name}:{int(entry.stat().st_mtime)}")
    except Exception:
        pass
    sig = "|".join(sig_parts)

    if os.path.exists(cache_path):
        try:
            cached = json.load(open(cache_path, encoding="utf-8"))
            if cached.get("sig") == sig and isinstance(cached.get("index"), dict):
                return cached["index"]
        except Exception:
            pass

    index = {}
    for dp, dns, fns in os.walk(cards_root):
        rel = os.path.relpath(dp, cards_root)
        if rel.startswith("99.E R Aカード") or rel.startswith("00.調整中カード"):
            dns[:] = []
            continue
        for fn in fns:
            if not fn.endswith(".ERB"):
                continue
            m = re.match(r"^(\d+)_(.+)\.ERB$", fn)
            if not m:
                continue
            eid, ename = int(m.group(1)), m.group(2)
            full = os.path.join(dp, fn)
            try:
                txt = open(full, encoding="utf-8-sig", errors="replace").read(2500)
            except Exception:
                continue
            gm = re.search(r'CASE\s+"性別"\s*\n\s*RETURN\s+(\S+)', txt)
            gender = GENDER_MAP.get(gm.group(1)) if gm else None
            val = [eid, gender]
            index[norm_jp(ename)] = val
            nm = re.search(r'CASE\s+"名前"\s*\n\s*RESULTS\s*=\s*(.+)', txt)
            if nm:
                index[norm_jp(nm.group(1).strip())] = val

    try:
        with open(cache_path, "w", encoding="utf-8") as f:
            json.dump({"sig": sig, "index": index}, f, ensure_ascii=False)
    except Exception:
        pass
    return index


def load_era_source_links(eraocg_dir, warnings):
    """Read static 連動ID declarations once per export, independently of the name cache."""
    if not eraocg_dir or not os.path.isdir(eraocg_dir):
        return {}
    reader = os.path.join(PROJECT_ROOT, "Tools", "EraDuelLinks.ps1")
    try:
        result = subprocess.run(
            ["pwsh", "-NoProfile", "-File", reader, "-Source", eraocg_dir, "-Json"],
            capture_output=True, encoding="utf-8-sig", check=True, timeout=120,
        )
        links = json.loads(result.stdout)
        if not isinstance(links, dict):
            raise ValueError("expected a JSON object")
        for key, values in links.items():
            if not (key.isdecimal() and isinstance(values, list) and values
                    and all(type(n) is int and n > 0 for n in values)):
                raise ValueError(f"invalid source links for {key}")
        return {int(key): values for key, values in links.items()}
    except (OSError, subprocess.SubprocessError, ValueError) as exc:
        warnings.append(f"Could not refresh ERAOCG source links: {exc}")
        return {}


def detect_generated_tokens(cid: int, token_ids_in_cdb: set, script_index: ScriptSourceIndex = None):
    if script_index is not None:
        txt = script_index.read_text(cid)
    else:
        lua_path = os.path.join(OCG_SCRIPTS_DIR, f"c{cid}.lua")
        if not os.path.exists(lua_path):
            return []
        txt = open(lua_path, encoding="utf-8", errors="replace").read()
    if not txt:
        return []
    found = set()
    for pat in (
        r"CreateToken\s*\([^,]+,\s*(\d+)\s*\)",
        r"IsPlayerCanSpecialSummonMonster\s*\([^,]+,\s*(\d+)\s*,",
    ):
        for m in re.finditer(pat, txt):
            tid = int(m.group(1))
            if tid in token_ids_in_cdb and tid != cid:
                found.add(tid)
    for pat in (
        r"CreateToken\s*\([^,]+,\s*id\s*\+\s*(\d+)\s*\)",
        r"IsPlayerCanSpecialSummonMonster\s*\([^,]+,\s*id\s*\+\s*(\d+)\s*,",
    ):
        for m in re.finditer(pat, txt):
            tid = cid + int(m.group(1))
            if tid in token_ids_in_cdb and tid != cid:
                found.add(tid)
    return sorted(found)


def collapse_ids(raw_ids, alt_to_root):
    """Collapses alt-art print IDs into their base card IDs while preserving order and deduplicating."""
    out = []
    seen = set()
    collapsed = []
    for cid in raw_ids:
        root = alt_to_root.get(cid, cid)
        if root != cid:
            collapsed.append({"altId": cid, "baseId": root})
        if root not in seen:
            seen.add(root)
            out.append(root)
    return out, collapsed


def cmd_search(args):
    mdpro_dirs = resolve_mdpro_dirs(args.mdpro4, args.mdpro3)
    cdbs = open_cdbs(mdpro_dirs)
    id_to_mod, _, existing_modules = load_existing_ocg_cards()
    q = args.query.strip()
    if not q:
        print(json.dumps({"results": [], "modules": existing_modules}, ensure_ascii=False))
        return

    base_conns = get_base_conns(cdbs)
    alt_to_root, root_to_alts = load_alt_art_maps(base_conns)
    matched_ids = set()

    hex_m = re.fullmatch(r"0[xX]([0-9a-fA-F]{1,4})", q)
    if hex_m:
        target_sc = int(hex_m.group(1), 16)
        for conn in base_conns:
            for cid, sc in conn.execute("SELECT id, setcode FROM datas").fetchall():
                if target_sc in unpack_setcodes(sc):
                    matched_ids.add(alt_to_root.get(cid, cid))
    elif q.isdigit():
        cid = int(q)
        for conn in base_conns:
            if conn.execute("SELECT 1 FROM datas WHERE id=?", (cid,)).fetchone():
                matched_ids.add(alt_to_root.get(cid, cid))
                break
    else:
        like = f"%{q}%"
        for conns in cdbs.values():
            for conn in conns:
                for (cid,) in conn.execute("SELECT id FROM texts WHERE name LIKE ? LIMIT 500", (like,)).fetchall():
                    matched_ids.add(alt_to_root.get(cid, cid))

    if not matched_ids:
        print(json.dumps({"results": [], "modules": existing_modules}, ensure_ascii=False))
        return

    ids_sorted = sorted(matched_ids)[: args.limit]
    datas = query_datas(base_conns, ids_sorted)
    texts = query_texts(cdbs, ids_sorted)

    sc_by_int, _ = load_archetype_map()
    results = []
    for cid in ids_sorted:
        if cid not in datas:
            continue
        _, _, _, sc, ctype, atk, df, lvl, race, attr, _ = datas[cid]
        scs = unpack_setcodes(sc)
        results.append({
            "id": cid,
            "cn": texts["zh-CN"].get(cid, ("", ""))[0],
            "en": texts["en-US"].get(cid, ("", ""))[0],
            "jp": texts["ja-JP"].get(cid, ("", ""))[0],
            "type": format_type(ctype),
            "setcodes": [f"0x{s:X}" for s in scs],
            "tags": [sc_by_int[s] for s in scs if s in sc_by_int],
            "alternateArt": root_to_alts.get(cid, []),
            "existingModule": id_to_mod.get(cid, ""),
        })

    print(json.dumps({"results": results, "modules": existing_modules}, ensure_ascii=False))


def parse_ids(ids_str: str):
    out = []
    seen = set()
    for tok in re.split(r"[\s,;]+", ids_str or ""):
        tok = tok.strip()
        if tok.isdigit():
            v = int(tok)
            if v not in seen:
                seen.add(v)
                out.append(v)
    return out


def build_catalog_card(cid, row, en_name, sc_by_int, primary_arch, era_info, gen_tokens, alt_arts,
                       prev_card=None, source_links=None, overrides=None):
    _, ot, alias, sc, ctype, atk, df, lvl, race, attr, cat = row
    scs = unpack_setcodes(sc)
    tags = [sc_by_int[s] for s in scs if s in sc_by_int]
    if not tags and primary_arch:
        tags = [primary_arch]

    c = {"id": cid, "ocgId": cid}
    if era_info and era_info[0]:
        c["eraocgId"] = era_info[0]
    elif prev_card and prev_card.get("eraocgId"):
        c["eraocgId"] = prev_card["eraocgId"]
    if cat:
        c["category"] = cat
    # Keep authored roster and artwork choices independent of the Japanese source.
    for key in ("eraCharacter", "eraLinks", "eraArtCharacterId", "eraVariantArtHost"):
        if isinstance(overrides, dict) and key in overrides:
            c[key] = overrides[key]
        elif prev_card and key in prev_card:
            c[key] = prev_card[key]
    era_id = c.get("eraocgId")
    links = (source_links or {}).get(era_id)
    if links is None and prev_card and prev_card.get("eraocgId") == era_id:
        links = prev_card.get("eraSourceLinks")
    if links and links != [era_id]:
        c["eraSourceLinks"] = links

    merged_alts = sorted(set((prev_card.get("alternateArt") or []) if prev_card else []) | set(alt_arts or []))
    if merged_alts:
        c["alternateArt"] = merged_alts

    c["name"] = en_name

    is_spell = (ctype & 0x2) != 0
    is_trap = (ctype & 0x4) != 0
    is_token = (ctype & 0x4000) != 0
    is_fusion = (ctype & 0x40) != 0
    is_synchro = (ctype & 0x2000) != 0
    is_xyz = (ctype & 0x800000) != 0
    is_link = (ctype & 0x4000000) != 0
    is_pend = (ctype & 0x1000000) != 0
    is_tuner = (ctype & 0x1000) != 0
    is_normal = (ctype & 0x10) != 0

    if is_spell:
        c["type"] = "Spell Card"
        if ctype & 0x80000: c["race"] = "Field"
        elif ctype & 0x40000: c["race"] = "Equip"
        elif ctype & 0x20000: c["race"] = "Continuous"
        elif ctype & 0x10000: c["race"] = "Quick-Play"
        elif ctype & 0x80: c["race"] = "Ritual"
        else: c["race"] = "Normal"
    elif is_trap:
        c["type"] = "Trap Card"
        if ctype & 0x20000: c["race"] = "Continuous"
        elif ctype & 0x100000: c["race"] = "Counter"
        else: c["race"] = "Normal"
    elif is_token:
        c["type"] = "Token"
        c["race"] = RACES.get(race, "Warrior")
        c["attribute"] = ATTRS.get(attr, "DARK")
        c["atk"] = atk
        c["def"] = df
        c["level"] = lvl & 0xFF
        if is_tuner:
            c["tuner"] = True
    else:
        if is_fusion: c["type"] = "Fusion Monster"
        elif is_synchro: c["type"] = "Synchro Monster"
        elif is_xyz: c["type"] = "XYZ Monster"
        elif is_link: c["type"] = "Link Monster"
        elif is_pend: c["type"] = "Pendulum Effect Monster"
        elif is_normal: c["type"] = "Normal Monster"
        else: c["type"] = "Effect Monster"
        c["race"] = RACES.get(race, "Warrior")
        c["attribute"] = ATTRS.get(attr, "DARK")
        c["atk"] = atk
        if is_link:
            c["linkRating"] = lvl & 0xFF
            c["linkMarkers"] = df
        else:
            c["def"] = df
            c["level"] = lvl & 0xFF
        if is_tuner:
            c["tuner"] = True

    # Existing tags can include ERA memberships even when the tag has a registered
    # set code. An explicit selection in the importer replaces the complete list.
    if prev_card and prev_card.get("tags"):
        for tag in prev_card["tags"]:
            if tag not in tags:
                tags.append(tag)
    if tags:
        c["tags"] = tags
    if primary_arch:
        c["archetype"] = primary_arch
    elif tags:
        c["archetype"] = tags[0]
    if era_info and era_info[1]:
        c["eraGender"] = era_info[1]
    elif prev_card and prev_card.get("eraGender"):
        c["eraGender"] = prev_card["eraGender"]
    if gen_tokens:
        c["generatedCards"] = gen_tokens
    if is_fusion: c["recipe"] = {"kind": "Fusion"}
    elif is_synchro: c["recipe"] = {"kind": "Synchro"}
    elif is_xyz: c["recipe"] = {"kind": "Xyz"}
    elif is_link: c["recipe"] = {"kind": "Link", "min": 1, "max": max(1, lvl & 0xFF)}
    c["abilities"] = []
    return c


def cmd_inspect(args):
    raw_ids = parse_ids(args.ids)
    mdpro_dirs = resolve_mdpro_dirs(args.mdpro4, args.mdpro3)
    cdbs = open_cdbs(mdpro_dirs)
    base_conns = get_base_conns(cdbs)
    alt_to_root, root_to_alts = load_alt_art_maps(base_conns)
    ids, collapsed_alts = collapse_ids(raw_ids, alt_to_root)

    id_to_mod, _, existing_modules = load_existing_ocg_cards()
    core_ids = load_core_card_ids()
    sc_by_int, _ = load_archetype_map()

    if not ids:
        print(
            json.dumps(
                {
                    "cards": [],
                    "missingIds": [],
                    "collapsedAltArts": collapsed_alts,
                    "setcodeInfos": [],
                    "unmappedSetcodes": [],
                    "suggestedTokens": [],
                    "modules": existing_modules,
                },
                ensure_ascii=False,
            )
        )
        return

    datas = query_datas(base_conns, ids)
    token_ids_in_cdb = query_token_ids(base_conns)
    texts = query_texts(cdbs, ids)
    era_index = load_eraocg_index(args.eraocg)

    cards_out = []
    missing_ids = []
    all_scs = set()
    unmapped_scs = set()
    suggested_tokens = set()
    id_set = set(ids)

    dict_db = json.load(open(DUEL_BUILDER_DICT_PATH, encoding="utf-8")) if os.path.exists(DUEL_BUILDER_DICT_PATH) else {}
    zh_db = dict_db.get("Dictionary", {}).get("Entries", {}).get("zh-cn", {})
    en_db = dict_db.get("Dictionary", {}).get("Entries", {}).get("en-us", {})
    md_setnames = load_mdpro_setnames(mdpro_dirs)
    script_index = ScriptSourceIndex(mdpro_dirs)

    def resolved_tag(s: int) -> str:
        if s in sc_by_int:
            return sc_by_int[s]
        en_sn = md_setnames["en-US"].get(s, "")
        return make_ascii_tag(en_sn, s) if en_sn else ""

    try:
        for cid in ids:
            if cid not in datas:
                missing_ids.append(cid)
                continue
            row = datas[cid]
            _, ot, alias, sc, ctype, atk, df, lvl, race, attr, cat = row
            scs = unpack_setcodes(sc)
            for s in scs:
                all_scs.add(s)
                if s not in sc_by_int:
                    unmapped_scs.add(s)

            jp_name = texts["ja-JP"].get(cid, ("", ""))[0]
            era_info = era_index.get(norm_jp(jp_name))
            gen_tokens = detect_generated_tokens(cid, token_ids_in_cdb, script_index)
            for t in gen_tokens:
                if t not in id_set and t not in id_to_mod:
                    suggested_tokens.add(t)

            art_path = find_preview_art_path(cid, mdpro_dirs)
            is_token = (ctype & 0x4000) != 0
            is_vanilla = (ctype & 0x10) != 0 and (ctype & 0x1000000) == 0
            lua_local = os.path.exists(os.path.join(OCG_SCRIPTS_DIR, f"c{cid}.lua"))
            lua_in_source = False if (is_token or is_vanilla or lua_local) else script_index.has_source(cid)
            lua_ok = is_token or is_vanilla or lua_local
            card_tags = [t for t in (resolved_tag(s) for s in scs) if t]

            cards_out.append({
                "id": cid,
                "cn": texts["zh-CN"].get(cid, ("", ""))[0],
                "cnDesc": texts["zh-CN"].get(cid, ("", ""))[1],
                "en": texts["en-US"].get(cid, ("", ""))[0],
                "enDesc": texts["en-US"].get(cid, ("", ""))[1],
                "jp": jp_name,
                "type": format_type(ctype),
                "race": RACES.get(race, "") if not (ctype & 0x6) else "",
                "attribute": ATTRS.get(attr, "") if not (ctype & 0x6) else "",
                "level": (lvl & 0xFF) if not (ctype & 0x6) else 0,
                "atk": atk if not (ctype & 0x6) else 0,
                "def": df if not (ctype & 0x6) and not (ctype & 0x4000000) else 0,
                "setcodes": [f"0x{s:X}" for s in scs],
                "tags": card_tags,
                "archetype": card_tags[0] if card_tags else "",
                "alternateArt": root_to_alts.get(cid, []),
                "eraocgId": era_info[0] if era_info else 0,
                "eraGender": (era_info[1] or "") if era_info else "",
                "generatedCards": gen_tokens,
                "hasLua": lua_ok,
                "luaInSource": lua_in_source,
                "inCoreCardsJson": cid in core_ids,
                "hasArt": bool(art_path),
                "artPath": art_path,
                "existingModule": id_to_mod.get(cid, ""),
            })
    finally:
        script_index.close()

    setcode_infos = []
    for s in sorted(all_scs):
        mapped = s in sc_by_int
        tag = sc_by_int[s] if mapped else resolved_tag(s)
        zh_lbl = zh_db.get(f"deck_value_{tag}", "") if mapped else md_setnames["zh-CN"].get(s, "")
        en_lbl = en_db.get(f"deck_value_{tag}", "") if mapped else md_setnames["en-US"].get(s, "")
        setcode_infos.append({
            "hex": f"0x{s:X}",
            "tag": tag,
            "zh": zh_lbl,
            "en": en_lbl,
            "mapped": mapped,
        })

    print(
        json.dumps(
            {
                "cards": cards_out,
                "missingIds": missing_ids,
                "collapsedAltArts": collapsed_alts,
                "setcodeInfos": setcode_infos,
                "unmappedSetcodes": [f"0x{s:X}" for s in sorted(unmapped_scs)],
                "suggestedTokens": sorted(suggested_tokens),
                "modules": existing_modules,
            },
            ensure_ascii=False,
        )
    )


def extract_needed_scripts(cids_and_types, script_index: ScriptSourceIndex, dry_run: bool):
    """
    Extracts missing c<id>.lua scripts (and any transitively referenced c<ref>.lua) from MDPro4 -> MDPro3.
    cids_and_types: list of (cid, ctype) tuples.
    Returns (extracted_list, missing_list).
    """
    extracted = []
    missing = []
    queue = []
    seen = set()

    for cid, ctype in cids_and_types:
        is_token = (ctype & 0x4000) != 0
        is_vanilla = (ctype & 0x10) != 0 and (ctype & 0x1000000) == 0
        if is_token or is_vanilla:
            continue
        if cid not in seen:
            seen.add(cid)
            queue.append(cid)

    while queue:
        cid = queue.pop(0)
        local_path = os.path.join(OCG_SCRIPTS_DIR, f"c{cid}.lua")
        if os.path.exists(local_path):
            txt = script_index.read_text(cid)
        elif script_index.has_source(cid):
            if dry_run:
                extracted.append({"id": cid, "source": "dry-run"})
            else:
                did_extract, label = script_index.extract_if_missing(cid, OCG_SCRIPTS_DIR)
                if did_extract:
                    extracted.append({"id": cid, "source": label})
            txt = script_index.read_text(cid)
        else:
            missing.append(cid)
            txt = ""

        if txt:
            for m in re.finditer(r"c(\d+)\.lua", txt):
                ref_id = int(m.group(1))
                if ref_id not in seen:
                    seen.add(ref_id)
                    queue.append(ref_id)

    return extracted, missing


def cmd_export(args):
    raw_ids = parse_ids(args.ids)
    module_name = re.sub(r"[^A-Za-z0-9_]", "", (args.module or "").strip())
    if not module_name:
        raise ValueError("Module name must be a non-empty ASCII identifier.")
    if not raw_ids:
        raise ValueError("No valid card IDs provided.")

    mdpro_dirs = resolve_mdpro_dirs(args.mdpro4, args.mdpro3)
    cdbs = open_cdbs(mdpro_dirs)
    base_conns = get_base_conns(cdbs)
    alt_to_root, root_to_alts = load_alt_art_maps(base_conns)
    ids, collapsed_alts = collapse_ids(raw_ids, alt_to_root)

    id_to_mod, max_order, _ = load_existing_ocg_cards()
    sc_by_int, sc_raw_map = load_archetype_map()
    md_setnames = load_mdpro_setnames(mdpro_dirs)

    new_setcodes = json.loads(args.setcodes_json) if args.setcodes_json else []
    card_overrides = json.loads(args.card_overrides_json) if args.card_overrides_json else {}
    existing_mode = args.existing_mode or "skip"
    dict_db = json.load(open(DUEL_BUILDER_DICT_PATH, encoding="utf-8"))
    zh_db = dict_db["Dictionary"]["Entries"]["zh-cn"]
    en_db = dict_db["Dictionary"]["Entries"]["en-us"]

    added_setcodes = []
    updated_setcodes = []
    lua_setcode_additions = []
    warnings = []
    dict_dirty = False

    def register_setcode(val: int, tag: str, zh_lbl: str, en_lbl: str, auto_register: bool = False):
        nonlocal dict_dirty
        hex_norm = f"0x{val:X}"
        prev_tag = sc_by_int.get(val)
        sc_by_int[val] = tag
        if tag not in sc_raw_map or sc_raw_map.get(tag, "").upper() != hex_norm.upper():
            if prev_tag and prev_tag != tag and sc_raw_map.get(prev_tag, "").upper() == hex_norm.upper():
                sc_raw_map.pop(prev_tag, None)
            sc_raw_map[tag] = hex_norm
            if prev_tag:
                updated_setcodes.append(f"{hex_norm}->{tag}")
            else:
                added_setcodes.append(f"{hex_norm}={tag}")
            lua_setcode_additions.append((val, tag, zh_lbl or en_lbl or tag))
        key = f"deck_value_{tag}"
        if zh_lbl:
            # Reuse existing exact deck_value_<tag> if already populated on auto-register
            if not (auto_register and zh_db.get(key)):
                if zh_db.get(key) != zh_lbl:
                    zh_db[key] = zh_lbl
                    dict_dirty = True
            actual_zh = zh_db.get(key, zh_lbl)
            for k, v in zh_db.items():
                if k.startswith("deck_value_") and k != key and v == actual_zh:
                    warnings.append(f"Label collision (zh-cn): '{actual_zh}' is used by both {key} and {k}")
        if en_lbl:
            if not (auto_register and en_db.get(key)):
                if en_db.get(key) != en_lbl:
                    en_db[key] = en_lbl
                    dict_dirty = True
            actual_en = en_db.get(key, en_lbl)
            for k, v in en_db.items():
                if k.startswith("deck_value_") and k != key and v == actual_en:
                    warnings.append(f"Label collision (en-us): '{actual_en}' is used by both {key} and {k}")

    for entry in new_setcodes:
        hx = (entry.get("hex") or "").strip()
        tag = (entry.get("tag") or "").strip()
        zh_lbl = (entry.get("zh") or "").strip()
        en_lbl = (entry.get("en") or "").strip()
        if not hx or not tag:
            continue
        register_setcode(int(hx, 16), tag, zh_lbl, en_lbl, auto_register=False)

    datas = query_datas(base_conns, ids)
    token_ids_in_cdb = query_token_ids(base_conns)

    # Auto-register any unmapped setcodes from MDPro4/MDPro3 strings.conf (supports direct Export without Inspect)
    for cid in ids:
        if cid not in datas:
            continue
        for s in unpack_setcodes(datas[cid][3]):
            if s not in sc_by_int and s in md_setnames["en-US"]:
                en_sn = md_setnames["en-US"][s]
                zh_sn = md_setnames["zh-CN"].get(s, en_sn)
                tag = make_ascii_tag(en_sn, s)
                register_setcode(s, tag, zh_sn, en_sn, auto_register=True)

    texts = query_texts(cdbs, ids)
    era_index = load_eraocg_index(args.eraocg)
    source_links = load_era_source_links(args.eraocg, warnings)
    script_index = ScriptSourceIndex(mdpro_dirs)

    loaded_mods = {}
    dirty_mods = set()

    def get_mod(name: str):
        if name in loaded_mods:
            return loaded_mods[name]
        p = os.path.join(OCG_CARDS_DIR, f"{name}.json")
        if os.path.exists(p):
            j = json.load(open(p, encoding="utf-8"))
        else:
            j = {"Cards": {"modules": {name: {"order": max_order + 1, "data": []}}}}
        loaded_mods[name] = (p, j)
        return p, j

    mod_path, mod_json = get_mod(module_name)
    card_list = mod_json["Cards"]["modules"][module_name]["data"]
    existing_in_this_mod = {c["id"]: i for i, c in enumerate(card_list)}
    loc_json = json.load(open(OCG_LOC_PATH, encoding="utf-8"))
    zh_loc = loc_json["Dictionary"]["Entries"]["zh-cn"]
    en_loc = loc_json["Dictionary"]["Entries"]["en-us"]

    added = []
    updated = []
    updated_in_place = []
    alt_arts_merged = []
    moved = []
    skipped_other_mod = []
    script_targets = []
    art_ids = set()

    try:
        for cid in ids:
            if cid not in datas:
                warnings.append(f"ID {cid} not found in cards.cdb")
                continue
            other_mod = id_to_mod.get(cid)
            alt_arts = root_to_alts.get(cid, [])
            art_ids.add(cid)
            for a in alt_arts:
                art_ids.add(a)
            script_targets.append((cid, datas[cid][4]))

            # Even in 'skip' mode, if an existing base card in another module is missing alt-art IDs, merge them!
            if other_mod and other_mod != module_name and existing_mode == "skip":
                if alt_arts:
                    _, old_json = get_mod(other_mod)
                    for oc in old_json["Cards"]["modules"][other_mod]["data"]:
                        if oc["id"] == cid:
                            prev_alts = set(oc.get("alternateArt") or [])
                            new_alts = sorted(prev_alts | set(alt_arts))
                            if len(new_alts) > len(prev_alts):
                                oc["alternateArt"] = new_alts
                                dirty_mods.add(other_mod)
                                alt_arts_merged.append({"id": cid, "module": other_mod, "added": sorted(set(alt_arts) - prev_alts)})
                            break
                skipped_other_mod.append({"id": cid, "module": other_mod})
                continue

            prev_card = None
            if other_mod and other_mod != module_name:
                _, old_json = get_mod(other_mod)
                for oc in old_json["Cards"]["modules"][other_mod]["data"]:
                    if oc["id"] == cid:
                        prev_card = oc
                        break
            elif cid in existing_in_this_mod:
                prev_card = card_list[existing_in_this_mod[cid]]

            row = datas[cid]
            en_name, en_desc = texts["en-US"].get(cid, (f"Card {cid}", ""))
            cn_name, cn_desc = texts["zh-CN"].get(cid, (en_name, en_desc))
            jp_name = texts["ja-JP"].get(cid, ("", ""))[0]
            era_info = era_index.get(norm_jp(jp_name))
            gen_tokens = detect_generated_tokens(cid, token_ids_in_cdb, script_index)
            for gt in gen_tokens:
                art_ids.add(gt)

            scs = unpack_setcodes(row[3])
            primary_arch = next((sc_by_int[s] for s in scs if s in sc_by_int), "")
            ov = card_overrides.get(str(cid))
            card_obj = build_catalog_card(cid, row, en_name, sc_by_int, primary_arch, era_info,
                                          gen_tokens, alt_arts, prev_card, source_links, ov)
            for a in card_obj.get("alternateArt") or []:
                art_ids.add(a)

            if isinstance(ov, dict):
                ov_tags = [t.strip() for t in ov.get("tags", []) if isinstance(t, str) and t.strip()]
                ov_arch = (ov.get("archetype") or "").strip()
                if ov_tags:
                    card_obj["tags"] = ov_tags
                if ov_arch:
                    card_obj["archetype"] = ov_arch

            if other_mod and other_mod != module_name and existing_mode == "update-in-place":
                _, old_json = get_mod(other_mod)
                old_list = old_json["Cards"]["modules"][other_mod]["data"]
                for idx, oc in enumerate(old_list):
                    if oc["id"] == cid:
                        old_list[idx] = card_obj
                        break
                dirty_mods.add(other_mod)
                updated_in_place.append({"id": cid, "module": other_mod})
            else:
                if other_mod and other_mod != module_name and existing_mode == "move":
                    _, old_json = get_mod(other_mod)
                    old_list = old_json["Cards"]["modules"][other_mod]["data"]
                    old_json["Cards"]["modules"][other_mod]["data"] = [oc for oc in old_list if oc["id"] != cid]
                    dirty_mods.add(other_mod)
                    moved.append({"id": cid, "from": other_mod, "to": module_name})

                if cid in existing_in_this_mod:
                    card_list[existing_in_this_mod[cid]] = card_obj
                    updated.append(cid)
                else:
                    card_list.append(card_obj)
                    existing_in_this_mod[cid] = len(card_list) - 1
                    added.append(cid)
                dirty_mods.add(module_name)

            zh_loc[f"duel_card_{cid}"] = cn_name
            zh_loc[f"duel_card_desc_{cid}"] = cn_desc
            en_loc[f"duel_card_{cid}"] = en_name
            en_loc[f"duel_card_desc_{cid}"] = en_desc

        extracted_scripts, missing_scripts = extract_needed_scripts(script_targets, script_index, bool(args.dry_run))
        for mcid in missing_scripts:
            warnings.append(f"Lua script c{mcid}.lua not found in OcgScripts or MDPro4/MDPro3 archives")
    finally:
        script_index.close()

    for mname in dirty_mods:
        _, mj = loaded_mods[mname]
        for c in mj["Cards"]["modules"][mname]["data"]:
            arch = c.get("archetype")
            if arch and f"deck_value_{arch}" not in zh_db:
                warnings.append(f"Missing deck_value_{arch} in dictionary_DuelBuilder.json")

    new_official_count = None
    if not args.dry_run:
        for mname in sorted(dirty_mods):
            mp, mj = loaded_mods[mname]
            with open(mp, "w", encoding="utf-8") as f:
                json.dump(mj, f, ensure_ascii=False, indent=2)
                f.write("\n")
        if added or updated or updated_in_place or moved:
            with open(OCG_LOC_PATH, "w", encoding="utf-8") as f:
                json.dump(loc_json, f, ensure_ascii=False, indent=2)
                f.write("\n")
        if added_setcodes or updated_setcodes:
            arch_json = json.load(open(ERA_ARCHETYPES_PATH, encoding="utf-8"))
            arch_json["setcodes"] = sc_raw_map
            with open(ERA_ARCHETYPES_PATH, "w", encoding="utf-8") as f:
                json.dump(arch_json, f, ensure_ascii=False, indent=2)
                f.write("\n")
            if os.path.exists(ERA_LUA_PATH) and lua_setcode_additions:
                lua_txt = open(ERA_LUA_PATH, encoding="utf-8").read()
                lines_to_add = []
                for val, tag, lbl in lua_setcode_additions:
                    hx_l = f"0x{val:x}"
                    if re.search(rf"={re.escape(hx_l)}\b", lua_txt, re.I):
                        continue
                    const_name = "SET_" + re.sub(r"[^A-Za-z0-9]+", "_", tag).strip("_").upper()
                    if const_name not in lua_txt:
                        lines_to_add.append(f"{const_name}={hx_l} --{lbl} (official OCG setcode)")
                if lines_to_add:
                    anchor = re.search(r"(SET_SEX_PATRON_DUELIST=[^\n]+)", lua_txt)
                    if anchor:
                        lua_txt = lua_txt[: anchor.end()] + "\n" + "\n".join(lines_to_add) + lua_txt[anchor.end() :]
                        with open(ERA_LUA_PATH, "w", encoding="utf-8") as f:
                            f.write(lua_txt)
        if dict_dirty:
            with open(DUEL_BUILDER_DICT_PATH, "w", encoding="utf-8") as f:
                json.dump(dict_db, f, ensure_ascii=False, indent=2)
                f.write("\n")

        if args.update_counts and (added or moved) and os.path.exists(DUEL_NAME_CHECKS_PATH):
            all_ocg, _, _ = load_existing_ocg_cards()
            new_official_count = len(all_ocg)
            cs = open(DUEL_NAME_CHECKS_PATH, encoding="utf-8").read()
            cs2 = re.sub(
                r"Assert\.AreEqual\(\d+,\s*officialCount\);",
                f"Assert.AreEqual({new_official_count}, officialCount);",
                cs,
            )
            if cs2 != cs:
                with open(DUEL_NAME_CHECKS_PATH, "w", encoding="utf-8") as f:
                    f.write(cs2)

    print(
        json.dumps(
            {
                "dryRun": bool(args.dry_run),
                "module": module_name,
                "modulePath": mod_path,
                "added": added,
                "updated": updated,
                "updatedInPlace": updated_in_place,
                "altArtsMerged": alt_arts_merged,
                "collapsedAltArts": collapsed_alts,
                "moved": moved,
                "skippedOtherModule": skipped_other_mod,
                "addedSetcodes": added_setcodes,
                "updatedSetcodes": updated_setcodes,
                "extractedScripts": extracted_scripts,
                "missingScripts": missing_scripts,
                "exportedArtIds": sorted(art_ids),
                "newOfficialCount": new_official_count,
                "warnings": warnings,
            },
            ensure_ascii=False,
        )
    )


def collect_needed_script_ids(keep_test_scripts: bool = True):
    """
    Collects all c<id>.lua IDs needed by MistERA:
      - Catalog cards (Mods/OcgScripts/Cards and Mods/OcgScriptsEra/Cards): id, ocgId, generatedCards, alternateArt
      - Deck presets (Mods/OcgScripts/Presets and Mods/OcgScriptsEra/Presets)
      - Optional: EditMode tests in Assets/Editor/*(ocg|era|duel|card)*.cs referencing existing scripts
      - Transitive c<id>.lua references from kept OCG scripts and Mods/OcgScriptsEra/OcgScriptsEra/*.lua
    Returns (needed_ids, counts_dict).
    """
    catalog_ids = set()
    for root_dir in (OCG_CARDS_DIR, ERA_CARDS_DIR):
        if not os.path.isdir(root_dir):
            continue
        for dp, dns, fns in os.walk(root_dir):
            if os.path.basename(dp).lower() == "localization":
                dns[:] = []
                continue
            for fn in fns:
                if not fn.endswith(".json"):
                    continue
                try:
                    d = json.load(open(os.path.join(dp, fn), encoding="utf-8"))
                except Exception:
                    continue
                for info in d.get("Cards", {}).get("modules", {}).values():
                    for c in info.get("data", []):
                        for k in ("id", "ocgId"):
                            v = c.get(k)
                            if isinstance(v, int) and v > 0:
                                catalog_ids.add(v)
                        for list_key in ("generatedCards", "alternateArt"):
                            for v in c.get(list_key) or []:
                                if isinstance(v, int) and v > 0:
                                    catalog_ids.add(v)

    preset_ids = set()
    for root_dir in (OCG_PRESETS_DIR, ERA_PRESETS_DIR):
        if not os.path.isdir(root_dir):
            continue
        for dp, _, fns in os.walk(root_dir):
            for fn in fns:
                if not fn.endswith(".json"):
                    continue
                try:
                    d = json.load(open(os.path.join(dp, fn), encoding="utf-8"))
                except Exception:
                    continue
                for key in ("main", "extra", "side"):
                    for e in d.get(key) or []:
                        if isinstance(e, dict) and isinstance(e.get("id"), int) and e["id"] > 0:
                            preset_ids.add(e["id"])
                        elif isinstance(e, int) and e > 0:
                            preset_ids.add(e)

    test_ids = set()
    if keep_test_scripts and os.path.isdir(EDITOR_DIR):
        existing_lua_ids = set()
        if os.path.isdir(OCG_SCRIPTS_DIR):
            for entry in os.scandir(OCG_SCRIPTS_DIR):
                m = re.fullmatch(r"c(\d+)\.lua", entry.name, re.IGNORECASE)
                if m:
                    existing_lua_ids.add(int(m.group(1)))
        for p in glob.glob(os.path.join(EDITOR_DIR, "*.cs")):
            try:
                txt = open(p, encoding="utf-8", errors="replace").read()
            except Exception:
                continue
            for m in re.finditer(r"(?<!\d)(\d{4,9})(?!\d)", txt):
                v = int(m.group(1))
                if v in existing_lua_ids and v not in catalog_ids:
                    test_ids.add(v)

    needed = set(catalog_ids) | set(preset_ids) | set(test_ids)
    ref_ids = set()

    # Seed from ERA lua scripts
    if os.path.isdir(ERA_SCRIPTS_DIR):
        for p in glob.glob(os.path.join(ERA_SCRIPTS_DIR, "*.lua")):
            try:
                txt = open(p, encoding="utf-8", errors="replace").read()
            except Exception:
                continue
            for m in re.finditer(r"c(\d+)\.lua", txt):
                v = int(m.group(1))
                if v not in needed:
                    ref_ids.add(v)
                    needed.add(v)

    # Transitively scan kept OCG scripts for c<id>.lua references
    queue = list(needed)
    visited = set(needed)
    while queue:
        cid = queue.pop(0)
        p = os.path.join(OCG_SCRIPTS_DIR, f"c{cid}.lua")
        if not os.path.exists(p):
            continue
        try:
            txt = open(p, encoding="utf-8", errors="replace").read()
        except Exception:
            continue
        for m in re.finditer(r"c(\d+)\.lua", txt):
            v = int(m.group(1))
            if v not in visited:
                visited.add(v)
                ref_ids.add(v)
                needed.add(v)
                queue.append(v)

    return needed, {
        "catalogIds": len(catalog_ids),
        "presetOnlyIds": len(preset_ids - catalog_ids),
        "testOnlyIds": len(test_ids),
        "referencedOnlyIds": len(ref_ids),
    }


def cmd_prune_scripts(args):
    if not os.path.isdir(OCG_SCRIPTS_DIR):
        print(json.dumps({"dryRun": bool(args.dry_run), "totalScripts": 0, "keptScripts": 0, "removedCount": 0}))
        return

    needed_ids, counts = collect_needed_script_ids(keep_test_scripts=args.keep_test_scripts)
    total_card_scripts = 0
    kept_card_scripts = 0
    kept_core = 0
    to_remove = []

    for entry in os.scandir(OCG_SCRIPTS_DIR):
        if not entry.is_file():
            continue
        if entry.name in CORE_LUA_KEEP_FILES:
            kept_core += 1
            continue
        m = re.fullmatch(r"c(\d+)\.lua", entry.name, re.IGNORECASE)
        if not m:
            kept_core += 1
            continue
        total_card_scripts += 1
        cid = int(m.group(1))
        if cid in needed_ids:
            kept_card_scripts += 1
        else:
            to_remove.append(entry.path)

    if not args.dry_run:
        for p in to_remove:
            os.remove(p)

    print(
        json.dumps(
            {
                "dryRun": bool(args.dry_run),
                "totalScripts": total_card_scripts,
                "keptCoreFiles": kept_core,
                "keptScripts": kept_card_scripts,
                "removedCount": len(to_remove),
                "breakdown": counts,
            },
            ensure_ascii=False,
        )
    )


def cmd_check_collisions(args):
    if not os.path.exists(DUEL_BUILDER_DICT_PATH):
        print(json.dumps({"zhCollisions": [], "enCollisions": [], "spacedKeys": []}, ensure_ascii=False))
        return

    dict_db = json.load(open(DUEL_BUILDER_DICT_PATH, encoding="utf-8"))
    entries = dict_db.get("Dictionary", {}).get("Entries", {})
    zh_db = entries.get("zh-cn", {})
    en_db = entries.get("en-us", {})

    def find_dups(lang_map):
        by_val = {}
        for k, v in lang_map.items():
            if not k.startswith("deck_value_") or not v:
                continue
            by_val.setdefault(v, []).append(k)
        return [
            {"label": lbl, "keys": sorted(keys)}
            for lbl, keys in sorted(by_val.items())
            if len(keys) > 1
        ]

    all_deck_keys = sorted(
        {k for k in zh_db if k.startswith("deck_value_")} | {k for k in en_db if k.startswith("deck_value_")}
    )
    spaced_keys = [
        {"key": k, "zh": zh_db.get(k, ""), "en": en_db.get(k, "")}
        for k in all_deck_keys
        if " " in k[len("deck_value_"):]
    ]

    print(
        json.dumps(
            {
                "zhCollisions": find_dups(zh_db),
                "enCollisions": find_dups(en_db),
                "spacedKeys": spaced_keys,
            },
            ensure_ascii=False,
        )
    )


def main():
    ap = argparse.ArgumentParser(description="MistERA OCG Card Importer")
    sub = ap.add_subparsers(dest="cmd", required=True)

    p_search = sub.add_parser("search")
    p_search.add_argument("--query", required=True)
    p_search.add_argument("--limit", type=int, default=100)
    p_search.add_argument("--mdpro4", default=DEFAULT_MDPRO4_DIR)
    p_search.add_argument("--mdpro3", default=DEFAULT_MDPRO3_DIR)
    p_search.set_defaults(func=cmd_search)

    p_ins = sub.add_parser("inspect")
    p_ins.add_argument("--ids", required=True)
    p_ins.add_argument("--mdpro4", default=DEFAULT_MDPRO4_DIR)
    p_ins.add_argument("--mdpro3", default=DEFAULT_MDPRO3_DIR)
    p_ins.add_argument("--eraocg", default=DEFAULT_ERAOCG_DIR)
    p_ins.set_defaults(func=cmd_inspect)

    p_exp = sub.add_parser("export")
    p_exp.add_argument("--module", required=True)
    p_exp.add_argument("--ids", required=True)
    p_exp.add_argument("--setcodes-json", default="")
    p_exp.add_argument("--card-overrides-json", default="")
    p_exp.add_argument("--existing-mode", choices=["skip", "update-in-place", "move"], default="skip")
    p_exp.add_argument("--mdpro4", default=DEFAULT_MDPRO4_DIR)
    p_exp.add_argument("--mdpro3", default=DEFAULT_MDPRO3_DIR)
    p_exp.add_argument("--eraocg", default=DEFAULT_ERAOCG_DIR)
    p_exp.add_argument("--update-counts", action="store_true")
    p_exp.add_argument("--dry-run", action="store_true")
    p_exp.set_defaults(func=cmd_export)

    p_prune = sub.add_parser("prune-scripts")
    p_prune.add_argument("--keep-test-scripts", dest="keep_test_scripts", action="store_true", default=True)
    p_prune.add_argument("--no-keep-test-scripts", dest="keep_test_scripts", action="store_false")
    p_prune.add_argument("--dry-run", action="store_true")
    p_prune.set_defaults(func=cmd_prune_scripts)

    p_col = sub.add_parser("check-collisions")
    p_col.set_defaults(func=cmd_check_collisions)

    args = ap.parse_args()
    try:
        args.func(args)
    except Exception as ex:
        sys.stderr.write(f"ERROR: {ex}\n")
        sys.exit(1)


if __name__ == "__main__":
    main()
