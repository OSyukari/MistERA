"""List alternate artwork prints from a local MDPro3 cards.cdb for Import-DuelArt.ps1.

Reads card passwords from stdin, one per line. For each card prints
"<id>:<print>,<print>,..." listing every print of the same card, the card's
own password included. An alternate artwork has an alias to a card with the
same name. An alias to a differently named card is a separate card that is
treated as that name, so it is not an artwork.
"""
import sqlite3
import sys


def main():
    if len(sys.argv) != 2:
        print("usage: Read-DuelPrints.py <cards.cdb>", file=sys.stderr)
        return 2
    connection = sqlite3.connect("file:" + sys.argv[1] + "?mode=ro", uri=True)
    try:
        rows = connection.execute(
            "SELECT d.id, d.alias, t.name, a.name FROM datas d "
            "LEFT JOIN texts t ON t.id = d.id LEFT JOIN texts a ON a.id = d.alias").fetchall()
    finally:
        connection.close()

    groups = {}
    root_of = {}
    for card_id, alias, name, alias_name in rows:
        root = alias if alias and name is not None and name == alias_name else card_id
        root_of[card_id] = root
        groups.setdefault(root, set()).add(card_id)

    for line in sys.stdin:
        line = line.strip()
        if not line.isdigit():
            continue
        card_id = int(line)
        root = root_of.get(card_id)
        if root is None:
            continue
        prints = sorted(groups[root])
        if len(prints) > 1:
            print(f"{card_id}:{','.join(str(p) for p in prints)}")
    return 0


if __name__ == "__main__":
    sys.exit(main())
