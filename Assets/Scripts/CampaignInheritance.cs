using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

public sealed class InheritanceSource
{
    public string Path, Label, Error;
}

/// <summary>Detached progression only. Never activate a donor or run its deserialization callbacks.</summary>
public sealed class CampaignInheritance
{
    internal static string Text(string english, string chinese)
        => LocalizeDictionary.Instance?.Index?.cachedLang == "zh-cn" ? chinese : english;

    internal static string ErrorMessage(Exception error)
        => error is InvalidDataException ? error.Message :
            Text("Could not read inheritance data. Check the save and try again.", "无法读取继承数据，请检查存档后重试。");

    public bool General = true, Sexual, Relationships = true, Inventory = true;
    public string Label { get; private set; }
    public string Path { get; private set; }
    public bool Applicable { get; private set; }

    long length;
    DateTime modified;
    string warning;
    readonly Dictionary<int, JObject> sources = new Dictionary<int, JObject>();
    readonly Dictionary<int, List<(int other, float[] scores)>> pairs = new Dictionary<int, List<(int, float[])>>();
    InheritedInventory inventory;

    public static bool Eligible(DateTime start, DateTime now) =>
        start != default && now - start >= TimeSpan.FromDays(30);

    static string Canonical(string template, string id)
    {
        // CharGen stores its generator in baseTemplateID. Different people can share one
        // generator. Only the old overwritten slot IDs need to recover the original template.
        if (id != "ErAV_Companion" && id != "JP_Sandbox_Companion" &&
            id != "ErAV_Player" && id != "JP_Sandbox_Player") return id;
        if (string.IsNullOrWhiteSpace(template)) return id;
        return scr_System_Serializer.current?.MasterList?.Character_Bases?.GetGeneratorByID(template) != null
            ? null : template;
    }
    public static string Identity(JObject c) => Canonical((string)c?["baseTemplateID"], (string)c?["baseID"]);
    public static string Identity(Character_Trainable c) => Canonical(c.baseTemplateID, c.BaseID);

    // Resolve labels without creating a live character or changing the identity used for matching.
    static string PreviewName(string id, JObject source)
    {
        var template = scr_System_Serializer.current?.MasterList?.Character_Bases?.GetByID(id);
        if (template != null)
        {
            string name = template.FullName;
            if (!string.IsNullOrWhiteSpace(name) && name != "(missing name)") return name;
        }

        string Field(string key) => source[key]?.Type == JTokenType.String ? (string)source[key] : "";
        string first = Field("firstName"), middle = Field("middleName"), last = Field("lastName");
        if (string.IsNullOrWhiteSpace(first + middle + last)) return id;
        string format = Field("nameDisplayFormat");
        if (string.IsNullOrEmpty(format)) format = "chara_fullname_firstToLast";
        string Localize(string value) => LocalizeDictionary.QueryThenParse(value, value);
        return LocalizeDictionary.QueryThenParse(format, "$firstName$ $middleName$ $lastName$")
            .Replace("$lastName$", Localize(last))
            .Replace(" $middleName$", middle.Length == 0 ? "" : " " + Localize(middle))
            .Replace("$middleName$", Localize(middle))
            .Replace("$firstName$", Localize(first)).Trim();
    }

    public static List<InheritanceSource> ListSources()
    {
        var rows = new List<InheritanceSource>();
        var directory = new DirectoryInfo(scr_System_Serializer.SavePath);
        if (!directory.Exists) return rows;
        foreach (var file in directory.GetFiles("*.json").OrderByDescending(f => f.LastWriteTimeUtc))
        {
            var row = new InheritanceSource { Path = file.FullName, Label = file.Name };
            rows.Add(row);
            try { Inspect(Project(file.FullName, true), row); }
            catch (Exception) { row.Error = Text("Unreadable save header", "无法读取存档信息"); }
        }
        return rows;
    }

    static void Inspect(JObject root, InheritanceSource row)
    {
        if (!(root["Time"] is JObject time) || time["startDate"] == null || time["currentDate"] == null)
            throw new InvalidDataException(Text("Missing campaign dates", "缺少战役日期"));
        DateTime start = (DateTime)time["startDate"], current = (DateTime)time["currentDate"];
        if (start == default || current < start) throw new InvalidDataException(Text("Invalid campaign dates", "战役日期无效"));
        row.Label = $"{System.IO.Path.GetFileName(row.Path)} · {(current - start).Days}{Text(" days", "天")} · {(string)root["Version"]}";
        if (!Eligible(start, current)) row.Error = Text("Requires 30 full campaign days", "战役需满30天");
        else if (root["SafeMode"]?.Type != JTokenType.Boolean ||
                 (bool)root["SafeMode"] != scr_System_CentralControl.current.isSafeMode)
            row.Error = Text("Incompatible content mode", "内容模式不兼容");
    }

