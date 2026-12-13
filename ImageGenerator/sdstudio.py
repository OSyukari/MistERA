"""Convert SDStudio scene presets to a single ImageGenerator template."""

from collections import Counter, defaultdict
import json
from pathlib import Path
import re


UNCLASSIFIED = "unclassified"
SCENE_TAGS = set("pov|pov crotch|pov hands|pov feet|solo focus|hetero|1boy|1girl|from above|from below|straight-on|upper body|lower body|close-up|on bed|against wall|x-ray|cross-section".split("|"))
EXPRESSION_TAGS = set((":o|:d|:p|:q|ahegao|annoyed|aroused|blush|blushing|cheek bulge|clenched teeth|closed eyes|closed mouth|"
                       "confused|disgust|drooling|doyagao|embarrassed|expressionless|frown|full-face blush|furrowed brow|gagging|"
                       "glaring|half-closed eye|half-closed eyes|happy|heart-shaped pupils|heavy breathing|jitome|licking lips|"
                       "light smile|narrowed eyes|naughty face|nervous|no eyes|one eye closed|open mouth|parted lips|penis awe|"
                       "puffy cheeks|raised eyebrows|rolling eyes|saliva|seductive smile|smile|smug|tearing up|tongue|tongue out|"
                       "torogao|wavy mouth|wink").split("|"))


def classifier_routes(rules):
    if not isinstance(rules, dict) or not rules.get("files_category"):
        return {}
    routes = defaultdict(set)
    for category in rules["files_category"]:
        if category.get("hold"):
            continue
        folder = category["id"]
        for rule in rules[category.get("nameSet", "file_names")]:
            stem = next(iter(rule))
            if (rule.get("onlyInCategories") and folder not in rule["onlyInCategories"]
                    or category.get("allowedNames") and stem not in category["allowedNames"]):
                continue
            variants = [*rule.get("hasVariants", [])]
            if rule.get("defaultVariant"):
                variants.append(rule["defaultVariant"])
            if category.get("allowedVariants") is not None:
                variants = [variant for variant in variants if variant in category["allowedVariants"]]
            stems = {stem, *(f"{stem}_{variant}" for variant in variants)}
            routes[folder].update(stems)
            if rule.get("isperform"):
                routes[folder + "_perform"].update(stems)
    return {folder: sorted(stems) for folder, stems in sorted(routes.items())}


def match_tags(slot):
    """Use authored cues shared by every choice in a group, without mixing alternatives or negatives."""
    def tags(prompts):
        return {tag.strip().casefold() for prompt in prompts for tag in prompt.split(",") if tag.strip()}

    evidence = tags(slot.get("actorPrompts", []))
    for group in slot["promptGroups"]:
        alternatives = [tags([*choice.get("actors", []), *(choice.get(field, "") for field in ("scene", "action", "expression"))])
                        for choice in group]
        evidence.update(set.intersection(*alternatives))
    return sorted(evidence)


def plain_tags(prompt, fragments, missing, stack=(), appearance=None):
    def expand(match):
        ref = match[1]
        if ref in stack or ref not in fragments:
            missing.add(ref)
            return ""
        tags = plain_tags(fragments[ref], fragments, missing, (*stack, ref))
        if appearance is not None and ref.rsplit(".", 1)[-1] in {"eyes", "clothed"}:
            appearance.extend(tags)
            return ""
        return ", ".join(tags)

    text = re.sub(r"<([^<>]+)>", expand, prompt)
    text = re.sub(r"(?<=[}\]])\s+(?=[{\[])", ", ", text)
    text = re.sub(r"[{}\[\]]", "", text)
    return list(dict.fromkeys(" ".join(tag.split()) for tag in text.split(",") if tag.strip()))


def character_prompts(values):
    if isinstance(values, str):
        return [values] if values.strip() else []
    if isinstance(values, dict):
        if values.get("enabled") is False:
            return []
        for key in ("prompt", "characterPrompt", "positive"):
            if isinstance(values.get(key), str) and values[key].strip():
                return [values[key]]
        return []
    if isinstance(values, list):
        return [text for value in values for text in character_prompts(value)]
    return []


def library_fragments(libraries):
    return {f"{name}.{piece['name']}": piece["prompt"] for name, library in libraries.items()
            for piece in library.get("pieces", []) if isinstance(piece.get("prompt"), str)}


