using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Newtonsoft.Json.Linq;

namespace MistEra.Duels.Ocg
{
    // Catalog card fields the core needs (ERA cards have no cards.cdb row).
    public struct OcgCatalogCard
    {
        public int id;
        public string type, race, attribute;
        public string gender;               // catalog eraGender: fallback when no character is linked
        public List<string> typeline, tags;
        public int level, atk, def, linkRating, linkMarkers, scale;
        public bool tuner;
        public bool hasCharacter;           // assigned character, authored link or imported source link
        public string characterBaseId;      // assigned eraCharacter baseID (e.g. "era_duel_1880")
        public int primaryLink;             // first linked identity (eraLinks[0] or eraSourceLinks[0])
    }

    // Converts catalog cards (strings) into core card rows (bit fields), and maps catalog tags to set codes
    // (Data/OcgCards/era_archetypes.json). Pure C#: Unity feeds it DuelCatalog cards, tests feed catalog JSON.
    public static class OcgEraCards
    {
        public const uint TypeMonster = 0x1, TypeSpell = 0x2, TypeTrap = 0x4, TypeNormal = 0x10, TypeEffect = 0x20,
            TypeFusion = 0x40, TypeRitual = 0x80, TypeSpirit = 0x200, TypeUnion = 0x400, TypeGemini = 0x800,
            TypeTuner = 0x1000, TypeSynchro = 0x2000, TypeToken = 0x4000, TypeQuickPlay = 0x10000,
            TypeContinuous = 0x20000, TypeEquip = 0x40000, TypeField = 0x80000, TypeCounter = 0x100000,
            TypeFlip = 0x200000, TypeToon = 0x400000, TypeXyz = 0x800000, TypePendulum = 0x1000000, TypeLink = 0x4000000;
        public const uint TypeHyperdimension = 0x8000000;
        public const uint TypeEphemeral = 0x10000000;
        public const uint TypeEraToken = 0x20000000;

        static readonly Dictionary<string, uint> Races = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase)
        {
            ["Warrior"] = 0x1, ["Spellcaster"] = 0x2, ["Fairy"] = 0x4, ["Fiend"] = 0x8, ["Zombie"] = 0x10,
            ["Machine"] = 0x20, ["Aqua"] = 0x40, ["Pyro"] = 0x80, ["Rock"] = 0x100, ["Winged Beast"] = 0x200,
            ["Plant"] = 0x400, ["Insect"] = 0x800, ["Thunder"] = 0x1000, ["Dragon"] = 0x2000, ["Beast"] = 0x4000,
            ["Beast-Warrior"] = 0x8000, ["Dinosaur"] = 0x10000, ["Fish"] = 0x20000, ["Sea Serpent"] = 0x40000,
            ["Reptile"] = 0x80000, ["Psychic"] = 0x100000, ["Divine-Beast"] = 0x200000, ["Creator God"] = 0x400000,
            ["Wyrm"] = 0x800000, ["Cyberse"] = 0x1000000, ["Illusion"] = 0x2000000,
        };

        static readonly Dictionary<string, uint> Attributes = new Dictionary<string, uint>(StringComparer.OrdinalIgnoreCase)
        {
            ["EARTH"] = 0x1, ["WATER"] = 0x2, ["FIRE"] = 0x4, ["WIND"] = 0x8, ["LIGHT"] = 0x10, ["DARK"] = 0x20, ["DIVINE"] = 0x40,
        };

        public static IEnumerable<string> SupportedRaces => Races.Keys;
        public static IEnumerable<string> SupportedAttributes => Attributes.Keys;

        static readonly Dictionary<string, ushort> archetypes = new Dictionary<string, ushort>();

