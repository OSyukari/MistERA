import sqlite3, struct, sys
c = sqlite3.connect(r"file:D:\Game\MDPro3\Data\locales\en-US\cards.cdb?mode=ro", uri=True)
rows = c.execute("select id, alias, setcode, type, level, attribute, race, atk, def from datas").fetchall()
with open(sys.argv[1], "wb") as f:
    f.write(struct.pack("<i", len(rows)))
    for r in rows:
        f.write(struct.pack("<IIqIIIIii", r[0], r[1], r[2] & 0xFFFFFFFFFFFFFFFF if r[2] >= 0 else r[2], r[3], r[4], r[5], r[6], r[7], r[8]))
print(len(rows))
