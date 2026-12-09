using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Linq;

/// <summary>
/// Sex auto-undress (Docs/Interactions/Plan_SexAutoUndress.md): an act in a sex scene that passed only by taking equipment
/// off (AutoUndressPass) takes it off when accepted, before its begin text. A piece that refuses aborts the act and is
/// blocked for the scene; a piece whose unequip event has not answered yet stops the act until it does, then the scene
/// re-injects it into the running round (Job_Sex_Group.ResolveAutoUndressWaits) - like an answered condom demand.
/// </summary>
public abstract partial class ActionPackage
{
    /// <summary>Opt-in for event-driven sex APs (EventAPPreview.autoUndress / canExecuteCOM): enables AutoUndressUtility
    /// outside Job_Sex_Group for non-event-gated covering/occupying equipment.</summary>
    [JsonIgnore] public bool AllowAutoUndress = false;
    /// <summary>
    /// GetValidVariant's second pass (Evaluate): the strict pass found no variant, so coverage over minRevealingScore counts
    /// as met when the covering pieces can come off (AutoUndressUtility.TryClearCoverage). True after Evaluate = this
    /// package is only valid by undressing. Transient.
    /// </summary>
    [JsonIgnore] public bool AutoUndressPass = false;
    /// <summary> set while AutoUndressUtility.BuildPlan re-runs the requirement checks: TryClearCoverage adds its pieces here </summary>
    [JsonIgnore] internal List<AutoUndressUtility.Piece> AutoUndressCollector = null;
    /// <summary> why the second pass failed: the pieces that would have to come off but can't (tooltip) </summary>
    [JsonIgnore] internal List<string> AutoUndressBlockers = null;
    /// <summary> set by AutoUndressUtility.BuildPlan: something in the act's way can no longer come off </summary>
    [JsonIgnore] internal bool AutoUndressIncomplete = false;

    /// <summary>
    /// Evaluate's variant pick with the auto-undress second pass: strict first (an over-clothes variant always wins over
    /// undressing for a bare one), then - in a sex scene only, and only when nothing passed - with AutoUndressPass.
    /// </summary>
    int GetValidVariantWithAutoUndress(int actorCountMult)
    {
        AutoUndressPass = false;
        AutoUndressBlockers = null;
        int tooltipCount = tooltip.Count;
        int index = targetCOM.GetValidVariant(ref this.tooltip, job, this.doer, this.receiver, false, actorCountMult, this.Master, this);
        if (index != -1 || !AutoUndressUtility.Allows(this)) return index;

        AutoUndressPass = true;
        var scratch = new List<string>();
        int second = targetCOM.GetValidVariant(ref scratch, job, this.doer, this.receiver, false, actorCountMult, this.Master, this);
        if (second >= 0)
        {
            // valid after all: the strict pass's reasons no longer apply
            if (tooltip.Count > tooltipCount) tooltip.RemoveRange(tooltipCount, tooltip.Count - tooltipCount);
            return second;
        }
        AutoUndressPass = false;
        if (AutoUndressBlockers != null) tooltip.AddRange(AutoUndressBlockers);
        return index;
    }

    /// <summary>
    /// The pieces this package takes off when it begins (tooltip preview: AutoUndressPreview). Empty unless it is only
    /// valid by undressing or its organ is occupied by a removable item.
    /// </summary>
    internal List<AutoUndressUtility.Piece> GetAutoUndressPlan()
    {
        return AutoUndressUtility.BuildPlan(this, this.doer, this.receiver);
    }

    /// <summary> one tooltip line listing what this act takes off ("" when nothing) </summary>
    [JsonIgnore] public string AutoUndressPreview
    {
        get
        {
            if (!AutoUndressUtility.Allows(this)) return "";
            var plan = GetAutoUndressPlan();
            if (plan.Count == 0) return "";
            var names = new List<string>();
            var refusing = new List<string>();
            foreach (var piece in plan)
            {
                var wearer = scr_System_CampaignManager.current.FindInstanceByID(piece.wearerRef);
                var item = wearer?.Body?.ResolveEquip(piece.itemRefID);
                if (item == null) continue;
                string name = LocalizeDictionary.QueryThenParse("ui_sex_autoUndressPiece")
                    .Replace("$name$", wearer.FirstName).Replace("$item$", item.DisplayName);
                if (AutoUndressUtility.MayRefuse(wearer, piece.itemRefID)) refusing.Add(name);
                else names.Add(name);
            }
            var line = names.Count > 0 ? LocalizeDictionary.QueryThenParse("ui_sex_autoUndressPreview").Replace("$items$", String.Join(", ", names)) : "";
            if (refusing.Count > 0)
            {
                var refuseLine = LocalizeDictionary.QueryThenParse("ui_sex_autoUndressMayRefuse").Replace("$items$", String.Join(", ", refusing));
                line = line.Length > 0 ? line + "\n" + refuseLine : refuseLine;
            }
            return line;
        }
    }

