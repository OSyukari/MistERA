"""Standalone worker. UTF-8 JSON on stdin/stdout; shared actor logic ships beside it."""
import base64
import hashlib
import json
import os
from pathlib import Path
import random
import re
import shutil
import sys
import tempfile
import time
from urllib.error import HTTPError
from urllib.parse import urlencode, urlsplit
from urllib.request import Request, urlopen
import uuid

APP = Path(__file__).resolve().parent
sys.path[:0] = [str(APP), str(APP.parent / "Tools" / "comfy")]
from mistera_action_selector.actor_package import register_character, set_template, template_text
from mistera_action_selector.characters import load_characters
from mistera_action_selector.inline import resolve_prompt
from mistera_action_selector.newemotions import append_emotion, load_emotions, overlay_emotion, valid_emotions
import prompt_settings as settings
import scene_rules
from mistera_action_selector.roles import actor_identity
from mistera_action_selector.scene_builder import MistEraSceneBuilder
from sdstudio import UNCLASSIFIED, classifier_routes, import_presets
import png_prompts
import workflow_modes

# the classifier's own files, so both tools treat the same folders as work folders
GENERATOR_FILE = "_image_generator.json"
WORK_MARKER = "_image_work_folder"
TAG_FILE = "_image_tags.jsonl"
OUTPUTS_FILE = "_image_generator_images.json"
IMAGE_SUFFIXES = (".png", ".jpg", ".jpeg", ".webp")
CLOTHING_MODES = ("default", "none", "custom")
SAMPLES = 24
PLACEHOLDER = re.compile(r"\$([A-Za-z_]+)\$")


def read(path):
    return json.loads(Path(path).read_text(encoding="utf-8-sig"))


def check(condition, message):
    if not condition:
        raise ValueError(message)


def component(value):
    check(isinstance(value, str) and value.strip() == value and value and
          not re.search(r'[<>:"/\\|?*\x00-\x1f]', value) and not value.endswith(".") and
          not os.path.isreserved(value), f"Invalid name: {value!r}")
    return value


def split_tags(text):
    """Comma separated tags; commas inside {..} (..) [..] belong to the tag."""
    tags, depth, start = [], 0, 0
    for index, char in enumerate(text):
        if char in "{([":
            depth += 1
        elif char in "})]":
            depth = max(0, depth - 1)
        elif char == "," and depth == 0:
            tags.append(text[start:index].strip())
            start = index + 1
    tags.append(text[start:].strip())
    return [tag for tag in tags if tag]


def unique(tags):
    return list(dict.fromkeys(tags))


def paths(cfg):
    pack = Path(cfg["root"]).resolve() / "Assetpacks"
    return pack / "characterDBs.json", pack / "Image_Generation_Config.json"


def sources(cfg):
    """The character database and the rules, as strings; the root must be the game's Mods folder that holds them."""
    db, rules = paths(cfg)
    missing = next((path for path in (db, rules) if not path.is_file()), None)
    if missing is not None:
        raise ValueError(f"{cfg['root']} is not the Mods folder: {missing} is missing. Set the root to the game's Mods folder.")
    return str(db), str(rules)


def folded(tags):
    return {tag.strip().casefold() for tag in tags}


# ---------------------------------------------------------------- character database

def guard_text(rule):
    """When an optional prompt rule applies, from its actor tag guards ("!tag" reads as "not tag")."""
    def name(tag):
        return "not " + tag[1:] if tag.startswith("!") else tag
    parts = []
    if rule.get("requireActorTags"):
        parts.append("needs " + ", ".join(map(name, rule["requireActorTags"])))
    if rule.get("requireAnyActorTags"):
        parts.append("needs one of " + " / ".join(map(name, rule["requireAnyActorTags"])))
    if rule.get("excludeActorTags"):
        parts.append("not " + ", ".join(rule["excludeActorTags"]))
    return "; ".join(parts)


def clothing_tags(actor):
    naked = folded(split_tags(actor["main_naked_prompt"]))
    return [tag for tag in split_tags(actor["main_clothed_prompt"]) if tag.casefold() not in naked]


def tag_categories(actor):
    """The character's prompt tags by category: the main prompts (body, clothing, naked only), then each optional prompt
    rule by its id (or its body group). A tag is listed once, in the first category that has it."""
    naked = split_tags(actor["main_naked_prompt"])
    clothed = split_tags(actor["main_clothed_prompt"])
    naked_keys, clothed_keys = folded(naked), folded(clothed)
    categories = [
        {"id": "body", "label": "Body", "state": "both", "tags": [t for t in clothed if t.casefold() in naked_keys]},
        {"id": "clothing", "label": "Clothing", "state": "clothed", "clothing": True, "tags": clothing_tags(actor)},
        {"id": "naked", "label": "Naked only", "state": "naked", "tags": [t for t in naked if t.casefold() not in clothed_keys]}]
    rules = {}
    for state, groups in actor.get("optional_prompts", {}).items():
        for group, entries in groups.items():
            for rule in entries:
                rule_id = rule.get("id") or group
                entry = rules.setdefault((group, rule_id), {
                    "id": rule_id, "label": rule_id, "states": set(), "tags": [], "when": guard_text(rule),
                    "group": "" if group == "__base__" else group})
                entry["states"].add(state)
                entry["tags"].extend(split_tags(", ".join(rule.get("prompts", []))))
    for entry in rules.values():
        states = entry.pop("states")
        entry["state"] = "both" if len(states) > 1 else next(iter(states))
        categories.append(entry)
    seen = set()
    for category in categories:
        category["tags"] = [t for t in unique(category["tags"]) if t.casefold() not in seen]
        seen.update(t.casefold() for t in category["tags"])
    return [category for category in categories if category["tags"]]


def catalog(cfg):
    """Every character with all of its exported detail; clothing is what the clothed prompt has beyond the naked one."""
    db, rules = sources(cfg)
    _, characters = load_characters(db)
    _, emotions = load_emotions(rules)
    result = {}
    for key, actor in characters.items():
        result[key] = {"name": actor["name"], "actor_tags": list(actor.get("actor_tags", [])),
                       "emotions": valid_emotions(emotions, actor.get("actor_tags", [])),
                       "short": split_tags(actor["short_prompt"]),
                       "categories": tag_categories(actor),
                       "clothing": clothing_tags(actor),
                       # the character's own folders (its portrait handlers), to offer a folder its character
                       "handlers": [handler.get("path", "") for handler in actor.get("global_handlers", [])]}
    return result


# ---------------------------------------------------------------- work folders (ImageWorkFolders.Walk)

def skipped(name):
    return name.startswith(("_", ".")) or name.lower() == "unsorted"


def pack_roots(mods):
    """Mods/Assetpacks, then Mods/<mod>/Assetpacks by mod folder name (ImageWorkFolders.PackRoots)."""
    roots = []
    if not mods.is_dir():
        return roots
    if (mods / "Assetpacks").is_dir():
        roots.append(mods / "Assetpacks")
    for child in sorted((c for c in mods.iterdir() if c.is_dir()), key=lambda c: c.name.lower()):
        if child.name.lower() != "assetpacks" and not skipped(child.name) and (child / "Assetpacks").is_dir():
            roots.append(child / "Assetpacks")
    return roots


def is_image(path):
    return path.suffix.lower() in IMAGE_SUFFIXES and not path.name.startswith("_image_")


def image_files(folder):
    for path in folder.rglob("*"):
        try:
            if path.is_file() and is_image(path):
                yield path
        except OSError:
            continue


def direct_images(folder):
    try:
        return any(is_image(p) for p in folder.iterdir() if p.is_file())
    except OSError:
        return False


def classifier_work(folder):
    return ((folder / WORK_MARKER).is_file() or (folder / TAG_FILE).is_file() or direct_images(folder))


def work_folder(folder):
    return (folder / GENERATOR_FILE).is_file() or classifier_work(folder)


def walk(folder):
    try:
        if work_folder(folder):
            yield folder
            return
        children = sorted((c for c in folder.iterdir() if c.is_dir()), key=lambda c: c.name.lower())
    except OSError:
        return
    for child in children:
        if not skipped(child.name):
            yield from walk(child)


def load_config(folder):
    path = folder / GENERATOR_FILE
    if not path.is_file():
        return None
    try:
        config = json.loads(path.read_text(encoding="utf-8-sig"))
    except (ValueError, OSError) as error:
        raise ValueError(f"{GENERATOR_FILE} unreadable: {error}") from error
    check(isinstance(config, dict), f"{GENERATOR_FILE} must be a JSON object")
    return config


def describe(cfg, path, data_dir):
    """One folder the user picked (it need not be a work folder yet): the same description the tree lists."""
    mods = Path(cfg["root"]).resolve()
    folder = Path(path).resolve()
    check(folder.is_dir() and folder != mods and folder.is_relative_to(mods), "Choose a folder inside the Mods root")
    db, _ = sources(cfg)
    _, characters = load_characters(db)
    return item_of(mods, folder, cfg, data_dir, characters)


