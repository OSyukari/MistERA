#!/usr/bin/env python3
"""
Clone kojo entry structure from Data/Personality/personality_default/commands/
into Data/Personality/personality_base/commands/ with localized (unimplemented)
Dictionary stubs (pb_<entry>_<n>), while preserving any already-written real
Chinese lines in personality_base and cleaning up migrated legacy entries.

Usage:
  python Tools/clone_kojo_structure.py --group group1 --dry-run
  python Tools/clone_kojo_structure.py --group group1
  python Tools/clone_kojo_structure.py --files com_interaction_talk.json
"""

import argparse
import copy
import glob
import json
import os
import re
import sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), ".."))
DEFAULT_DIR = os.path.join(ROOT, "Data", "Personality", "personality_default")
DEFAULT_CMD_DIR = os.path.join(DEFAULT_DIR, "commands")
BASE_DIR = os.path.join(ROOT, "Data", "Personality", "personality_base")
BASE_CMD_DIR = os.path.join(BASE_DIR, "commands")

PLACEHOLDER = "(unimplemented)"

FEMALE_PORTRAIT_TAGS = {"spread_pussy", "boobjob", "breasts"}


def get_group4_files():
    sex_files = sorted(
        "commands/" + os.path.basename(p)
        for p in glob.glob(os.path.join(DEFAULT_CMD_DIR, "com_sex_*.json"))
        if not os.path.basename(p).endswith("_loc.json")
    )
    sex_files.append("commands/com_interaction_endOngoingSex.json")
    return sex_files

GROUPS = {
    "group1": [
        "commands/com_interaction_talk.json",
        "commands/com_furniture_playVideoGames.json",
        "commands/com_furniture_takingBreak.json",
        "commands/com_furniture_watchVideo.json",
        "commands/com_job_cleaning.json",
        "commands/com_job_farm_cultivate_crop.json",
        "commands/com_job_farm_maintain.json",
        "commands/com_job_production_cooking.json",
    ],
    "group2": [
        "OnCharaWakeUp.json",
        "commands/com_furniture_sleep.json",
        "commands/com_interaction_carry.json",
        "commands/com_interaction_initiateSex.json",
        "commands/com_interaction_partyDisband.json",
        "commands/com_interaction_partyInvite.json",
        "commands/com_interaction_talk_topic.json",
        "commands/com_touch_abdomen.json",
        "commands/com_touch_back.json",
        "commands/com_touch_butt.json",
        "commands/com_touch_cheek.json",
        "commands/com_touch_ears.json",
        "commands/com_touch_fingers.json",
        "commands/com_touch_foot_toes.json",
        "commands/com_touch_hair.json",
        "commands/com_touch_head.json",
        "commands/com_touch_hug.json",
        "commands/com_touch_shoulders.json",
        "commands/com_touch_thigh.json",
    ],
    "group3": [
        "commands/checkup_examination.json",
        "commands/com_condom_byTarget_hand.json",
        "commands/com_condom_byTarget_mouth.json",
        "commands/com_condom_onTarget_hand.json",
        "commands/com_condom_onTarget_mouth.json",
        "commands/com_condom_remove_byTarget.json",
        "commands/com_condom_remove_onTarget.json",
        "commands/com_condom_remove_self.json",
        "commands/com_condom_self.json",
        "commands/com_furniture_changeOutfit.json",
        "commands/com_furniture_combat_sim.json",
        "commands/com_furniture_cryosleep_ADD.json",
        "commands/com_furniture_cryosleep_REMOVE.json",
        "commands/com_furniture_divider_enter.json",
        "commands/com_furniture_divider_leave.json",
        "commands/com_furniture_getmeal.json",
        "commands/com_furniture_ingestAnus_onTarget.json",
        "commands/com_furniture_ingestAnus_self.json",
        "commands/com_furniture_ingestStomach_onTarget.json",
        "commands/com_furniture_ingestStomach_self.json",
        "commands/com_furniture_ingestVagina_onTarget.json",
        "commands/com_furniture_ingestVagina_self.json",
        "commands/com_furniture_mealPrep.json",
        "commands/com_furniture_medical_checkup.json",
        "commands/com_furniture_music_practice.json",
        "commands/com_furniture_prison_ADD.json",
        "commands/com_furniture_prison_REMOVE.json",
        "commands/com_furniture_putDown.json",
        "commands/com_furniture_readBooks.json",
        "commands/com_furniture_rest_required.json",
        "commands/com_furniture_restroom.json",
        "commands/com_furniture_restroom_fix.json",
        "commands/com_furniture_training_melee.json",
        "commands/com_furniture_training_shooting.json",
        "commands/com_furniture_wait.json",
        "commands/com_instrument_practice_outdoor.json",
        "commands/com_job_farm_cultivate_meat.json",
        "commands/com_job_farm_remove.json",
        "commands/com_player_putDown.json",
        "commands/com_player_putDownHere.json",
        "commands/com_recording_begin.json",
        "commands/com_recording_edit.json",
        "commands/com_recording_end.json",
        "commands/com_recording_replay.json",
        "commands/com_useItem_condom.json",
        "commands/com_useItem_consumable_alcohol_beer.json",
        "commands/com_useItem_consumable_alcohol_wine.json",
        "commands/com_useItem_consumable_drug_rapedrug.json",
        "commands/com_useItem_consumable_drug_sleepingpill.json",
        "commands/com_useItem_consumable_lube.json",
        "commands/com_useItem_consumable_medicine_analgesic.json",
        "commands/com_useItem_consumable_medicine_contraceptive_daily.json",
        "commands/com_useItem_consumable_medicine_contraceptive_emergency.json",
        "commands/com_useItem_consumable_medicine_fertility.json",
        "commands/com_useItem_consumable_medicine_ovulation_trigger.json",
        "commands/recreation_activity_wait.json",
    ],
}


