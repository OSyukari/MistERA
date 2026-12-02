using Newtonsoft.Json;

public interface I_ItemComponentTemplate_Comp
{
    public bool TryValidate(out string errorMsg);
    public ItemComponent_Base Instantiate(Item_Base itemBase);
}

public class ItemComponentTemplate
{
    public string compType = "ItemComponent_Base";
    [JsonIgnore] public string Tooltip{get{return "";}}
    // Shared data not copied
    public bool stackable = true;   // stackable = delete self and duplicate other
    protected bool serializeInstanceData = false;


    // ItemComponent_PhysicalData
    /* health
     * hardness
     * degradable
     * minutesTillDestroy
     * daysTillDestroy
     * destroyUnlessTag
     */
    // 
    public int minutesTillDestroy;
    public int daysTillDestroy;
    // ItemComponent_ThrowableWeapon
    public float breakThreshold;
    public float attackValue;



    // ItemComponent_Equippable
    public ItemComponentTemplate_Equippable comp_Equippable = null;
    // ItemComponent_Armor
    public ItemComponentTemplate_Defense comp_Defense = null;
    // add armor as tag for equippable, check destructible tag
    // get health and hardness from it
    // how do we calculate armor penetration
    public ItemComponentTemplate_Weapon comp_Weapon = null;



    // ItemComponent_Ingestible
    public ItemComponentTemplate_Ingestible comp_Ingestible = null;
    // ItemComponent_Edible
    public float nutritionValue;

    public ItemComponentTemplate_Craftable comp_Craftable = null;
    // ItemComponent_Harvestable
    public ItemComponentTemplate_Harvestable comp_Harvestable = null;
    // ItemComponent_Degradable
    public ItemComponentTemplate_Degradable comp_Degradable = null;

    public ItemComponentTemplate_Knowledges comp_Knowledge = null;

    public ItemComponentTemplate_Furniture Comp_Furniture = null;

    public ItemComponentTemplate_Recorder Comp_Recorder = null;
    public ItemComponentTemplate_Records Comp_Records = null;
    // ItemComponent_Contents (condoms)
    public ItemComponentTemplate_Contents comp_Contents = null;
    // ItemComponent_Media (movie discs, games - media activities, Job_MediaSession)
    public ItemComponentTemplate_Media comp_Media = null;
    // ItemComponent_Vibrator (vibrator, egg - vibration levels, pulse schedule, decay hold)
    public ItemComponentTemplate_Vibrator comp_Vibrator = null;
    // ItemComponent_BodyInternal (strap-on, dildo, onahole - item-owned artificial BodyInternal_Instance)
    public ItemComponentTemplate_BodyInternal comp_BodyInternal = null;
    public ItemComponent_Base Instantiate(Item_Base parent)
    {
        switch (compType)
        {
            case "ItemComponent_Equippable":
                return new ItemComponent_Equippable(parent);
            //case "ItemComponent_Armor":
            //    return new ItemComponent_Armor(health, hardness); 
            case "ItemComponent_Degradable":
                return new ItemComponent_Degradable(parent);
            case "ItemComponent_Ingestible":
                return new ItemComponent_Ingestible(parent);
            case "ItemComponent_Weapon":
                return new ItemComponent_Weapon(parent);
            case "ItemComponent_Defense":
                return new ItemComponent_Defense(parent);
            case "ItemComponent_Recorder":
                return new ItemComponent_Recorder(parent);
            case "ItemComponent_Records":
                return new ItemComponent_Records(parent);
            case "ItemComponent_Knowledges":
                return new ItemComponent_Knowledges(parent);
            case "ItemComponent_Furniture":
                return new ItemComponent_Furniture(parent);
            case "ItemComponent_Contents":
                return new ItemComponent_Contents(parent);
            case "ItemComponent_Media":
                return new ItemComponent_Media(parent);
            case "ItemComponent_Vibrator":
                return new ItemComponent_Vibrator(parent);
            case "ItemComponent_BodyInternal":
                return new ItemComponent_BodyInternal(parent);
            default:
                return null;

        }
    }
}

