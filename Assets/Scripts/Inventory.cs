using System.Collections.Generic;
using UnityEngine;
using System;
using Unity;
using Newtonsoft.Json;


[System.Serializable]
public class FactionInventory : Inventory
{
    private I_IsJobGiver ownerCache = null;
    [JsonIgnore]
    public I_IsJobGiver FactionOwner
    {
        get
        {
            return ownerCache;
        }
    }
    public void ReEstablishParent(I_IsJobGiver FactionOwner)
    {
        this.ownerCache = FactionOwner;
    }

    public FactionInventory()
    {
    }

    public FactionInventory(I_IsJobGiver FactionOwner, List<string> tagTracker = null) : this()
    {
        if (tagTracker != null) tracksTag.AddRange(tagTracker);
        this.ownerCache = FactionOwner;
    }

    void Note(Manageable provider, string id, int count)
    {
        if (count <= 0) return;
        var receiver = (Manageable)ownerCache;
        receiver.DailyReport.AddInventoryLinkRecord(provider, id, count);
        provider.DailyReport.AddInventoryLinkRecord(receiver, id, -count);
    }

    // Each source offers its tokens and then its ordinary items before the next
    // source is consulted. Negative remaining amounts are shortages.
    public int ConsumeDaily(string tag, int remaining, Dictionary<string, int> tokens,
        List<Item_Instance> items, List<string> messages)
    {
        remaining = TickTokenItem(tag, remaining, tokens);
        if (remaining < 0) remaining = -TakeTaggedLocal(tag, -remaining, items, messages);
        var linked = Partners;
        for (int j = 0; remaining < 0 && j < linked.Count; j++)
        {
            var source = linked[j].Inventory;
            remaining = source.TickTokenItem(tag, remaining, tokens, this);
            if (remaining < 0) remaining = -source.TakeTaggedLocal(tag, -remaining, items, messages, this);
        }
        return remaining;
    }

    public int TickTokenItem(string tokenTag, int count, Dictionary<string, int> tokenrecord = null, FactionInventory receiver = null)
    {
        if (count >= 0) return count;   // count is a negative number
        var cTemp = Math.Abs(count);
        //Debug.LogError("TickTokenItem " + tokenTag + " " + count);
        List<Item_Instance> items = Contents.FindAll(x => !x.markForDelete && x.isToken && x.Count > 0 && x.Tags.Contains(tokenTag));

        foreach (var i in items)
        {
            if (cTemp <= 0) break;
            var modValue = Math.Min(i.Count, cTemp);
            i.markTokenUsed += modValue;
            receiver?.Note((Manageable)ownerCache, i.BaseID, modValue);
            count += modValue;
            foreach (string tag in i.Tags) if (tag != "" && tracker.ContainsKey(tag)) tracker[tag] -= modValue;
            cTemp -= modValue;
            if (tokenrecord != null)
            {
                if (tokenrecord.ContainsKey(i.DisplayName)) tokenrecord[i.DisplayName] += modValue;
                else tokenrecord[i.DisplayName] = modValue;
            }
        }

        return count;
    }

    /// <summary>
    /// if remove meal item then do not actually remove, instead send in a replacement<br/>
    /// source is allowed to be null
    /// </summary>
    /// <param name="baseID"></param>
    /// 
    /// <returns></returns>
    public Item_Instance RemoveItem(string baseID, Character_Trainable source)
    {
        var results = RemoveItem(baseID, 1);
        if (results.Count > 0)
        {
            ApplyMealAdditives(source, results[0]);
            return results[0];
        }
        return null;
    }

    public void ApplyMealAdditives(Character_Trainable source, Item_Instance item)
    {
        if (source != null) FactionOwner?.Faction?.MealManager?.CheckAdditives(source, item, item.Comp_Ingestible);
    }