def load_json(path):
    with open(path, "r", encoding="utf-8-sig") as f:
        return json.load(f)


def save_json(path, data):
    os.makedirs(os.path.dirname(path), exist_ok=True)
    with open(path, "w", encoding="utf-8", newline="\n") as f:
        json.dump(data, f, ensure_ascii=False, indent=4)
        f.write("\n")


def is_real_text(val):
    if not isinstance(val, str):
        return False
    s = val.strip()
    return bool(s) and s != PLACEHOLDER


def collect_variant_map(variants, prefix="variants"):
    """Map variant path -> variant dict."""
    out = {}
    for i, v in enumerate(variants or []):
        vp = f"{prefix}[{i}]"
        out[vp] = v
        if v.get("variants"):
            out.update(collect_variant_map(v["variants"], vp + ".variants"))
    return out


def collect_response_keys(entry):
    keys = []
    for v in collect_variant_map(entry.get("variants")).values():
        for r in v.get("responses") or []:
            if isinstance(r, str):
                keys.append(r)
    return keys


def index_base_personality(exclude_paths):
    """Scan existing personality_base JSON files for entries and dictionary values."""
    entries = {}  # entry_id -> (file_path, entry_dict)
    zh_dict = {}  # key -> (file_path, text)
    en_dict = {}  # key -> (file_path, text)
    all_keys = set()

    for path in sorted(glob.glob(os.path.join(BASE_DIR, "**", "*.json"), recursive=True)):
        norm = os.path.normcase(os.path.abspath(path))
        if norm in exclude_paths:
            continue
        d = load_json(path)
        if not isinstance(d, dict):
            continue
        dict_entries = (d.get("Dictionary") or {}).get("Entries") or {}
        for k, v in (dict_entries.get("zh-cn") or {}).items():
            zh_dict[k] = (path, v)
            all_keys.add(k)
        for k, v in (dict_entries.get("en-us") or {}).items():
            en_dict[k] = (path, v)
            all_keys.add(k)

        cp = d.get("Character_Personalities") or {}
        for item in cp.get("looselist") or []:
            e = item.get("Entry")
            if isinstance(e, dict) and "ID" in e:
                entries[e["ID"]] = (path, e)
        for item in cp.get("list") or []:
            for e in item.get("entries_list") or []:
                if isinstance(e, dict) and "ID" in e:
                    entries[e["ID"]] = (path, e)

    return entries, zh_dict, en_dict, all_keys


