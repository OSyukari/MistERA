using System;
using System.Collections.Generic;

/// <summary>
/// Reusable enema syringe command (针筒灌肠) for Anus and Vagina.
/// Runs ActionPackage_ItemSex penetration with the syringe's ItemComponent_BodyInternal, injects an accessible liquid
/// consumable matching the target organ tag, and withdraws without equipping anything.
/// </summary>
public class COM_UseEnema : COM_UseItemCOM
{
    public string targetBodyTag = "anus";

    static bool IsPlayer(Character_Trainable actor) => actor == scr_System_CampaignManager.current.Player;

    bool IsEligibleOrgan(BodyInternal_Instance organ)
        => organ != null && organ.canContain && organ.hasTag(targetBodyTag)
            && !organ.IsOccupiedByEquipment && !organ.IsLiquidSealed;

    bool IsEligibleLiquid(Item_Instance item)
    {
        var ing = item?.Comp_Ingestible;
        if (ing == null || !ing.isLiquid || ing.amount <= 0f) return false;
        return ing.ingestMethod != null && ing.ingestMethod.Exists(m => m.bodyTags == targetBodyTag);
    }

    List<Inventory> GatherAccessibleInventories(Job job, List<Character_Trainable> doers,
        List<Character_Trainable> receivers, Character_Trainable master, I_IsJobGiver jobFaction)
    {
        var list = new List<Inventory>();
        void Add(Inventory inv) { if (inv != null && !list.Contains(inv)) list.Add(inv); }
        if (doers != null) for (int i = 0; i < doers.Count; i++) Add(doers[i]?.Inventory);
        if (receivers != null) for (int i = 0; i < receivers.Count; i++) Add(receivers[i]?.Inventory);
        if (master != null) Add(master.Inventory);
        if (job != null)
        {
            var factions = job.GetValidInventoryFactionsOf(doers, receivers, master);
            for (int i = 0; i < factions.Count; i++) Add(factions[i]?.Inventory);
        }
        Add((job?.ParentRoom?.FactionOwner ?? job?.FactionOwner ?? jobFaction)?.Inventory);
        return list;
    }

    bool HasEligibleLiquid(Job job, List<Character_Trainable> doers, List<Character_Trainable> receivers,
        Character_Trainable master, I_IsJobGiver jobFaction)
    {
        var invs = GatherAccessibleInventories(job, doers, receivers, master, jobFaction);
        for (int i = 0; i < invs.Count; i++)
        {
            var partners = ItemUseNoteUtility.Partners(invs[i]);
            for (int j = -1; j < partners.Count; j++)
            {
                var contents = (j < 0 ? invs[i] : partners[j].Inventory).Contents;
                if (contents == null) continue;
                for (int c = 0; c < contents.Count; c++)
                    if (IsEligibleLiquid(contents[c])) return true;
            }
        }
        return false;
    }

    bool CanApplyToWearer(Character_Trainable wearer)
    {
        if (wearer?.Body == null) return false;
        var internals = wearer.Body.Internals;
        for (int i = 0; i < internals.Count; i++)
            if (IsEligibleOrgan(internals[i])) return true;
        return false;
    }

    protected override bool ValidateCondition(List<string> tooltip, List<Character_Trainable> doers,
        List<Character_Trainable> receivers, COM com, out bool hardlock, COM_Variant variant = null,
        int actorCountMult = 1, I_IsJobGiver jobFaction = null, ActionPackage p = null)
    {
        if (!base.ValidateCondition(tooltip, doers, receivers, com, out hardlock, variant, actorCountMult, jobFaction, p))
            return false;
        if (variant == null) return true;
        var wearers = selfOnly || receivers == null || receivers.Count == 0 ? doers : receivers;
        foreach (var wearer in wearers)
            if (!CanApplyToWearer(wearer)) return false;
        return HasEligibleLiquid(p?.job, doers, receivers, p?.Master, jobFaction);
    }

    protected override bool ValidateCondition(List<string> tooltip, Character_Trainable doer, COM com,
        out bool hardlock, COM_Variant variant = null, I_IsJobGiver jobFaction = null, ActionPackage p = null)
    {
        if (!base.ValidateCondition(tooltip, doer, com, out hardlock, variant, jobFaction, p))
            return false;
        if (variant == null) return true;
        if (!CanApplyToWearer(doer)) return false;
        var single = doer != null ? new List<Character_Trainable>(1) { doer } : null;
        return HasEligibleLiquid(p?.job, single, null, p?.Master, jobFaction);
    }

    internal void Apply(Job job, List<Character_Trainable> doers, List<Character_Trainable> receivers,
        Character_Trainable master, Character_Trainable actor, Character_Trainable wearer)
    {
        if (actor == null || wearer?.Body == null || InnerItem == null) return;
        var room = actor.CurrentRoom;
        bool StillHere() => room != null && !actor.Deleted && !wearer.Deleted
            && actor.CurrentRoom == room && wearer.CurrentRoom == room;
        if (!StillHere()) return;

        var invs = GatherAccessibleInventories(job, doers, receivers, master, null);
        Item_Instance syringe = null;
        for (int i = 0; i < invs.Count && syringe == null; i++)
        {
            var found = invs[i].GetItem(InnerItem.ID);
            if (found != null && found.Comp_BodyInternal != null) syringe = found;
        }
        if (syringe == null) return;

        BodyInternal_Instance first = null;
        List<Event.EventEntry.Options> organOptions = null;
        foreach (var organ in wearer.Body.Internals)
        {
            if (!IsEligibleOrgan(organ)) continue;
            if (first == null) { first = organ; continue; }
            if (!IsPlayer(actor)) break;
            if (organOptions == null)
            {
                organOptions = new List<Event.EventEntry.Options>();
                organOptions.Add(OrganOption(first, syringe, invs, actor, wearer, StillHere));
            }
            organOptions.Add(OrganOption(organ, syringe, invs, actor, wearer, StillHere));
        }
        if (organOptions != null) StartChoice(actor, "Equipment_BodyTarget", organOptions);
        else if (first != null) ChooseLiquid(syringe, invs, actor, wearer, first, StillHere);
    }

