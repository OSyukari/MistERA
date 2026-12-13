"""Stage-specific changes to a freshly loaded ComfyUI API graph."""
import math
import re


def branches(node):
    if node["class_type"] != "Any Switch (rgthree)":
        return {}
    return {key: link for key, link in node["inputs"].items()
            if key.startswith("any_") and isinstance(link, list) and len(link) == 2}


def controls(node):
    return {"branches": branches(node),
            "parameters": {k: v for k, v in node["inputs"].items() if type(v) in (str, int, float, bool)}}


def detect_captures(graph):
    found = []
    for key, node in graph.items():
        title = (node.get("_meta") or {}).get("title", "").strip()
        if node["class_type"] == "ttN text7BOX_concat" and re.fullmatch(r"FINAL PROMPT\s+\d+", title, re.I):
            found.append({"node": key, "slot": 7, "label": title})
    return sorted(found, key=lambda row: row["label"])


def configure(graph, mode):
    for key, field in mode.get("switches", {}).items():
        link = branches(graph[key]).get(field) if key in graph else None
        if not link or link[0] not in graph:
            raise ValueError(f"Switch {key} has no connected {field}. Check the all-branches API export.")
        graph[key]["inputs"] = {field: link}
    for key, fields in mode.get("inputs", {}).items():
        for field, value in fields.items():
            original = graph.get(key, {}).get("inputs", {}).get(field)
            if type(original) in (int, float):
                valid = type(value) in (int, float) and math.isfinite(value)
            else:
                valid = type(original) in (str, bool) and type(value) is type(original)
            if not valid:
                raise ValueError(f"Missing or incompatible parameter {key}.{field}")
            graph[key]["inputs"][field] = value


def add_captures(graph, captures):
    """Return the output node ids used to read this job's evaluated text."""
    ids = {}
    for row in captures:
        label, key, slot = row["label"].strip(), row["node"], row["slot"]
        if not label or label in ids:
            raise ValueError("Each captured output needs a unique name")
        if key not in graph or type(slot) is not int or slot < 0:
            raise ValueError(f"Invalid capture {label} at node {key}, output {slot}")
        probe = "mistera_prompt_" + str(len(ids))
        while probe in graph:
            probe += "_"
        graph[probe] = {"class_type": "PreviewAny", "inputs": {"source": [key, slot]}}
        ids[label] = probe
    return ids


def read_captures(outputs, ids):
    prompts = {}
    for label, probe in ids.items():
        values = outputs.get(probe, {}).get("text")
        if not isinstance(values, list) or not values or not all(isinstance(v, str) for v in values):
            raise ValueError(f"ComfyUI returned no text for {label}. Check the captured output and PreviewAny.")
        prompts[label] = "\n".join(values)
    return prompts