def next_key_index(entry_id, used_keys):
    prefix = f"pb_{entry_id}_"
    max_n = 0
    for k in used_keys:
        if k.startswith(prefix):
            tail = k[len(prefix):]
            if tail.isdigit():
                max_n = max(max_n, int(tail))
    return max_n + 1


def resolve_rel_path(arg):
    p = arg if arg.endswith(".json") else arg + ".json"
    p = p.replace("\\", "/")
    if "/" in p:
        return p
    if os.path.isfile(os.path.join(DEFAULT_DIR, p)):
        return p
    return "commands/" + p


def apply_male_adaptations(entry, stats):
    """Adapt female-oriented kojo structure for male NPC (personality_base)."""
    # 1. Remove firstexpV from templateExtras
    if isinstance(entry.get("templateExtras"), list) and "firstexpV" in entry["templateExtras"]:
        entry["templateExtras"] = [x for x in entry["templateExtras"] if x != "firstexpV"]
        if not entry["templateExtras"]:
            del entry["templateExtras"]

    def adapt_variants(variants):
        kept = []
        for v in variants or []:
            req = v.get("requirement") or {}
            st = req.get("selfTags") or []
            # 2. Prune firstexp_V branches
            if "firstexp_V" in st:
                stats["pruned_firstexp_v"] += 1
                continue

            # 3. Strip female-anatomy extraSelfPortraitTags
            pts = v.get("extraSelfPortraitTags")
            if isinstance(pts, list):
                new_pts = [t for t in pts if t not in FEMALE_PORTRAIT_TAGS]
                removed = len(pts) - len(new_pts)
                if removed:
                    stats["stripped_portrait_tags"] += removed
                    if new_pts:
                        v["extraSelfPortraitTags"] = new_pts
                    else:
                        del v["extraSelfPortraitTags"]

            # 4. Adapt requireInflatedBodyTags: ["vagina"] -> ["anus"]
            sr = req.get("selfReq")
            if isinstance(sr, dict) and isinstance(sr.get("requireInflatedBodyTags"), list):
                if "vagina" in sr["requireInflatedBodyTags"]:
                    sr["requireInflatedBodyTags"] = [
                        "anus" if t == "vagina" else t for t in sr["requireInflatedBodyTags"]
                    ]
                    stats["adapted_inflated_tags"] += 1

            if "variants" in v and isinstance(v["variants"], list):
                v["variants"] = adapt_variants(v["variants"])
                if not v["variants"]:
                    del v["variants"]

            kept.append(v)
        return kept

    if isinstance(entry.get("variants"), list):
        entry["variants"] = adapt_variants(entry["variants"])


