using System.Collections.Generic;

/// <summary>
/// Notes in a faction's daily report (Manageable.DailyReport misc messages, Management Overview) who took or borrowed
/// which item from its inventory and for what (the command's name). Character inventories and ownerless inventories
/// (the recycler) get no note.
/// </summary>
public static class ItemUseNoteUtility
{
    internal static IReadOnlyList<Manageable> Partners(Inventory inventory) =>
        (inventory as FactionInventory)?.FactionOwner is Manageable owner
            ? owner.InventoryPartners : System.Array.Empty<Manageable>();

    internal static Inventory PhysicalSource(Inventory inventory, Item_Instance item)
    {
        if (inventory == null || item == null) return null;
        if (inventory.Contains(item)) return inventory;
        var partners = Partners(inventory);
        for (int i = 0; i < partners.Count; i++)
            if (partners[i].Inventory.Contains(item)) return partners[i].Inventory;
        return null;
    }

    // For commands which can still fail after taking an item, return it to the
    // physical provider on failure and call NoteTaken only when the action commits.
    internal static Item_Instance TakeOne(Inventory inventory, string id, Character_Trainable mealTarget, out Inventory provider)
    {
        provider = inventory;
        if (inventory is FactionInventory faction)
        {
            var taken = faction.RemoveLocal(id, 1);
            var partners = Partners(inventory);
            for (int i = 0; taken.Count == 0 && i < partners.Count; i++)
            {
                var partner = partners[i].Inventory;
                if (partner.GetLocalItemCount(id) <= 0) continue;
                taken = partner.RemoveLocal(id, 1);
                provider = partner;
            }
            if (taken.Count == 0) return null;
            if (mealTarget != null) faction.ApplyMealAdditives(mealTarget, taken[0]);
            return taken[0];
        }
        var items = inventory.RemoveItem(id, 1);
        return items != null && items.Count > 0 ? items[0] : null;
    }

    internal static void NoteTaken(Inventory inventory, Inventory provider, Character_Trainable user, string id, string purpose)
    {
        if (provider != inventory && (inventory as FactionInventory)?.FactionOwner is Manageable receiver
            && (provider as FactionInventory)?.FactionOwner is Manageable supplier)
        {
            receiver.DailyReport.AddInventoryLinkRecord(supplier, id, 1);
            supplier.DailyReport.AddInventoryLinkRecord(receiver, id, -1);
        }
        Note(provider, user, id, 1, purpose);
    }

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
            var provider = PhysicalSource(factions[i]?.Inventory, item);
            if (provider == null) continue;
            Note(provider, user, item.BaseID, 1, purpose);
            return;
        }
    }
}