    Event.EventEntry.Options OrganOption(BodyInternal_Instance organ, Item_Instance syringe, List<Inventory> invs,
        Character_Trainable actor, Character_Trainable wearer, Func<bool> stillHere)
    {
        return new Event.EventEntry.Options
        {
            option = organ.DisplayNameFull,
            onSelect = ev =>
            {
                EquipmentEventUtility.SetOutcome(ev, LocalizeDictionary.QueryThenParse("Equipment_BodyTarget_done")
                    .Replace("$actor$", actor.FirstName)
                    .Replace("$part$", organ.DisplayNameFull));
                ChooseLiquid(syringe, invs, actor, wearer, organ, stillHere);
            }
        };
    }

    void ChooseLiquid(Item_Instance syringe, List<Inventory> invs, Character_Trainable actor,
        Character_Trainable wearer, BodyInternal_Instance organ, Func<bool> stillHere)
    {
        if (!stillHere() || !IsEligibleOrgan(organ)) return;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var choices = new List<(Inventory inv, Item_Instance sample)>();
        for (int i = 0; i < invs.Count; i++)
        {
            var contents = invs[i].AvailableContents;
            if (contents == null) continue;
            for (int c = 0; c < contents.Count; c++)
            {
                var item = contents[c];
                if (!IsEligibleLiquid(item) || !seen.Add(item.BaseID)) continue;
                choices.Add((invs[i], item));
            }
        }
        if (choices.Count == 0) return;
        if (choices.Count == 1 || !IsPlayer(actor))
        {
            StartEnemaEvent(syringe, choices[0].inv, choices[0].sample.BaseID, choices[0].sample.DisplayName, actor, wearer, organ, stillHere);
            return;
        }
        var options = new List<Event.EventEntry.Options>(choices.Count);
        for (int i = 0; i < choices.Count; i++)
        {
            var (inv, sample) = choices[i];
            string baseID = sample.BaseID;
            string name = sample.DisplayName;
            options.Add(new Event.EventEntry.Options
            {
                option = name,
                tooltip = sample.Tooltip,
                onSelect = ev =>
                {
                    if (!stillHere() || !IsEligibleOrgan(organ) || inv.GetItem(baseID) == null)
                    {
                        EquipmentEventUtility.SetOutcome(ev, LocalizeDictionary.QueryThenParse("Equipment_ActionStale"));
                        return;
                    }
                    string key = actor == wearer ? "Equipment_EnemaLiquid_self_done" : "Equipment_EnemaLiquid_done";
                    EquipmentEventUtility.SetOutcome(ev, LocalizeDictionary.QueryThenParse(key)
                        .Replace("$actor$", actor.FirstName)
                        .Replace("$wearer$", wearer.FirstName)
                        .Replace("$part$", organ.DisplayName)
                        .Replace("$liquid$", name));
                    StartEnemaEvent(syringe, inv, baseID, name, actor, wearer, organ, stillHere);
                }
            });
        }
        StartChoice(actor, "Equipment_EnemaLiquid", options);
    }

    void StartEnemaEvent(Item_Instance syringe, Inventory liquidSource, string liquidBaseID, string liquidName,
        Character_Trainable actor, Character_Trainable wearer, BodyInternal_Instance organ, Func<bool> stillHere)
    {
        var manager = scr_UpdateHandler.current?.EventHandler;
        var def = scr_System_Serializer.current?.GetEventByID("Equipment_AdministerEnema");
        if (manager == null || def == null || manager.BlockedWithoutTargets(def, wearer)) return;

        var ev = new EventInstance(wearer, "Equipment_AdministerEnema", "", immediateInit: false);
        EquipmentEventUtility.BindItemSexContext(ev, syringe, organ, wearer, actor);
        ev.AppendStrings["item"] = new List<string> { syringe.DisplayName };
        ev.AppendStrings["liquid"] = new List<string> { liquidName };
        ev.AppendStrings["organ"] = new List<string> { organ.DisplayNameFull };
        bool injected = false;
        ev.FunctionCalls["enemaInject"] = new List<Action>
        {
            () =>
            {
                if (injected || !stillHere() || !IsEligibleOrgan(organ)) return;
                injected = true;
                var taken = ItemUseNoteUtility.TakeOne(liquidSource, liquidBaseID, null, out var provider);
                if (taken == null) return;
                ItemUseNoteUtility.NoteTaken(liquidSource, provider, actor, liquidBaseID, DisplayName());
                organ.Ingest(taken);
            }
        };
        ev.LoadNext(def, "");
        if (ev.isValid) manager.StartEvent(ev, false);
    }

    static void StartChoice(Character_Trainable actor, string eventID, List<Event.EventEntry.Options> options)
    {
        var instance = new EventInstance(actor, eventID, "");
        instance.StoredOptions["equipmentOptions"] = options;
        if (instance.isValid) scr_UpdateHandler.current.EventHandler.StartEvent(instance, false);
    }
}