def clone_file(rel_path, base_entries, base_zh, base_en, used_keys, dry_run=False, male_adapt=False):
    src_path = os.path.join(DEFAULT_DIR, *rel_path.split("/"))
    dst_path = os.path.join(BASE_DIR, *rel_path.split("/"))
    if not os.path.isfile(src_path):
        raise FileNotFoundError(f"Source file not found: {src_path}")

    src_data = load_json(src_path)
    src_looselist = (src_data.get("Character_Personalities") or {}).get("looselist") or []

    new_looselist = []
    new_zh = {}
    new_en = {}

    migrated_entry_ids = {}  # legacy_file -> set(entry_ids)
    removed_dict_keys = {}   # legacy_file -> set(keys)

    stats = {
        "entries": 0,
        "stub_branches": 0,
        "preserved_branches": 0,
        "preserved_lines": 0,
        "empty_branches": 0,
        "pruned_firstexp_v": 0,
        "stripped_portrait_tags": 0,
        "adapted_inflated_tags": 0,
    }

    seen_eids = set()
    for item in src_looselist:
        if "Entry" not in item:
            continue
        entry = copy.deepcopy(item["Entry"])
        eid = entry["ID"]
        if eid in seen_eids:
            continue
        seen_eids.add(eid)
        stats["entries"] += 1
        if male_adapt:
            apply_male_adaptations(entry, stats)

        # Check if personality_base already has this entry in a legacy file
        old_file = None
        old_vmap = {}
        if eid in base_entries:
            old_file, old_entry = base_entries[eid]
            old_vmap = collect_variant_map(old_entry.get("variants"))
            migrated_entry_ids.setdefault(old_file, set()).add(eid)
            for ok in collect_response_keys(old_entry):
                if ok in base_zh:
                    removed_dict_keys.setdefault(base_zh[ok][0], set()).add(ok)
                if ok in base_en:
                    removed_dict_keys.setdefault(base_en[ok][0], set()).add(ok)

        # First pass: determine which existing real keys to preserve so new key numbering avoids them
        preserved_by_path = {}
        new_vmap = collect_variant_map(entry.get("variants"))
        for vp, v in new_vmap.items():
            if not v.get("responses"):
                continue
            old_v = old_vmap.get(vp)
            if old_v and old_v.get("responses"):
                real_keys = []
                for rk in old_v["responses"]:
                    if rk in base_zh and is_real_text(base_zh[rk][1]):
                        real_keys.append(rk)
                if real_keys:
                    preserved_by_path[vp] = real_keys
                    used_keys.update(real_keys)

        counter = next_key_index(eid, used_keys)

        # Second pass: rewrite responses in tree order
        def rewrite_variants(variants, prefix="variants"):
            nonlocal counter
            for i, v in enumerate(variants or []):
                vp = f"{prefix}[{i}]"
                if "responses" in v and isinstance(v["responses"], list) and len(v["responses"]) > 0:
                    if vp in preserved_by_path:
                        rks = preserved_by_path[vp]
                        v["responses"] = list(rks)
                        for rk in rks:
                            new_zh[rk] = base_zh[rk][1]
                            if rk in base_en and is_real_text(base_en[rk][1]):
                                new_en[rk] = base_en[rk][1]
                        stats["preserved_branches"] += 1
                        stats["preserved_lines"] += len(rks)
                    else:
                        key = f"pb_{eid}_{counter}"
                        while key in used_keys:
                            counter += 1
                            key = f"pb_{eid}_{counter}"
                        counter += 1
                        used_keys.add(key)
                        v["responses"] = [key]
                        new_zh[key] = PLACEHOLDER
                        stats["stub_branches"] += 1
                else:
                    stats["empty_branches"] += 1

                if v.get("variants"):
                    rewrite_variants(v["variants"], vp + ".variants")

        rewrite_variants(entry.get("variants"))

        new_looselist.append({
            "ID": "personality_base",
            "Entry": entry,
        })

    out_data = {
        "Character_Personalities": {
            "looselist": new_looselist,
        },
        "Dictionary": {
            "Entries": {
                "zh-cn": new_zh,
                "en-us": new_en,
            }
        },
    }

    if not dry_run:
        save_json(dst_path, out_data)

    return dst_path, stats, migrated_entry_ids, removed_dict_keys


def cleanup_legacy_files(migrated_by_file, removed_keys_by_file, dry_run=False):
    touched = sorted(set(migrated_by_file.keys()) | set(removed_keys_by_file.keys()))
    actions = []
    for path in touched:
        d = load_json(path)
        rm_eids = migrated_by_file.get(path, set())
        rm_keys = removed_keys_by_file.get(path, set())

        cp = d.get("Character_Personalities") or {}
        if "looselist" in cp and isinstance(cp["looselist"], list):
            before = len(cp["looselist"])
            cp["looselist"] = [
                item for item in cp["looselist"]
                if not (isinstance(item, dict) and isinstance(item.get("Entry"), dict) and item["Entry"].get("ID") in rm_eids)
            ]
            removed_e = before - len(cp["looselist"])
        else:
            removed_e = 0

        dict_entries = (d.get("Dictionary") or {}).get("Entries") or {}
        removed_k = 0
        for lang in ("zh-cn", "en-us"):
            if lang in dict_entries and isinstance(dict_entries[lang], dict):
                for k in list(rm_keys):
                    if k in dict_entries[lang]:
                        del dict_entries[lang][k]
                        removed_k += 1

        remaining_entries = len(cp.get("looselist") or []) + sum(
            len(x.get("entries_list") or []) for x in (cp.get("list") or [])
        )
        remaining_keys = sum(
            len(v) for v in dict_entries.values() if isinstance(v, dict)
        )

        if remaining_entries == 0 and remaining_keys == 0:
            actions.append((path, f"DELETE empty legacy file (removed {removed_e} entries, {removed_k} keys)"))
            if not dry_run:
                os.remove(path)
        else:
            actions.append((path, f"UPDATE legacy file (removed {removed_e} entries, {removed_k} keys; {remaining_entries} entries, {remaining_keys} keys remain)"))
            if not dry_run:
                save_json(path, d)
    return actions