    // Read only selected branches. Skip jobs, maps, event chains and unknown objects even when
    // their serialized CLR types no longer exist. Never interpret donor $type metadata.
    static JObject Project(string path, bool header)
    {
        using var input = File.OpenText(path);
        using var reader = new JsonTextReader(input) { DateParseHandling = DateParseHandling.None };
        if (!reader.Read()) throw new InvalidDataException(Text("Empty save", "存档为空"));
        var root = new JObject();
        Fields(reader, key =>
        {
            switch (key)
            {
                case "Version": case "SafeMode": case "Time": case "Mods":
                    root[key] = JToken.ReadFrom(reader);
                    break;
                case "Campaign" when !header:
                    var campaign = new JObject();
                    root[key] = campaign;
                    Fields(reader, part =>
                    {
                        if (part == "Characters")
                        {
                            var actors = new JObject();
                            campaign[part] = actors;
                            Fields(reader, id =>
                            {
                                if (!int.TryParse(id, out int number) || number < 0 ||
                                    reader.TokenType != JsonToken.StartObject) return;
                                var actor = new JObject();
                                Fields(reader, field =>
                                {
                                    switch (field)
                                    {
                                        case "baseID": case "baseTemplateID": case "referenceID":
                                        case "firstName": case "middleName": case "lastName": case "nameDisplayFormat":
                                        case "fallbackPoolID":
                                        case "_Skills": case "Body": case "Memory": case "factionManager":
                                            actor[field] = JToken.ReadFrom(reader);
                                            break;
                                        case "Relationships" when reader.TokenType == JsonToken.StartObject:
                                            Fields(reader, name =>
                                            {
                                                if (name == "relationships") actor[name] = JToken.ReadFrom(reader);
                                            });
                                            break;
                                    }
                                });
                                InheritedHistory.RetainFirsts(actor);
                                actors[id] = actor;
                            });
                        }
                        else if (part == "Items" || part == "Factions" || part == "PendingInheritance")
                            campaign[part] = JToken.ReadFrom(reader);
                    });
                    break;
            }
        }, header);
        if (!header && reader.Read()) throw new InvalidDataException(Text("Unexpected save data", "存档包含异常数据"));
        return root;
    }

    static void Fields(JsonTextReader reader, Action<string> visit, bool header = false)
    {
        if (reader.TokenType != JsonToken.StartObject) throw new InvalidDataException(Text("Expected save object", "存档格式无效"));
        while (reader.Read())
        {
            if (reader.TokenType == JsonToken.EndObject) return;
            if (reader.TokenType == JsonToken.Comment) continue;
            if (reader.TokenType != JsonToken.PropertyName) break;
            string name = (string)reader.Value;
            if (!reader.Read()) break;
            visit(name);
            reader.Skip();
            if (header && name == "Time") return;
        }
        throw new InvalidDataException(Text("Incomplete save", "存档不完整"));
    }

