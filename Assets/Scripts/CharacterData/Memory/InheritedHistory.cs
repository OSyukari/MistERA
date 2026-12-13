using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json.Linq;

/// Historical firsts are display records, never entries in the new campaign's memory timeline.
public static class InheritedHistory
{
    internal static string BeforeCampaign =>
        LocalizeDictionary.QueryThenParse("ui_inherited_before_campaign",
            CampaignInheritance.Text("Before this campaign", "本次战役开始前"));

    public sealed class Participant
    {
        public string name = "";
        public string baseID = "";
        public int referenceID = -1;
    }

    public sealed class Record
    {
        public List<Participant> participants = new List<Participant>();

        internal void UpdateLink(Character_Trainable other, bool removing)
        {
            foreach (var p in participants)
            {
                if (removing)
                {
                    if (p.referenceID == other.RefID) p.referenceID = -1;
                    continue;
                }
                if (p.referenceID >= 0 || string.IsNullOrWhiteSpace(p.baseID) ||
                    p.baseID != CampaignInheritance.Identity(other)) continue;
                if (UniqueTarget(p.baseID, out bool ambiguous) == other) p.referenceID = other.RefID;
                else if (ambiguous) p.baseID = "";
            }
        }

        internal string AppendTooltip(string text, string description)
        {
            if (text.Length != 0) text += "\n";
            text += BeforeCampaign;
            if (!string.IsNullOrEmpty(description)) text += "\n" + description;
            foreach (var p in participants)
            {
                var live = p.referenceID < 0 ? null : scr_System_CampaignManager.current.FindInstanceByID(p.referenceID);
                if (!string.IsNullOrEmpty(p.name)) text += "\n" + p.name;
                if (live != null && live.FirstName != p.name)
                    text += string.IsNullOrEmpty(p.name) ? "\n" + live.FirstName : " (" + live.FirstName + ")";
            }
            return text;
        }
    }

    public static void Resolve(Character_Trainable owner, Character_Trainable other)
    {
        if (owner == null || other == null || owner == other || other.RefID <= 0 ||
            !string.IsNullOrEmpty(other.fallbackPoolID)) return;
        owner.Body?.UpdateHistoricalLinks(other, false);
    }

    static Character_Trainable UniqueTarget(string id, out bool ambiguous)
    {
        ambiguous = false;
        Character_Trainable found = null;
        foreach (var c in scr_System_CampaignManager.current.AllCharacters)
        {
            if (c == null || c.RefID <= 0 || !string.IsNullOrEmpty(c.fallbackPoolID) ||
                CampaignInheritance.Identity(c) != id) continue;
            if (found != null) { ambiguous = true; return null; }
            found = c;
        }
        return found;
    }

    static IEnumerable<JObject> Organs(JObject character)
    {
        if (!((character?["Body"] as JObject)?["body"] is JArray parts)) yield break;
        foreach (var part in parts)
            if ((part as JObject)?["internals"] is JArray organs)
                foreach (var organ in organs)
                    if (organ is JObject obj && !string.IsNullOrEmpty(Text(obj, "baseID"))) yield return obj;
    }

    static string Text(JObject obj, string field) =>
        obj?[field]?.Type == JTokenType.String ? (string)obj[field] : "";

    static long Tick(JObject obj, string field) =>
        long.TryParse(obj?[field]?.ToString(), out var value) && value >= BodyInternal_Instance.HistoricalFirst &&
        value <= DateTime.MaxValue.Ticks ? value : 0;

    static int Reference(JToken token) =>
        int.TryParse(token?.ToString(), out var value) && value >= 0 ? value : -1;

    // Keep no timeline, only the parts and participants used by the two historical records.
    internal static void RetainFirsts(JObject actor)
    {
        var kept = new JArray();
        var entries = new JObject();
        foreach (var organ in Organs(actor))
        {
            long first = Tick(organ, "firstExperience"), unaware = Tick(organ, "unawareExperience");
            // Keep empty slots too. The ordinal disambiguates repeated parts with the same ID.
            var record = new JObject();
            foreach (var field in organ.Properties())
                switch (field.Name)
                {
                    case "baseID": case "firstExperience": case "unawareExperience":
                    case "firstExpDesc": case "unawareExpDesc": case "unawareTargetName":
                    case "inheritedFirst": case "inheritedUnaware":
                        record[field.Name] = field.Value;
                        break;
                }
            kept.Add(record);
            Retain(first);
            Retain(unaware);
        }
        actor.Remove("Body");
        actor.Remove("Memory");
        if (kept.Count != 0)
            actor["Body"] = new JObject { ["body"] = new JArray(new JObject { ["internals"] = kept }) };
        if (entries.Count != 0) actor["Memory"] = new JObject { ["entries"] = entries };

        void Retain(long tick)
        {
            if (tick <= 1 || !(FindMemory(actor, tick)?["interactions"] is JArray interactions)) return;
            var retained = new JArray();
            foreach (var token in interactions)
                if (token is JObject action)
                    retained.Add(new JObject { ["targets"] = action["targets"],
                        ["unregisteredTargetNames"] = action["unregisteredTargetNames"] });
            entries[tick.ToString(CultureInfo.InvariantCulture)] = new JObject { ["interactions"] = retained };
        }
    }