def main():
    parser = argparse.ArgumentParser(description="Clone personality_default command structure into personality_base with (unimplemented) stubs.")
    parser.add_argument("--group", choices=sorted(list(GROUPS.keys()) + ["group4"]), help="Named command group preset.")
    parser.add_argument("--files", nargs="+", help="Specific command filenames under personality_default/commands/.")
    parser.add_argument("--male-adapt", action="store_true", help="Apply male-NPC structural adaptations (auto-enabled for group4).")
    parser.add_argument("--dry-run", action="store_true", help="Preview without modifying files.")
    args = parser.parse_args()

    files = []
    male_adapt = args.male_adapt
    if args.group == "group4":
        files.extend(get_group4_files())
        male_adapt = True
    elif args.group:
        files.extend(GROUPS[args.group])
    if args.files:
        for f in args.files:
            files.append(resolve_rel_path(f))
    if not files:
        parser.error("Provide --group or --files.")

    # Deduplicate while preserving order
    seen = set()
    files = [f for f in files if not (f in seen or seen.add(f))]

    exclude_paths = {os.path.normcase(os.path.abspath(os.path.join(BASE_DIR, *f.split("/")))) for f in files}
    base_entries, base_zh, base_en, used_keys = index_base_personality(exclude_paths)

    all_migrated = {}
    all_removed_keys = {}
    totals = {
        "entries": 0, "stub_branches": 0, "preserved_branches": 0,
        "preserved_lines": 0, "empty_branches": 0,
        "pruned_firstexp_v": 0, "stripped_portrait_tags": 0, "adapted_inflated_tags": 0,
    }

    for fn in files:
        dst_path, stats, mig, rmk = clone_file(
            fn, base_entries, base_zh, base_en, used_keys, dry_run=args.dry_run, male_adapt=male_adapt
        )
        for k in totals:
            totals[k] += stats[k]
        for lf, s in mig.items():
            all_migrated.setdefault(lf, set()).update(s)
        for lf, s in rmk.items():
            all_removed_keys.setdefault(lf, set()).update(s)
        tag = "[DRY-RUN] " if args.dry_run else ""
        print(
            f"{tag}{os.path.relpath(dst_path, ROOT)}: "
            f"{stats['entries']} entries, {stats['stub_branches']} stub branches, "
            f"{stats['preserved_branches']} preserved ({stats['preserved_lines']} lines)"
        )

    actions = cleanup_legacy_files(all_migrated, all_removed_keys, dry_run=args.dry_run)
    for path, msg in actions:
        tag = "[DRY-RUN] " if args.dry_run else ""
        print(f"{tag}{os.path.relpath(path, ROOT)}: {msg}")

    print(
        f"\nTOTAL: {len(files)} files, {totals['entries']} entries, "
        f"{totals['stub_branches']} stub branches -> '(unimplemented)', "
        f"{totals['preserved_branches']} preserved branches ({totals['preserved_lines']} real lines)."
    )
    if male_adapt:
        print(
            f"MALE ADAPT: pruned {totals['pruned_firstexp_v']} firstexp_V branches, "
            f"stripped {totals['stripped_portrait_tags']} female portrait tags, "
            f"adapted {totals['adapted_inflated_tags']} requireInflatedBodyTags (vagina -> anus)."
        )


if __name__ == "__main__":
    main()