        static readonly (uint bit, string name)[] OfficialRaces =
        {
            (0x1, "Warrior"), (0x2, "Spellcaster"), (0x4, "Fairy"), (0x8, "Fiend"), (0x10, "Zombie"),
            (0x20, "Machine"), (0x40, "Aqua"), (0x80, "Pyro"), (0x100, "Rock"), (0x200, "Winged Beast"),
            (0x400, "Plant"), (0x800, "Insect"), (0x1000, "Thunder"), (0x2000, "Dragon"), (0x4000, "Beast"),
            (0x8000, "Beast-Warrior"), (0x10000, "Dinosaur"), (0x20000, "Fish"), (0x40000, "Sea Serpent"),
            (0x80000, "Reptile"), (0x100000, "Psychic"), (0x200000, "Divine-Beast"), (0x400000, "Creator God"),
            (0x800000, "Wyrm"), (0x1000000, "Cyberse"), (0x2000000, "Illusion"),
        };

        static readonly (uint bit, string name)[] OrderedAttributes =
        {
            (0x1, "EARTH"), (0x2, "WATER"), (0x4, "FIRE"), (0x8, "WIND"), (0x10, "LIGHT"), (0x20, "DARK"), (0x40, "DIVINE"),
        };

        // eraOCG races (Data/OcgCards/era_races.json): own bit + the official races they count as, both ways.
        static readonly List<(uint eraBit, uint ocgMask, string name)> eraRaces = new List<(uint, uint, string)>();

        public static void LoadRaces(string path)
        {
            eraRaces.Clear();
            if (!File.Exists(path)) return;
            var root = JObject.Parse(File.ReadAllText(path));
            if (!(root["races"] is JArray list)) return;
            foreach (var t in list)
            {
                string name = (string)t["name"], bit = (string)t["bit"];
                if (name == null || bit == null || !bit.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ||
                    !uint.TryParse(bit.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint eraBit)) continue;
                uint mask = 0;
                if (t["alsoCountsAs"] is JArray also)
                    foreach (var r in also)
                        if (Races.TryGetValue((string)r ?? "", out uint ocg)) mask |= ocg;
                Races[name] = eraBit;
                eraRaces.Add((eraBit, mask, name));
            }
        }

        // A card's race bits plus every race it counts as (eraOCG race -> official races and back).
        public static uint ExpandRace(uint race)
        {
            uint result = race;
            foreach (var (eraBit, ocgMask, _) in eraRaces)
            {
                if ((race & eraBit) != 0) result |= ocgMask;
                if ((race & ocgMask) != 0) result |= eraBit;
            }
            return result;
        }

        // Display names for a live race bitmask, collapsing automatic era_races.json bidirectional expansions.
        public static List<string> RaceNames(uint race, string printedRace = null)
        {
            var result = new List<string>(2);
            if (race == 0) return result;
            uint remaining = race;
            foreach (var (eraBit, ocgMask, name) in eraRaces)
            {
                if ((remaining & eraBit) == 0) continue;
                bool printedIsEra = !string.IsNullOrEmpty(printedRace) &&
                    string.Equals(printedRace, name, StringComparison.OrdinalIgnoreCase);
                if (printedIsEra && (remaining & ocgMask) == ocgMask)
                {
                    result.Add(name);
                    remaining &= ~(eraBit | ocgMask);
                }
                else if (ocgMask != 0 && (remaining & ocgMask) != 0)
                {
                    remaining &= ~eraBit;
                }
                else
                {
                    result.Add(name);
                    remaining &= ~eraBit;
                }
            }
            foreach (var (bit, name) in OfficialRaces)
                if ((remaining & bit) != 0) result.Add(name);
            return result;
        }

        public static List<string> AttributeNames(uint attribute)
        {
            var result = new List<string>(2);
            if (attribute == 0) return result;
            foreach (var (bit, name) in OrderedAttributes)
                if ((attribute & bit) != 0) result.Add(name);
            return result;
        }

        public static string PrimaryAttributeName(uint attribute)
        {
            if (attribute == 0) return null;
            foreach (var (bit, name) in OrderedAttributes)
                if ((attribute & bit) != 0) return name;
            return null;
        }