def item_of(mods, folder, cfg, data_dir, characters):
    item = {"name": folder.relative_to(mods).as_posix(), "path": str(folder),
            "generator": (folder / GENERATOR_FILE).is_file(), "samples": []}
    try:
        item["config"] = load_config(folder)
        if item["config"] is not None:
            item["config"] = validate_config(item["config"], characters, cfg["templates"])
        item["error"] = None
    except ValueError as error:
        item["config"], item["error"] = None, str(error)
    # the image entries of the slots (Mods-relative image paths for the page) and each slot's stored preview
    item["entries"] = [page_entry(item["name"], entry) for entry in read_entries(folder)]
    item["previews"] = {}
    if item["config"] and data_dir:
        for template_id, entry in item["config"]["templates"].items():
            template = cfg["templates"].get(entry["type"], {})
            for index, slot in enumerate(template.get("slots", [])):
                if slot.get("retired"):
                    continue
                preview = read_preview(data_dir, item["name"], template_id, index)
                if preview:
                    item["previews"][f"{template_id}|{index}"] = preview
    count = 0
    for path in image_files(folder):
        if len(item["samples"]) < SAMPLES:
            try:
                stamp = int(path.stat().st_mtime)
            except OSError:
                stamp = 0
            item["samples"].append({"path": path.relative_to(mods).as_posix(), "mtime": stamp})
        count += 1
    item["images"] = count
    return item


def scan(cfg, data_dir):
    mods = Path(cfg["root"]).resolve()
    characters = catalog(cfg)
    items = []
    if mods.is_dir():
        for pack in pack_roots(mods):
            for folder in walk(pack):
                items.append(item_of(mods, folder, cfg, data_dir, characters))
    items.sort(key=lambda item: item["name"].lower())
    return {"items": items, "catalog": characters}


# ---------------------------------------------------------------- the slot of each rendered image

def new_seed():
    return random.randrange(2**31)


def read_entries(folder):
    """The image entries of this work folder's slots, from _image_generator_images.json:
    { version: 2, entries: [{ id, template, slot, name, seed, path (relative to the work folder, null before the first
    render), time, promptId }] }. Each entry is one image of its slot with its own seed. A version 1 file ({ images: [...] },
    one record per rendered file) reads as one entry per file. An entry whose file is gone (moved or deleted outside the
    generator) keeps its seed with no image; one with an image carries the file's mtime."""
    path = folder / OUTPUTS_FILE
    if not path.is_file():
        return []
    try:
        data = json.loads(path.read_text(encoding="utf-8-sig"))
        records = data.get("entries", data.get("images", []))
    except (ValueError, OSError, AttributeError):
        return []
    entries, migrated = [], False
    for record in records if isinstance(records, list) else []:
        if not (isinstance(record, dict) and isinstance(record.get("template"), str) and type(record.get("slot")) is int
                and type(record.get("seed")) is int and isinstance(record.get("path") or "", str)):
            continue
        migrated = migrated or not record.get("id")
        entry = {"id": str(record.get("id") or uuid.uuid4().hex[:12]), "template": record["template"], "slot": record["slot"],
                 "name": record.get("name", ""), "seed": record["seed"], "path": record.get("path") or None,
                 # the seed the image was rendered with: it differs from seed after a reroll until the next render
                 "imageSeed": record.get("imageSeed", record["seed"] if record.get("path") else None),
                 "time": record.get("time", ""), "promptId": record.get("promptId", "")}
        if entry["path"]:
            try:
                entry["mtime"] = int((folder / entry["path"]).stat().st_mtime)
            except OSError:
                entry["path"] = None
        entries.append(entry)
    if migrated:
        # entries read from records without an id keep the ids given now
        try:
            write_entries(folder, entries)
        except OSError:
            pass
    return entries


def write_entries(folder, entries):
    stored = [{key: value for key, value in entry.items() if key != "mtime"} for entry in entries]
    temp = folder / (OUTPUTS_FILE + ".tmp")
    temp.write_text(json.dumps({"version": 2, "entries": stored}, ensure_ascii=False, indent=2) + "\n", encoding="utf8")
    os.replace(temp, folder / OUTPUTS_FILE)


def page_entry(name, entry):
    """An entry as the page reads it: its image path relative to Mods (the folder host)."""
    return {**entry, "path": f"{name}/{entry['path']}" if entry["path"] else None}


def entry_folder(cfg, request):
    work = Path(request["folder"]["path"]).resolve()
    check(work.is_dir() and work.is_relative_to(Path(cfg["root"]).resolve()), "Choose a folder inside the Mods root")
    return work


def find_entry(entries, entry_id):
    entry = next((entry for entry in entries if entry["id"] == entry_id), None)
    check(entry is not None, "This image entry is gone; refresh the folder")
    return entry


def add_entry(cfg, request, persist=True):
    """A new image entry of one slot, with a new seed and no image yet."""
    work = entry_folder(cfg, request)
    template_id, index = request["template"], request["slot"]
    config = normalized(request["folder"]["config"], cfg["templates"])
    _, _, slot = template_slot(cfg, config, template_id, index)
    entry = {"id": uuid.uuid4().hex[:12], "template": template_id, "slot": index, "name": slot["name"],
             "seed": new_seed(), "path": None, "imageSeed": None, "time": "", "promptId": ""}
    if persist:
        write_entries(work, [*read_entries(work), entry])
    return entry


def set_entry_seed(cfg, request, seed):
    """Update an image entry's seed while keeping its last render."""
    check(type(seed) is int and 0 <= seed <= 2**53 - 1, "Seed must be a nonnegative safe integer")
    work = entry_folder(cfg, request)
    entries = read_entries(work)
    entry = find_entry(entries, request["entry"])
    entry["seed"] = seed
    write_entries(work, entries)
    return page_entry(request["folder"]["name"], entry)


def delete_entry(cfg, request):
    """Deletes one entry and its image."""
    work = entry_folder(cfg, request)
    entries = read_entries(work)
    entry = find_entry(entries, request["entry"])
    if entry["path"]:
        file = (work / entry["path"]).resolve()
        check(file.is_relative_to(work), "Invalid image path")
        file.unlink(missing_ok=True)
    write_entries(work, [other for other in entries if other is not entry])
    return {}


# ---------------------------------------------------------------- the one preview of each slot

def preview_stem(name, template_id, index):
    """The preview file of one slot (dataDir/previews/<stem>.png, with <stem>.json): one per slot, replaced by the next
    pose or quick preview."""
    return hashlib.sha1(f"{name.casefold()}|{template_id}|{index}".encode()).hexdigest()[:20]


def read_preview(data_dir, name, template_id, index):
    stem = preview_stem(name, template_id, index)
    folder = Path(data_dir) / "previews"
    try:
        meta = json.loads((folder / (stem + ".json")).read_text(encoding="utf-8"))
        return {"stage": meta["stage"], "workflow": meta["workflow"], "seed": meta.get("seed"), "file": stem + ".png",
                "mtime": str((folder / (stem + ".png")).stat().st_mtime_ns)}
    except (OSError, ValueError, KeyError, TypeError):
        return None


def save_preview(data_dir, plan, image):
    folder = Path(data_dir) / "previews"
    folder.mkdir(parents=True, exist_ok=True)
    stem = preview_stem(plan["folder"], plan["template"], plan["slot"])
    meta = {"stage": plan["stage"], "workflow": plan["workflow"], "seed": plan["seed"]}
    for suffix, data in ((".png", image), (".json", json.dumps(meta).encode())):
        temp = folder / (stem + suffix + ".tmp")
        temp.write_bytes(data)
        os.replace(temp, folder / (stem + suffix))
    return read_preview(data_dir, plan["folder"], plan["template"], plan["slot"])


# ---------------------------------------------------------------- the folder's own configuration file

def lora_list(files):
    """A family's character LoRAs: [{ lora, on }]; a plain file name (the first format) is an enabled LoRA."""
    return [{"lora": entry, "on": True} if isinstance(entry, str) else {"lora": entry["lora"], "on": entry.get("on", True)}
            for entry in files]


def normalized(config, definitions):
    check(type(config.get("version")) is int and config["version"] in (1, 2, 3),
          f"{GENERATOR_FILE}: expected a version 1, 2 or 3 generator configuration")
    templates = config.get("templates", {})
    if config["version"] == 1:
        # Preserve existing slot IDs and the definitions that were implicitly present in legacy folders.
        templates = {**{key: {} for key, definition in definitions.items() if not definition.get("manual")}, **templates}
        templates = {key: {**entry, "type": key} for key, entry in templates.items()}
    return {"version": 3, "character": config["character"],
            "loras": {family: lora_list(files) for family, files in config.get("loras", {}).items()},
            "templates": {template_id: {"type": entry["type"],
                                        "displayName": "" if config["version"] < 3 and entry.get("displayName") == entry["type"]
                                        else entry.get("displayName", ""),
                                        "enabled": entry.get("enabled", True), "seed": entry.get("seed", 0),
                                        "useFolderActor": entry.get("useFolderActor", True),
                                        "state": entry.get("state", "template"),
                                        "clothing": entry.get("clothing", "default"), "outfit": entry.get("outfit", ""),
                                        "disabledTags": list(entry.get("disabledTags", [])), "addedTags": list(entry.get("addedTags", [])),
                                        "enabledClothingTags": list(entry.get("enabledClothingTags", [])),
                                        **{k: entry[k] for k in ("promptDefaults", "slotPrompts") if k in entry},
                                        "targetImageCounts": dict(entry.get("targetImageCounts", {})),
                                        "partner": entry.get("partner", ""), "extraPartner": entry.get("extraPartner", ""),
                                        "workflows": dict(entry.get("workflows", {}))}
                          for template_id, entry in templates.items()}}


