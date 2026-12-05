using System;
using System.Collections.Generic;

/// <summary>
/// Inventory commands for putting a permanent tattoo trace on a chosen body part, or removing one already
/// there (Docs/Body/Plan_TattooTool.md). The tool is reusable; the tattoo is a TraceDefinition_Permanent
/// (tag "tattoo"), not an equippable item, so there is no equip event / cooldown machinery here.
/// </summary>
public class COM_UseTattooTool : COM_UseItemCOM
{
    /// <summary> trace slot the tattoo sits on; the target part's traceSlots must contain it </summary>
    public BodyPartEquipSlot targetSlot;
    /// <summary> tattoo trace ids offered on this command's part, in option order </summary>
    public List<string> tattooIDs = new List<string>();

    static bool IsPlayer(Character_Trainable actor) => actor == scr_System_CampaignManager.current.Player;

    protected override bool ValidateCondition(List<string> tooltip, List<Character_Trainable> doers,
        List<Character_Trainable> receivers, COM com, out bool hardlock, COM_Variant variant = null,
        int actorCountMult = 1, I_IsJobGiver jobFaction = null, ActionPackage p = null)
    {
        if (!base.ValidateCondition(tooltip, doers, receivers, com, out hardlock, variant, actorCountMult, jobFaction, p))
            return false;
        if (variant == null) return true;
        var wearers = selfOnly || receivers == null || receivers.Count == 0 ? doers : receivers;
        foreach (var wearer in wearers)
            if (FindParts(wearer).Count == 0) return false;
        return true;
    }

    protected override bool ValidateCondition(List<string> tooltip, Character_Trainable doer, COM com,
        out bool hardlock, COM_Variant variant = null, I_IsJobGiver jobFaction = null, ActionPackage p = null)
    {
        return base.ValidateCondition(tooltip, doer, com, out hardlock, variant, jobFaction, p)
            && (variant == null || FindParts(doer).Count > 0);
    }

    /// <summary> the wearer's parts that hold traces on targetSlot (two arms) </summary>
    List<BodyPart_Instance> FindParts(Character_Trainable wearer)
    {
        var parts = new List<BodyPart_Instance>();
        if (wearer?.Body == null) return parts;
        foreach (var part in wearer.Body.Body)
        {
            if (part == null || !part.AllowTraces) continue;
            if (part.TraceSlots.Contains(targetSlot)) parts.Add(part);
        }
        return parts;
    }

    /// <summary> the tattoo of this id already sitting on the part's target slot, null if none </summary>
    TraceInstance FindTattoo(BodyPart_Instance part, string traceID)
    {
        foreach (var t in part.Traces)
            if (t.traceID == traceID && t.slot == targetSlot) return t;
        return null;
    }

    internal void Apply(FactionInventory source, Character_Trainable actor, Character_Trainable wearer)
    {
        if (actor == null || wearer == null || tattooIDs.Count == 0) return;
        var room = actor.CurrentRoom;
        bool StillHere() => room != null && !actor.Deleted && !wearer.Deleted
            && actor.CurrentRoom == room && wearer.CurrentRoom == room;
        if (!StillHere() || source?.GetItem(InnerItem.ID) == null) return;

        var parts = FindParts(wearer);
        if (parts.Count == 0) return;
        if (IsPlayer(actor) && parts.Count > 1)
        {
            // e.g. both arms: which one (same question event the piercing tool uses for its organ choice)
            var options = new List<Event.EventEntry.Options>();
            foreach (var part in parts) options.Add(PartOption(actor, wearer, part, StillHere));
            StartChoice(actor, "Equipment_BodyTarget", options);
            return;
        }
        ApplyToPart(actor, wearer, parts[0], StillHere);
    }

    Event.EventEntry.Options PartOption(Character_Trainable actor, Character_Trainable wearer,
        BodyPart_Instance part, Func<bool> stillHere)
    {
        string partLabel = PartLabel(actor, wearer, part);
        return new Event.EventEntry.Options
        {
            option = partLabel,
            onSelect = ev =>
            {
                EquipmentEventUtility.SetOutcome(ev, LocalizeDictionary.QueryThenParse("Equipment_BodyTarget_done")
                    .Replace("$actor$", actor.FirstName)
                    .Replace("$part$", partLabel));
                ApplyToPart(actor, wearer, part, stillHere);
            }
        };
    }

    /// <summary> "Alice's arm"; numbered among the parts sharing this slot only when there are several </summary>
    string PartLabel(Character_Trainable actor, Character_Trainable wearer, BodyPart_Instance part)
    {
        string label = LocalizeDictionary.QueryThenParse("bodyPart_Fulldisplayname")
            .Replace("$name$", wearer.FirstName).Replace("$part$", part.DisplayName);
        int count = 0, ordinal = 0;
        foreach (var other in FindParts(wearer))
        {
            if (other.DisplayName != part.DisplayName) continue;
            count++;
            if (other == part) ordinal = count;
        }
        return count > 1 ? $"{label} {ordinal}" : label;
    }

