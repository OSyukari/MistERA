using System.Collections.Generic;

/// <summary>
/// Notes in a faction's daily report (Manageable.DailyReport misc messages, Management Overview) who took or borrowed
/// which item from its inventory and for what (the command's name). Character inventories and ownerless inventories
/// (the recycler) get no note.
/// </summary>
public static class ItemUseNoteUtility
{
    public static void Note(Inventory source, Character_Trainable user, string itemID, int count, string purpose)
    {
        if (source is FactionInventory fi) Note(fi.FactionOwner, user, itemID, count, purpose);
    }

    public static void Note(I_IsJobGiver source, Character_Trainable user, string itemID, int count, string purpose)
    {
        var faction = source?.Faction;
        if (faction == null || user == null || count <= 0 || string.IsNullOrEmpty(itemID)) return;
        faction.DailyReport.AddItemUseRecord(user, itemID, count, purpose);
    }

    /// <summary>
    /// A handheld toy used where it lies (Job_Sex_Group.RegisterActiveSexToy, not moved out of storage): notes the
    /// faction among the actors' inventory factions whose inventory holds it.
    /// </summary>
    public static void NoteInPlace(Item_Instance item, Job job, List<Character_Trainable> doers, List<Character_Trainable> receivers,
        Character_Trainable master, Character_Trainable user, string purpose)
    {
        if (item == null || job == null) return;
        var factions = job.GetValidInventoryFactionsOf(doers, receivers, master);
        for (int i = 0; i < factions.Count; i++)
        {
            if (factions[i]?.Inventory == null || !factions[i].Inventory.Contains(item)) continue;
            Note(factions[i], user, item.BaseID, 1, purpose);
            return;
        }
    }
}