def validate_config(config, characters, definitions):
    context = f"{GENERATOR_FILE}: "
    check(isinstance(config, dict) and type(config.get("version")) is int and config["version"] in (1, 2, 3),
          context + "expected a version 1, 2 or 3 generator configuration")
    owner = config.get("character")
    check(isinstance(owner, str) and (not owner or owner in characters),
          context + f"unknown character {config.get('character')!r}; re-export characterDBs.json or pick another")
    check(isinstance(config.get("templates", {}), dict), context + "templates must be an object")
    for template_id, entry in config.get("templates", {}).items():
        where = context + f"template {template_id}: "
        check(isinstance(entry, dict), where + "expected an object")
        if config["version"] >= 2:
            check(isinstance(entry.get("type"), str) and entry["type"].strip(), where + "type must be a nonempty string")
        check(isinstance(entry.get("displayName", ""), str), where + "displayName must be a string")
        for field in ("outfit", "partner", "extraPartner"):
            check(isinstance(entry.get(field, ""), str), where + f"{field} must be a string")
        workflows = entry.get("workflows", {})
        check(isinstance(workflows, dict) and all(stage in STAGES and isinstance(name, str) and name.strip()
              for stage, name in workflows.items()), where + "workflows must map stages to workflow names")
        for field in ("disabledTags", "addedTags", "enabledClothingTags"):
            value = entry.get(field, [])
            check(isinstance(value, list) and all(isinstance(tag, str) and tag.strip() for tag in value),
                  where + f"{field} must be an array of nonempty tags")
        settings.validate(entry, where)
        counts = entry.get("targetImageCounts", {})
        check(isinstance(counts, dict) and all(re.fullmatch(r"0|[1-9][0-9]*", index) and type(count) is int and 0 <= count <= 2**53 - 1
              for index, count in counts.items()), where + "targetImageCounts must map slot indices to nonnegative safe integers")
        check(entry.get("clothing", "default") in CLOTHING_MODES, where + f"clothing must be one of {CLOTHING_MODES}")
        check(entry.get("state", "template") in ("template", "clothed", "naked"), where + "invalid character state")
        check(type(entry.get("enabled", True)) is bool, where + "enabled must be true or false")
        check(type(entry.get("useFolderActor", True)) is bool, where + "useFolderActor must be true or false")
        seed = entry.get("seed", 0)
        check(type(seed) is int and 0 <= seed <= 2**53 - 1, where + "seed must be a nonnegative safe integer")
    loras = config.get("loras", {})
    def lora_entry(entry):
        if isinstance(entry, str):
            return bool(entry.strip())
        return (isinstance(entry, dict) and isinstance(entry.get("lora"), str) and entry["lora"].strip()
                and type(entry.get("on", True)) is bool)
    check(isinstance(loras, dict) and all(isinstance(files, list) and all(map(lora_entry, files)) for files in loras.values()),
          context + "loras must map workflow families to arrays of { lora, on }")
    return normalized(config, definitions)


def save_config(cfg, name, config):
    mods = Path(cfg["root"]).resolve()
    db, _ = sources(cfg)
    _, characters = load_characters(db)
    config = validate_config(config, characters, cfg["templates"])
    parts = name.replace("\\", "/").strip("/").split("/")
    for part in parts:
        component(part)
        check(not skipped(part), f"The classifier ignores {part!r} in a path")
    pack_index = 0 if parts[0].lower() == "assetpacks" else 1
    check(len(parts) > pack_index + 1 and parts[pack_index].lower() == "assetpacks",
          "A work folder is a subfolder of Mods/Assetpacks or Mods/<mod>/Assetpacks")
    folder = mods.joinpath(*parts).resolve()
    pack = mods.joinpath(*parts[:pack_index + 1]).resolve()
    check(folder.is_relative_to(pack) and folder != pack, "Invalid work folder")
    # like the classifier's walk: a work folder ends the branch, so it can neither sit in one nor contain one
    for parent in folder.parents:
        check(not (parent.is_dir() and classifier_work(parent)),
              f"{parent} is already a work folder: put {GENERATOR_FILE} there, or choose a folder beside its work folders")
        if parent == pack:
            break
    # a folder that already is a work folder ends the walk itself: the folders inside it are its category folders
    if folder.is_dir() and not work_folder(folder):
        inside = next((found for child in folder.iterdir() if child.is_dir() and not skipped(child.name)
                       for found in walk(child)), None)
        if inside is not None:
            raise ValueError(f"{parts[-1]} contains the work folder {inside.name}: put the file in that one")
    folder.mkdir(parents=True, exist_ok=True)
    (folder / WORK_MARKER).touch(exist_ok=True)
    temp = folder / (GENERATOR_FILE + ".tmp")
    temp.write_text(json.dumps(config, ensure_ascii=False, indent=2) + "\n", encoding="utf8")
    os.replace(temp, folder / GENERATOR_FILE)
    return {"name": "/".join(parts), "path": str(folder), "config": config}


def remove_config(cfg, path):
    folder = Path(path).resolve()
    check(folder.is_relative_to(Path(cfg["root"]).resolve()), "Choose a folder inside the Mods root")
    (folder / GENERATOR_FILE).unlink(missing_ok=True)


# ---------------------------------------------------------------- one slot

def without(tags, entry):
    """A database prompt without the tags this folder switched off."""
    drop = folded(entry.get("disabledTags", []))
    return [tag for tag in tags if tag.casefold() not in drop]


def apply_style(tags, entry):
    """The folder's tag choices over a database prompt: switched-off tags dropped, added tags appended."""
    return unique([*without(tags, entry), *split_tags(", ".join(entry.get("addedTags", [])))])


def resolve_actor_tags(tags, seed, index):
    """Use the same choice for a tag wherever the actor's description includes it."""
    resolved = []
    for tag in tags:
        if "{" in tag and "|" in tag:
            resolved.extend(split_tags(resolve_prompt(tag, seed, f"actor:{index}:{tag}")))
        else:
            resolved.append(tag)
    return unique(resolved)


# ---------------------------------------------------------------- workflows: imported ComfyUI API files shared across stages

STAGES = ("pose", "quick", "full")
# the $keyword$ placeholders the generator fills in a workflow's text inputs
KEYWORDS = {
    "actors_simple": "every actor's basic CharacterDB prompt and expression, comma joined",
    "actors_complex": "every actor's full prompt, joined with || (split it with a String OutputList)",
    "composition": "the scene composition the action builds (counts, framing, who does what)",
    "actions": "the action prompt (poses and contact)",
    "scene": "the slot's scene text",
    "location": "the slot's location text",
    "negative": "the template's and the slot's negative text",
    "seed": "the render seed, as text (feed it to a String to Int node)",
}
# a stage's workflow without these renders the wrong picture; the recommended ones lose part of the scene
REQUIRED = {"pose": ("actors_simple", "seed"), "quick": ("actors_simple", "actors_complex", "seed"),
            "full": ("actors_simple", "actors_complex", "seed")}
RECOMMENDED = ("composition", "actions", "scene", "location")
WORKFLOW_DIR = "workflows"
IMAGE_OUTPUTS = ("SaveImage", "PreviewImage", "Image Saver")
LORA_LOADER = "Power Lora Loader (rgthree)"


def template_slot(cfg, config, template_id, index):
    entry = config["templates"].get(template_id)
    check(entry is not None, f"Template {template_id!r} is no longer in this folder")
    template = cfg["templates"].get(entry["type"])
    check(template is not None, f"Unknown template definition {entry['type']!r}")
    check(type(index) is int and 0 <= index < len(template["slots"]), "Unknown template slot")
    slot = template["slots"][index]
    check(not slot.get("retired"), "This template slot has been retired")
    return entry, template, slot


def stage_workflow(cfg, entry, template, stage):
    """The workflow a template renders a stage with: its own override, else the default of the stage."""
    check(stage in STAGES, f"Unknown stage {stage!r}")
    override = entry["workflows"].get(stage)
    name = override if override in cfg["workflows"] else (template.get("workflows") or {}).get(stage) or (cfg.get("stages") or {}).get(stage)
    check(name, f"No {stage} workflow: choose a default under Workflows, or one for {entry['displayName']}")
    check(name in cfg["workflows"], f"{entry['displayName']}: the {stage} workflow {name!r} is not imported")
    return name, cfg["workflows"][name]