        public static string CardTypeName(uint type)
        {
            if ((type & TypeMonster) == 0)
            {
                if ((type & TypeSpell) != 0) return "Spell Card";
                if ((type & TypeTrap) != 0) return "Trap Card";
                if ((type & TypeToken) != 0) return "Token";
                return null;
            }
            bool pendulum = (type & TypePendulum) != 0;
            if ((type & TypeLink) != 0) return "Link Monster";
            if ((type & TypeHyperdimension) != 0) return "Hyperdimension Monster";
            if ((type & TypeXyz) != 0) return pendulum ? "XYZ Pendulum Effect Monster" : "XYZ Monster";
            if ((type & TypeSynchro) != 0) return pendulum ? "Synchro Pendulum Effect Monster" : "Synchro Monster";
            if ((type & TypeFusion) != 0) return pendulum ? "Pendulum Effect Fusion Monster" : "Fusion Monster";
            if ((type & TypeRitual) != 0) return "Ritual Monster";
            if ((type & TypeToken) != 0) return "Token";
            if (pendulum) return (type & TypeEffect) != 0 ? "Pendulum Effect Monster" : "Pendulum Normal Monster";
            if ((type & TypeFlip) != 0 && (type & TypeEffect) != 0) return "Flip Effect Monster";
            if ((type & TypeEffect) != 0) return "Effect Monster";
            return "Normal Monster";
        }

        public static string SpellTrapSubType(uint type)
        {
            if ((type & TypeField) != 0) return "Field";
            if ((type & TypeEquip) != 0) return "Equip";
            if ((type & TypeContinuous) != 0) return "Continuous";
            if ((type & TypeQuickPlay) != 0) return "Quick-Play";
            if ((type & TypeRitual) != 0) return "Ritual";
            if ((type & TypeCounter) != 0) return "Counter";
            if ((type & TypePendulum) != 0) return "Pendulum";
            return "Normal";
        }

        public static string GenderName(int gender) => gender switch
        {
            GenderFemale => "Female",
            GenderMale => "Male",
            GenderFutanari => "Futanari",
            _ => null
        };

        public static void LoadArchetypes(string path)
        {
            archetypes.Clear();
            if (!File.Exists(path)) return;
            var root = JObject.Parse(File.ReadAllText(path));
            if (!(root["setcodes"] is JObject map)) return;
            foreach (var p in map.Properties())
            {
                string v = (string)p.Value;
                if (v != null && v.StartsWith("0x", StringComparison.OrdinalIgnoreCase) &&
                    ushort.TryParse(v.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ushort code))
                    archetypes[p.Name] = code;
            }
        }

        public static string ArchetypeName(int setCode)
        {
            foreach (var entry in archetypes)
                if (entry.Value == setCode) return entry.Key;
            return null;
        }

        public static bool UsesEraTokenRules(List<string> tags) =>
            tags != null && (tags.Contains("E.R.A") || tags.Contains("BlueArchive"));