    /// <summary>
    /// This will skip token items
    /// </summary>
    /// <param name="tag"></param>
    /// <param name="count"></param>
    /// <param name="list"></param>
    /// <returns></returns>
    public override bool RemoveItemByTag(string tag, int count, ref List<Item_Instance> list, ref List<string> message)
    {
        return TakeTaggedLocal(tag, count, list, message) == 0;
    }

    int TakeTaggedLocal(string tag, int count, List<Item_Instance> list, List<string> message, FactionInventory receiver = null)
    {
        var tempList = new Dictionary<string, int>();

        foreach (var item in this.Contents)
        {
            if (item.markForDelete || item.isToken) continue;
            if (!item.Tags.Contains(tag)) continue;
            if (item.Count < 1) continue;
            if (!tempList.ContainsKey(item.BaseID)) tempList.Add(item.BaseID, 0);
            tempList[item.BaseID] += item.Count;
        }
        foreach (var kvp in tempList)
        {
            if (count < 1) break;
            var removeCount = Math.Min(kvp.Value, count);
            var temp = RemoveLocal(kvp.Key, removeCount);
            receiver?.Note((Manageable)ownerCache, kvp.Key, removeCount);

            if (temp.Count > 0)
            {
                list.AddRange(temp);
                var names = new List<string>();
                foreach (var item in temp) names.Add(item.Print());
                message.AddRange(names);
                count -= removeCount;
            }
        }

        return count;
    }

    public override List<Item_Instance> RemoveItem(string baseID, int count)
    {
        var results = RemoveLocal(baseID, count);
        if (Partners.Count != 0) CompleteWithdrawal(results, baseID, null, count);
        return results;
    }

    void CompleteWithdrawal(List<Item_Instance> results, string baseID, Func<Item_Instance, bool> matches, int remaining)
    {
        foreach (var item in results) remaining -= item.Count;
        var linked = Partners;
        for (int j = 0; remaining > 0 && j < linked.Count; j++)
        {
            var source = linked[j];
            var taken = matches == null ? source.Inventory.RemoveLocal(baseID, remaining)
                                        : source.Inventory.RemoveMatchingLocal(matches, remaining);
            foreach (var item in taken)
            {
                remaining -= item.Count;
                Note(source, item.BaseID, item.Count);
                results.Add(item);
            }
        }
    }

    public List<Item_Instance> RemoveLocal(string baseID, int count)
    {
        var lists = Contents.FindAll(x => x.BaseID == baseID && !x.markForDelete && x.Count > 0);
        return WithdrawStacks(lists, count);
    }

    List<Item_Instance> WithdrawStacks(List<Item_Instance> lists, int count)
    {
        var results = new List<Item_Instance>();

        for (int i = lists.Count - 1; i >= 0; i--)
        {
            var item = lists[i];
            if (count < 1 || item == null) break;
            if (item.isToken || !this.FactionOwner.isPlayerFaction)
            {
                var vvvv = WorldManager.Instantiate(item.BaseID, item.DisplayName, count);
                results.Add(vvvv);
                break;
            }
            else if (item.Count <= count)
            {
                count -= item.Count;
                results.Add(item);
                this.Remove(item); // must go through Remove() to update contentRefs (the persisted store), not just the Contents cache; Remove() also decrements the tag tracker
            }
            else
            {
                var vv = WorldManager.Instantiate(item.BaseID, item.nameOverwrite, count);
                foreach (string tag in item.Tags) if (tag != "" && tracker.ContainsKey(tag)) tracker[tag] -= count;
                item.ModCount(-count);
                results.Add(vv);
            }
        }

        return results;
    }