    void ApplyToPart(Character_Trainable actor, Character_Trainable wearer, BodyPart_Instance part, Func<bool> stillHere)
    {
        bool StillValid() => stillHere() && wearer.Body.Body.Contains(part) && part.TraceSlots.Contains(targetSlot);
        if (!StillValid()) return;

        // NPC: the first design this slot doesn't wear yet, no choice, never removes
        if (!IsPlayer(actor))
        {
            foreach (var id in tattooIDs)
            {
                if (FindTattoo(part, id) != null) continue;
                var def = TraceUtility.GetDefinition(id);
                if (def == null) continue;
                TraceUtility.Add(part, def, 1, TraceSource.From(actor), targetSlot);
                return;
            }
            return;
        }

        // player: one option per design (the ones this slot already wears disabled with the reason), then one
        // removal option per tattoo anywhere on the part
        var options = new List<Event.EventEntry.Options>();
        Event.EventEntry.Options only = null;
        int fitting = 0;
        foreach (var id in tattooIDs)
        {
            var def = TraceUtility.GetDefinition(id);
            if (def == null) continue;
            string blocked = FindTattoo(part, id) != null
                ? LocalizeDictionary.QueryThenParse("Equipment_TattooAlreadyThere") : "";
            var probe = new TraceInstance() { traceID = id };
            TraceSource.From(actor).WriteTo(probe);
            string tattooName = TraceUtility.FormatText(def.DisplayNameKey, probe, part);
            var option = new Event.EventEntry.Options
            {
                option = tattooName,
                tooltip = TraceUtility.FormatText(def.TooltipKey, probe, part),
                disabledReasonText = blocked,
                onSelect = ev =>
                {
                    if (!StillValid())
                    {
                        EquipmentEventUtility.SetOutcome(ev, LocalizeDictionary.QueryThenParse("Equipment_ActionStale"));
                        return;
                    }
                    TraceUtility.Add(part, def, 1, TraceSource.From(actor), targetSlot);
                    string key = actor == wearer ? "Equipment_TattooAdd_self_done" : "Equipment_TattooAdd_done";
                    EquipmentEventUtility.SetOutcome(ev, LocalizeDictionary.QueryThenParse(key)
                        .Replace("$actor$", actor.FirstName)
                        .Replace("$wearer$", wearer.FirstName)
                        .Replace("$part$", part.DisplayName)
                        .Replace("$trace$", tattooName));
                }
            };
            options.Add(option);
            if (blocked == "")
            {
                fitting++;
                only = option;
            }
        }
        foreach (var t in part.Traces)
        {
            if (t.Base == null || t.Base.tags == null || !t.Base.tags.Contains(TraceUtility.TattooTag)) continue;
            var target = t;
            string removeTraceName = TraceUtility.GetDisplayName(target, part);
            options.Add(new Event.EventEntry.Options
            {
                option = LocalizeDictionary.QueryThenParse("Equipment_TattooRemove")
                    .Replace("$trace$", removeTraceName),
                tooltip = LocalizeDictionary.QueryThenParse("Equipment_TattooRemove_tooltip"),
                onSelect = ev =>
                {
                    if (!StillValid())
                    {
                        EquipmentEventUtility.SetOutcome(ev, LocalizeDictionary.QueryThenParse("Equipment_ActionStale"));
                        return;
                    }
                    TraceUtility.Remove(part, target);
                    string key = actor == wearer ? "Equipment_TattooRemove_self_done" : "Equipment_TattooRemove_done";
                    EquipmentEventUtility.SetOutcome(ev, LocalizeDictionary.QueryThenParse(key)
                        .Replace("$actor$", actor.FirstName)
                        .Replace("$wearer$", wearer.FirstName)
                        .Replace("$part$", part.DisplayName)
                        .Replace("$trace$", removeTraceName));
                }
            });
        }
        // one design that fits, nothing to explain and nothing to remove: no question needed
        if (options.Count == 1 && fitting == 1)
        {
            only.onSelect(null);
            return;
        }
        if (options.Count > 0) StartChoice(actor, "Equipment_TattooDesign", options);
    }

    static void StartChoice(Character_Trainable actor, string eventID, List<Event.EventEntry.Options> options)
    {
        var instance = new EventInstance(actor, eventID, "");
        instance.StoredOptions["equipmentOptions"] = options;
        if (instance.isValid) scr_UpdateHandler.current.EventHandler.StartEvent(instance, false);
    }
}