def workflow_path(entry, *, read_only=False):
    """The workflow's file in the tool folder; a newer source file (ComfyUI exported over it) is copied in first."""
    path = (APP / entry["file"]).resolve()
    check(path.is_relative_to(APP), f"Invalid workflow file {entry['file']!r}")
    source = Path(entry["source"]) if entry.get("source") else None
    synced = False
    try:
        if source and source.is_file() and source.resolve() != path and (
                not path.is_file() or source.stat().st_mtime > path.stat().st_mtime):
            if read_only:
                return source, False
            path.parent.mkdir(parents=True, exist_ok=True)
            shutil.copy2(source, path)
            synced = True
    except OSError as error:
        raise ValueError(f"Could not copy {source} into the tool folder: {error}") from error
    check(path.is_file(), f"Workflow file {path} is missing")
    return path, synced


def load_graph(path):
    try:
        data = json.loads(Path(path).read_text(encoding="utf-8-sig"))
    except (OSError, ValueError) as error:
        raise ValueError(f"{path}: not readable JSON ({error})") from error
    check(isinstance(data, dict), f"{path}: not a ComfyUI workflow")
    check(not ("nodes" in data and "links" in data),
          f"{Path(path).name} is a UI workflow: in ComfyUI use Workflow > Export (API) and import that file")
    check(data and all(isinstance(node, dict) and isinstance(node.get("class_type"), str) and isinstance(node.get("inputs"), dict)
                       for node in data.values()), f"{Path(path).name}: not a ComfyUI API workflow (nodes need class_type and inputs)")
    return data


def image_outputs(graph):
    return [node_id for node_id, node in graph.items() if any(kind in node["class_type"] for kind in IMAGE_OUTPUTS)]


def lora_loaders(graph):
    return [node_id for node_id, node in graph.items() if node["class_type"] == LORA_LOADER]


def scene_lora_loaders(graph):
    # These loaders use their baked inputs. Only the character loader needs a known input format.
    return [node_id for node_id, node in graph.items()
            if "lora" in node["class_type"].casefold() and "loader" in node["class_type"].casefold()]


def node_info(node_id, node):
    meta = node.get("_meta")
    title = meta.get("title") if isinstance(meta, dict) else None
    kind = node["class_type"]
    return {"id": node_id, "name": title.strip() if isinstance(title, str) and title.strip() else kind, "class": kind,
            **workflow_modes.controls(node)}


def analyze_workflow(entry, graph=None):
    """Discover the workflow's keywords, image outputs, and scene and character LoRA loaders."""
    result = {"keywords": [], "unknown": [], "missing": [], "recommendedMissing": [], "nodes": [], "outputs": [],
              "loraLoaders": [], "sceneLoraLoaders": [], "output": None, "sceneLoraNode": None, "characterLoraNode": None,
              "warnings": [], "error": None, "synced": False, "mtime": 0}
    if graph is None:
        try:
            path, result["synced"] = workflow_path(entry)
            result["mtime"] = int(path.stat().st_mtime)
            graph = load_graph(path)
        except ValueError as error:
            result["error"] = str(error)
            return result
    found, unknown = [], []
    for node in graph.values():
        for value in node["inputs"].values():
            for match in PLACEHOLDER.finditer(value) if isinstance(value, str) else ():
                (found if match[1] in KEYWORDS else unknown).append(match[1])
    result["keywords"], result["unknown"] = unique(found), unique(unknown)
    stage = entry.get("stage", "full")
    result["missing"] = [k for k in REQUIRED.get(stage, ()) if k not in found]
    result["recommendedMissing"] = [k for k in RECOMMENDED if k not in found]
    nodes = {node_id: node_info(node_id, node) for node_id, node in graph.items()}
    result["nodes"] = list(nodes.values())
    outputs = image_outputs(graph)
    result["outputs"] = [nodes[node_id] for node_id in outputs]
    output = str(entry["output"]) if entry.get("output") else (outputs[0] if len(outputs) == 1 else None)
    if output and output not in graph:
        result["warnings"].append(f"The output node {output} is not in the workflow")
        output = None
    if not output:
        result["warnings"].append("Several image outputs: set this workflow's output node" if result["outputs"]
                                  else "No Save Image / Preview Image node: the workflow returns no picture")
    result["output"] = output
    loaders = lora_loaders(graph)
    scene_loaders = scene_lora_loaders(graph)
    result["loraLoaders"] = [nodes[node_id] for node_id in loaders]
    result["sceneLoraLoaders"] = [nodes[node_id] for node_id in scene_loaders]
    titles = {node_id: set(re.findall(r"[a-z]+", nodes[node_id]["name"].casefold())) for node_id in scene_loaders}
    scene = entry.get("sceneLoraNode")
    character = entry.get("characterLoraNode") or entry.get("loraNode")
    if not scene:
        scene = next((node_id for node_id in scene_loaders if node_id != str(character)
                      and titles[node_id] & {"scene", "action", "composition"}), None)
    if not character:
        candidates = [node_id for node_id in loaders if node_id != str(scene)]
        character = next((node_id for node_id in candidates if "character" in titles[node_id]), next(iter(candidates), None))
        if character is None and len(loaders) == 1 and not entry.get("sceneLoraNode"):
            character = loaders[0]
    if not scene:
        scene = next((node_id for node_id in scene_loaders if node_id != str(character)), None)
        if scene is None and len(scene_loaders) == 1:
            scene = scene_loaders[0]
    scene = str(scene) if scene else None
    character = str(character) if character else None
    if scene and scene not in scene_loaders:
        result["warnings"].append(f"Scene/action/composition LoRA node {scene} is not a LoRA loader in the workflow")
    if character and character not in loaders:
        result["warnings"].append(f"Character LoRA node {character} is not a {LORA_LOADER} in the workflow")
    if scene and character == scene and len(scene_loaders) > 1:
        result["warnings"].append("Select different nodes for scene and character LoRAs")
        character = None
    result["sceneLoraNode"] = scene if scene in scene_loaders else None
    result["characterLoraNode"] = character if character in loaders else None
    if not result["characterLoraNode"]:
        result["warnings"].append("No character LoRA loader selected: the folders' character LoRAs are not loaded")
    if "seed" not in found:
        fixed = [node_id for node_id, node in graph.items() if "Sampler" in node["class_type"]
                 and any(isinstance(node["inputs"].get(f), int) for f in ("seed", "noise_seed"))]
        if fixed:
            result["warnings"].append("Samplers " + ", ".join(fixed) + " have a fixed seed: every image entry renders the same picture")
    for unknown_name in result["unknown"]:
        result["warnings"].append(f"${unknown_name}$ is not a generator keyword: it stays as written")
    return result


def analyze_all(cfg):
    """Every imported workflow's analysis, with the keyword reference the Workflows tab shows."""
    return {"workflows": {name: analyze_workflow(entry) for name, entry in cfg["workflows"].items()},
            "keywords": KEYWORDS, "required": REQUIRED, "recommended": RECOMMENDED}


def import_workflow(cfg, request):
    """Copies a ComfyUI API workflow into the tool's workflows folder under its name, and reports what it supports.
    The source path is kept: a newer export over it is copied in again whenever the workflow is read."""
    source = Path(request["source"]).resolve()
    name = component(request["name"].strip())
    stage = request.get("stage", "full")
    check(stage in STAGES, f"Unknown stage {stage!r}")
    check(request.get("replace") or name not in cfg["workflows"], f"A workflow named {name!r} is imported already")
    graph = load_graph(source)
    entry = {**(cfg["workflows"].get(name, {}) if request.get("replace") else {}),
             "file": f"{WORKFLOW_DIR}/{name}.json", "source": str(source), "stage": stage, "family": request.get("family", "").strip()}
    entry.setdefault("captures", workflow_modes.detect_captures(graph))
    if "nodes" in request:
        selected = request["nodes"]
        check(isinstance(selected, dict), "Workflow node selections must be an object")
        entry.pop("loraNode", None)
        scene_loaders = scene_lora_loaders(graph)
        for field, candidates in (("output", graph), ("sceneLoraNode", scene_loaders), ("characterLoraNode", lora_loaders(graph))):
            entry.pop(field, None)
            node_id = selected.get(field)
            if node_id:
                check(isinstance(node_id, str) and node_id in graph, f"Workflow node {node_id} is missing")
                check(node_id in candidates, f"Node {node_id} cannot serve as {field}")
                entry[field] = node_id
        check(len(scene_loaders) < 2 or not entry.get("sceneLoraNode") or entry.get("sceneLoraNode") != entry.get("characterLoraNode"),
              "Select different nodes for scene and character LoRAs")
    target = APP / WORKFLOW_DIR / f"{name}.json"
    target.parent.mkdir(parents=True, exist_ok=True)
    if source != target.resolve():
        shutil.copy2(source, target)
    return {"name": name, "entry": entry, "analysis": analyze_workflow(entry, graph)}