    public static CampaignInheritance Read(string path)
    {
        var file = new FileInfo(path);
        var data = new CampaignInheritance { Path = path, length = file.Length, modified = file.LastWriteTimeUtc };
        var root = Project(path, false);
        var row = new InheritanceSource { Path = path };
        Inspect(root, row);
        if (row.Error != null) throw new InvalidDataException(row.Error);
        data.Label = row.Label;
        if (!(root["Campaign"] is JObject campaign) || !(campaign["Characters"] is JObject characters)
            || !(characters["0"] is JObject)) throw new InvalidDataException(Text("Missing saved player", "存档中缺少玩家角色"));
        if (root["Mods"] is JArray mods)
        {
            var list = mods.ToObject<List<SaveModEntry>>(new JsonSerializer { TypeNameHandling = TypeNameHandling.None });
            data.warning = ModLoader.DescribeMissingMods(list) ?? ModLoader.DescribeModListMismatch(list);
        }
        SaveFile.MigrateInheritedItems(campaign["Items"] as JObject, (string)root["Version"]);
        data.inventory = InheritedInventory.Read(campaign);
        campaign.Remove("Items");
        campaign.Remove("Factions");
        foreach (var entry in characters.Properties())
        {
            int id = int.Parse(entry.Name);
            var actor = (JObject)entry.Value;
            if (actor["referenceID"] != null && (int)actor["referenceID"] != id)
                throw new InvalidDataException(Text("Inconsistent character ID", "角色编号不一致"));
            actor["referenceID"] = id;
            actor.Remove("factionManager");
            data.sources.Add(id, actor);
            if (actor["relationships"] is JObject links)
            {
                var values = new List<(int, float[])>();
                foreach (var link in links.Properties())
                {
                    if (!int.TryParse(link.Name, out int other) || other == id ||
                        !(link.Value is JObject rel) || !(rel["relationshipScores"] is JArray scores) ||
                        scores.Count != 5 || scores.Any(v => v.Type != JTokenType.Float && v.Type != JTokenType.Integer)) continue;
                    var raw = scores.Values<float>().ToArray();
                    Character_Relationship.FloorScores(raw);
                    if (!raw.Any(v => float.IsNaN(v) || float.IsInfinity(v))) values.Add((other, raw));
                }
                data.pairs[id] = values;
                actor.Remove("relationships");
            }
        }
        if (campaign["PendingInheritance"] is JObject saved)
            saved.ToObject<PendingInheritance>(new JsonSerializer { TypeNameHandling = TypeNameHandling.None })
                .MergeInto(data.sources, data.pairs);
        return data;
    }

    // Player identity follows the role. Remove that pair first, then require unique NPC identities
    // on both sides. Duplicate IDs are deliberately marked ambiguous, never resolved by iteration order.
    Dictionary<int, Character_Trainable> Match(Character_Trainable player, IEnumerable<Character_Trainable> actors,
        HashSet<int> pending, List<string> excluded)
    {
        var result = new Dictionary<int, Character_Trainable> { [0] = player };
        var available = new Dictionary<string, Character_Trainable>();
        foreach (var actor in actors)
        {
            if (actor == null || actor == player || !string.IsNullOrEmpty(actor.fallbackPoolID)) continue;
            string id = Identity(actor);
            if (!string.IsNullOrWhiteSpace(id)) available[id] = available.ContainsKey(id) ? null : actor;
        }
        var unique = new Dictionary<string, (int source, bool duplicate)>();
        foreach (var entry in sources)
        {
            if (entry.Key == 0 || !string.IsNullOrEmpty((string)entry.Value["fallbackPoolID"])) continue;
            string id = Identity(entry.Value);
            if (!string.IsNullOrWhiteSpace(id))
                unique[id] = unique.TryGetValue(id, out var prior) ? (prior.source, true) : (entry.Key, false);
        }
        foreach (var entry in unique)
        {
            bool found = available.TryGetValue(entry.Key, out var actor);
            if (entry.Value.duplicate || (found && actor == null))
                excluded?.Add(PreviewName(entry.Key, sources[entry.Value.source]) + Text(" · ambiguous identity", " · 身份重复，无法唯一匹配"));
            else
            {
                result.Add(entry.Value.source, actor);
                if (!found) pending?.Add(entry.Value.source);
            }
        }
        return result;
    }

    static HashSet<string> Candidates(CampaignStartSelection selection)
    {
        var ids = new HashSet<string>();
        void Include(string id) { if (!string.IsNullOrWhiteSpace(id)) ids.Add(id); }
        var options = selection.selectedOptions;
        if (options.Count == 0 && selection.rootOption != null)
            options = new List<CampaignSettings_ExtraOptions> { selection.rootOption };
        foreach (var option in options)
        {
            if (option?.initializers == null) continue;
            foreach (var init in option.initializers)
            {
                var args = init?.initArguments;
                if (args == null || args.Count == 0) continue;
                switch (init.initClass)
                {
                    case "campaign_init_world":
                        var world = scr_System_Serializer.current.GetByNameOrID_WorldPlan(args[0]);
                        if (world?.npcInit == null) break;
                        foreach (var npc in world.npcInit)
                        {
                            if (npc == null) continue;
                            if (npc.actors == null || npc.actors.Count == 0) Include(npc.actorBaseID);
                            else foreach (var actor in npc.actors) Include(actor?.actorBaseID);
                        }
                        break;
                    case "campaign_init_partymembers": foreach (var id in args) Include(id); break;
                    case "campaign_init_factionVisitor": if (args.Count > 2) Include(args[2]); break;
                    case "campaign_init_companion":
                        if (args[0]?.StartsWith("preset:", StringComparison.Ordinal) == true) Include(args[0].Substring(7));
                        break;
                }
            }
        }
        return ids;
    }