def convert_slot(scene, fragments, missing):
    def actor_text(values):
        return [text for prompt in character_prompts(values) if (text := ", ".join(plain_tags(prompt, fragments, missing)))]

    actors = actor_text(scene.get("sceneCharacterPrompts")) if scene.get("useSceneCharacterPrompts", True) else []
    actors = actors or actor_text(scene.get("characterMiddlePrompt")) or actor_text(scene.get("mains"))
    slot = {"actorPrompts": actors} if actors else {}
    groups = []
    for group in scene.get("slots", []):
        choices = []
        for option in group:
            if not option.get("enabled", True):
                continue
            fields = defaultdict(list)
            for tag in plain_tags(option.get("prompt", ""), fragments, missing, appearance=fields["appearance"]):
                lower = tag.casefold()
                field = "expression" if lower in EXPRESSION_TAGS or lower.startswith("looking ") else "scene" if lower in SCENE_TAGS else "action"
                fields[field].append(tag)
            choice = {field: ", ".join(tags) for field, tags in fields.items() if tags}
            if embedded := actor_text(option.get("characterPrompts")):
                choice["actors"] = embedded
            choices.append(choice)
        if any(choices):
            groups.append(choices)
    slot["promptGroups"] = groups
    if isinstance(scene.get("sceneUC"), str) and scene["sceneUC"].strip():
        slot["negative"] = ", ".join(plain_tags(scene["sceneUC"], fragments, missing))
    return slot


def import_presets(files, routes):
    if not isinstance(files, list) or not files or not all(isinstance(path, str) and path for path in files):
        raise ValueError("Select one or more SDStudio preset JSON files")
    presets, libraries = [], {}
    for filename in dict.fromkeys(files):
        path = Path(filename)
        try:
            with path.open(encoding="utf-8-sig") as stream:
                data = json.load(stream)
        except (OSError, ValueError) as error:
            raise ValueError(f"{path.name}: {error}") from error
        if not isinstance(data, dict):
            raise ValueError(f"{path.name}: expected an SDStudio preset or prompt library")
        if isinstance(data.get("scenes"), dict) and data["scenes"]:
            presets.append((path, data))
        elif isinstance(data.get("name"), str) and isinstance(data.get("pieces"), list):
            libraries[data["name"]] = data
        else:
            raise ValueError(f"{path.name}: no SDStudio scenes or prompt library found")
    if not presets:
        raise ValueError("Select a preset with scenes along with any prompt library files")

    slots, review, missing = [], [], set()
    for path, preset in presets:
        fragments = library_fragments({**libraries, **preset.get("library", {})})
        for scene_id, scene in preset["scenes"].items():
            if not isinstance(scene, dict):
                raise ValueError(f"{path.name}: scene {scene_id!r} must be an object")
            label = scene.get("name") or scene_id
            try:
                slot = convert_slot(scene, fragments, missing)
            except (AttributeError, TypeError) as error:
                raise ValueError(f"{path.name}: invalid prompt data in scene {label!r}") from error
            stem = re.sub(r"[^\w]+", "_", label.casefold()).strip("_")[:72]
            slot.update(displayName=label, category=UNCLASSIFIED, name=f"scene_{stem}" if stem else "scene")
            authored = slot.get("actorPrompts") or any(all(choice.get("actors") for choice in group) for group in slot["promptGroups"])
            mixed = not authored and any(choice.get("actors") for group in slot["promptGroups"] for choice in group)
            review.append({"source": path.name, "sceneName": label, "matchTags": match_tags(slot),
                           "actor": "Preset" if authored else "Varies by seed" if mixed else "Optional CharacterDB actor"})
            slots.append(slot)
    repeats = Counter(slot["displayName"] for slot in slots)
    for slot, row in zip(slots, review):
        if repeats[slot["displayName"]] > 1:
            slot["displayName"] += f" ({Path(row['source']).stem})"
    name = (presets[0][1].get("name") or presets[0][0].stem) if len(presets) == 1 else "SDStudio import"
    warnings = ["Unresolved prompt fragments: " + ", ".join(sorted(missing))] if missing else []
    if any(scene.get("resolution") == "landscape" for _, preset in presets for scene in preset["scenes"].values()):
        warnings.append("The selected workflows control image dimensions, including for landscape scenes.")
    return {"name": name, "template": {"manual": True, "actorOptional": True, "state": "naked", "slots": slots},
            "review": review, "routes": routes, "warnings": warnings}