def remove_workflow(cfg, request):
    """Deletes an imported workflow's copy in the tool folder (the source file stays)."""
    entry = cfg["workflows"].get(request["name"])
    check(entry is not None, f"Unknown workflow {request['name']!r}")
    path = (APP / entry["file"]).resolve()
    others = [other for name, other in cfg["workflows"].items() if name != request["name"] and other.get("file") == entry["file"]]
    if path.is_relative_to(APP / WORKFLOW_DIR) and not others:
        path.unlink(missing_ok=True)
    return {}


def roll_prompt_groups(groups, seed, choices=None, indices=None):
    """Choose one variant per group, keeping its scene, action, and expression cues together."""
    check(isinstance(groups, list), "promptGroups must be an array")
    if choices is None:
        choices = []
    check(isinstance(choices, list) and len(choices) <= len(groups), "Invalid preview choices")
    rng = random.Random(f"{seed}:promptGroups")
    selected = []
    for number, group in enumerate(groups):
        check(isinstance(group, list) and group and all(
            isinstance(variant, dict) and variant.keys() <= {"scene", "action", "expression", "appearance", "actors"}
            and all(isinstance(text, str) for field, text in variant.items() if field != "actors")
            and isinstance(variant.get("actors", []), list) and all(isinstance(text, str) for text in variant.get("actors", []))
            for variant in group), "Invalid prompt group or variant")
        # Always draw once, so pinning one choice leaves other groups' seeded rolls unchanged.
        rolled = rng.randrange(len(group))
        choice = choices[number] if number < len(choices) else -1
        check(type(choice) is int and -1 <= choice < len(group), f"Invalid choice in group {number + 1}")
        index = rolled if choice == -1 else choice
        selected.append(group[index])
        if indices is not None:
            indices.append(index)
    return selected


def base_layout(template, slot):
    key = slot.get("layout", template.get("defaultLayout", "workflow"))
    if key == "workflow":
        return None
    layouts = template.get("layouts", {})
    check(isinstance(layouts, dict) and isinstance(key, str) and isinstance(layouts.get(key), dict),
          f"Missing image layout: {key}")
    layout = layouts[key]
    check(isinstance(layout.get("name"), str) and layout["name"].strip(), "Image layout needs a name")
    check(all(type(layout.get(k)) is int and 0 < layout[k] <= 2**53 - 1 for k in ("width", "height")),
          "Base width and height must be positive integers")
    return {k: layout[k] for k in ("name", "width", "height")}


def apply_base_layout(graph, plan):
    """Only change the resolution feeding the active base latent, never an upscale or the stored workflow."""
    layout = plan.get("baseLayout")
    latents = [node["inputs"] for node in graph.values() if node["class_type"] == "EmptyLatentImage"]
    selector = None
    if len(latents) == 1:
        width, height = (latents[0].get(k) for k in ("width", "height"))
        if isinstance(width, list) and len(width) == 2 and width[1] == 0 and height == [width[0], 1]:
            source = graph.get(width[0], {})
            if source.get("class_type") == "TTResolutionSelector":
                selector = source["inputs"]
    if layout:
        check(selector is not None and {"use_custom_resolution", "custom_width", "custom_height"} <= selector.keys(),
              f"Workflow {plan['workflow']} needs one base EmptyLatentImage fed by TTResolutionSelector "
              "to use an image layout. Choose workflow original resolution to keep its settings.")
        selector.update(use_custom_resolution=True, custom_width=layout["width"], custom_height=layout["height"])
    elif selector:
        if selector.get("use_custom_resolution") is True:
            size = (selector.get("custom_width"), selector.get("custom_height"))
            if all(type(n) is int for n in size):
                plan["workflowSize"] = size
        elif selector.get("use_custom_resolution") is False:
            match = re.match(r"(\d+)\s*[x×]\s*(\d+)", str(selector.get("resolution", "")))
            if match:
                plan["workflowSize"] = tuple(map(int, match.groups()))