        public static OcgLibrary.CardRow ToRow(OcgCatalogCard c)
        {
            var row = new OcgLibrary.CardRow { code = (uint)c.id, atk = c.atk, def = c.def, level = (uint)Math.Max(0, c.level) };
            string type = c.type ?? "";
            string race = c.race ?? "";
            bool Has(string word) => type.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0 ||
                (c.typeline != null && c.typeline.Exists(t => string.Equals(t, word, StringComparison.OrdinalIgnoreCase)));
            if (Has("Spell"))
            {
                row.type = TypeSpell;
                if (race == "Field") row.type |= TypeField | (Has("Quick-Play") ? TypeQuickPlay : 0u);
                // The core sends unattached Equips to the GY. Player equipment has no monster target.
                else if (race == "Equip") row.type |= Has("DuelistEquip") ? TypeContinuous : TypeEquip;
                else if (race == "Continuous") row.type |= TypeContinuous;
                else if (race == "Quick-Play") row.type |= TypeQuickPlay;
                else if (race == "Ritual" || (c.tags != null && c.tags.Contains("儀式魔法"))) row.type |= TypeRitual;
                row.atk = row.def = 0;
                row.level = 0;
            }
            else if (Has("Trap"))
            {
                row.type = TypeTrap;
                if (race == "Continuous") row.type |= TypeContinuous;
                else if (race == "Counter") row.type |= TypeCounter;
                row.atk = row.def = 0;
                row.level = 0;
            }
            else if (Has("Token") && race == "Continuous")
            {
                // Kasumi's Hot Spring occupies a Spell & Trap Zone and vanishes on leaving play.
                row.type = TypeToken | TypeSpell | TypeContinuous;
                row.atk = row.def = 0;
                row.level = 0;
            }
            else if (Has("Token") && Has("Overlay"))
            {
                // Pure Xyz Material Token: counts only as a card / overlay material (no Monster/Spell/Trap bit),
                // transferable between Xyz monsters, vanishes when detached or when the Xyz leaves the field.
                row.type = TypeToken;
                row.atk = row.def = 0;
                row.level = 0;
            }
            else
            {
                row.type = TypeMonster;
                if (Has("Fusion")) row.type |= TypeFusion;
                if (Has("Hyperdimension")) row.type |= TypeHyperdimension;
                if (Has("Ephemeral")) row.type |= TypeEphemeral;
                if (Has("Synchro")) row.type |= TypeSynchro;
                if (Has("XYZ") || Has("Xyz")) row.type |= TypeXyz;
                if (Has("Link")) row.type |= TypeLink;
                if (Has("Ritual")) row.type |= TypeRitual;
                if (Has("Token") && !Has("Persistent"))
                {
                    row.type |= TypeToken;
                    // Blue Archive originals use ERA rules without the E.R.A event tag.
                    if (UsesEraTokenRules(c.tags))
                        row.type |= TypeEraToken;
                }
                if (c.tuner || Has("Tuner")) row.type |= TypeTuner;
                if (Has("Flip")) row.type |= TypeFlip;
                if (Has("Pendulum")) row.type |= TypePendulum;
                if (Has("Union")) row.type |= TypeUnion;
                if (Has("Spirit")) row.type |= TypeSpirit;
                if (Has("Toon")) row.type |= TypeToon;
                if (Has("Gemini")) row.type |= TypeGemini;
                if (Has("Effect")) row.type |= TypeEffect;
                else if (Has("Normal Monster") || Has("Normal") || Has("Persistent") || Has("Token")) row.type |= TypeNormal;
                else if ((row.type & TypeToken) == 0) row.type |= TypeEffect;
                if (Races.TryGetValue(race, out uint r)) row.race = r;
                if (Attributes.TryGetValue(c.attribute ?? "", out uint a)) row.attribute = a;
                if ((row.type & TypeLink) != 0)
                {
                    // cdb convention: Link rating in level, markers in def (the card reader moves them).
                    row.level = (uint)c.linkRating;
                    row.def = c.linkMarkers;
                }
                else if ((row.type & TypePendulum) != 0 && c.scale > 0)
                {
                    uint s = (uint)(c.scale & 0xff);
                    row.level = (row.level & 0xff) | (s << 24) | (s << 16);
                }
            }
            row.setcode = SetCodes(c.tags);
            return row;
        }

        // Up to four set codes, 16 bits each (cdb convention).
        static ulong SetCodes(List<string> tags)
        {
            ulong packed = 0;
            int n = 0;
            if (tags == null) return 0;
            foreach (var tag in tags)
            {
                if (n == 4 || !archetypes.TryGetValue(tag, out ushort code)) continue;
                packed |= (ulong)code << (16 * n++);
            }
            return packed;
        }