    /// <summary>
    /// Takes up to count of baseID out of the actual stock and destroys it - also on a non-player inventory, where
    /// RemoveItem only hands out copies. For undoing what was put in (Job_Expedition.UndoExpeditionAdditions). Returns
    /// how many were removed (less than count when some are gone, e.g. looted or eaten).
    /// </summary>
    public int RemoveOwnStock(string baseID, int count)
    {
        int removed = 0;
        var lists = Contents.FindAll(x => x != null && !x.markForDelete && x.BaseID == baseID);
        for (int i = lists.Count - 1; i >= 0 && removed < count; i--)
        {
            var item = lists[i];
            int take = Math.Min(item.Count, count - removed);
            if (take <= 0) continue;
            if (item.Count <= take)
            {
                this.Remove(item);
                scr_System_CampaignManager.current.Unregister(item);
            }
            else
            {
                foreach (string tag in item.Tags) if (tag != "" && tracker.ContainsKey(tag)) tracker[tag] -= take;
                item.ModCount(-take);
            }
            removed += take;
        }
        return removed;
    }

    /// <summary>
    /// Same removal logic as RemoveItem(baseID, count), but scoped by an arbitrary predicate instead of
    /// BaseID equality - needed when a caller's grouping is finer than BaseID (e.g. SalesManager.ItemMatch,
    /// where two listings can share a BaseID but have different RetailIDs).
    /// </summary>
    public List<Item_Instance> RemoveItem(Func<Item_Instance, bool> matches, int count)
    {
        var results = RemoveMatchingLocal(matches, count);
        if (Partners.Count != 0) CompleteWithdrawal(results, null, matches, count);
        return results;
    }

    List<Item_Instance> RemoveMatchingLocal(Func<Item_Instance, bool> matches, int count)
    {
        return WithdrawStacks(Contents.FindAll(x => !x.markForDelete && x.Count > 0 && matches(x)), count);
    }

    public int ConsumeStock(string baseID, int count)
    {
        var taken = RemoveOwnStock(baseID, count);
        var linked = Partners;
        for (int j = 0; taken < count && j < linked.Count; j++)
        {
            int supplied = linked[j].Inventory.RemoveOwnStock(baseID, count - taken);
            Note(linked[j], baseID, supplied);
            taken += supplied;
        }
        return taken;
    }

    public bool RemoveAvailableInstance(Item_Instance item)
    {
        if (Contains(item)) { Remove(item); return true; }
        var linked = Partners;
        for (int j = 0; j < linked.Count; j++)
        {
            if (!linked[j].Inventory.Contains(item)) continue;
            linked[j].Inventory.Remove(item);
            Note(linked[j], item.BaseID, item.Count);
            return true;
        }
        return false;
    }


    public void UpdateTimeMinute(TimeSpan t)
    {
        //Debug.LogError("INVENTORY UpdateTimeMinute " + t.Minutes);

        if (Contents.Count < 1) return;
        for (int j = Contents.Count - 1; j >= 0; j--)
        {
            if (Contents[j] == null)
            {
                Debug.LogError("Inventory Tick null content skipping");
                continue;
            }
            Contents[j].Tick(t);

            if (Contents[j].markForDelete)
            {
                Item_Instance item = Contents[j];

                Contents.RemoveAt(j);
                contentRefs.Remove(item.RefID);
                OnContentsChanged();
                foreach (string tag in item.Tags) if (tag != "" && tracker.ContainsKey(tag)) tracker[tag] -= item.Count;
                scr_System_CampaignManager.current.Unregister(item);

            }
        }

    }


    public List<string> tracksTag = new List<string>();
    private Dictionary<string, int> tracker_cache = null;

    /// <summary>
    /// tracksTag plus whatever tags the owning Manageable's members currently need (GetMaintenanceCost_Chara),
    /// so the inventory tracks the right tags automatically as faction membership changes. Falls back to
    /// tracksTag alone when the owner isn't a Manageable (e.g. FactionOwner.Faction is null).
    /// </summary>
    [JsonIgnore]
    private List<string> TrackedTags
    {
        get
        {
            var owner = FactionOwner?.FactionOwnerRoot;
            if (owner == null) return tracksTag;
            var combined = new List<string>(tracksTag);
            foreach (var tag in owner.GetMaintenanceCost_Chara().Keys) if (!combined.Contains(tag)) combined.Add(tag);
            Utility.DistinctInPlace(combined);
            return combined;
        }
    }