def prepare(request, editor=None, *, draft=None):
    cfg = request["config"]
    folder = request["folder"]
    work = Path(folder["path"])
    check(editor is not None or draft is not None or (work.is_dir() and (work / GENERATOR_FILE).is_file()),
          f"{work} has no {GENERATOR_FILE}")
    mods = Path(cfg["root"]).resolve()
    check(work.resolve().is_relative_to(mods), f"{work} is outside {mods}")
    db, rules = sources(cfg)
    _, characters = load_characters(db)
    _, emotions = load_emotions(rules)
    config = validate_config(folder["config"], characters, cfg["templates"])
    owner = config["character"]
    template_id = request["template"]
    entry, template, slot = template_slot(cfg, config, template_id, request["slot"])
    entry = {**entry, "displayName": entry["displayName"] or template.get("displayName") or entry["type"]}
    check(editor is not None or entry["enabled"], f"{entry['displayName']} is disabled for this folder")
    stage = request.get("stage", "full")
    try:
        workflow_name, profile = stage_workflow(cfg, entry, template, stage) if editor is None else ("", {})
    except ValueError as exc:
        if draft is None or request["mode"] != "draftPreview":
            raise
        draft["warnings"] = [str(exc)]
        workflow_name, profile = "", {}
    seed = request.get("seed", entry.get("seed", 0))
    check(type(seed) is int and 0 <= seed <= 2**53 - 1, "Seed must be a nonnegative safe integer")
    settings.validate({"promptDefaults": template.get("promptDefaults", {}),
                       "slotPrompts": {str(request["slot"]): slot.get("prompt", {})}}, f"{entry['displayName']}: ")
    edits = settings.effective(entry, request["slot"], slot, template.get("promptDefaults"))
    role, action_id = edits["role"], edits["actionId"]
    partner = edits.get("partner") or entry["partner"] or template.get("defaultPartner")
    extra = edits.get("extraPartner") or entry["extraPartner"] or template.get("defaultExtraPartner")
    if editor is not None:
        editor.update(actionId=action_id, role=role, group=edits["group"], partner=partner, extraPartner=extra,
                      options=edits["options"], seed=seed, actors=[], fields={}, sceneRules=edits.get("sceneRules", False),
                      stateTags=[k for k, v in emotions.items() if k in v.get("actorTags", [])], authored={
                          **{k: slot.get(k, "") for k in ("scene", "location", "negative")},
                          "action": slot.get("actionText", ""), **edits.get("fields", {})},
                      scene={"tags": [], "rules": [], "derived": []})
    check(role in ("solo", "receiver", "performer"), f"Unknown role: {role}")
    variants = roll_prompt_groups(slot.get("promptGroups", []), seed,
                                  request.get("choices") if draft is not None else None,
                                  draft["choices"] if draft is not None else None)
    preset_actors = [*slot.get("actorPrompts", template.get("actorPrompts", [])),
                     *(actor for variant in variants for actor in variant.get("actors", []))]
    optional_actor = template.get("actorOptional") and role == "solo" and not action_id
    if not optional_actor:
        check(owner, f"{entry['displayName']}: select a folder character")
    use_owner = bool(owner) and (not optional_actor or (not preset_actors and entry["useFolderActor"]))
    bindings = [(owner, role, slot.get("emotion", template.get("emotion", "none")), entry)] if use_owner else []
    if role != "solo":
        check(isinstance(partner, str) and partner in characters, f"{entry['displayName']}: select a partner")
        bindings.append((partner, "receiver" if role == "performer" else "performer",
                         slot.get("partnerEmotion", template.get("partnerEmotion", "none")), {}))
        if edits["group"]:
            check(isinstance(extra, str) and extra in characters, f"{entry['displayName']}: select a second partner for this slot")
            bindings.append((extra, "performer", "none", {}))
    data = None
    if action_id:
        data = scene_rules.select(rules, action_id, edits["options"], cfg.get("actionDefaults", {}), seed)
    elif edits.get("sceneRules") and bindings:
        data = scene_rules.manual(rules, seed)
    elif editor is None:
        check(role == "solo" or edits.get("fields", {}).get("action", slot.get("actionText")) or edits.get("appendAction"),
              "Paired slots need an action ID or action text")
    actors = []
    controls = []
    if editor is not None and data is not None:
        editor["aliases"] = sorted(set(data.get("bindings", {})) | set(data.get("role_groups", {})) |
                                   {"doer", "receiver", "actDoer", "actReceiver"})
    for index, (key, side, emotion, style) in enumerate(bindings):
        original = characters[key]
        control, emotion = settings.actor_options(edits, index, emotions, emotion)
        if data is None:
            control["flags"] = {**edits.get("flags", {}), **control["flags"]}
        default_side = side
        if data is not None and control.get("role", "auto") != "auto":
            side = control["role"]
        if editor is not None:
            alias = control.get("binding", "")
            if data is not None and ((alias and alias not in editor["aliases"]) or (side == "binding" and not alias)):
                editor["error"] = f"Choose a valid binding for {original['name']}. Preview uses the default role."
                control["binding"] = ""
                side = default_side
            if emotion not in valid_emotions(emotions, original.get("actor_tags", [])):
                editor["error"] = f"Choose a valid emotion for {original['name']}. Preview uses none."
                emotion = "none"
        controls.append(control)
        bindings[index] = key, side, emotion, style
        check(emotion in valid_emotions(emotions, original.get("actor_tags", [])),
              f"{original['name']} ({key}) cannot use emotion {emotion!r}")
        record = overlay_emotion(original, emotions[emotion])
        record["actor_tags"] = settings.apply_flags(record.get("actor_tags", []), control["flags"])
        suppressed = {k: v for k, v in control.get("tags", {}).items() if not v}
        if suppressed:
            def filtered(text):
                return ", ".join(settings.set_tags(split_tags(text), suppressed))
            record["short_prompt"] = filtered(record["short_prompt"])
            for groups in record.get("optional_prompts", {}).values():
                for entries in groups.values():
                    for rule in entries:
                        rule["prompts"] = [filtered(text) for text in rule["prompts"]]
        if data is not None:
            alias = control.get("binding", "")
            check(side != "binding" or alias, "Select a binding before using binding-only mode")
            data = register_character(data, key, record, actor_binding=alias, is_doer=side in ("performer", "solo"),
                                      is_receiver=side in ("receiver", "solo"), registration_id=str(index))
        actors.append((key, record, emotion, style))
    append_to_package = data is not None and edits.get("appendAction") and "action" not in edits.get("fields", {})
    if append_to_package:
        set_template(data, ", ".join(filter(None, (template_text(data), edits["appendAction"]))))
    data, scene_info = scene_rules.edit(data, edits.get("flags", {}), controls, seed)
    if editor is not None:
        editor["scene"] = scene_info
        if data is not None:
            editor["package"] = data
    action, composition = MistEraSceneBuilder().build(data) if data is not None else (slot.get("actionText", ""), "")
    if data is not None and not action_id:
        action = ", ".join(filter(None, (slot.get("actionText", ""), action)))
    scene = ", ".join(filter(None, (template.get("scene", ""), slot.get("scene", ""))))
    slot_expression = []
    appearance = []
    if variants:
        action = ", ".join(unique(split_tags(", ".join([action, *(variant.get("action", "") for variant in variants)]))))
        scene = ", ".join(unique(split_tags(", ".join([scene, *(variant.get("scene", "") for variant in variants)]))))
        expression = ", ".join(variant.get("expression", "") for variant in variants)
        slot_expression = split_tags(resolve_prompt(expression, seed, "expression"))
        appearance = split_tags(", ".join(variant.get("appearance", "") for variant in variants))
    if not bindings and not preset_actors:
        scene = ", ".join(unique([*split_tags(scene), *appearance, *slot_expression]))
    if data is None and role != "solo":
        identities = [(actor_identity(record), side, style) for (_, record, _, style), (_, side, _, _) in zip(actors, bindings)]
        classifiers = [identity["short_tag"].casefold() for identity, _, _ in identities]
        count_tags = [f"{count}{tag}{'s' if count > 1 else ''}" for tag, count in
                      (("girl", classifiers.count("girl") + classifiers.count("futa")), ("boy", classifiers.count("boy"))) if count]
        roles = []
        for index, (identity, side, style) in enumerate(identities):
            tags = without(split_tags(identity["short_prompt"]), style)
            description = ", ".join(resolve_actor_tags(tags, seed, index))
            if description:
                roles.append(f"The {side} is ({description}).")
        composition = ", ".join([*count_tags, "group" if len(actors) > 2 else "duo"]) + ". " + " ".join(roles)
    negative = ", ".join(text for text in (template.get("negative", ""), slot.get("negative", "")) if text.strip())
    authored = {"action": action, "composition": composition, "scene": scene,
                "location": slot.get("location", template.get("location", "")),
                "negative": negative, **edits.get("fields", {})}
    if editor is not None:
        editor["authored"] = dict(authored)
    if edits.get("appendAction") and not append_to_package:
        authored["action"] = ", ".join(filter(None, (authored["action"], edits["appendAction"])))
    # the final text is built here, never by prompt nodes in the workflow: the same seed always rolls the same choices
    final = {key: resolve_prompt(value, seed, key) for key, value in authored.items()}
    details, simple = [], []
    model = profile.get("family") or workflow_name
    loras = [entry["lora"] for entry in config.get("loras", {}).get(model, []) if entry["on"]] if use_owner else []
    for index, (key, record, emotion, style) in enumerate(actors):
        control = controls[index]
        prompts = append_emotion(scene_rules.prompts(data, record, index, control), emotions[emotion])
        state_key = "state" if index == 0 else "partnerState"
        state = slot.get(state_key, template.get(state_key, "clothed"))
        if index == 0 and style["state"] != "template":
            state = style["state"]
        state = control.get("state", state)
        tags = split_tags(prompts[{"support": 0, "naked": 1, "clothed": 2}[state]])
        actor_expression = slot_expression if index == 0 else []
        tags.extend(actor_expression)
        if index == 0 and state == "clothed" and style.get("clothing") == "custom":
            # Keep any enabled clothing tags from the database and append the custom outfit.
            tags.extend(without(clothing_tags(record), style))
            tags.extend(split_tags(style.get("outfit", "")))
        tags = apply_style(tags, style)
        if index == 0 and state == "naked" and style["enabledClothingTags"]:
            enabled = folded(style["enabledClothingTags"])
            tags = unique([*tags, *(tag for tag in clothing_tags(record) if tag.casefold() in enabled)])
        overrides = control.get("tags", {})
        tags = settings.set_tags(unique([*tags, *split_tags(control.get("extra", ""))]), overrides)
        resolved = settings.set_tags(resolve_actor_tags(tags, seed, index), overrides, add=False)
        details.append(", ".join(resolved))
        body_tags = split_tags(record["short_prompt"])
        expression_tags = split_tags(", ".join(emotions[emotion]["prompts"]))
        simple_tags = without([*body_tags, *expression_tags, *actor_expression], style)
        simple.append(", ".join(settings.set_tags(resolve_actor_tags(simple_tags, seed, index), overrides, add=False)))
        if editor is not None:
            context = scene_info["actors"][index]
            flags = settings.apply_flags(unique([*record["actor_tags"], *context["flags"]]), control["flags"])
            guards = [t.lstrip("!") for groups in record.get("optional_prompts", {}).values()
                      for ruleset in groups.values() for rule in ruleset
                      for guard in ("requireActorTags", "requireAnyActorTags", "excludeActorTags")
                      for t in rule.get(guard, [])]
            editor["actors"].append(dict(id=key, role=bindings[index][1], emotion=emotion, state=state,
                                         flags=flags, guards=unique(guards), groups=context["groups"],
                                         mainGroups=context.get("mainGroups", context["groups"]),
                                         tags=unique([*tags, *resolved]), details=details[-1], simple=simple[-1]))
    if not bindings:
        for index, prompt in enumerate(preset_actors):
            control = edits.get("actors", {}).get(str(index), {})
            prompt = control.get("prompt", prompt)
            tags = split_tags(resolve_prompt(prompt, seed, f"presetActor{index}"))
            expression = slot_expression if index == 0 else []
            subject = [tag for tag in tags if re.fullmatch(r"[0-9]*\+?(?:girls?|boys?|futa|women|woman|men|man)", tag, re.I)]
            overrides = control.get("tags", {})
            simple.append(", ".join(settings.set_tags(unique([*subject, *expression]), overrides, add=False)))
            resolved = resolve_actor_tags([*tags, *(appearance if index == 0 else []), *expression,
                                           *split_tags(control.get("extra", ""))], seed, index)
            effective_tags = settings.set_tags(resolved, overrides)
            details.append(", ".join(effective_tags))
            if editor is not None:
                editor["actors"].append(dict(prompt=prompt, tags=effective_tags, details=details[-1], simple=simple[-1]))
    if editor is not None:
        editor["fields"] = final
        return
    # Prompt roles do not change the classification destination of an existing slot.
    route = slot.get("role", "solo")
    check(slot.get("category") or route in template.get("routes", {}),
          f"Template {template_id}: no category for role {role}; add routes.{role} or the slot's category")
    category = component(slot.get("category") or template["routes"][route])
    if category != UNCLASSIFIED:
        categories = {c["id"] for c in read(rules)["files_category"] if not c.get("hold")}
        check(category.removesuffix("_perform") in categories, f"Unknown classifier category: {category}")
    stem = component(slot["name"])
    return {"owner": owner, "folder": folder["name"], "template": template_id, "slot": request["slot"],
            "bindings": [{"id": k, "role": r, "emotion": e} for k, r, e, _ in bindings],
            "presetActors": len(preset_actors) if not bindings else 0,
            "seed": seed, **final, "simple": simple, "details": details, "loras": loras,
            "unresolved": {key: value for key, value in authored.items() if final[key] != value},
            "folderPath": str(work), "category": category, "name": stem, "baseLayout": base_layout(template, slot),
            "stage": stage, "workflow": workflow_name, "family": model}, profile, template


