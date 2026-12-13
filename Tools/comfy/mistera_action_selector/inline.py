"""Final inline {A|B|C} text for a render: the game's ActionScenePrompt.ExpandInlineOptions with a caller's seed."""

import random
import re

from .action_data import parse_inline


def options(text, start, end):
    """Spans of the alternatives between one brace pair, and the index after its closing brace."""
    spans, option, depth = [], start, 0
    for index in range(start, end):
        char = text[index]
        if char == "{":
            depth += 1
        elif char == "}":
            if depth == 0:
                spans.append((option, index))
                return spans, index + 1
            depth -= 1
        elif char == "|" and depth == 0:
            spans.append((option, index))
            option = index + 1
    raise ValueError("Unclosed brace in inline prompt")


def expand(text, start, end, rng):
    parts, index = [], start
    while index < end:
        char = text[index]
        if char != "{":
            parts.append(char)
            index += 1
            continue
        opening = index
        spans, index = options(text, index + 1, end)
        # a group without a top-level pipe is a placeholder such as {count}: kept whole, nothing inside is rolled
        parts.append(text[opening:index] if len(spans) == 1 else expand(text, *rng.choice(spans), rng))
    return "".join(parts)


def resolve_inline(text, rng):
    """Roll every inline choice independently, recursing into the chosen alternative."""
    parse_inline(text)
    return expand(text, 0, len(text), rng)


def resolve_prompt(text, seed, key):
    """The final text of one prompt field: its choices come from the render seed, so the same seed and data always
    give the same text. Comma segments a chosen empty alternative left behind are dropped."""
    rolled = resolve_inline(text, random.Random(f"{seed}:{key}"))
    rolled = re.sub(r"^\s*,\s*|,\s*$", "", re.sub(r"(?:,\s*)+,", ",", rolled))
    return re.sub(r"\s{2,}", " ", rolled).strip()