    [JsonIgnore]
    public Dictionary<string, int> tracker
    {
        get
        {
            if (tracker_cache == null)
            {
                tracker_cache = new Dictionary<string, int>();
                foreach (var i in TrackedTags) if (!tracker_cache.ContainsKey(i)) tracker_cache.Add(i, GetLocalItemCountByTag(i));
            }

            return tracker_cache;
        }
    }

    /// <summary>
    /// Call when the set of tags this inventory should track may have changed, e.g. faction membership changed.
    /// </summary>
    public void InvalidateTracker()
    {
        tracker_cache = null;
    }

    public override Item_Instance Split(Item_Instance item, int count)
    {
        tracker_cache = null;
        return base.Split(item, count);
    }

    public override bool AddItem(Item_Instance i)
    {
        var temp = tracker;
        bool added = base.AddItem(i);
        if (added)
        {
            foreach (string tag in i.Tags) if (tag != "" && tracker.ContainsKey(tag)) tracker[tag] += i.Count;
        }
        return added;
    }

    public override void Remove(Item_Instance item)
    {
        base.Remove(item);
        foreach (string tag in item.Tags) if (tag != "" && tracker.ContainsKey(tag)) tracker[tag] -= item.Count;
    }

    public void Dump(FactionInventory target, List<string> tooltip= null)
    {
        var items = new List<Item_Instance>(this.Contents);
        foreach(var i in items)
        {
            this.Remove(i);
            target.AddItem(i);
            if (tooltip != null) tooltip.Add(i.Print());
        }
    }
}

public class CharacterInventory : Inventory
{

    Dictionary<I_CombatItem, List<CombatAction>> _combatActions = null;
    [JsonIgnore]
    public Dictionary<I_CombatItem, List<CombatAction>> CombatActions
    { get
        {
            if (_combatActions == null)
            {
                _combatActions = new Dictionary<I_CombatItem, List<CombatAction>>();
                foreach(var i in this.Contents)
                {
                   // Debug.Log($"CombatActions {i.DisplayName} isWeapon? {i.Comp_Weapon != null}");
                    if (i.Comp_Weapon == null) continue;
                    _combatActions.Add(i, i.CombatActions);
                }
            }
            return _combatActions;
        } }


    public override bool AddItem(Item_Instance item)
    {
        if (item == null) return false;
        if (item.RefID <= -2)
        {
            // virtual outfit pieces belong to the wardrobe, never to an inventory
            Debug.LogError($"CharacterInventory: refused virtual outfit piece [{item.DisplayName}] ({item.RefID}) for {ownerCache?.FirstName}");
            return false;
        }
        if (item.Comp_Weapon != null) _combatActions = null;
        // a worn item keeps its own refID (the body slots point at it): never merge it into another stack
        if (ownerCache != null && ownerCache.Body != null && ownerCache.Body.IsEquipped(item.RefID))
        {
            if (!contentRefs.Contains(item.RefID))
            {
                contentRefs.Add(item.RefID);
                contents_cache = null;
                OnContentsChanged();
            }
            return true;
        }
        return base.AddItem(item);
    }

    /// <summary> owned clothes changed: the owner's redress candidates are stale </summary>
    protected override void OnContentsChanged()
    {
        ownerCache?.ClearRedressCache();
    }

    /// <summary> losing a worn item also takes it off the owner (worn items stay in the inventory) </summary>
    public override void Remove(Item_Instance item)
    {
        if (item == null) return;
        if (item.Comp_Weapon != null) _combatActions = null;
        bool had = contentRefs.Contains(item.RefID);
        base.Remove(item);
        if (had)
        {
            if (item.boundEquipSlot != BodyPartEquipSlot.None) item.SetBoundEquipSlot(BodyPartEquipSlot.None);
            if (ownerCache != null) ownerCache.OnInventoryItemLost(item);
        }
    }

