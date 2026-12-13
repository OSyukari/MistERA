"""Desktop edits to the same action packages consumed by the MistEra Comfy nodes."""

from copy import deepcopy
import re

from mistera_action_selector.action_data import resolve_action_data
from mistera_action_selector.actor_package import (
    _body_context, _rebuild, _tags, character_prompts, set_template, template_text,
)
from mistera_action_selector.characters import apply_action
from mistera_action_selector.nodes import load_catalog, validate_choices
from mistera_action_selector.roles import resolve_roles
from mistera_action_selector.scene_context import build_scene_context, render_composition


DERIVATIONS = ("prompt_derived_tags", "prompt_pair_derived_tags")


def _derived(rules):
    return {tag for name in DERIVATIONS for rule in rules.get(name) or [] for tag in rule.get("add", [])}


def catalog(rules_path):
    source = load_catalog(rules_path)
    rules = source["scene_rules"]
    derived = _derived(rules)
    tags = derived.union(rules["scene_pair_prompts"])

    def collect(node, slots=()):
        tags.update(node.get("actionTags", []))
        for key in ("all", "any", "none"):
            for clause in node.get(key) or []:
                for term in clause.split("|"):
                    name, sep, value = term.strip().partition(":")
                    if sep and name in slots:
                        name = value
                    elif sep:
                        continue  # A side predicate or count, not an editable action tag.
                    for tag in name.split("&"):
                        if tag.strip().lstrip("!"):
                            tags.add(tag.strip().lstrip("!"))
        for key in ("actions", "children", "anyOf", "pick"):
            for child in node.get(key) or []:
                collect(child, slots)
        for choices in node.get("options", {}).values():
            for choice in choices:
                collect(choice, slots)

    for rule in source["action_rules"].values():
        collect(rule, {action["id"] for action in rule["actions"]})
    for name in DERIVATIONS:
        for rule in rules.get(name) or []:
            collect(rule)
    for name in ("prompt_composition_rules", "prompt_pair_rules"):
        collect(rules.get(name) or {})
    return {"actions": source["action_groups"], "options": source["registry"],
            "groups": source["prompt_actor_groups"], "tags": sorted(tags), "derived": sorted(derived)}


def select(rules_path, action_id, options, defaults, seed):
    source = load_catalog(rules_path)
    if action_id not in source["action_groups"]:
        raise ValueError(f"Unknown action {action_id!r}")
    groups = source["action_groups"][action_id]
    defaults = {k: v for k, v in defaults.items() if k in groups and v in groups[k]}
    validate_choices(options, groups, f"action {action_id}")
    choices = {key: options[key] if options.get(key, "auto") != "auto" else defaults.get(key, "auto")
               for key in groups}
    return resolve_action_data(source["action_rules"][action_id], choices, source["prompt_actor_groups"],
                               seed, scene_rules=source["scene_rules"])


def manual(rules_path, seed):
    """Supply a scene context without pretending a free-text slot has a configured action."""
    catalog = load_catalog(rules_path)
    return {"version": 1, "seed": seed, "scene_rules": catalog["scene_rules"],
            "role_body_groups": catalog["prompt_actor_groups"], "actor_action_tags": {},
            "actor_requests": {}, "bindings": {}, "node_role_mode": "logical",
            "prompt_template": "", "resolved_prompt": "", "action_tags": []}


def _override(values, changes):
    removed = {tag.casefold() for tag, on in changes.items() if not on}
    return list(dict.fromkeys(tag for tag in [*values, *(tag for tag, on in changes.items() if on)]
                              if tag.casefold() not in removed))


def _scene_flags(data, changes):
    # Derived values are normally stripped from raw inputs and recomputed.
    # A manual choice takes ownership of just that value for this package.
    chosen = {key.casefold() for key in changes}
    for name in DERIVATIONS:
        for rule in data["scene_rules"].get(name) or []:
            rule["add"] = [tag for tag in rule.get("add", []) if tag.casefold() not in chosen]
    for key in ("action_tags", "root_action_tags"):
        data[key] = _override(data.get(key, []), changes)
    for alias, tags in data["actor_action_tags"].items():
        data["actor_action_tags"][alias] = _override(tags, changes)