def graph_for(plan, profile, *, read_only=False):
    """The stage workflow with the generator's text filled in: its $keywords$, the folder's character LoRAs on its LoRA
    loader, its own input patches (inputs: { node: { field: value } }), cut down to what its image output needs."""
    path, _ = workflow_path(profile, read_only=read_only)
    graph = load_graph(path)
    def inputs(node):
        check(str(node) in graph, f"Workflow {plan['workflow']}: no node {node}")
        return graph[str(node)]["inputs"]
    for node, fields in profile.get("inputs", {}).items():
        for field, value in fields.items():
            check(field in inputs(node), f"Workflow {plan['workflow']}: node {node} has no input {field}")
            inputs(node)[field] = value
    workflow_modes.configure(graph, profile.get("modes", {}).get(plan["stage"], {}))
    analysis = analyze_workflow({**profile, "stage": plan["stage"]}, graph)
    plan["warnings"] = [f"{plan['workflow']} lacks ${k}$" for k in analysis["missing"]]
    character_loader = analysis["characterLoraNode"]
    if plan["loras"]:
        if character_loader:
            loader = inputs(character_loader)
            for lora in plan["loras"]:
                index = 1
                while f"lora_{index}" in loader:
                    index += 1
                loader[f"lora_{index}"] = {"on": True, "lora": lora, "strength": 1.0}
        else:
            plan["warnings"].append(f"{plan['workflow']} has no usable character LoRA loader")
    values = {"composition": plan["composition"], "location": plan["location"], "scene": plan["scene"],
              "actions": plan["action"], "actors_simple": ", ".join(plan["simple"]),
              "actors_complex": "||".join(plan["details"]), "negative": plan["negative"], "seed": str(plan["seed"])}
    output = analysis["output"]
    check(output, f"Workflow {plan['workflow']}: " + "; ".join(analysis["warnings"][:1] or ["no image output"]))
    used = {}
    def visit(node):
        if node in used:
            return
        used[node] = graph[node]
        for field, value in inputs(node).items():
            if isinstance(value, list) and len(value) == 2 and isinstance(value[0], str) and value[0] in graph:
                visit(value[0])
            elif isinstance(value, str) and PLACEHOLDER.search(value):
                # unknown $names$ stay as written; empty fields leave no ", ," runs behind
                text = PLACEHOLDER.sub(lambda m: values.get(m[1], m[0]), value)
                text = re.sub(r",(\s*,)+", ",", text)
                inputs(node)[field] = text.lstrip(", ") if PLACEHOLDER.match(value) else text
    visit(output)
    apply_base_layout(used, plan)
    # Pose may only condition on prompt 1. Evaluate the other requested text
    # outputs too, without pulling their downstream samplers into the job.
    for capture in profile.get("captures", []):
        check(capture["node"] in graph, f"Missing captured node {capture['node']}")
        visit(capture["node"])
    if plan["loras"] and character_loader and character_loader not in used:
        plan["warnings"].append(f"Character LoRA loader {character_loader} is disconnected from output {output}")
    scene_loader = analysis["sceneLoraNode"]
    if profile.get("sceneLoraNode") and scene_loader and scene_loader not in used:
        plan["warnings"].append(f"Scene/action/composition LoRA loader {scene_loader} is disconnected from output {output}")
    return used, output


def text_value(graph, ref, index=0):
    """The text a node gives at one output, for the text nodes of the workflows (the prompt panel's "as sent" text).
    A node it does not know reads as [node id: class]."""
    node = graph.get(str(ref))
    if node is None:
        return f"[missing node {ref}]"
    kind, inputs = node.get("class_type", ""), node.get("inputs", {})

    def value(field):
        raw = inputs.get(field, "")
        if isinstance(raw, list) and len(raw) == 2 and isinstance(raw[0], str):
            result = text_value(graph, raw[0], raw[1])
            return ", ".join(result) if isinstance(result, list) else result
        return raw if isinstance(raw, str) else str(raw)

    def delimiter():
        text = value("delimiter")
        return "\n" if text == "\\n" else text

    if kind in ("Textbox", "CLIPTextEncode", "PrimitiveString", "PrimitiveStringMultiline"):
        return value("text") if "text" in inputs else value("value")
    if kind == "ttN text7BOX_concat":
        texts = [value(f"text{n}") for n in range(1, 8)]
        return [*texts, delimiter().join(t for t in texts if t)][index]
    if kind == "ttN text3BOX_3WAYconcat":
        a, b, c = (value(f"text{n}") for n in range(1, 4))
        d = delimiter()
        return [a, b, c, d.join([a, b]), d.join([a, c]), d.join([b, c]), d.join([a, b, c])][index]
    if kind == "StringOutputList":
        raw = inputs.get("values", "")
        text = text_value(graph, raw[0], raw[1]) if isinstance(raw, list) else str(raw)
        text = ", ".join(text) if isinstance(text, list) else text
        return [part.strip() for part in text.rstrip().split(value("separator").encode().decode("unicode_escape"))]
    if kind == "StringListToString":
        raw = inputs.get("string_list", [])
        parts = text_value(graph, raw[0], raw[1]) if isinstance(raw, list) and len(raw) == 2 else []
        join = value("join_with")
        return ("\n" if join == "\\n" else join).join(parts if isinstance(parts, list) else [parts])
    if kind == "Power Prompt (rgthree)":
        return value("prompt")
    return f"[node {ref}: {kind}]"


def sampler_prompts(graph):
    """The positive and negative text of every sampler, as the workflow builds it from the filled-in inputs."""
    found = {}
    for node_id, node in graph.items():
        if "Sampler" not in node.get("class_type", ""):
            continue
        for field in ("positive", "negative"):
            link = node.get("inputs", {}).get(field)
            if not (isinstance(link, list) and len(link) == 2):
                continue
            key = (field, str(link[0]))
            if key not in found:
                cond = graph.get(str(link[0]), {})
                text_field = "prompt" if "prompt" in cond.get("inputs", {}) else "text"
                raw = cond.get("inputs", {}).get(text_field, "")
                text = text_value(graph, raw[0], raw[1]) if isinstance(raw, list) else str(raw)
                found[key] = {"field": field, "node": str(link[0]), "class": cond.get("class_type", ""), "samplers": [],
                              "text": ", ".join(text) if isinstance(text, list) else text}
            found[key]["samplers"].append(node_id)
    return sorted(found.values(), key=lambda item: (item["field"] != "positive", int(item["samplers"][0]) if item["samplers"][0].isdigit() else 0))


def validation_error(body):
    """Put ComfyUI's specific node failure before its generic validation summary."""
    try:
        response = json.loads(body)
    except ValueError:
        return body
    if not isinstance(response, dict):
        return body
    details = []
    nodes = response.get("node_errors")
    for key, node in nodes.items() if isinstance(nodes, dict) else ():
        if not isinstance(node, dict):
            continue
        for problem in node.get("errors") or []:
            if isinstance(problem, dict):
                reason = " — ".join(str(problem[k]) for k in ("message", "details") if problem.get(k))
                if reason:
                    details.append(f"Node {key} ({node.get('class_type') or 'unknown'}): {reason}")
    if details:
        return "\n".join(details)
    error = response.get("error")
    if isinstance(error, dict):
        return " — ".join(str(error[k]) for k in ("message", "details") if error.get(k)) or body
    return body


def http(url, payload=None):
    req = Request(url, data=json.dumps(payload).encode() if payload is not None else None,
                  headers={"Content-Type": "application/json"})
    try:
        with urlopen(req, timeout=60) as response:
            return response.read()
    except HTTPError as error:
        body = error.read(65536).decode(errors="replace")
        raise ValueError(f"ComfyUI HTTP {error.code}: {validation_error(body)}") from error


def render_comfy(url, graph, output, probes):
    url = url.rstrip("/")
    check(urlsplit(url).scheme in ("http", "https"), "Invalid ComfyUI URL")
    job = json.loads(http(url + "/prompt", {"prompt": graph, "client_id": str(uuid.uuid4())}))["prompt_id"]
    deadline = time.monotonic() + 1200
    while time.monotonic() < deadline:
        history = json.loads(http(url + "/history/" + job)).get(job)
        if history:
            if history.get("status", {}).get("status_str") == "error":
                messages = history["status"].get("messages", [])
                for event, info in reversed(messages):
                    if event == "execution_error":
                        reason = info.get("exception_message") or info.get("exception_type") or "Execution failed"
                        raise ValueError(f"ComfyUI node {info.get('node_id')} ({info.get('node_type')}): {reason}\nJob {job}")
                raise ValueError(f"ComfyUI job {job} failed: {messages}")
            images = history.get("outputs", {}).get(output, {}).get("images", [])
            if len(images) != 1:
                hint = ("Check the selected output node." if not images else
                        "Check the batch size and whether a prompt node returns a list of separate values.")
                raise ValueError(f"ComfyUI output {output} returned {len(images)} images. Expected exactly one. {hint}\nJob {job}")
            data = http(url + "/view?" + urlencode({k: images[0][k] for k in ("filename", "subfolder", "type")}))
            check(data.startswith(b"\x89PNG\r\n\x1a\n"), "Workflow must return a PNG")
            return data, job, workflow_modes.read_captures(history["outputs"], probes)
        time.sleep(0.5)
    raise TimeoutError(f"Timed out waiting for ComfyUI job {job}")


