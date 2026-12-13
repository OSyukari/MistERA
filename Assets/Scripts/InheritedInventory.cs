using System;
using System.Collections.Generic;
using static CampaignInheritance;
using Newtonsoft.Json.Linq;

/// <summary>Portable stock from the player's managed permanent home. No live references cross campaigns.</summary>
public sealed class InheritedInventory
{
    readonly Dictionary<(string id, string name), int> stock = new Dictionary<(string, string), int>();
    readonly Dictionary<string, int> skipped = new Dictionary<string, int>();
    public bool HasItems => stock.Count != 0;

    static string Field(JToken token, string key) =>
        token is JObject obj && obj[key]?.Type == JTokenType.String ? (string)obj[key] : null;

    // Match Manageable.ManagerRefs, including the temporary status of a locked player.
    static JObject ManagedHome(JObject campaign)
    {
        var player = (campaign?["Characters"] as JObject)?["0"] as JObject;
        string id = Field(player?["factionManager"], "FactionID_Home");
        if (string.IsNullOrEmpty(id)) return null;
        var home = (campaign["Factions"] as JObject)?[id] as JObject;
        string status = Field(home?["charaGuestStatus"], "0");
        if (string.IsNullOrEmpty(status)) return null;
        string locked = Field((home["lockOverrides"] as JObject)?["0"], "typeID");
        if (!string.IsNullOrEmpty(locked)) status = locked;
        var plans = scr_System_Serializer.current.MasterList.MapPlans;
        var type = plans.GetByID_MemberType(status) ?? plans.GetByLegacyID_MemberType(status);
        return type?.isManager == true ? home : null;
    }

    // SaveFile's item-ID migrations run on the input before this projection.
    public static InheritedInventory Read(JObject campaign)
    {
        var result = new InheritedInventory();
        var home = ManagedHome(campaign);
        if (home == null) return result;
        var refs = (home["_inventory"] as JObject)?["contentRefs"] as JArray;
        if (refs == null) return result;
        var items = campaign["Items"] as JObject;
        var seen = new HashSet<int>();
        foreach (var token in refs)
        {
            if (token.Type != JTokenType.Integer || !int.TryParse(token.ToString(), out int id) ||
                id < 0 || !seen.Add(id))
            {
                result.Skip(Text("invalid or duplicate reference", "引用无效或重复"));
                continue;
            }
            result.ReadStack(items?[token.ToString()] as JObject);
        }
        return result;
    }

    void Skip(string reason)
    {
        skipped.TryGetValue(reason, out int count);
        skipped[reason] = count + 1;
    }

    static bool QuestMarker(string value) =>
        !string.IsNullOrEmpty(value) && (value.Equals("quest", StringComparison.OrdinalIgnoreCase)
            || value.StartsWith("quest_", StringComparison.OrdinalIgnoreCase)
            || value.StartsWith("item_quest", StringComparison.OrdinalIgnoreCase)
            || value.EndsWith("_quest", StringComparison.OrdinalIgnoreCase));

    void ReadStack(JObject item)
    {
        string id = Field(item, "parentID");
        if (string.IsNullOrEmpty(id) || item["count"]?.Type != JTokenType.Integer ||
            !int.TryParse(item["count"].ToString(), out int qty) || qty <= 0 ||
            (item["markForDelete"] != null && !JToken.DeepEquals(item["markForDelete"], new JValue(false))))
        {
            Skip(Text("missing, empty or deleted", "缺失、数量为零或已删除"));
            return;
        }
        var definition = scr_System_Serializer.current.GetByNameOrID_Item_Base(id);
        if (definition == null) { Skip(Text("unavailable item", "物品不可用")); return; }
        if (QuestMarker(id) || definition.Tags.Exists(QuestMarker)) { Skip(Text("quest item", "任务物品")); return; }
        if (definition.isTokenItem || (item["markTokenUsed"]?.ToString() ?? "0") != "0")
        {
            Skip(Text("token", "代币"));
            return;
        }

        // Only ordinary stacks can be reconstructed from base ID, name and quantity.
        // Also check current components in case the definition changed since the save.
        var slot = item["boundEquipSlot"]?.ToString() ?? "0";
        if ((slot != "0" && slot != "None") ||
            (item["compInstances"] != null && !(item["compInstances"] is JArray comps && comps.Count == 0)) ||
            item["$type"] != null || item["ownerRefID"] != null ||
            !string.IsNullOrEmpty(Field(item, "extraTooltip")) ||
            item["promptTags"] != null || item["promptTags_overrideBase"] != null || item["promptTags_slots"] != null ||
            definition.itemComps_Template.Exists(c => c.Instantiate(definition)?.Stackable == false))
        {
            Skip(Text("bound or has individual state", "已绑定或含独立状态"));
            return;
        }
        var key = (definition.id, Field(item, "nameOverwrite") ?? "");
        stock.TryGetValue(key, out int previous);
        stock[key] = (int)Math.Min(int.MaxValue, (long)previous + qty);
    }

    public string Preview(List<string> lines)
    {
        string label = HasItems
            ? Text($"Faction inventory ({stock.Count} item types)", $"势力库存（{stock.Count} 种物品）")
            : Text("No eligible stock from a player-managed home", "玩家管理的据点中没有可继承的物品");
        if (lines == null) return label;
        if (HasItems) lines.Add(Text("If you manage the new home, keep the higher quantity of each item.",
            "若你管理新据点，每种物品保留两份库存中较高的数量。"));
        foreach (var entry in stock)
        {
            var definition = scr_System_Serializer.current.GetByNameOrID_Item_Base(entry.Key.id);
            string name = definition?.DisplayName ?? entry.Key.id;
            if (entry.Key.name.Length > 0)
                name += " (" + entry.Key.name.Replace('<', '＜').Replace('>', '＞') + ")";
            lines.Add(name + " × " + entry.Value);
        }
        foreach (var entry in skipped)
            lines.Add(Text($"Skipped {entry.Value} · ", $"跳过 {entry.Value} 项 · ") + entry.Key);
        return label;
    }

    public int Apply(Character_Trainable player)
    {
        if (!HasItems) return 0;
        var home = player?.FactionManager?.Faction_Home;
        if (home?.Inventory == null || !home.isPlayerFaction) return 0;
        var inventory = home.Inventory;
        var missing = new Dictionary<(string id, string name), int>(stock);
        foreach (var item in inventory.Contents)
        {
            if (item == null || item.markForDelete || item.Count <= 0 || item.HasInstanceState ||
                item.boundEquipSlot != BodyPartEquipSlot.None || !string.IsNullOrEmpty(item.extraTooltip)) continue;
            var key = (item.BaseID, item.nameOverwrite ?? "");
            if (missing.TryGetValue(key, out int remaining))
                missing[key] = Math.Max(0, remaining - item.Count);
        }
        int added = 0;
        foreach (var entry in missing)
        {
            if (entry.Value <= 0) continue;
            inventory.AddItem(WorldManager.Instantiate(entry.Key.id, entry.Key.name, entry.Value));
            added++;
        }
        return added;
    }
}