    public string Preview(CampaignStartSelection selection, Character_Trainable player,
        Action<string, List<string>> showRow = null, bool compact = false)
    {
        Applicable = false;
        var summary = new StringBuilder();
        void Row(string label, List<string> lines = null)
        {
            summary.AppendLine(label);
            showRow?.Invoke(label, lines);
        }
        if (selection == null || player == null)
        {
            string prompt = Text("Select a campaign and player first.", "请先选择战役和玩家角色。");
            showRow?.Invoke(prompt, null);
            return prompt;
        }
        if (!compact && !string.IsNullOrEmpty(warning)) Row(warning);
        var excluded = new List<string>();
        var candidates = Candidates(selection);
        var matches = Match(player, selection.selectedCharacters.Values, null, excluded);
        string Name(int id) => matches[id]?.FullName ??
            PreviewName(Identity(sources[id]), sources[id]) +
            (candidates.Contains(Identity(sources[id])) ? Text(" (conditional)", "（待生成）") :
                Text(" (pending spawn)", "（等待角色出现）"));
        if (General || Sexual || Relationships)
        {
            if (!compact)
                Row(Text("Available progress · final eligibility depends on world generation",
                "可继承的进度 · 实际继承内容以世界生成结果为准"));
            foreach (var match in matches)
            {
                var actor = sources[match.Key];
                var lines = showRow == null ? null : new List<string>();
                var details = new List<string>();
                string progress = InheritedSkills.Preview(actor, General, Sexual, lines);
                if (!string.IsNullOrEmpty(progress)) details.Add(progress);
                if (Sexual && InheritedHistory.HasRecords(actor, match.Value, lines))
                    details.Add(Text("first experiences", "首次经历"));
                if (Relationships && pairs.TryGetValue(match.Key, out var links))
                {
                    int count = 0;
                    foreach (var link in links)
                    {
                        if (!matches.ContainsKey(link.other)) continue;
                        count++;
                        if (lines == null) continue;
                        var scores = link.scores;
                        lines.Add(Text("Toward ", "对") + Name(link.other) + " · " +
                            Text("Trust ", "信任 ") + scores[(int)RelationshipScoreType.Trust] +
                            Text(", goodwill ", "，好感 ") + scores[(int)RelationshipScoreType.Goodwill] +
                            Text(", desire ", "，欲望 ") + scores[(int)RelationshipScoreType.Desire] +
                            Text(", ill will ", "，恶感 ") + scores[(int)RelationshipScoreType.Badwill] +
                            Text(", fear ", "，恐惧 ") + scores[(int)RelationshipScoreType.Fear]);
                    }
                    if (count > 0) details.Add(Text($"{count} outgoing relationships", $"{count} 项关系"));
                }
                if (details.Count == 0) continue;
                Applicable = true;
                string name = (match.Key == 0 ? Text("Player · ", "玩家 · ") : "") + Name(match.Key);
                Row(name + " — " + string.Join(Text(", ", "、"), details), lines);
            }
        }
        if (Inventory)
        {
            var lines = showRow == null ? null : new List<string>();
            Row(inventory.Preview(lines), lines);
            Applicable |= inventory.HasItems;
        }
        if (!Applicable) Row(Text("No applicable progression selected.", "所选内容中没有可继承的进度。"));
        if (excluded.Count > 0 && (General || Sexual || Relationships))
            Row(Text($"Excluded characters ({excluded.Count})", $"未匹配角色（{excluded.Count}）"), excluded);
        if (compact && !string.IsNullOrEmpty(warning)) Row(warning);
        return summary.ToString();
    }

    public string Validate(CampaignStartSelection selection, Character_Trainable player)
    {
        var file = new FileInfo(Path);
        if (!file.Exists || file.Length != length || file.LastWriteTimeUtc != modified)
            return Text("The selected save changed or disappeared. Select a source again.", "所选存档已更改或不存在，请重新选择。");
        Preview(selection, player);
        return Applicable ? null : Text("No applicable progression. Change the selection or remove inheritance.", "没有可继承的内容，请更改选择或取消继承。");
    }

