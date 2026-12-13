public class Result_JobContainer
{

    public Entry_Condition entry_conditions = null;
    public Entry_Result entry_results = null;

    public void Apply(Job job, ActionPackage package, EvaluationPackage m, Character_Trainable c) { Apply(job as Job_Furniture, package, m, c); }

    public void Apply(Job_Furniture job, ActionPackage package, EvaluationPackage m, Character_Trainable c)
    {
        //Debug.Log("Validator_Result Apply on " + c.FirstName);
        if (job == null) return;
        if (job.ParentRoom == null) return;
        if (entry_conditions != null && !entry_conditions.Validate(job, package, m, c)) return;
        if (entry_results != null) entry_results.Apply(job, package, m, c);
    }

    public class Entry_Condition
    {

        public bool applyToDoer = false;
        public bool applyToReceiver = false;

        public bool Validate(Job job, ActionPackage package, EvaluationPackage m, Character_Trainable c)
        {
            bool isDoer = package.doer.Contains(c);
            bool isReceiver = package.receiver.Contains(c);
            if ((applyToDoer && isDoer) || (applyToReceiver && isReceiver))
            {

            }
            else return false;
            return true;
        }
    }

    public class Entry_Result
    {
        public bool isItemContainer = false;
        public bool isCharaContainer = false;

        public Result_SetItem setItem = null;
        public Result_LockChara lockChara = null;
        public bool ResetMaintenance = false;


        public class Result_SetItem
        {
            public bool isUnset = false;
            public string itemID = "";
            public ItemComponentTemplate_Harvestable comp = null;

            public Result_SetItem(ItemComponentTemplate_Harvestable comp)
            {
                this.comp = comp;
            }

            public void Apply(Job_Furniture job, ActionPackage package, EvaluationPackage m, Character_Trainable c)
            {
                if (isUnset)
                {
                    job.SetContainer(targetCrop:null, true);
                    return;
                }
                if (itemID != "")
                {

                }
                else
                {
                    if (comp != null) (job as Job_Furniture).SetContainer(comp);
                    else (job as Job_Furniture).SetContainer(comp, true);
                }
            }
        }

        public void Apply(Job_Furniture job, ActionPackage package, EvaluationPackage m, Character_Trainable c)
        {
            if (isCharaContainer && lockChara != null) lockChara.Apply(job, package, m, c);
            else if (isItemContainer && setItem != null) setItem.Apply(job, package, m, c);

            if (ResetMaintenance) job.Container.Maintenance();
        }

        public class Result_LockChara
        {
            public bool isUndo = false;
            public string statusID = "";
            public float statusSeverity = 0f;
            public bool locationLock = true;

            public void Apply(Job_Furniture job, ActionPackage package, EvaluationPackage m, Character_Trainable c)
            {
                if (isUndo) Unlock(job, package, m, c);
                else Lock(job, package, m, c);
            }

            protected void Lock(Job_Furniture job, ActionPackage package, EvaluationPackage m, Character_Trainable c)
            {
                if (locationLock && job.IsDivider && (!FurnitureOccupancyUtility.IsInFurnitureRoom(c, job)
                    || FurnitureOccupancyUtility.IsCarriedRef(c.RefID))) return;
                job.SetContainer(c);
                // restraint only: the lock gives no room (Docs/Prison/Plan_PrisonRework.md §6); its MemberType override
                // comes from the lock command's saved choice (PrisonCommand.Resolve)
                if (locationLock)
                {
                    c.LockFurnitureJob(job);
                    // locked in a divider (prison cell): inside it (Docs/Prison/Plan_PrisonRework.md)
                    if (job.IsDivider) FurnitureOccupancyUtility.Enter(c, job, OccupancyReason.Enter);
                }
                if (scr_System_Serializer.current.GetByNameOrID_Status_Base(statusID) != null) c.Stats.AddOrModStatus(statusID, statusSeverity);
            }

            protected void Unlock(Job_Furniture job, ActionPackage package, EvaluationPackage m, Character_Trainable c)
            {

                var list = job.SetContainer(c, true);
                foreach (var cc in list)
                {
                    if (locationLock)
                    {
                        cc.UnlockFurnitureJob();
                        // they resume their own MemberType; one the lock made a member leaves
                        (job.FactionOwner as Manageable)?.ClearLockOverride(cc);
                    }
                    if (scr_System_Serializer.current.GetByNameOrID_Status_Base(statusID) != null) cc.Stats.RemoveStatusByStringMatch(statusID);
                }

            }
        }
    }
}