    private Character_Trainable ownerCache = null;
    [JsonIgnore]
    public Character_Trainable FactionOwner
    {
        get
        {
            return ownerCache;
        }
    }
    public void ReEstablishParent(Character_Trainable charaOwner)
    {
        this.ownerCache = charaOwner;
    }

    public CharacterInventory()
    {
    }

    public CharacterInventory(Character_Trainable charaOwner, List<string> tagTracker = null) : this()
    {
        this.ownerCache = charaOwner;
    }


}


public class Inventory
{

    [JsonProperty] protected List<int> contentRefs = new List<int>();
    [JsonIgnore] public List<int> ContentRefs { get { return contentRefs; } }
    protected List<Item_Instance> contents_cache = null;

    /// <summary>
    /// This is a cached list, to remove item properly remove from contentrefs
    /// </summary>
    [JsonIgnore]
    public List<Item_Instance> Contents
    {
        get
        {
            if (contents_cache == null)
            {
                contents_cache = new List<Item_Instance>();
                if (contentRefs == null) contentRefs = new List<int>();
                foreach (var item in contentRefs)
                {
                    var i = scr_System_CampaignManager.current.FindItemInstanceByID(item);
                    if (i == null) continue;
                    else contents_cache.Add(i);
                }
            }
            return contents_cache;
        }
        set
        {
            contents_cache = null;
            OnContentsChanged();
        }
    }

    /// <summary> the item list changed (added / removed - not a stack's count) </summary>
    protected virtual void OnContentsChanged() { }
    public void Destroy()
    {
        foreach (var i in contentRefs)
        {
            var item = scr_System_CampaignManager.current.FindItemInstanceByID(i);
            scr_System_CampaignManager.current.Unregister(item);
        }
        this.contentRefs.Clear();
        this.Contents = null;
    }

    public virtual bool AddItem(Item_Instance i)
    {
        if (i == null) return false;
        bool log = scr_System_CampaignManager.current.Recycler != this && scr_System_CentralControl.current.LogPrefs.DLog_Inventory;
        bool added = false;

        if (!added)
        {
            var v = this.Contents.Find(x => x.canStackWith(i));
            if (v != null)
            {
                if (log) Debug.Log($"Merging item {i.DisplayName}x{i.Count}|{i.RefID}| with {v.DisplayName}x{v.Count}|{v.RefID}|");
                added = true;
                v.ModCount(i.Count);
                scr_System_CampaignManager.current.Unregister(i);
            }
        }

        if(!added)
        {
            added = true;
            this.contentRefs.Add(i.RefID);
            this.contents_cache = null;
            OnContentsChanged();
        }

        return added;

    }

    public void AddItem(List<Item_Instance> list)
    {
        if (list == null || list.Count < 1) return;
        foreach (var ii in list) AddItem(ii);
    }
    [JsonIgnore] protected IReadOnlyList<Manageable> Partners =>
        (this as FactionInventory)?.FactionOwner is Manageable owner ? owner.InventoryPartners : Array.Empty<Manageable>();

    // Read-only view for selectors. Never persist, tick or mutate this list.
    [JsonIgnore] public List<Item_Instance> AvailableContents
    {
        get
        {
            var linked = Partners;
            if (linked.Count == 0) return Contents;
            var all = new List<Item_Instance>(Contents);
            for (int j = 0; j < linked.Count; j++) all.AddRange(linked[j].Inventory.Contents);
            return all;
        }
    }

    public Item_Instance GetItem(string id)
    {
        var own = GetLocalItem(id);
        if (own != null) return own;
        var linked = Partners;
        for (int j = 0; j < linked.Count; j++)
        {
            var found = linked[j].Inventory.GetLocalItem(id);
            if (found != null) return found;
        }
        return null;
    }