    internal string Apply(Dictionary<int, Character_Trainable> actors, out PendingInheritance pending)
    {
        var player = actors[0];
        var absent = new HashSet<int>();
        var matches = Match(player, actors.Values, absent, null);
        pending = new PendingInheritance { General = General, Sexual = Sexual };
        foreach (int id in absent) matches.Remove(id);
        int records = 0, relationships = 0;
        foreach (var match in matches)
        {
            var source = sources[match.Key];
            if (Sexual) records += InheritedHistory.Apply(source, match.Value, matches, sources);
            InheritedSkills.Apply(source, match.Value, General, Sexual);
        }
        if (Relationships)
            foreach (var pair in pairs)
            {
                if (!matches.TryGetValue(pair.Key, out var from) && !absent.Contains(pair.Key)) continue;
                foreach (var link in pair.Value)
                {
                    if (!matches.TryGetValue(link.other, out var to) && !absent.Contains(link.other)) continue;
                    if (from == null || to == null)
                        pending.Defer(pair.Key, link.other, link.scores);
                    else if (from.Relationships.ImportScores(to, link.scores)) relationships++;
                }
            }
        foreach (int id in absent) pending.Add(id, sources[id]);
        if (pending.Count == 0) pending = null;
        else pending.Bind(matches, absent, sources);
        var summary = new List<string> { Text($"{matches.Count} characters matched", $"匹配了 {matches.Count} 名角色") };
        if (pending != null) summary.Add(Text($"{pending.Count} characters pending spawn", $"{pending.Count} 名角色等待出现"));
        if (Sexual) summary.Add(Text($"{records} first experiences restored", $"继承了 {records} 条首次经历"));
        if (Relationships) summary.Add(Text($"{relationships} directed relationships restored", $"继承了 {relationships} 项单向关系"));
        if (Inventory)
        {
            int increased = inventory.Apply(player);
            summary.Add(Text($"{increased} stock types increased", $"增加了 {increased} 种物品的库存"));
        }
        return Text("Inheritance · ", "存档继承 · ") + string.Join(Text(", ", "，"), summary);
    }
}

// Donor IDs are local to this projection. Only Bound values are live campaign references.
public sealed class PendingInheritance
{
    public sealed class Link
    {
        public int From, To;
        public float[] Scores;

        [System.Runtime.Serialization.OnDeserialized]
        void OnDeserialized(System.Runtime.Serialization.StreamingContext context)
        {
            Character_Relationship.FloorScores(Scores);
        }
    }

    public bool General, Sexual;
    public Dictionary<string, JObject> Records = new Dictionary<string, JObject>();
    public Dictionary<int, int> Bound = new Dictionary<int, int>();
    public List<Link> Links = new List<Link>();
    [JsonIgnore] public int Count => Records.Count;
    [JsonIgnore] readonly HashSet<int> endpoints = new HashSet<int>();

    internal void Defer(int from, int to, float[] scores)
    {
        Links.Add(new Link { From = from, To = to, Scores = scores });
        endpoints.Add(from);
        endpoints.Add(to);
    }

    internal void Add(int id, JObject source)
    {
        var skills = InheritedSkills.Project(source, General, Sexual);
        bool history = Sexual && InheritedHistory.HasRecords(source);
        if (skills == null && !history && !endpoints.Contains(id)) return;
        var record = new JObject();
        foreach (var field in new[] { "referenceID", "baseID", "baseTemplateID", "firstName", "middleName", "lastName", "nameDisplayFormat" })
            if (source[field] != null) record[field] = source[field];
        if (skills != null) record["_Skills"] = skills;
        if (history)
        {
            record["Body"] = source["Body"];
            if (source["Memory"] != null) record["Memory"] = source["Memory"];
        }
        Records.Add(CampaignInheritance.Identity(source), record);
    }

    // Firsts can refer to someone without any inheritable progress of their own.
    static IEnumerable<JValue> References(JObject record)
    {
        foreach (var field in record.Descendants().OfType<JProperty>())
        {
            if (field.Name == "targets" && field.Value is JArray targets)
                foreach (var target in targets.OfType<JValue>()) yield return target;
            if (field.Name == "referenceID" && field.Parent != record && field.Value is JValue id)
                yield return id;
        }
    }

    public Dictionary<int, JObject> Participants = new Dictionary<int, JObject>();