def _suppress(record, disabled):
    """An inherited root flag or shared role token can still be present for other actors."""
    if not disabled:
        return
    for groups in record.get("optional_prompts", {}).values():
        for group, rules in groups.items():
            if group in disabled:
                groups[group] = []
                continue
            for rule in rules:
                # Evaluate references to disabled facts as absent while leaving
                # all other predicates for the node's branch-local evaluation.
                for key in ("requireActorTags", "requireAnyActorTags", "excludeActorTags"):
                    terms = rule.get(key, [])
                    if not any(t.lstrip("!") in disabled for t in terms):
                        continue
                    remaining = [t for t in terms if t.lstrip("!") not in disabled]
                    positive = any(t in disabled for t in terms)
                    negative = any(t.startswith("!") and t[1:] in disabled for t in terms)
                    if ((key == "requireActorTags" and positive) or (key == "excludeActorTags" and negative)
                            or (key == "requireAnyActorTags" and not negative and not remaining)):
                        rule["prompts"] = []
                    rule[key] = [] if key == "requireAnyActorTags" and negative else remaining


def _groups(data, actor, text):
    return _body_context(data, actor, text)[2]({})


def edit(data, scene_flags, actor_settings, seed):
    """Apply edits after all registrations. Never modify the caller's records or config."""
    info = {"tags": _override([], scene_flags), "derived": [], "rules": [], "actors": [],
            "options": {}, "diagnostics": []}
    if data is None:
        for item in actor_settings:
            groups = _override([], item.get("groups", {}))
            info["actors"].append({"flags": _override(info["tags"], item.get("flags", {})),
                                   "groups": groups, "mainGroups": groups})
        return None, info

    data = deepcopy(data)
    data["seed"] = seed
    derived = _derived(data["scene_rules"])
    if scene_flags:
        _scene_flags(data, scene_flags)
    actors = data["actor_registrations"]
    for i, item in enumerate(actor_settings):
        record = actors[str(i)]["record"]
        flags = item.get("flags", {})
        record["actor_tags"] = _override(record.get("actor_tags", []), flags)
        _suppress(record, {k for table in (flags, item.get("groups", {})) for k, on in table.items() if not on})
    _rebuild(data)
    context = build_scene_context(data)
    render_composition(data, context)
    # Resolve on a copy because the shared Scene Builder will evaluate the
    # original option tokens itself when rendering the final action.
    resolved = deepcopy(data)
    resolved["scene_context"] = context
    resolve_roles(resolved, preserve_empty_roles=True)
    tags = list(dict.fromkeys([*context["tags"], *(t for pair in context["pairs"] for t in pair["tags"])]))
    info.update(tags=tags, derived=[tag for tag in tags if tag in derived], rules=context["applied_rules"],
                options={choice["group"]: choice["id"] for choice in resolved["resolved_options"]},
                diagnostics=context["diagnostics"])
    for i, item in enumerate(actor_settings):
        actor = actors[str(i)]
        requested = item.get("groups", {})
        main = _groups(data, actor, template_text(data))
        actual = _groups(data, actor, resolved["resolved_prompt"])
        for group, enabled in requested.items():
            if enabled and group not in actual:
                if not re.fullmatch(r"[\w-]+", group):
                    raise ValueError(f"Invalid actor group {group!r}")
                # A role can contain multiple people. This alias targets just
                # this registration and leaves doer/receiver membership alone.
                alias = f"generatorActor{i}"
                if alias not in actor["roles"]:
                    actor["roles"].append(alias)
                set_template(data, ", ".join(filter(None, (template_text(data), f"${alias}.{group}$"))))
        flags = _override(sorted(_tags(data, actor)), item.get("flags", {}))
        info["actors"].append({"flags": flags, "groups": _override(actual, requested),
                               "mainGroups": _override(main, requested)})
    return data, info


def prompts(data, record, index, actor_settings_item):
    """Return support, naked and clothed prompts before emotion text is appended."""
    changes = actor_settings_item.get("flags", {})
    requested = actor_settings_item.get("groups", {})
    if data is not None and not changes and not requested:
        return character_prompts(data, record, str(index))
    actor = data["actor_registrations"][str(index)] if data is not None else None
    flags = sorted(_tags(data, actor)) if actor else record.get("actor_tags", [])
    groups = _groups(data, actor, template_text(data)) if actor else []
    # Pass the effective per-registration facts to the node's guard evaluator.
    effective = dict(record, actor_tags=_override(flags, changes))
    package = {"version": 1, "bindings": {}, "actor_requests": {"main": _override(groups, requested)},
               "actor_action_tags": {"main": []}}
    return apply_action(effective, package, "main")
