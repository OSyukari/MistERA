"""Sparse folder-template and slot edits. No defaults are written into shared templates."""
import re


FIELDS = ("action", "composition", "location", "scene", "negative")
STATES = ("support", "clothed", "naked")


def validate(entry, where):
    def require(ok, name):
        if not ok:
            raise ValueError(f"{where}invalid prompt setting {name}")

    def mapping(value, name, expected):
        require(isinstance(value, dict) and all(isinstance(k, str) and k.strip() and type(v) is expected
                                                for k, v in value.items()), name)

    slots = entry.get("slotPrompts", {})
    mapping(slots, "slotPrompts", dict)
    require(all(re.fullmatch(r"0|[1-9][0-9]*", k) for k in slots), "slot index")
    for layer in [entry.get("promptDefaults", {}), *slots.values()]:
        require(isinstance(layer, dict), "promptDefaults")
        for name in ("actionId", "optionAction", "appendAction", "partner", "extraPartner"):
            require(isinstance(layer.get(name, ""), str), name)
        require(layer.get("role", "solo") in ("solo", "receiver", "performer"), "role")
        require(type(layer.get("group", False)) is bool, "group")
        require(type(layer.get("sceneRules", False)) is bool, "sceneRules")
        mapping(layer.get("options", {}), "options", str)
        mapping(layer.get("fields", {}), "fields", str)
        require(all(k in FIELDS for k in layer.get("fields", {})), "fields")
        mapping(layer.get("flags", {}), "flags", bool)
        mapping(layer.get("actors", {}), "actors", dict)
        for index, actor in layer.get("actors", {}).items():
            require(index.isdecimal(), "actor index")
            require(actor.get("state", "clothed") in STATES, "actor state")
            require(actor.get("role", "auto") in ("auto", "performer", "receiver", "solo", "binding"), "actor role")
            for key in ("emotion", "extra", "prompt", "binding"):
                require(isinstance(actor.get(key, ""), str), key)
            for key in ("tags", "flags", "groups"):
                mapping(actor.get(key, {}), key, bool)


def merge(base, layer):
    """The closest explicit value wins, including false and empty text."""
    result = dict(base)
    for key, value in layer.items():
        if isinstance(value, dict):
            result[key] = merge(base.get(key, {}), value)
        else:
            result[key] = value
    return result


def effective(entry, index, slot, defaults=None):
    result = {"actionId": "", "options": {}, "role": "solo", "group": False}
    authored = {key: slot[key] for key in ("options", "role", "group") if key in slot}
    if "action" in slot:
        authored["actionId"] = slot["action"]
    for layer in (defaults or {}, authored, slot.get("prompt", {}), entry.get("promptDefaults", {}),
                  entry.get("slotPrompts", {}).get(str(index), {})):
        selected = layer.get("actionId", result["actionId"])
        if selected != result["actionId"]:
            result["options"] = {}
        if layer.get("optionAction", selected) != selected:
            layer = {k: v for k, v in layer.items() if k != "options"}
        result = merge(result, layer)
    return result


def apply_flags(values, flags):
    return list(dict.fromkeys([tag for tag in values if flags.get(tag, True)] +
                              [tag for tag, on in flags.items() if on]))


def actor_options(edits, index, emotions, emotion):
    actor = edits.get("actors", {}).get(str(index), {})
    emotion = actor.get("emotion", emotion)
    # A state chip such as sleeping carries the full configured emotion overlay.
    # Expand these implications after merging so a slot can undo a template choice.
    flags = actor.get("flags", {})
    implied = {}
    for tag, on in flags.items():
        effect = emotions.get(tag, {})
        if tag in effect.get("actorTags", []):
            if on:
                implied.update(dict.fromkeys(effect["actorTags"], True))
                implied.update(dict.fromkeys(effect.get("removeActorTags", []), False))
            elif tag == emotion:
                emotion = "none"
    return {**actor, "flags": {**implied, **flags}}, emotion


def set_tags(tags, overrides, add=True):
    by_key = {tag.casefold(): on for tag, on in overrides.items()}
    result = [tag for tag in tags if by_key.get(tag.casefold(), True)]
    if add:
        present = {tag.casefold() for tag in result}
        result.extend(tag for tag, on in overrides.items() if on and tag.casefold() not in present)
    return result