    internal void Bind(Dictionary<int, Character_Trainable> matches, HashSet<int> absent, Dictionary<int, JObject> sources)
    {
        foreach (var record in Records.Values)
            foreach (var reference in References(record))
                if (int.TryParse(reference.ToString(), out int id) && sources.TryGetValue(id, out var source))
                {
                    endpoints.Add(id);
                    // Excluded and duplicate donor identities must stay name-only even when
                    // only one member of that group appears in the retained history.
                    Participants[id] = new JObject {
                        ["firstName"] = source["firstName"],
                        ["baseID"] = matches.ContainsKey(id) || absent.Contains(id)
                            ? CampaignInheritance.Identity(source) : ""
                    };
                }
        foreach (int id in endpoints)
            if (matches.TryGetValue(id, out var actor)) Bound[id] = actor.RefID;
        endpoints.Clear();
    }

    // A removed actor's reference may be reused for an unrelated character.
    internal void Forget(int reference)
    {
        foreach (var entry in Bound)
            if (entry.Value == reference)
            {
                Bound.Remove(entry.Key);
                Links.RemoveAll(link => link.From == entry.Key || link.To == entry.Key);
                break;
            }
    }

    public bool TryConsume(Character_Trainable actor, Dictionary<int, Character_Trainable> actors)
    {
        if (actor == null || actor.RefID <= 0 || !string.IsNullOrEmpty(actor.fallbackPoolID)) return false;
        string identity = CampaignInheritance.Identity(actor);
        if (identity == null || !Records.TryGetValue(identity, out var source) ||
            !actors.TryGetValue(actor.RefID, out var registered) || registered != actor) return false;
        foreach (var other in actors.Values)
            if (other != null && other != actor && other.RefID > 0 && string.IsNullOrEmpty(other.fallbackPoolID)
                && CampaignInheritance.Identity(other) == identity) return false;

        int id = (int)source["referenceID"];
        if (Sexual && source["Body"] != null)
        {
            var matches = new Dictionary<int, Character_Trainable>();
            foreach (var pair in Bound)
                if (actors.TryGetValue(pair.Value, out var live)) matches[pair.Key] = live;
            InheritedHistory.Apply(source, actor, matches, Participants);
        }
        InheritedSkills.Apply(source, actor, General, Sexual);
        Bound[id] = actor.RefID;
        for (int i = Links.Count - 1; i >= 0; i--)
        {
            var link = Links[i];
            if (!Bound.TryGetValue(link.From, out int from) || !Bound.TryGetValue(link.To, out int to)) continue;
            if (actors.TryGetValue(from, out var owner) && actors.TryGetValue(to, out var target))
                owner.Relationships.ImportScores(target, link.Scores);
            Links.RemoveAt(i);
        }
        Records.Remove(identity);
        return true;
    }

    // A later campaign can itself be a donor. Allocate disjoint IDs for still absent actors
    // before matching, including their directed scores and historical participant references.
    internal void MergeInto(Dictionary<int, JObject> sources,
        Dictionary<int, List<(int other, float[] scores)>> pairs)
    {
        int next = sources.Keys.Max();
        var ids = new Dictionary<int, int>();
        foreach (var pair in Bound)
            if (sources.ContainsKey(pair.Value)) ids.Add(pair.Key, pair.Value);
        foreach (var record in Records.Values)
        {
            int id = checked(++next);
            ids.Add((int)record["referenceID"], id);
            record["referenceID"] = id;
            sources.Add(id, record);
        }
        foreach (var participant in Participants)
            if (!ids.ContainsKey(participant.Key))
            {
                int id = checked(++next);
                ids.Add(participant.Key, id);
                sources.Add(id, participant.Value);
            }
        foreach (var record in Records.Values)
            foreach (var reference in References(record))
                reference.Value = int.TryParse(reference.ToString(), out int old) && ids.TryGetValue(old, out int mapped)
                    ? mapped : -1;
        foreach (var link in Links)
        {
            if (!ids.TryGetValue(link.From, out int from) || !ids.TryGetValue(link.To, out int to) ||
                link.Scores?.Length != 5 || link.Scores.Any(x => float.IsNaN(x) || float.IsInfinity(x))) continue;
            if (!pairs.TryGetValue(from, out var list)) pairs[from] = list = new List<(int, float[])>();
            list.Add((to, link.Scores));
        }
    }
}
