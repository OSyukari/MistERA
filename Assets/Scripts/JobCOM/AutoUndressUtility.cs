using System;
using System.Collections.Generic;

/// <summary>
/// Sex auto-undress (Docs/Interactions/Plan_SexAutoUndress.md). In a sex scene an act blocked only by equipment that can
/// come off is valid: coverage over CharaReq.minRevealingScore (TryClearCoverage, GetValidVariant's second pass) and, for
/// penetration, an occupiesCavity item in the organ (CanClearOccupancy). BuildPlan lists those pieces;
/// ActionPackage.TryStopForAutoUndress takes them off when the act is accepted.
/// </summary>
internal static class AutoUndressUtility
{
    internal struct Piece
    {
        public int wearerRef;
        public int itemRefID;
    }

    /// <summary>
    /// The package runs in a sex scene, where acts take off what is in their way: sex acts, and in-scene item/body
    /// interactions (COM_UseBodyEquipment, COM_UseTattooTool, COM_UseEnema, COM_LubeToy, COM_IngestItem).
    /// </summary>
    internal static bool Allows(ActionPackage p)
        => p != null && (p.job is Job_Sex_Group || p.AllowAutoUndress)
            && (p is ActionPackage_Sex
                || p.targetCOM is COM_UseBodyEquipment
                || p.targetCOM is COM_UseTattooTool
                || p.targetCOM is COM_UseEnema
                || p.targetCOM is COM_LubeToy
                || p.targetCOM is COM_IngestItem);

    /// <summary> taking it off runs an unequip event (lockable / unequipEventID), which may refuse </summary>
    internal static bool MayRefuse(Character_Trainable wearer, int itemRefID)
        => !string.IsNullOrEmpty(wearer?.Body?.ResolveEquip(itemRefID)?.Comp_Equippable?.UnequipEventID);

    /// <summary>
    /// The act may take this worn item off: not the act's own tool (a strap-on's artificial organ, the item an item act
    /// uses), not blocked in this scene (Job_Sex_Group.BlockAutoUndress), and an unequip event that can be asked now (not
    /// cooling down, not already pending - an open request is waited for, not repeated).
    /// </summary>
    internal static bool IsRemovable(Character_Trainable wearer, int itemRefID, ActionPackage p)
    {
        if (wearer?.Body == null || itemRefID == -1) return false;
        var comp = wearer.Body.ResolveEquip(itemRefID)?.Comp_Equippable;
        if (comp == null || IsActTool(wearer, itemRefID, p)) return false;
        if (p?.job is Job_Sex_Group scene && scene.IsAutoUndressBlocked(wearer.RefID, itemRefID)) return false;
        var eventID = comp.UnequipEventID;
        if (!string.IsNullOrEmpty(eventID))
        {
            // Event-driven APs (outside Job_Sex_Group) cannot suspend for a nested unequip event: treat event-gated gear as non-removable
            if (!(p?.job is Job_Sex_Group)) return false;
            if (EquipmentEventUtility.IsCoolingDown(wearer, eventID)
                || EquipmentEventUtility.IsPending(wearer, itemRefID, false)) return false;
        }
        return true;
    }

    static bool IsActTool(Character_Trainable wearer, int itemRefID, ActionPackage p)
    {
        if (p is ActionPackage_ItemSex itemSex && itemSex.ResolveSourceItem()?.RefID == itemRefID) return true;
        foreach (var part in wearer.Body.Body)
        {
            var artificial = part.artificialInternals;
            if (artificial == null) continue;
            for (int i = 0; i < artificial.Count; i++)
                if (artificial[i] != null && artificial[i].sourceItemRef == itemRefID) return true;
        }
        return false;
    }