def publish(folder, stem, image):
    folder.mkdir(parents=True, exist_ok=True)
    with tempfile.NamedTemporaryFile(dir=folder, suffix=".tmp", delete=False) as stream:
        temp = Path(stream.name)
        try:
            stream.write(image)
        except BaseException:
            stream.close()
            temp.unlink(missing_ok=True)
            raise
    try:
        n = 1
        while True:
            path = folder / f"{stem}_{n}.png"
            try:
                temp.rename(path)  # Windows rename never replaces an existing destination.
                return path
            except FileExistsError:
                n += 1
    finally:
        temp.unlink(missing_ok=True)


def available_classifier_routes(cfg):
    _, rules_path = paths(cfg)
    try:
        return classifier_routes(read(rules_path))
    except (OSError, ValueError, AttributeError, KeyError, TypeError, StopIteration):
        return {}


def preview_draft(request):
    """Resolve a definition with a fresh instance. Never publish, update entries, or replace stored previews."""
    cfg, folder = request["config"], request["folder"]
    original = folder.get("config") or {}
    partners = {key: request[key] for key in ("partner", "extraPartner") if request.get(key)}
    config = {"version": 3, "character": original.get("character", ""), "loras": original.get("loras", {}),
              "templates": {"draft": {"type": "draft", "promptDefaults": partners}}}
    isolated = {**request, "template": "draft", "folder": {**folder, "config": config},
                "config": {**cfg, "templates": {"draft": request["definition"]}}}
    draft = {"choices": [], "sent": [], "warnings": []}
    plan, profile, _ = prepare(isolated, draft=draft)
    plan.update(draft)
    if not plan["workflow"]:
        return plan
    try:
        check(profile.get("provider", "comfy") == "comfy", "Unsupported provider")
        graph, output = graph_for(plan, profile, read_only=True)
        plan["sent"] = sampler_prompts(graph)
    except (KeyError, ValueError, OSError) as exc:
        if request["mode"] == "draftGenerate":
            raise
        plan["warnings"].append(str(exc))
        return plan
    if request["mode"] == "draftGenerate":
        # Avoid permanent ComfyUI SaveImage outputs, including when testing the full stage.
        for node_id in image_outputs(graph):
            images = graph[node_id]["inputs"].get("images")
            check(images is not None, f"Output {node_id} cannot be converted to a temporary preview")
            graph[node_id] = {"class_type": "PreviewImage", "inputs": {"images": images}}
        probes = workflow_modes.add_captures(graph, profile.get("captures", []))
        image, plan["promptId"], plan["prompts"] = render_comfy(cfg["endpoint"], graph, output, probes)
        plan["image"] = "data:image/png;base64," + base64.b64encode(image).decode("ascii")
    return plan


def run(request):
    mode = request["mode"]
    cfg = request["config"]
    if mode in ("draftPreview", "draftGenerate"):
        return preview_draft(request)
    if mode == "promptEditor":
        model = {}
        try:
            prepare(request, model)
        except (KeyError, ValueError, OSError) as exc:
            if not model:
                raise
            model["error"] = str(exc)
        return model
    if mode == "promptCatalog":
        return scene_rules.catalog(sources(cfg)[1])
    if mode == "imagePrompts":
        preview = "preview" in request
        root = (Path(request["dataDir"]) / "previews" if preview else Path(cfg["root"])).resolve()
        path = (root / request["preview" if preview else "path"]).resolve()
        check(path.is_relative_to(root) and path.is_file(), "Image unavailable")
        return {"record": png_prompts.extract(path.read_bytes()) if path.suffix.lower() == ".png" else None}
    if mode == "scan":
        return scan(cfg, request["dataDir"])
    if mode == "describe":
        return describe(cfg, request["path"], request["dataDir"])
    if mode == "saveConfig":
        return save_config(cfg, request["name"], request["folderConfig"])
    if mode == "removeConfig":
        remove_config(cfg, request["path"])
        return {}
    if mode == "addEntry":
        return page_entry(request["folder"]["name"], add_entry(cfg, request))
    if mode == "rerollEntry":
        return set_entry_seed(cfg, request, new_seed())
    if mode == "setEntrySeed":
        return set_entry_seed(cfg, request, request.get("seed"))
    if mode == "deleteEntry":
        return delete_entry(cfg, request)
    if mode == "workflows":
        return analyze_all(cfg)
    if mode == "classifierRoutes":
        return available_classifier_routes(cfg)
    if mode == "inspectSDStudio":
        result = import_presets(request.get("files"), available_classifier_routes(cfg))
        if not result["routes"]:
            result["warnings"].append("Classifier rules are unavailable. You can still import unclassified slots.")
        return result
    if mode == "inspectWorkflow":
        graph = load_graph(request["source"])
        entry = request.get("entry", {})
        selected = {field: entry[field] for field, candidates in (("output", graph), ("sceneLoraNode", scene_lora_loaders(graph)),
                    ("characterLoraNode", lora_loaders(graph))) if entry.get(field) and str(entry[field]) in candidates}
        return analyze_workflow({"stage": entry.get("stage", "full"), **selected}, graph)
    if mode == "importWorkflow":
        return import_workflow(cfg, request)
    if mode == "removeWorkflow":
        return remove_workflow(cfg, request)
    # inspect builds the prompt of a stage; pose and quick render the slot's preview, full renders into the folder
    check(mode in ("inspect", *STAGES), "Unknown operation")
    stage = request.get("stage", "full") if mode == "inspect" else mode
    # Only full renders use image entries. Full prompt inspection can use an existing entry's seed.
    entry = None
    if stage == "full":
        if request.get("entry"):
            entry = find_entry(read_entries(entry_folder(cfg, request)), request["entry"])
            check(entry["template"] == request["template"] and entry["slot"] == request["slot"], "The image entry belongs to another slot")
        elif mode == "full":
            entry = add_entry(cfg, request, persist=False)
    request = {**request, "stage": stage, **({"seed": entry["seed"]} if entry is not None else {})}
    plan, profile, template = prepare(request)
    check(profile.get("provider", "comfy") == "comfy", "Unsupported provider")
    graph, output = graph_for(plan, profile)
    probes = workflow_modes.add_captures(graph, profile.get("captures", []))
    plan["graphHash"] = hashlib.sha256(json.dumps(graph, sort_keys=True).encode()).hexdigest()
    plan["entry"] = entry["id"] if entry else None
    if mode == "inspect":
        plan["sent"] = sampler_prompts(graph)
        return plan
    image, plan["promptId"], plan["prompts"] = render_comfy(cfg["endpoint"], graph, output, probes)
    if probes:
        image = png_prompts.embed(image, {key: plan[key] for key in ("stage", "workflow", "seed", "prompts")})
    data_dir = Path(request["dataDir"])
    work = Path(plan["folderPath"]).resolve()
    plan["mode"] = mode
    if mode != "full":
        plan["preview"] = save_preview(data_dir, plan, image)
        plan["path"] = str(data_dir / "previews" / plan["preview"]["file"])
    else:
        (work / WORK_MARKER).touch(exist_ok=True)
        folder = work if plan["category"] == UNCLASSIFIED else work / plan["category"]
        check(folder == work or folder.resolve().parent == work, "Category points outside work folder")
        path = publish(folder, plan["name"], image)
        plan["path"] = str(path)
        # the entry's image is this render now; its earlier file goes
        entries = read_entries(work)
        stored = next((other for other in entries if other["id"] == entry["id"]), None)
        if stored is None:
            stored = entry
            entries.append(stored)
        previous = stored["path"]
        stored.update(path=path.relative_to(work).as_posix(), imageSeed=plan["seed"], time=time.strftime("%Y-%m-%dT%H:%M:%S"),
                      promptId=plan["promptId"])
        try:
            write_entries(work, entries)
            if previous and previous != stored["path"]:
                (work / previous).unlink(missing_ok=True)
        except OSError as error:
            plan["warning"] = f"Image saved; {OUTPUTS_FILE} could not be written: {error}"
        plan["entryData"] = page_entry(plan["folder"], {**stored, "mtime": int(path.stat().st_mtime)})
    records = data_dir / "history"
    try:
        records.mkdir(parents=True, exist_ok=True)
        (records / (uuid.uuid4().hex + ".json")).write_text(json.dumps(plan, ensure_ascii=False, indent=2), encoding="utf8")
    except OSError as error:
        plan["warning"] = f"Image saved; history could not be written: {error}"
    return plan


if __name__ == "__main__":
    try:
        print(json.dumps(run(json.loads(sys.stdin.buffer.read().decode("utf-8-sig")))))
    except Exception as error:
        print(f"{type(error).__name__}: {error}", file=sys.stderr)
        sys.exit(1)