        // All mapped set codes for a card's catalog tags (used to fill ygopro-core's setcode[16] slots,
        // including ERA-range 0xE00-0xEFF tags authored on official OCG cards).
        public static ushort[] ExtraSetCodes(List<string> tags, bool eraRangeOnly)
        {
            if (tags == null || tags.Count == 0) return null;
            List<ushort> list = null;
            foreach (var tag in tags)
            {
                if (!archetypes.TryGetValue(tag, out ushort code)) continue;
                if (eraRangeOnly && (code & 0x0F00) != 0x0E00) continue;
                if (list == null) list = new List<ushort>(4);
                if (!list.Contains(code)) list.Add(code);
            }
            return list?.ToArray();
        }

        // Catalog JSON (Mods/OcgScripts*/Cards/**/*.json or legacy Data/Cards/**/*.json) -> cards, for hosts without DuelCatalog.
        public static IEnumerable<OcgCatalogCard> ReadCatalogJson(string path)
        {
            if (!File.Exists(path))
            {
                string full = Path.GetFullPath(path);
                string marker = Path.DirectorySeparatorChar + "Data" + Path.DirectorySeparatorChar + "Cards" + Path.DirectorySeparatorChar;
                int idx = full.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
                if (idx >= 0)
                {
                    string projectRoot = full.Substring(0, idx);
                    string rel = full.Substring(idx + marker.Length);
                    string modEra = Path.Combine(projectRoot, "Mods", "OcgScriptsEra", "Cards", rel);
                    string modOcg = Path.Combine(projectRoot, "Mods", "OcgScripts", "Cards", rel);
                    if (File.Exists(modEra)) path = modEra;
                    else if (File.Exists(modOcg)) path = modOcg;
                }
            }
            var root = JObject.Parse(File.ReadAllText(path));
            if (!(root["Cards"]?["modules"] is JObject modules)) yield break;
            foreach (var module in modules.Properties())
            {
                if (!(module.Value["data"] is JArray data)) continue;
                foreach (var t in data)
                {
                    if (t["id"] == null) continue;
                    yield return new OcgCatalogCard
                    {
                        id = (int)t["id"],
                        type = (string)t["type"], race = (string)t["race"], attribute = (string)t["attribute"],
                        gender = (string)t["eraGender"],
                        typeline = t["typeline"]?.ToObject<List<string>>(), tags = t["tags"]?.ToObject<List<string>>(),
                        level = ToInt(t["level"]), atk = ToInt(t["atk"]), def = ToInt(t["def"]),
                        linkRating = ToInt(t["linkRating"]), linkMarkers = ToInt(t["linkMarkers"]),
                        scale = ToInt(t["scale"]),
                        tuner = t["tuner"]?.Value<bool>() ?? false,
                        hasCharacter = !string.IsNullOrEmpty((string)t["eraCharacter"]) ||
                            t["eraLinks"] is JArray { Count: > 0 } || t["eraSourceLinks"] is JArray { Count: > 0 },
                        characterBaseId = (string)t["eraCharacter"],
                        primaryLink = PrimaryLink(t),
                    };
                }
            }
        }

        static int PrimaryLink(JToken t)
        {
            if (t["eraLinks"] is JArray { Count: > 0 } links)
            {
                int v = ToInt(links[0]);
                if (v > 0) return v;
            }
            if (t["eraSourceLinks"] is JArray { Count: > 0 } source)
            {
                int v = ToInt(source[0]);
                if (v > 0) return v;
            }
            return 0;
        }

        static int ToInt(JToken t) => t == null || t.Type == JTokenType.Null || t.Type == JTokenType.String ? 0 : (int)t;

        // Gender codes shared with era.lua (ERA_GENDER_*). Matches the old engine's gender strings.
        public const int GenderNone = 0, GenderFemale = 1, GenderMale = 2, GenderFutanari = 3;

        public static int GenderCode(string gender)
        {
            switch (gender)
            {
                case "Female": return GenderFemale;
                case "Male": return GenderMale;
                case "Futanari": return GenderFutanari;
            }
            return GenderNone;
        }
    }
}