    /// <summary>
    /// CharaReqUtility's minRevealingScore gate during the second pass (p.AutoUndressPass): true when taking removable
    /// pieces off brings c's coverage down to q.minRevealingScore. Outermost layer first; pieces that turn out not to be
    /// needed stay on. Items with revealing 0 or below add nothing to coverage and are never taken (a condom stays on).
    /// While BuildPlan collects (p.AutoUndressCollector), the pieces are added there - and pieces another requirement of the
    /// same act already takes count as off. On failure the blocking pieces go to p.AutoUndressBlockers / tooltip.
    /// </summary>
    internal static bool TryClearCoverage(CharaReq q, Character_Trainable c, ActionPackage p, List<string> tooltip)
    {
        if (p == null || !p.AutoUndressPass || !Allows(p) || c?.Body == null) return false;
        var collector = p.AutoUndressCollector;
        var off = new HashSet<int>();
        if (collector != null)
            foreach (var piece in collector) if (piece.wearerRef == c.RefID) off.Add(piece.itemRefID);

        var previous = BodyPart_Instance.SimulatedOff;
        BodyPart_Instance.SimulatedOff = off;
        try
        {
            int max = q.minRevealingScore;
            int score = CharaReqUtility.CoverageScore(q, c);
            if (score <= max) return true;

            var candidates = CoveringItemsOutermostFirst(c);
            var plan = new List<int>();
            for (int i = 0; i < candidates.Count && score > max; i++)
            {
                int id = candidates[i];
                if (off.Contains(id) || !IsRemovable(c, id, p)) continue;
                off.Add(id);
                plan.Add(id);
                score = CharaReqUtility.CoverageScore(q, c);
            }
            if (score > max)
            {
                if (collector != null) p.AutoUndressIncomplete = true;
                ReportBlockers(q, c, p, candidates, off, score, tooltip);
                return false;
            }
            // put back what was not needed after all (a hat taken while walking the list)
            for (int i = 0; i < plan.Count; i++)
            {
                off.Remove(plan[i]);
                if (CharaReqUtility.CoverageScore(q, c) <= max) { plan.RemoveAt(i); i--; }
                else off.Add(plan[i]);
            }
            if (collector != null)
                foreach (var id in plan) AddPiece(collector, c.RefID, id);
            return true;
        }
        finally
        {
            BodyPart_Instance.SimulatedOff = previous;
        }
    }

    /// <summary> c's worn items that add coverage (revealing above 0), Outer layer first, then Inner, then Skin </summary>
    static List<int> CoveringItemsOutermostFirst(Character_Trainable c)
    {
        var result = new List<int>();
        var refs = c.Body.EquippedItemRefs;
        for (var layer = BodyEquipLayer.Outer; layer > BodyEquipLayer.None; layer--)
        {
            for (int i = 0; i < refs.Count; i++)
            {
                int id = refs[i];
                if (id == -1 || result.Contains(id)) continue;
                var comp = c.Body.ResolveEquip(id)?.Comp_Equippable;
                if (comp == null || comp.equipLayer != layer || (int)comp.revealing <= 0) continue;
                result.Add(id);
            }
        }
        return result;
    }

    /// <summary> the non-removable pieces whose removal would lower the coverage still over the limit, as one line </summary>
    static void ReportBlockers(CharaReq q, Character_Trainable c, ActionPackage p, List<int> candidates, HashSet<int> off, int score, List<string> tooltip)
    {
        var names = new List<string>();
        foreach (var id in candidates)
        {
            if (off.Contains(id)) continue;
            off.Add(id);
            bool lowers = CharaReqUtility.CoverageScore(q, c) < score;
            off.Remove(id);
            if (lowers) names.Add(c.Body.ResolveEquip(id)?.DisplayName ?? "");
        }
        if (names.Count == 0) return;
        var line = LocalizeDictionary.QueryThenParse("ui_sex_autoUndressBlocked")
            .Replace("$name$", c.FirstName).Replace("$items$", String.Join(", ", names));
        tooltip?.Add(line);
        p.AutoUndressBlockers ??= new List<string>();
        if (!p.AutoUndressBlockers.Contains(line)) p.AutoUndressBlockers.Add(line);
    }

    // ---------- slot-based cavity conflict ----------
    // An act conflicts with an occupiesCavity item when its act organ has a slot the item is worn in (on that body) - any
    // sex act, not just penetration. Acts on worn toys (COM_EquippedToy) and an item act's own organ
    // (ActionPackage_ItemSex.ExemptsOccupiedOrgan) are exempt. Both directions: the act takes the item out
    // (BuildPlan), putting such an item in ends the act (Job_Sex_Group.EndActsUsingSlots).

