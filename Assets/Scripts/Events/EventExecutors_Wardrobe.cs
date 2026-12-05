using System.Collections.Generic;

/// <summary>
/// Change Outfit's outfit choice (Docs/Wardrobe/Plan_FreshenUpChangeOutfit.md §5): ListWardrobeOutfits builds the
/// options, ApplySelectedOutfit puts the pick on.
/// </summary>
public static class EventExecutors_Wardrobe
{
    /// <summary> AppendStrings value of the "what the schedule wants" option (kept apart from the wardrobe keys) </summary>
    public const string WantedKey = "#wanted";

    public static bool ListWardrobeOutfits(EventInstance owner, List<string> args)
    {
        if (args.Count < 3) return false;
        string selectedKey = args[2];
        var options = new List<Event.EventEntry.Options>();
        owner.StoredOptions[args[0]] = options;
        if (!EventUtility.TryResolveExecTargets(owner, args[1], out var targets) || targets == null) return true;
        var c = targets.Find(x => x != null);
        var wardrobe = c?.Wardrobe;
        if (wardrobe == null) return true;

        string worn = LocalizeDictionary.QueryThenParse("ui_freshen_outfit_worn");
        string activeKey = wardrobe.ActiveKey ?? "";

        // first: what the schedule (or a player-picked assignment) wants now - the NPC's own pick
        var wanted = wardrobe.WantedOutfit;
        string wantedName = wanted != null ? wanted.DisplayName : OutfitUtility.KeyDisplayName(OutfitUtility.Key_Default);
        string wantedText = LocalizeDictionary.QueryThenParse("ui_freshen_outfit_wanted").Replace("$outfit$", wantedName);
        if ((wanted != null ? wanted.key : "") == activeKey) wantedText += worn;
        options.Add(new Event.EventEntry.Options()
        {
            option = wantedText,
            isDefaultAccept = true,
            // right-click skip on the player's question takes the schedule too
            isDefaultCancel = true,
            onSelect = ev => ev.AppendStrings[selectedKey] = new List<string>() { WantedKey },
        });

        foreach (var entry in wardrobe.GetEntries())
        {
            var outfit = wardrobe.OutfitForKey(entry.key);
            // the default clothes are always there (null = the plain inventory clothes); other empty slots are skipped
            if (outfit == null && entry.key != OutfitUtility.Key_Default) continue;
            string text = outfit != null && !string.IsNullOrEmpty(outfit.name) ? $"{entry.DisplayName} —— {outfit.name}" : entry.DisplayName;
            bool isWorn = entry.key == OutfitUtility.Key_Default
                ? activeKey == "" || activeKey == OutfitUtility.Key_Default
                : activeKey == entry.key;
            if (isWorn) text += worn;
            string key = entry.key;
            bool wearable = outfit == null || ConditionalOutfit.CanWearOutfit(c, outfit);
            options.Add(new Event.EventEntry.Options()
            {
                option = text,
                onSelect = wearable ? (System.Action<EventInstance>)(ev => ev.AppendStrings[selectedKey] = new List<string>() { key }) : null,
                disabledReasonKey = wearable ? "" : "ui_freshen_outfit_cannotWear",
            });
        }
        return true;
    }

    public static bool ApplySelectedOutfit(EventInstance owner, List<string> args)
    {
        if (args.Count < 2) return false;
        if (!EventUtility.TryResolveExecTargets(owner, args[0], out var targets) || targets == null) return false;
        var c = targets.Find(x => x != null);
        var wardrobe = c?.Wardrobe;
        if (wardrobe == null || c.Body == null) return false;
        if (!owner.AppendStrings.TryGetValue(args[1], out var picked) || picked == null || picked.Count == 0) return false;
        string key = picked[0];

        var player = scr_System_CampaignManager.current.Player;
        bool playerChose = false;
        if (args.Count >= 3 && EventUtility.TryResolveExecTargets(owner, args[2], out var choosers) && choosers != null)
            playerChose = choosers.Contains(player);

        var before = new Dictionary<int, Item_Instance>();
        foreach (var id in c.EquippedItemRefs) before[id] = c.Body.ResolveEquip(id);

        if (key == WantedKey) wardrobe.ApplyWanted();
        else if (c == player) wardrobe.ApplyOutfit(wardrobe.OutfitForKey(key));
        else
        {
            // only the player can pick another outfit for an NPC; it holds until the schedule block ends
            if (playerChose) wardrobe.AssignOutfit(key);
            wardrobe.ApplyWanted();
        }

        var after = c.EquippedItemRefs;
        if (after.Count != before.Count) return true;
        foreach (var id in after)
        {
            if (!before.TryGetValue(id, out var item) || !ReferenceEquals(item, c.Body.ResolveEquip(id))) return true;
        }
        return false;
    }
}
