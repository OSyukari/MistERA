using System;
using System.Collections.Generic;
using Newtonsoft.Json;

/// <summary>
/// The injected masturbation spot command (com_furniture_masturbate, COM.injectOnly - Docs/SleepSex/Plan_SleepSexBehaviorNodes.md
/// §5.7): the actor reached the furniture it chose (Job_Furniture walked it there, into the divider when it is one), and on
/// completion starts its solo scene there (SleepSexUtility.StartSpotScene). Like ActionPackage_DividerMove a temporary transit
/// step - never refused, no EP execution (memory, EXP, relationship hooks).
/// </summary>
public class ActionPackage_SleepSexSpot : ActionPackage_Interaction
{
    // Only live between Execution and this minute's callback drain. AddActor
    // replaces the match even when the actor takes another job on the same furniture.
    [JsonIgnore] internal Job.COM_Match PendingAssignment { get; private set; }

    [JsonIgnore] public override bool isTemporaryAP { get { return true; } }

    public ActionPackage_SleepSexSpot() : base()
    {

    }
    public ActionPackage_SleepSexSpot(Job job, COM targetCOM, List<int> doer, List<int> receiver, int masterRef) : base(job, targetCOM, doer, receiver, masterRef)
    {

    }

    protected override ActionPackage CopyPackage()
    {
        var copy = new ActionPackage_SleepSexSpot(job, targetCOM, DoerRefs, ReceiverRefs, masterRef);
        copy.SetVariantID(this.validVariant);
        copy.LoggedBegin = this.LoggedBegin;
        return copy;
    }

    /// <summary> the actor's own decision - never refused </summary>
    protected override bool Evaluate()
    {
        if (!base.Evaluate()) return false;
        requestRate = 100;
        responseRate = 100;
        return isValid;
    }

    protected override bool Request(bool rebuildPackage = true, Memory_Response forceAccept = Memory_Response.None)
    {
        return base.Request(rebuildPackage, Memory_Response.Accept);
    }

    /// <summary> nothing was rolled </summary>
    public override void LogAcceptanceCheck(MessageCollect m = null)
    {
    }

    /// <summary> starts the solo scene here - skips base EP execution, like ActionPackage_PathTo / DividerMove </summary>
    protected override void Execution(MessageCollect m = null, List<Action> eventCollector = null)
    {
        if (!requested) Request();
        executeSuccessful = true;
        var spot = job as Job_Furniture;
        var c = doer.Count > 0 ? doer[0] : null;
        var handler = scr_UpdateHandler.current;
        if (spot == null || c == null || handler == null) return;
        PendingAssignment = spot.SpotAssignment(c.RefID);
        if (PendingAssignment == null) return;
        handler.AddEventCallback(() =>
        {
            var assignment = PendingAssignment;
            PendingAssignment = null;
            if (assignment != null && spot.SpotAssignment(c.RefID) == assignment)
                SleepSexUtility.StartSpotScene(c, spot, targetCOM);
        });
    }
}