    /// <summary>
    /// The act is subject to the cavity conflict: any sex act (ActionPackage_Sex), and penetration wherever it runs (as
    /// before); never an act on a worn toy (COM_EquippedToy). Touch interactions outside sex are not.
    /// </summary>
    internal static bool OccupancyApplies(COM com, ActionPackage p)
        => com != null && !(com is COM_EquippedToy) && (p is ActionPackage_Sex || COM_Sex.IsPenetrationCOM(com));

    /// <summary> the occupiesCavity items worn in any of organ's slots on its owner's body (empty list when none) </summary>
    internal static List<int> SlotOccupants(BodyInternal_Instance organ)
    {
        var result = new List<int>();
        if (organ?.Owner?.Body == null || !AnyOrganOccupied(organ.Owner.Body)) return result;
        organ.Owner.Body.CollectOccupyingItemsInSlots(organ.availableSlots, result);
        return result;
    }

    /// <summary> an item occupying one of organ's slots is worn (no allocation when nothing on the body occupies) </summary>
    internal static bool IsSlotOccupied(BodyInternal_Instance organ)
        => organ?.Owner?.Body != null && AnyOrganOccupied(organ.Owner.Body) && SlotOccupants(organ).Count > 0;

    static bool AnyOrganOccupied(Character_Body body)
    {
        var organs = body.Internals;
        for (int i = 0; i < organs.Count; i++) if (organs[i].IsOccupiedByEquipment) return true;
        return false;
    }

    /// <summary>
    /// An organ whose slots are occupied counts as free in a sex scene when every occupying item can come off.
    /// </summary>
    internal static bool CanClearOccupancy(BodyInternal_Instance organ, ActionPackage p)
    {
        if (organ == null || !Allows(p)) return false;
        var owner = organ.Owner;
        if (owner == null) return false;
        foreach (var id in SlotOccupants(organ)) if (!IsRemovable(owner, id, p)) return false;
        return true;
    }

    /// <summary>
    /// What the act takes off when it begins: the coverage pieces of the command's and its variant's requirements
    /// (re-running them with AutoUndressPass + a collector, so this always matches the gate), and for any sex act the
    /// occupiesCavity items in each pair's act organs' slots (the picked organ, else the one the pick would use).
    /// p.AutoUndressIncomplete afterwards: something in the act's way can no longer come off (changed since validation).
    /// </summary>
    internal static List<Piece> BuildPlan(ActionPackage p, List<Character_Trainable> doers, List<Character_Trainable> receivers)
    {
        var result = new List<Piece>();
        p.AutoUndressIncomplete = false;
        if (!Allows(p) || p.targetCOM == null || p.COMVariantID < 0) return result;

        bool pass = p.AutoUndressPass;
        p.AutoUndressPass = true;
        p.AutoUndressCollector = result;
        try
        {
            p.targetCOM.CollectAutoUndress(doers, receivers, p);
        }
        finally
        {
            p.AutoUndressCollector = null;
            p.AutoUndressPass = pass;
        }

        if (p is ActionPackage_Sex && OccupancyApplies(p.targetCOM, p) && p.ListEP != null)
        {
            foreach (var ep in p.ListEP)
            {
                if (ep == null) continue;
                foreach (bool doerSide in new[] { true, false })
                {
                    var organ = ep.AutoUndressOccupiedOrgan(doerSide);
                    if (organ?.Owner == null) continue;
                    foreach (var id in SlotOccupants(organ))
                    {
                        if (!IsRemovable(organ.Owner, id, p)) p.AutoUndressIncomplete = true;
                        else AddPiece(result, organ.Owner.RefID, id);
                    }
                }
            }
        }
        return result;
    }

    internal static void AddPiece(List<Piece> list, int wearerRef, int itemRefID)
    {
        for (int i = 0; i < list.Count; i++)
            if (list[i].wearerRef == wearerRef && list[i].itemRefID == itemRefID) return;
        list.Add(new Piece() { wearerRef = wearerRef, itemRefID = itemRefID });
    }
}