    /// <summary>
    /// Right after acceptance (Tick), before the begin text and any condom demand: takes off what is in the act's way.
    /// True = the act stopped here (a piece refused: aborted; an unequip event still open: waits in the scene).
    /// </summary>
    bool TryStopForAutoUndress(MessageCollect m)
    {
        if (!AutoUndressUtility.Allows(this) || !(job is Job_Sex_Group scene)) return false;
        var plan = GetAutoUndressPlan();
        if (m == null) m = job.m;
        var room = PackageRoom;
        if (AutoUndressIncomplete)
        {
            // validated while it could come off, but no longer (another act's unequip event is open on it, a cooldown...)
            FailureReason = LocalizeDictionary.QueryThenParse("ui_sex_autoUndressStale");
            tooltip.Add(FailureReason);
            m?.AddMessage_Before(new DescriptionCollector(FailureReason, new List<int>(actorRefs)), room);
            StopAccepted();
            return true;
        }
        if (plan.Count == 0) return false;

        var campaign = scr_System_CampaignManager.current;
        var firstDoer = doer.Count > 0 ? doer[0] : null;
        var waiting = new List<AutoUndressUtility.Piece>();
        var changed = new List<Character_Trainable>();
        string failedName = null;
        foreach (var piece in plan)
        {
            var wearer = campaign.FindInstanceByID(piece.wearerRef);
            int itemRef = piece.itemRefID;
            if (wearer?.Body == null || !wearer.Body.IsEquipped(itemRef)) continue;
            var item = wearer.Body.ResolveEquip(itemRef);
            string itemName = item?.DisplayName ?? "";
            // the wearer takes their own things off when acting; otherwise the (first) doer does it
            var initiator = DoerRefs.Contains(wearer.RefID) || firstDoer == null ? wearer : firstDoer;
            bool hasEvent = AutoUndressUtility.MayRefuse(wearer, itemRef);
            int wearerRef = wearer.RefID;
            Action<bool> finished = hasEvent ? ok => scene.NoteAutoUndressOutcome(wearerRef, itemRef, ok) : (Action<bool>)null;
            bool started = wearer.RequestUnequipItem(itemRef, -1, true, initiator == wearer, null, finished, initiator);
            if (!wearer.Body.IsEquipped(itemRef))
            {
                if (!changed.Contains(wearer)) changed.Add(wearer);
                m?.AddMessage_Before(new DescriptionCollector(LocalizeDictionary.QueryThenParse("ui_sex_autoUndressLog")
                    .Replace("$doer$", initiator.FirstName).Replace("$name$", wearer.FirstName).Replace("$item$", itemName),
                    new List<int>() { wearer.RefID, initiator.RefID }), room);
                continue;
            }
            if (hasEvent && started)
            {
                waiting.Add(piece);
                continue;
            }
            scene.BlockAutoUndress(wearerRef, itemRef);
            failedName = LocalizeDictionary.QueryThenParse("ui_sex_autoUndressPiece").Replace("$name$", wearer.FirstName).Replace("$item$", itemName);
            break;
        }
        foreach (var c in changed) c.NotifyConsciousClothingChange(BodyEquipLayer.None);

        if (failedName != null)
        {
            FailureReason = LocalizeDictionary.QueryThenParse("ui_sex_autoUndressFailed").Replace("$items$", failedName);
            tooltip.Add(FailureReason);
            m?.AddMessage_Before(new DescriptionCollector(FailureReason, new List<int>(actorRefs)), room);
            StopAccepted();
            return true;
        }
        if (waiting.Count == 0) return false;

        // the act waits for the events' answers; the scene re-injects a continuation once every piece is off
        int acceptedVariant = COMVariantID;
        bool repeatAfter = toggleRepeat;
        bool resumeDemandAnswered = demandAnswered;
        ActionPackage resume = this.Copy();
        resume.Reset(true);
        resume.demandAnswered = resumeDemandAnswered;
        StopAccepted();
        scene.WaitForAutoUndress(waiting, new List<int>(actorRefs), new List<int>(DoerRefs), () =>
        {
            if (resume == null) return;
            if (!resume.Validate()) return;
            if (resume.COMVariantID != acceptedVariant) resume.SetVariantID(acceptedVariant);

            // Move, do not share or rebuild: retain the actual pairs, organs, attitudes and acceptance result.
            resume.packages = packages;
            packages = new List<EvaluationPackage>();
            foreach (var accepted in resume.packages)
            {
                accepted.TransferAcceptedDemand(this, resume);
                accepted.Evaluate(true);
                accepted.ApplyPersonalityMods();
            }
            resume.requested = true;
            resume.requestAccepted = true;
            resume.acceptedDemandPendingBegin = true;
            resume.autoUndressResumed = true;
            resume.toggleRepeat = repeatAfter;
            scene.InjectPackage(resume, true);
            resume = null;
        });
        return true;
    }

