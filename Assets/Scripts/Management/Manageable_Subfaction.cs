using Newtonsoft.Json;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;


public class Manageable_Subfaction : Manageable
{
    [JsonIgnore] public override I_IsJobGiver getLocaleFaction { get {
            if (this.Parent != null) return this.Parent;
            else return this; 
        } }
    public Manageable_Subfaction()
    {

    }

    [JsonIgnore]
    public override Room_Instance MainExit
    {
        get
        {
            if (this.Parent != null) return this.Parent.MainExit;
            else return base.MainExit;
        }
    }
    /// <summary>
    /// Its own mainExit room from its MapPlan (e.g. a mall shop's sportswear_room), not the parent's MainExit: the rally
    /// job only counts a character as arrived inside a room this faction owns, which the parent's room never is.
    /// </summary>
    [JsonIgnore]
    public override Room_Instance RallyRoom
    {
        get
        {
            return base.MainExit ?? MainExit;
        }
    }
    [JsonIgnore]
    public override List<Manageable> ConnectedFactions
    {
        get
        {
            if (this.Parent != null) return this.Parent.ConnectedFactions;
            else return base.ConnectedFactions;
        }
    }
    [JsonIgnore]
    public override int MainExitCost
    {
        get
        {
            if (this.Parent != null) return this.Parent.MainExitCost;
            else return base.MainExitCost;
        }
    }

    public override bool isMealHourAt(int hour)
    {
        if (this.mealHours != null && this.mealHours.Count > 0) return this.mealHours.Contains(hour);
        return this.Parent != null && this.Parent.isMealHourAt(hour);
    }

    [JsonIgnore] public Manageable Parent
    {
        get
        {
            // Keep the saved object (members, inventory and jobs), but stop inheriting the
            // old host once the authored faction has become an independent location.
            var plan = string.IsNullOrEmpty(mapPlanID) ? null
                : scr_System_Serializer.current.GetByNameOrID_MapPlan(mapPlanID);
            if (plan != null && plan.floors.Count > 0) return null;
            if (_parent == null && parentID != "")
            {
                _parent = scr_System_CampaignManager.current.FindFactionByID(parentID);
            }
            return _parent;
        }
    }

    Manageable _parent = null;
    [JsonProperty] protected string parentID = "";

    public Manageable_Subfaction(string id, Manageable parent) : base(id)
    {
        _parent = parent;
        parentID = parent == null ? "" : parent.ID;
    }

    

}