    Item_Instance GetLocalItem(string id)
    {
        if (id == "") return null;
        foreach (var item in Contents)
        {
            if (item.BaseID != id) continue; //!= baseID) continue; // && !item.markForDelete) i += item.Count;
            else if (item.markForDelete) continue;
            return item;
            /*
            if (!item.isToken && !item.markForDelete) i += item.Count;
            else if (item.isToken && !item.markForDelete) i += item.InnerCount;*/
        }

        //Debug.Log("Faction check item [" + baseID + "] count result [" + i + "]");
        return null;
    }
    public List<Item_Instance> GetItemByTag(string tag)
    {
        List<Item_Instance> results = new List<Item_Instance>();
        if (tag == "") return results;
        AppendLocalMatches(tag, results);
        var linked = Partners;
        for (int j = 0; j < linked.Count; j++) linked[j].Inventory.AppendLocalMatches(tag, results);
        return results;
    }

    void AppendLocalMatches(string tag, List<Item_Instance> results)
    {
        foreach (var item in Contents)
            if (!item.markForDelete && item.Tags.Contains(tag)) results.Add(item);
    }

    public int GetItemCount(string baseID)
    {
        long count = GetLocalItemCount(baseID);
        var linked = Partners;
        for (int j = 0; j < linked.Count; j++) count += linked[j].Inventory.GetLocalItemCount(baseID);
        return (int)Math.Min(count, int.MaxValue);
    }

    public int GetLocalItemCount(string baseID)
    {
        int i = 0;
        if (baseID == "") return 0;
        foreach (var item in Contents)
        {
            if (item.BaseID != baseID) continue; // && !item.markForDelete) i += item.Count;
            else if (item.markForDelete) continue;
            else i += item.Count;
            /*
            if (!item.isToken && !item.markForDelete) i += item.Count;
            else if (item.isToken && !item.markForDelete) i += item.InnerCount;*/
        }

        //Debug.Log("Faction check item [" + baseID + "] count result [" + i + "]");
        return i;
    }

    public int GetItemCountByTag(string itemTag)
    {
        long count = GetLocalItemCountByTag(itemTag);
        var linked = Partners;
        for (int j = 0; j < linked.Count; j++) count += linked[j].Inventory.GetLocalItemCountByTag(itemTag);
        return (int)Math.Min(count, int.MaxValue);
    }

    public int GetLocalItemCountByTag(string itemTag)
    {
        int i = 0;
        foreach (var item in Contents) if (item.Tags.Contains(itemTag) && !item.markForDelete) i += item.Count;

        //Debug.Log("Faction check item [" + baseID + "] count result [" + i + "]");
        return i;
    }

    [JsonIgnore] public List<Item_Instance> ContentsPrintable { get
        {
            return Contents.FindAll(x => x.Displayable);
        } }

    public void AddContentToDict(ref Dictionary<string, int> dict)
    {
        foreach(var item in Contents)
        {
            if (!dict.ContainsKey(item.BaseID)) dict.Add(item.BaseID, 0);
            dict[item.BaseID] += item.Count;
        }
    }

    public bool HasRequiredItems(ItemEntry entry, int count, bool localOnly = false)
    {
        if (entry.itemID == "" || count == 0) return true;
        long need = (long)entry.itemCount * count;
        if (need > int.MaxValue) return false;
        long have = GetLocalItemCount(entry.itemID);
        if (have >= need || localOnly) return have >= need;
        var linked = Partners;
        for (int j = 0; j < linked.Count && have < need; j++) have += linked[j].Inventory.GetLocalItemCount(entry.itemID);
        return have >= need;
    }

    public bool HasWeapon()
    {
        foreach (var i in this.Contents)
        {
            if (i.Comp_Weapon != null && i.CombatActions.Count > 0) return true;
        }
        return false;
    }