    /// <summary>
    /// Event-driven auto-undress (ExecuteAPOnSingleChara): synchronously removes covering/occupying non-event-gated
    /// pieces right before executing the AP. Returns false (with FailureReason set) if a piece could not be removed.
    /// </summary>
    internal bool TryApplyAutoUndressImmediate(MessageCollect m)
    {
        if (!AllowAutoUndress || !AutoUndressUtility.Allows(this)) return true;
        var plan = GetAutoUndressPlan();
        var room = PackageRoom;
        if (AutoUndressIncomplete)
        {
            FailureReason = LocalizeDictionary.QueryThenParse("ui_sex_autoUndressStale");
            tooltip.Add(FailureReason);
            return false;
        }
        if (plan.Count == 0) return true;

        var campaign = scr_System_CampaignManager.current;
        var firstDoer = doer.Count > 0 ? doer[0] : null;
        var changed = new List<Character_Trainable>();
        foreach (var piece in plan)
        {
            var wearer = campaign.FindInstanceByID(piece.wearerRef);
            int itemRef = piece.itemRefID;
            if (wearer?.Body == null || !wearer.Body.IsEquipped(itemRef)) continue;
            var item = wearer.Body.ResolveEquip(itemRef);
            string itemName = item?.DisplayName ?? "";
            var initiator = DoerRefs.Contains(wearer.RefID) || firstDoer == null ? wearer : firstDoer;
            wearer.RequestUnequipItem(itemRef, -1, true, initiator == wearer, null, null, initiator);
            if (!wearer.Body.IsEquipped(itemRef))
            {
                if (!changed.Contains(wearer)) changed.Add(wearer);
                m?.AddMessage_Before(new DescriptionCollector(LocalizeDictionary.QueryThenParse("ui_sex_autoUndressLog")
                    .Replace("$doer$", initiator.FirstName).Replace("$name$", wearer.FirstName).Replace("$item$", itemName),
                    new List<int>() { wearer.RefID, initiator.RefID }), room);
                continue;
            }
            foreach (var c in changed) c.NotifyConsciousClothingChange(BodyEquipLayer.None);
            FailureReason = LocalizeDictionary.QueryThenParse("ui_sex_autoUndressFailed")
                .Replace("$items$", LocalizeDictionary.QueryThenParse("ui_sex_autoUndressPiece").Replace("$name$", wearer.FirstName).Replace("$item$", itemName));
            tooltip.Add(FailureReason);
            return false;
        }
        foreach (var c in changed) c.NotifyConsciousClothingChange(BodyEquipLayer.None);
        return true;
    }

    /// <summary> a continuation re-injected after its undress events: it still owes the condom demand check it stopped before </summary>
    [JsonProperty] bool autoUndressResumed = false;

    /// <summary> the accepted act ends here without executing (as a stopped demand act does) </summary>
    void StopAccepted()
    {
        duration = 0;
        toggleRepeat = false;
        internalState = AP_Status.refused;
        LoggedBegin = true;
    }
}