    public static bool HasRecords(JObject sourceCharacter, Character_Trainable destination = null,
        List<string> lines = null)
    {
        bool found = false;
        foreach (var organ in Organs(sourceCharacter))
        {
            bool first = Tick(organ, "firstExperience") != 0;
            bool unaware = Tick(organ, "unawareExperience") != 0;
            string id = Text(organ, "baseID");
            if ((!first && !unaware) || destination?.Body?.CanInheritFirst(id) == false) continue;
            if (lines == null) return true;
            found = true;
            string name = scr_System_Serializer.current.GetByNameOrID_BodyInternal_Base(id)?.DisplayName ?? id;
            if (first) lines.Add(CampaignInheritance.Text($"First experience · {name}", $"首次经历 · {name}"));
            if (unaware) lines.Add(CampaignInheritance.Text($"First unaware experience · {name}", $"首次无意识经历 · {name}"));
        }
        return found;
    }

    public static int Apply(JObject sourceCharacter, Character_Trainable target,
        Dictionary<int, Character_Trainable> matches, Dictionary<int, JObject> sources)
    {
        if (target?.Body == null) return 0;
        int imported = 0;
        // Match duplicate organs in order, just like Character_Trainable.RegenerateBody.
        var organs = new List<JObject>(Organs(sourceCharacter));
        foreach (var part in target.Body.Internals)
        {
            if (part == null || part.sourceItemRef >= 0 || !part.CanLoseVirginity) continue;
            int index = organs.FindIndex(o => Text(o, "baseID") == part.baseID);
            if (index < 0) continue;
            var old = organs[index];
            organs.RemoveAt(index);
            Import(false);
            Import(true);

            void Import(bool unaware)
            {
                long tick = Tick(old, unaware ? "unawareExperience" : "firstExperience");
                if (tick == 0) return;
                var description = Text(old, unaware ? "unawareExpDesc" : "firstExpDesc");
                var record = new Record();
                if (tick == BodyInternal_Instance.HistoricalFirst)
                {
                    var previous = old[unaware ? "inheritedUnaware" : "inheritedFirst"] as JObject;
                    if (previous?["participants"] is JArray actors)
                        foreach (var actor in actors)
                            if (actor is JObject p)
                                Add(Reference(p["referenceID"]), Text(p, "name"), Text(p, "baseID"));
                }
                else if (tick > 1)
                {
                    var memory = FindMemory(sourceCharacter, tick);
                    if (memory?["interactions"] is JArray interactions)
                    {
                        var seen = new HashSet<int>();
                        seen.Add(Reference(sourceCharacter["referenceID"]));
                        var names = new HashSet<string>();
                        foreach (var interaction in interactions)
                        {
                            if (!(interaction is JObject action)) continue;
                            if (action["targets"] is JArray ids)
                                foreach (var id in ids)
                                {
                                    int reference = Reference(id);
                                    if (reference >= 0 && seen.Add(reference)) Add(reference, "", "");
                                }
                            if (action["unregisteredTargetNames"] is JArray removed)
                                foreach (var name in removed)
                                    if (name.Type == JTokenType.String && names.Add((string)name)) Add(-1, (string)name, "");
                        }
                    }
                }
                if (unaware && record.participants.Count == 0) Add(-1, Text(old, "unawareTargetName"), "");
                if (description == "" && record.participants.Count != 0) description = record.participants[0].name;
                part.InheritFirst(unaware, description, record);
                imported++;

                void Add(int oldRef, string name, string id)
                {
                    var actor = new Participant { name = name };
                    if (oldRef >= 0 && sources.TryGetValue(oldRef, out var source))
                    {
                        if (actor.name == "") actor.name = Text(source, "firstName");
                        if (Text(source, "fallbackPoolID") != "") id = "";
                        else if (matches.TryGetValue(oldRef, out var current) && current != null && current != target &&
                                 string.IsNullOrEmpty(current.fallbackPoolID))
                        {
                            actor.referenceID = current.RefID;
                            actor.baseID = CampaignInheritance.Identity(current);
                        }
                        else id = oldRef == 0 ? "" : CampaignInheritance.Identity(source);
                    }
                    if (actor.referenceID < 0 && !string.IsNullOrWhiteSpace(id))
                    {
                        int count = 0;
                        foreach (var pair in sources)
                            if (pair.Key != 0 && Text(pair.Value, "fallbackPoolID") == "" &&
                                CampaignInheritance.Identity(pair.Value) == id) count++;
                        var live = UniqueTarget(id, out bool ambiguous);
                        if (count <= 1 && !ambiguous && live != target)
                        {
                            actor.baseID = id;
                            if (live != null) actor.referenceID = live.RefID;
                        }
                    }
                    if (actor.name != "" || actor.referenceID >= 0 || !string.IsNullOrEmpty(actor.baseID))
                        record.participants.Add(actor);
                }
            }
        }
        return imported;
    }

    // Same exact-key then inclusive span lookup as MemoryManager.FindEntryByDateTimeTick.
    static JObject FindMemory(JObject source, long tick)
    {
        if (!((source["Memory"] as JObject)?["entries"] is JObject entries)) return null;
        if (entries[tick.ToString(CultureInfo.InvariantCulture)] is JObject exact) return exact;
        foreach (var pair in entries)
            if (pair.Value is JObject entry && Date(entry["StartTime"], out long start) && start <= tick &&
                Date(entry["EndTime"], out long end) && tick <= end) return entry;
        return null;
    }

    static bool Date(JToken token, out long ticks)
    {
        if (token?.Type == JTokenType.Date) { ticks = ((DateTime)token).Ticks; return true; }
        bool ok = DateTime.TryParse(token?.ToString(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var dt);
        ticks = dt.Ticks;
        return ok;
    }
}