    public bool Contains(Item_Instance item)
    {
        return this.Contents.Contains(item);
    }
    public virtual void Remove(Item_Instance item)
    {
        if (this.ContentRefs.Contains(item.RefID))
        {
            this.contents_cache = null;
            this.ContentRefs.Remove(item.RefID);
            OnContentsChanged();
            //this.Contents.Remove(item);
        }
    }

    /// <summary>
    /// Split self item inner count by count, and return the count 
    /// </summary>
    /// <param name="item"></param>
    /// <param name="count"></param>
    /// <returns></returns>
    public virtual Item_Instance Split(Item_Instance item, int count)
    {
        if (!Contains(item))
        {
            Debug.LogError("Error Inventory Split: does not contain itemRef");
            return null;
        }
        if (count <= 0) return null;
        if (count >= item.Count)
        {
            Remove(item);
            return item;
        }
        var newInstance = WorldManager.Instantiate(item.BaseID, item.nameOverwrite, count);
        item.ModCount(-count);
        return newInstance;
    }


    /// <summary>
    /// This will skip token items
    /// </summary>
    /// <param name="tag"></param>
    /// <param name="count"></param>
    /// <param name="list"></param>
    /// <returns></returns>
    public virtual bool RemoveItemByTag(string tag, int count, ref List<Item_Instance> list, ref List<string> message)
    {
        var tempList = new Dictionary<string, int>();

        foreach (var item in this.Contents)
        {
           // if (item.isToken) continue;
            if (!item.Tags.Contains(tag)) continue;
            if (item.Count < 1) continue;
            if (!tempList.ContainsKey(item.BaseID)) tempList.Add(item.BaseID, 0);
            tempList[item.BaseID] += item.Count;
        }
        foreach (var kvp in tempList)
        {
            if (count < 1) break;
            var removeCount = Math.Min(kvp.Value, count);
            var temp = RemoveItem(kvp.Key, removeCount);

            if (temp.Count > 0)
            {
                list.AddRange(temp);
                var names = new List<string>();
                foreach (var item in temp) names.Add(item.Print());
                message.AddRange(names);
                count -= removeCount;
            }
        }

        return count == 0;
    }
    public virtual List<Item_Instance> RemoveItem(string baseID, int count)
    {
        var lists = Contents.FindAll(x => x.BaseID == baseID);
        var results = new List<Item_Instance>();

        for (int i = lists.Count - 1; i >= 0; i--)
        {
            var item = lists[i];
            if (count < 1 || item == null) break;
            if (item.Count <= count)
            {
                count -= item.Count;
                //foreach (string tag in item.Tags) if (tag != "" && tracker.ContainsKey(tag)) tracker[tag] -= item.Count;
                results.Add(item);
                this.Remove(item); // must go through Remove() to update contentRefs (the persisted store), not just the Contents cache
            }
            else
            {
                var vv = WorldManager.Instantiate(item.BaseID, item.nameOverwrite, count);
               // foreach (string tag in item.Tags) if (tag != "" && tracker.ContainsKey(tag)) tracker[tag] -= count;
                item.ModCount(-count);
                results.Add(vv);
            }
        }

        return results;
    }
    public string PrintContent(string breakSymbol = " ", bool printFullContent = false)
    {
        /*
        if (!printFullContent)
        {
            List<string> list = new List<string>();
            //foreach(var kvp in tracker) list.Add(kvp.Key+":"+kvp.Value);
            foreach (KeyValuePair<string, int> kvp in tracker) list.Add(kvp.Key + ":" + kvp.Value);// tokentracker[stringkey] + "+" + );
            string s = "Total Item Count [" + Contents.Count + "], TagsTracker " + String.Join(verticalBreak ? "\n" : "|", list);
            return s;
        }
        else
        {*/
        List<string> list = new List<string>();
            //foreach(var kvp in tracker) list.Add(kvp.Key+":"+kvp.Value);
            foreach (var item in Contents) list.Add(item.Print());// tokentracker[stringkey] + "+" + );
            return String.Join(breakSymbol, list);
        //}
    }
}

