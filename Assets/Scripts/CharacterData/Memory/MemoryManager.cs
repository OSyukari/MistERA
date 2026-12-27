using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using System;
using Newtonsoft.Json;
using System.Linq;


/// <summary>
/// Manage Interaction Memory and Character Experiences
/// </summary>
public class MemoryManager
{

    /// <summary>
    /// Used for timestop
    /// </summary>
    public class MemoryPackage
    {
        public MemoryPackage() { }
        public MemoryPackage(Character_Trainable c)
        {
            lastLocationRef = scr_System_CampaignManager.current.GetCharaRoomInstance(c.RefID).RefID;

            lastEquipRefs.Clear();
            lastEquipRefs.AddRange(c.EquippedItemRefs);

            foreach (var part in c.Body.Internals)
            {
                if (part.Base.exposedKojoID != "")
                {
                    if (!exposedBodyRefs.ContainsKey(part.baseID)) exposedBodyRefs.Add(part.baseID, 2);
                    exposedBodyRefs[part.baseID] = Math.Min(part.GetRevealingScore(BodyEquipLayer.None), exposedBodyRefs[part.baseID]);
                }

                if (part.canContain)
                {
                    if (!container.ContainsKey(part.baseID)) container.Add(part.baseID, 0);
                    container[part.baseID] = Math.Max(container[part.baseID], (int)part.CurrentlyContained);
                }
            }

            furnitureLock = c.FurnitureLockRef;
            var pleasure = c.Stats.SexStimulation;
            var pain = c.Stats.Pain;
            pleasureSeverity = pleasure == null ? 0 : (int)pleasure.Severity;
            painSeverity = pain == null ? 0 : (int)pain.Severity;
        }

        public int lastLocationRef = -1;
        public List<int> lastEquipRefs = new List<int>();
        public Dictionary<string, int> exposedBodyRefs = new Dictionary<string, int>();
        public int painSeverity = 0;
        public int pleasureSeverity = 0;
        public Dictionary<string, int> container = new Dictionary<string, int>();
        public int furnitureLock = 0;
        
    }

    public MemoryPackage timestopMemory = null;
    public MemoryPackage consciousnessMemory = null;
    /// <summary>Partner RefIDs this character had conscious bedtime sex with before falling asleep; consumed on wake-up.</summary>
    public List<int> bedtimeSexPartnerRefs = new List<int>();

    public void RecordBedtimeSexPartner(int partnerRef)
    {
        if (partnerRef < 0 || (Owner != null && partnerRef == Owner.RefID)) return;
        bedtimeSexPartnerRefs ??= new List<int>();
        if (!bedtimeSexPartnerRefs.Contains(partnerRef)) bedtimeSexPartnerRefs.Add(partnerRef);
    }

    public void TimestopStart()
    {
        timestopMemory = new MemoryPackage(Owner);
    }

    public void TimestopEnd()
    {
        timestopMemory = null;
    }

    public void ConsciousnessLost_TryStart()
    {
        if (consciousnessMemory != null) return;
        consciousnessMemory = new MemoryPackage(Owner);
    }
    public void ConsciousnessRegained_End()
    {
        consciousnessMemory = null;
        bedtimeSexPartnerRefs?.Clear();
    }
    //public ExperienceManager Experience;
    //public SexLogManager SexLogManager;

    [JsonProperty] protected SortedList<long, Memory_Entry> entries = null;

    // snapshot list for external readers, refilled in place only after entries gained/lost an entry
    // (internal code indexes entries.Values directly). A merge into Last leaves it valid.
    List<Memory_Entry> _Entries = new List<Memory_Entry>();
    bool _entriesDirty = true;
    [JsonIgnore] public List<Memory_Entry> Entries
    {
        get {
            if (_entriesDirty)
            {
                if (entries == null) entries = new SortedList<long, Memory_Entry>();
                _entriesDirty = false;
                _Entries.Clear();
                _Entries.AddRange(entries.Values);
            }
            return _Entries;
        }
    }

    [JsonProperty] protected long lastRef = long.MinValue;

    [JsonIgnore] public Memory_Entry Last { get {

            if (entries == null || entries.Count < 1) return null;
            if (lastRef != long.MinValue && entries.TryGetValue(lastRef, out var value)) return value;
            lastRef = entries.Keys[entries.Count - 1];
            return entries.Values[entries.Count - 1]; } }

    private int ownerRef = -1;
    private Character_Trainable owner = null;
    [JsonIgnore] public Character_Trainable Owner
    {
        get
        {
            if (owner == null && ownerRef > -1) owner = scr_System_CampaignManager.current.FindInstanceByID(ownerRef);
            return owner;
        }
    }
    public void ReEstablishParent(Character_Trainable c) 
    {
        this.ownerRef = c.RefID;
        this.owner = c;

        foreach (var i in Entries) i.ReEstablishParent(c);
        //UpdateBlacklist();
    }

    public MemoryManager()
    {
        this.entries = new SortedList<long, Memory_Entry>();
    }
    public MemoryManager(Character_Trainable c):this()
    {
        ReEstablishParent(c);
    }

    public void Tick(int minutes = 1)
    {
        if (minutes <= 0) return;
        var t = minutes;
        // ClearCache();
        bool clearcache = false;
        if (Owner.Stats.isConsciousnessUnconscious) t *= 2;
        for (int i = entries.Count - 1; i >= 0; i--)
        {
            var entry = entries.Values[i];
            clearcache = (entry.Tick(t) && entry.HasStatMod) || clearcache;
            if (entry.Duration == 0)
            {
                entries.RemoveAt(i);
                _entriesDirty = true;
            }
        }
        if (clearcache) ClearCache();
    }

    /// <summary>
    /// Removes negative mood and stress deductions from all active (non-expired) memories, preserving positive
    /// moodlets and lust, and refreshes cached moodlets and attitudes.
    /// </summary>
    public bool ClearActiveNegativeMoodAndStress()
    {
        if (entries == null || entries.Count == 0) return false;
        bool changed = false;
        var values = entries.Values;
        for (int i = 0; i < values.Count; i++)
        {
            var entry = values[i];
            if (entry == null || entry.Duration == 0) continue;
            if (entry.ClearNegativeMoodAndStress()) changed = true;
        }
        if (changed) ClearCacheKeepEntries();
        return changed;
    }

    static bool HasStatModWithSign(List<Stat_Modifier> mods, int sign)
    {
        if (mods == null) return false;
        for (int i = 0; i < mods.Count; i++)
        {
            var m = mods[i];
            if (m == null || m.valueType != Stat_Modifier_Type.number) continue;
            string raw = !string.IsNullOrEmpty(m.valueString_backup) ? m.valueString_backup : m.valueString;
            if (int.TryParse(raw, out int val))
            {
                if (sign < 0 && val < 0) return true;
                if (sign > 0 && val > 0) return true;
            }
        }
        return false;
    }

    static bool EntryReferencesTarget(Memory_Entry entry, int targetRef)
    {
        if (entry == null || entry.interactions == null) return false;
        var interactions = entry.interactions;
        for (int i = 0; i < interactions.Count; i++)
        {
            var inst = interactions[i];
            if (inst == null || inst.targets == null) continue;
            for (int t = 0; t < inst.targets.Count; t++)
            {
                if (inst.targets[t] == targetRef) return true;
            }
        }
        return false;
    }

    /// <summary>
    /// True if any non-expired memory within window references targetRef and carries negative mood/stress or a Refuse response.
    /// Zero-LINQ, scans newest-first.
    /// </summary>
    public bool HasRecentNegativeMemoryWith(int targetRef, TimeSpan window)
    {
        if (entries == null || entries.Count == 0 || scr_System_Time.current == null) return false;
        DateTime cutoff = scr_System_Time.current.getCurrentTime() - window;
        var values = entries.Values;
        for (int i = values.Count - 1; i >= 0; i--)
        {
            var entry = values[i];
            if (entry == null) continue;
            if (entry.EndTime < cutoff) break;
            if (entry.Duration == 0) continue;
            if (!EntryReferencesTarget(entry, targetRef)) continue;

            if (HasStatModWithSign(entry.Mod_Mood, -1) || HasStatModWithSign(entry.Mod_Stress, -1))
                return true;

            var interactions = entry.interactions;
            if (interactions == null) continue;
            for (int j = 0; j < interactions.Count; j++)
            {
                var inst = interactions[j];
                if (inst == null) continue;
                if (inst.response == Memory_Response.Refuse || inst.Mood < 0 || inst.Stress < 0)
                    return true;
            }
        }
        return false;
    }

    /// <summary>
    /// True if any non-expired memory within window carries positive mood/stress or activity/recreation/job/cooking tags.
    /// Zero-LINQ, scans newest-first.
    /// </summary>
    public bool HasRecentPositiveOrActivityMemory(TimeSpan window)
    {
        if (entries == null || entries.Count == 0 || scr_System_Time.current == null) return false;
        DateTime cutoff = scr_System_Time.current.getCurrentTime() - window;
        var values = entries.Values;
        for (int i = values.Count - 1; i >= 0; i--)
        {
            var entry = values[i];
            if (entry == null) continue;
            if (entry.EndTime < cutoff) break;
            if (entry.Duration == 0) continue;

            if (HasStatModWithSign(entry.Mod_Mood, 1) || HasStatModWithSign(entry.Mod_Stress, 1))
                return true;

            var interactions = entry.interactions;
            if (interactions == null) continue;
            for (int j = 0; j < interactions.Count; j++)
            {
                var inst = interactions[j];
                if (inst == null) continue;
                if (inst.Mood > 0 || inst.Stress > 0) return true;
                var tags = inst.tags;
                if (tags == null) continue;
                for (int k = 0; k < tags.Count; k++)
                {
                    string tag = tags[k];
                    if (tag == "activity" || tag == "recreation" || tag == "job" || tag == "cooking")
                        return true;
                }
            }
        }
        return false;
    }

    /// <summary>
    /// True if any non-expired memory within window contains a recent outfit-change or shower command.
    /// Zero-LINQ, scans newest-first.
    /// </summary>
    public bool HasRecentOutfitOrShowerMemory(TimeSpan window)
    {
        if (entries == null || entries.Count == 0 || scr_System_Time.current == null) return false;
        DateTime cutoff = scr_System_Time.current.getCurrentTime() - window;
        var values = entries.Values;
        for (int i = values.Count - 1; i >= 0; i--)
        {
            var entry = values[i];
            if (entry == null) continue;
            if (entry.EndTime < cutoff) break;
            if (entry.Duration == 0) continue;

            var interactions = entry.interactions;
            if (interactions == null) continue;
            for (int j = 0; j < interactions.Count; j++)
            {
                var inst = interactions[j];
                if (inst == null) continue;
                if (inst.comID == "com_furniture_changeOutfit"
                    || inst.comID == "com_furniture_changeOutfit_other"
                    || inst.comID == "com_furniture_takeShower")
                    return true;
            }
        }
        return false;
    }

    /// <summary>
    /// Clears negative mood and stress modifiers on recent non-expired memories referencing targetRef
    /// and refreshes cached moodlets/attitudes if any entry changed. Zero-LINQ, scans newest-first.
    /// </summary>
    public void SoftenRecentNegativeMemoriesWith(int targetRef, TimeSpan window)
    {
        if (entries == null || entries.Count == 0 || scr_System_Time.current == null) return;
        DateTime cutoff = scr_System_Time.current.getCurrentTime() - window;
        bool changed = false;
        var values = entries.Values;
        for (int i = values.Count - 1; i >= 0; i--)
        {
            var entry = values[i];
            if (entry == null) continue;
            if (entry.EndTime < cutoff) break;
            if (entry.Duration == 0) continue;
            if (!EntryReferencesTarget(entry, targetRef)) continue;

            if (entry.ClearNegativeMoodAndStress()) changed = true;
        }
        if (changed) ClearCacheKeepEntries();
    }


    /// <summary>
    /// Wipe all 0 duration memory entries
    /// </summary>
    public void DailyClear()
    {
        for(var i = entries.Count - 1; i >= 0; i--)
        {
            if (entries.Values[i].Duration == 0)
            {
                entries.RemoveAt(entries.IndexOfValue(entries.Values[i]));
                _entriesDirty = true;
            }
        }
    }

    /// <summary>
    /// Wipe every entry that would eventually expire (counting down, not "important") along with already expired
    /// ones - only permanent entries remain. Used to keep parked fallback workers small in saves (Character_Trainable.SetDormant).
    /// </summary>
    public void ClearExpiring()
    {
        bool removed = false;
        for (var i = entries.Count - 1; i >= 0; i--)
        {
            var entry = entries.Values[i];
            if (entry.Duration < 0 || entry.HasTag("important")) continue;
            entries.RemoveAt(i);
            removed = true;
        }
        if (!removed) return;

        lastRef = long.MinValue;
        // body part first/last experience ticks may have pointed at a removed entry
        foreach (var part in Owner.Body.Internals) part.ClearExperienceCache();
        ClearCache();
    }

    private void calculateValue(ref int i, ref int max, ref int min, int memValue)
    {
        max = Math.Max(max, memValue);
        min = Math.Min(min, memValue);
        if (memValue >= 0) i = Math.Min(max, i + memValue);
        else i = Math.Max(min, i + memValue);
    }

    [NonSerialized][JsonIgnore] public List<MemBlacklist> Blacklist = new List<MemBlacklist>();

    /// <summary>
    /// Return true if blacklist match roomref and comid, use for searching job only.
    /// </summary>
    /// <param name="ap"></param>
    /// <returns></returns>
    public bool MatchBlacklist(int roomRef, List<COM> availableComs)
    {
        if (roomRef == -1) return false;
        foreach (var b in Blacklist)
        {
            if (b.roomRef != roomRef) continue;
            if (b.comID == "") return true;
            foreach (var i in availableComs) if (i.ID == b.comID) return true;
            //if (availableComID.Contains(b.comID)) return true;
        }
        return false;
    }
    /// <summary>
    /// Return count of blacklist match if Owner is receiver and recently refused<br/>
    /// Match by doerRef and by targetCOM
    /// </summary>
    /// <param name="ep"></param>
    /// <returns></returns>
    public int MatchBlacklist(Character_Relationship rel, COM com)
    {
        if (rel == null || rel.Target == null || rel.Target == rel.Owner || com == null) return 0;

        int count = 0;
        foreach(var b in Blacklist)
        {
            if (b == null || b.targetCOM == null) continue;
            if (!b.targets.Contains(rel.Target.RefID)) continue;
           // if (!ep.Package.actorRefs.Contains(source.RefID)) continue;
           // if (b.targets.Count < 1 || ep.Package.DoerRefs.Count < 1 || !Utility.ListContainsLoose(b.targets, ep.Package.DoerRefs)) continue;
            if (com != b.targetCOM && com.ParentCOM_includeSelf != b.targetCOM.ParentCOM_includeSelf) continue;

            count += b.count;
        }
        return count;
    }

    // rebuilt on every memory change - previous MemBlacklist objects are reused rather than reallocated
    [NonSerialized][JsonIgnore] List<MemBlacklist> blacklistPool = new List<MemBlacklist>();
    public void UpdateBlacklist()
    {
        blacklistPool.AddRange(Blacklist);
        Blacklist.Clear();
        int maxcount = Owner.Stats.MemoryEntryCount;
        var values = entries.Values;
        for (int i = entries.Count - 1; i >= 0; i--)
        {
            // MemoryEntryCount 0 (no memory keyword) = no recent entries considered, as in GetRecentMemoryStatMods
            if (maxcount <= 0) break;
           // if (Entries[i].Duration == 0) continue;

            values[i].FillBlacklist(Blacklist, blacklistPool);
            maxcount--;
            //if (!Entries[i].isRefuseOnly) break;
        }
    }

    public string PrintBlacklist()
    {
        List<string> s1 = new List<string>();
        foreach (var i in Blacklist) s1.Add($"{i.roomRef} {i.comID} {String.Join(" ", i.targets)} x{i.count}");
        return String.Join(" | ", s1);
    }

    List<int> rm_lust = new List<int>();
    List<int> rm_mood = new List<int>();
    List<int> rm_stress = new List<int>();
    /// <summary>
    /// Listing all recent [overrideMemoryCount] memory adjustment from newest to oldest<br/>
    /// Older memory adjustment intensity will be reduced by newer if newer has high opposite intensity
    /// </summary>
    /// <param name="overrideMemoryCount">How many memory entry are factored into statMod calculation</param>
    /// <returns></returns>
    public List<Stat_Modifier> GetRecentMemoryStatMods(int overrideMemoryCount = -1)
    {
        if (recentMemoryDirty)
        {
            recentMemoryDirty = false;
            if (overrideMemoryCount == -1) overrideMemoryCount = Owner.Stats.MemoryEntryCount;

            rm_lust.Clear();
            rm_mood.Clear();
            rm_stress.Clear();

            overrideMemoryCount = Math.Min(overrideMemoryCount, entries.Count);
            recentMemoryCache.Clear();
            var values = entries.Values;
            for (int i = entries.Count - 1; i >= 0; i--)
            {
                if (overrideMemoryCount < 1) break;
                var entry = values[i];
                if (entry.Duration == 0) continue;
                if (entry.noDisplay) continue;
                else if (entry.selfTags.Contains("unconscious")) continue;
                overrideMemoryCount -= 1;

                AddMoodlet(ref rm_lust, entry.Mod_Lust);
                AddMoodlet(ref rm_mood, entry.Mod_Mood);
                AddMoodlet(ref rm_stress, entry.Mod_Stress);
            }
            //Debug.Log($"{Owner.FirstName} GetRecentMemoryStatMods count {recentMemoryCache.Count}");
        }
        return recentMemoryCache;
    }
    // same list instance throughout, refilled when dirty (ClearCache already emptied the old one in place)
    List<Stat_Modifier> recentMemoryCache = new List<Stat_Modifier>();
    bool recentMemoryDirty = true;

    public const string MemoryStat_Stress = "chara_status_stress";
    public const string MemoryStat_Mood = "chara_status_mood";
    public const string MemoryStat_Lust = "chara_status_lust";

    /// <summary>
    /// Memory entries only produce moodlets for stress/mood/lust; any other stat can skip the memory lookup.
    /// </summary>
    public static bool IsMemoryStatID(string statID)
    {
        return statID == MemoryStat_Stress || statID == MemoryStat_Mood || statID == MemoryStat_Lust;
    }


    public List<Memory_Entry> GetAllMemoryMatch(List<string> selfTags, List<string> targetTags, int minuteRollback)
    {
        var endtime = scr_System_Time.current.getCurrentTime() - TimeSpan.FromMinutes(minuteRollback);
        var results = new List<Memory_Entry>();
        var keys = this.entries.Keys;
        for(int i = keys.Count - 1; i >= 0; i--)
        {
            var key = keys[i];
            if (entries[key].EndTime < endtime) break;
            if (selfTags.Count > 0 && !Utility.ListContainsStrict(entries[key].selfTags, selfTags)) continue;
            if (targetTags.Count > 0 && !entries[key].HasInteractionWithTags(targetTags)) continue;
            results.Add(entries[key]);
        }
        return results;
    }

    protected void AddMoodlet(ref List<int> compareList, List<Stat_Modifier> statmod)
    {
        for (int i = 0; i < statmod.Count; i++) AddMoodlet(ref compareList, statmod[i]);
    }
    /*
    protected void AddMoodlet(ref List<int> compareList, Stat_Modifier statmod)
    {
        if (statmod.valueType != Stat_Modifier_Type.number) return;
        if (int.TryParse(statmod.valueString, out int modvalue))
        {
            var oppCount = 0;
            var newVal = 0;
            if (modvalue > 0)
            {
                oppCount = compareList.FindAll(x => x < -modvalue).Count;
                newVal = Math.Max(0, modvalue - oppCount);
            }
            else //modvalue < 0
            {
                oppCount = compareList.FindAll(x => x > -modvalue).Count;
                newVal = Math.Min(0, modvalue + oppCount);
            }

            if (newVal == modvalue) recentMemoryCache.Add(statmod);
            else recentMemoryCache.Add(duplicateMoodlet(statmod, newVal));
            compareList.Add(newVal);
        }
        else return;
    }*/
    protected void AddMoodlet(ref List<int> compareList, Stat_Modifier statmod)
    {
        if (statmod.valueType != Stat_Modifier_Type.number) return;

        if (int.TryParse(statmod.valueString_backup, out int modvalue))
        {
            int oppCount = 0;
            int newVal = 0;
            int threshold = -modvalue; // Calculate this once to save math ops inside the loop

            if (modvalue > 0)
            {
                // Optimization: Iterate manually to avoid creating a new List with FindAll
                for (int i = 0; i < compareList.Count; i++)
                {
                    // Logic: Count existing moods that are 'stronger negatives' than this positive
                    if (compareList[i] < threshold)
                    {
                        oppCount++;
                    }
                }
                newVal = Math.Max(0, modvalue - oppCount);
            }
            else // modvalue < 0
            {
                // Optimization: Iterate manually
                for (int i = 0; i < compareList.Count; i++)
                {
                    // Logic: Count existing moods that are 'stronger positives' than this negative
                    if (compareList[i] > threshold)
                    {
                        oppCount++;
                    }
                }
                newVal = Math.Min(0, modvalue + oppCount);
            }

            // Cache Logic
            statmod.SetNumber(newVal);
            recentMemoryCache.Add(statmod);

            compareList.Add(newVal);
        }
    }

    public int GetMemoryAdjustment(EvaluationPackage.Modifiers modifiers, int targetRef, COM com, List<string> tags = null, bool requireConsciousness = true)
    {
        Memory_Entry returnMem = null;
        if (tags == null) tags = com.comTags;

        if (!Owner.hasStatKeyword("memory")) return 0;
        else if (Owner.Stats.Consciousness.Tags.Contains("consciousness_reduced") || Owner.Stats.Consciousness.Tags.Contains("consciousness_unconscious"))
        {
            // choose memory regardless of target
            // choose memory regardless of command
            return ProcessMemoryEntry(modifiers, GetMostRecentEntry(-1, null, tags, requireConsciousness), targetRef, com);

            returnMem = GetMostRecentEntry(-1, com);
            if (returnMem != null) return ProcessMemoryEntry(modifiers, returnMem, targetRef, com);
            else return ProcessMemoryEntry(modifiers, GetMostRecentEntry(-1, null, tags), targetRef, com);
        }
        else
        {
            // choose com with only target
            // choose memory regardless of command
            return ProcessMemoryEntry(modifiers, GetMostRecentEntry(targetRef, null, tags, requireConsciousness), targetRef, com);

            returnMem = GetMostRecentEntry(targetRef, com);
            if (returnMem != null) return ProcessMemoryEntry(modifiers, returnMem, targetRef, com);
            else return ProcessMemoryEntry(modifiers, GetMostRecentEntry(targetRef, null, tags), targetRef, com);
        }
        // if high consciousness then require same REFID
        // if reduced then allow different REFID
    }


    public Memory_Entry FindEntryByDateTime(DateTime time)
    {
        return entries.ContainsKey(time.Ticks) ? entries[time.Ticks] : null;
    }

    /// <summary> stored key (ticks) of entry - its EndTime at insertion, not advanced by merges. -1 if not stored here </summary>
    public long KeyOf(Memory_Entry entry)
    {
        if (entries == null || entry == null) return -1;
        int index = entries.IndexOfValue(entry);
        return index < 0 ? -1 : entries.Keys[index];
    }

    /// <summary>
    /// Re-keys entry to the current time as the newest entry (StartTime kept, so body part experience ticks inside its span
    /// still resolve through FindEntryByDateTimeTick) - additions of this tick then merge into it. Returns the new key; -1 if
    /// entry isn't stored here or another entry already holds the current tick (entry left in place).
    /// </summary>
    public long MoveToNow(Memory_Entry entry)
    {
        long key = KeyOf(entry);
        if (key < 0) return -1;
        var now = scr_System_Time.current.getCurrentTime();
        if (key == now.Ticks) return key;
        if (entries.ContainsKey(now.Ticks)) return -1;
        entries.Remove(key);
        entry.EndTime = now;
        entries.Add(now.Ticks, entry);
        lastRef = long.MinValue;
        entry.RefreshCache();
        ClearCache();
        return now.Ticks;
    }
    /// <summary>
    /// Exact key first; falls back to the entry whose time span contains the tick - stored ticks
    /// (e.g. body part first/last experience) outlive their key once the entry is merged into another
    /// (LLM session merge) or extended after insertion.
    /// </summary>
    public Memory_Entry FindEntryByDateTimeTick(long ticks)
    {
        if (entries.TryGetValue(ticks, out var exact)) return exact;
        foreach (var e in entries.Values)
        {
            if (e.StartTime.Ticks <= ticks && ticks <= e.EndTime.Ticks) return e;
        }
        return null;
    }
    private int ProcessMemoryEntry(EvaluationPackage.Modifiers modifiers, Memory_Entry mem, int targetRef, COM com)
    {
        if (mem == null) return 0;
        else return mem.GetInfluence(modifiers);
    }


    public IEnumerable<Memory_Entry> FindEntryWithFilter(int targetRef = -1, string targetCOM = "", List<string> comTags = null)
    {
        if (targetRef == -1 && targetCOM == "" && comTags == null) yield break;
        foreach (var i in Entries) if (i.isRelevant(targetRef, targetCOM, comTags)) yield return i;
    }

    private Memory_Entry GetMostRecentEntry(int targetRef = -1, COM com = null, List<string> comTags = null, bool checkConscious = true)
    {
        var values = entries.Values;
        string comID = com == null ? "" : com.ID;
        for (int i = entries.Count - 1; i >= 0; i--)
        {
            var mem = values[i];
            if (mem.isRelevant(targetRef, comID, comTags, checkConscious)) return mem;
        }
        return null;
    }

    public void ClearCache()
    {
        _entriesDirty = true;
        ClearCacheKeepEntries();
    }

    /// <summary> ClearCache for changes inside existing entries (merge into Last) - the Entries snapshot stays valid </summary>
    void ClearCacheKeepEntries()
    {
        recentMemoryCache.Clear();
        recentMemoryDirty = true;
        Owner.Stats.RefreshAttitude();
        Owner.Relationships.RefreshAttitudes();
        UpdateBlacklist();
    }


    //private int ownerRefID;
    //Character_Trainable ownerCache = null;
    //Character_Trainable Owner { get { if (ownerCache == null) ownerCache = scr_System_CampaignManager.current.FindInstanceByID(ownerRefID); return ownerCache; } }

    /// <summary> read-only empty tag list - MemInstance / Memory_Entry copy the tags they are given </summary>
    static readonly List<string> NoTags = new List<string>();

    public Memory_Entry AddEntryMSG(string msg, List<string> tags, int duration = -1)
    {
        var memInst = new MemInstance(new List<int>(), NoTags, "", -1, -1, true, Memory_Response.Accept, Memory_Attitude.None, msg);
        return AddEntry(memInst, tags, duration);
    }

    /// <summary>
    /// Returns all non-expired Memory_Entry records carrying a TalkTopicMemory that at least one listener
    /// in listenerRefs has not yet discussed (newest first).
    /// </summary>
    public List<Memory_Entry> GetValidTalkTopics(List<int> listenerRefs = null)
    {
        var result = new List<Memory_Entry>();
        if (entries == null || entries.Count == 0) return result;
        var keys = entries.Keys;
        for (int i = keys.Count - 1; i >= 0; i--)
        {
            var e = entries[keys[i]];
            if (e == null || e.talkTopic == null || string.IsNullOrEmpty(e.talkTopic.topicID)) continue;
            if (e.talkTopic.HasUndiscussedListener(listenerRefs))
            {
                result.Add(e);
            }
        }
        return result;
    }

    /// <summary>
    /// Shared tail of the AddEntry paths: merge candidate into Last, else finish its display and store it.
    /// candidate must have been built with deferDisplay. Returns the entry now holding the memory.
    /// </summary>
    Memory_Entry StoreOrMerge(Memory_Entry candidate, Room_Instance room = null)
    {
        var last = this.Last;
        if (last != null && last.TryMergeWith(candidate))
        {
            if (scr_System_CentralControl.current.LogPrefs.DLog_Memory) Debug.Log("memory merge last");
            ClearCacheKeepEntries();
            return last;
        }

        if (scr_System_CentralControl.current.LogPrefs.DLog_Memory) Debug.Log("memory new entry");
        candidate.BuildDisplay();
        while (this.entries.ContainsKey(candidate.EndTime.Ticks))
        {
            candidate.EndTime = candidate.EndTime.AddTicks(1);
        }
        this.entries.Add(candidate.EndTime.Ticks, candidate);
        if (lastRef < candidate.EndTime.Ticks) lastRef = candidate.EndTime.Ticks;
        if (room != null && room.isNameDynamic) candidate.roomNameOverride = room.DisplayName;
        ClearCache();
        return candidate;
    }

    /// <summary>
    /// Builds a Memory_Entry with entryDescription set directly (so it reads standalone if it can't merge
    /// into anything) and a single MemInstance joining every appendMessages entry. mergeWithAll bypasses the
    /// usual merge checks (job ref, entryDescription equality, softMerge rules) the same way COM-driven
    /// initSex/endSex entries already do.
    /// </summary>
    public Memory_Entry AddEntryWithAppend(string entryDescription, List<string> appendMessages, List<string> selfTags, int duration = -1, bool mergeWithAll = false)
    {
        if (appendMessages == null || appendMessages.Count < 1) return null;

        var room = scr_System_CampaignManager.current.GetCharaRoomInstance(Owner.RefID);
        var roomRef = room.RefID;
        var memInst = new MemInstance(new List<int>(), NoTags, "", -1, -1, true, Memory_Response.Accept, Memory_Attitude.None, String.Join("\n", appendMessages));
        Memory_Entry entry = new Memory_Entry(Owner, null, roomRef, selfTags, memInst, entryDescription, duration, true);
        entry.MergeWithAll = mergeWithAll;

        return StoreOrMerge(entry, room);
    }

    /// <summary>
    /// LLM session memory: force-merges every entry created since the session started (keys >= start,
    /// oldest first) into the earliest one, then applies the LLM description (see ApplyLLMDescription).
    /// Body part experience ticks pointing at merged-away entries resolve through FindEntryByDateTimeTick's
    /// time-span fallback. Returns false when nothing was logged since start (caller adds a present entry).
    /// </summary>
    public bool MergeLLMSession(DateTime start, string summary)
    {
        if (entries == null) return false;
        var keys = new List<long>();
        foreach (var k in entries.Keys) if (k >= start.Ticks) keys.Add(k);
        if (keys.Count < 1) return false;

        var target = entries[keys[0]];
        var end = target.EndTime;
        for (int i = 1; i < keys.Count; i++)
        {
            var e = entries[keys[i]];
            if (e.EndTime > end) end = e.EndTime;
            target.MergeFrom(e);
            entries.Remove(keys[i]);
        }
        target.EndTime = end;
        ApplyLLMDescription(target, summary);

        lastRef = long.MinValue;
        foreach (var part in Owner.Body.Internals) part.ClearExperienceCache();
        ClearCache();
        return true;
    }

    /// <summary>
    /// Display of an LLM memory: the wrapper line is short ("LLM interaction with ...", other participants
    /// via TargetNames, loc key ui_memory_llm_wrapper) with the room name shown, while the full LLM summary
    /// goes into memInstanceDescription (the entry's tooltip list) - too long for the memory list itself.
    /// </summary>
    static void ApplyLLMDescription(Memory_Entry entry, string summary)
    {
        entry.memInstanceDescription.Add(summary);
        var names = entry.TargetNames;
        entry.entryDescription = LocalizeDictionary.QueryThenParse("ui_memory_llm_wrapper", "LLM interaction with $names$")
            .Replace("$names$", names.Count > 0 ? String.Join(", ", names) : "-");
        // entryDescription/memInstanceDescription were edited after the last InternalUpdate -
        // rebuild so the tooltip cache picks the summary line up
        entry.RefreshCache();
    }

    /// <summary>
    /// LLM memory for an actor who logged nothing during the session (relevant but not participating):
    /// a standalone entry with a "present" instance, merged into the last entry only if the normal rules allow.
    /// </summary>
    public Memory_Entry AddLLMPresentEntry(string summary, MemInstance present, int roomRef)
    {
        var wrapper = new Memory_Entry(Owner, null, roomRef, new List<string>() { "forbidMerge" }, present, summary, -1);
        ApplyLLMDescription(wrapper, summary);

        if (this.Last == null || !this.Last.TryMergeWith(wrapper))
        {
            this.entries.Add(wrapper.EndTime.Ticks, wrapper);
            if (lastRef < wrapper.EndTime.Ticks) lastRef = wrapper.EndTime.Ticks;
            var room = scr_System_CampaignManager.current.GetCharaRoomInstance(Owner.RefID);
            if (room != null && room.isNameDynamic) wrapper.roomNameOverride = room.DisplayName;
            ClearCache();
            return wrapper;
        }
        else
        {
            ClearCache();
            return this.Last;
        }
    }

    public void NotifyCharaUnregister(Character_Trainable c)
    {
        Owner?.Body?.UpdateHistoricalLinks(c, true);
        bool changed = false;
        foreach (var m in this.Entries)
        {
            if (m.NotifyTargetUnregistered(c.RefID, c.FirstName)) changed = true;
        }
        if (changed) ClearCache();
    }
    public void NotifyRoomUnregister(Room_Instance r)
    {
        foreach(var m in this.Entries)
        {
            if (m.roomRef == r.RefID)
            {
                m.roomRef = -1;
                m.roomNameOverride = r.DisplayName;
            }
        }
    }

    /// <summary>
    /// Duration == -2 -> permanent. <br/> Duration == -1 -> default
    /// </summary>
    /// <param name="s"></param>
    /// <param name="duration"></param>
    /// <returns></returns>
    /// 
    public Memory_Entry AddEntry(MemInstance memInstance, List<string> selfTags, int duration = -1, bool mergeWithAll = false)
    {
        // ClearCache();
#if UNITY_EDITOR
        if (memInstance.response == Memory_Response.None) Debug.LogError($"Logging Null response memory on {Owner.FirstName} about {memInstance.description}");
#endif
        var room = scr_System_CampaignManager.current.GetCharaRoomInstance(Owner.RefID);
        var roomRef = room.RefID;
        Memory_Entry entry = new Memory_Entry(Owner, null, roomRef, selfTags, memInstance, "", duration, true);
        entry.MergeWithAll = mergeWithAll;

        return StoreOrMerge(entry, room);
    }

    /// <summary>
    /// Duration == -2 -> permanent. <br/> Duration == -1 -> default
    /// </summary>
    /// <param name="ep"></param>
    /// <param name="duration"></param>
    /// <returns></returns>
    public Memory_Entry AddEntry(EvaluationPackage ep, int duration = -1, bool mergeWithAll = false, bool interrupted = false)
    {
        if (ep == null || (ep.Package != null && ep.Package.isTemporaryAP)) return null;

        List<string> selfTags, targetTags;
        Memory_Attitude attitude;
        List<int> targets = new List<int>();
        foreach(var i in ep.Actors) if (i != Owner) targets.Add(i.SocialIdentity.RefID);
        bool isDoer = false;
        string description = ep.Package.DescriptionText(Owner.RefID);

#if UNITY_EDITOR
        if (false && ep.Package.targetCOM is COM_FarmRecipe)
        {
            Debug.LogError($"adding farm recipe description {description}");
        }
#endif

        if (ep.Doer == Owner)
        {
            selfTags = ep.DoerSelfTag;
            targetTags = ep.ReceiverTargetTag;
            attitude = ep.DoerAttitude;
            isDoer = true;
        }
        else if (ep.Receiver == Owner && !ep.Package.ComTags.Contains("ignored"))
        {
            selfTags = ep.ReceiverSelfTag;
            targetTags = ep.DoerTargetTag;
            attitude = ep.ReceiverAttitude;
        }
        else if (ep.Master == Owner)
        {
            selfTags = NoTags;
            targetTags = NoTags;
            attitude = Memory_Attitude.Neutral;
        }
        else
        {
            if (scr_System_CentralControl.current.LogPrefs.DLog_Memory) Debug.LogError($"Memory manager addentry EP error: {Owner.FirstName} not in ep");
            return null;
        }
        var memDuration = selfTags.Contains("important") || duration < -1 ? -2 : duration != -1 ? duration : Owner.Stats.MemoryLength;


        var job = ep == null || ep.Package == null ? null : ep.Package.job;
        var roomRef = ep == null || ep.Package == null ? -1 : ep.Package.RoomKey;
        var jobDesc = ep == null || ep.Package == null || ep.Package.job == null || !ep.job.MemoryEntrySoftMerge ? "" : ep.Package.job.GetJobDescription(Owner.RefID);

        MemInstance memInstance = new MemInstance(targets, targetTags, ep.targetCOM == null ? "" : ep.targetCOM.ID, ep.VariantID, ep.Master == null ? -1 : ep.Master.SocialIdentity.RefID, isDoer, interrupted ? Memory_Response.Interrupted : ep.Response, attitude, description);
        if (memInstance.response == Memory_Response.None) Debug.LogError($"Logging Null response memory on {Owner.FirstName} about {memInstance.description}");

        var effectiveResponse = interrupted ? Memory_Response.Interrupted : ep.Response;
        var moodCfg = ep.targetCOM != null ? ep.targetCOM.GetEffectiveOutcomeMoodlets(ep.VariantID) : null;
        if ((moodCfg != null && moodCfg.suppressAttitudeMood) || (ep.targetCOM != null && ep.targetCOM.comTags.Contains("coercion")))
        {
            if (!memInstance.tags.Contains("no_attitude_mood")) memInstance.tags.Add("no_attitude_mood");
        }

        if (moodCfg != null)
        {
            if (moodCfg.TryGetDelta(effectiveResponse, isDoer, out float dm, out float ds, out float dl))
            {
                memInstance.AddMoodletScore(dm, ds, dl);
            }
        }
        else if ((ep.Response == Memory_Response.Accept || ep.Response >= Memory_Response.Success) && ep.targetCOM != null && ep.targetCOM.DifficultyCheck != null)
        {
            var dc = ep.targetCOM.DifficultyCheck;
            memInstance.AddMoodletScore(dc.moodMod, dc.stressMod, dc.lustMod);
        }

        var identity = Owner.SocialIdentity;
        Memory_Entry entry = new Memory_Entry(identity, job, roomRef, selfTags, memInstance, jobDesc, memDuration, true);
        // job resolves through jobRefID and is null once the job is gone (or for job-less packages)
        var jobStartTime = job == null ? DateTime.MinValue : job.GetActorLastJoinTime(Owner.RefID);
        entry.StartTime = ep.Package.StartTime < jobStartTime ? jobStartTime : ep.Package.StartTime;

        if (ep.targetCOM != null && (ep.targetCOM.comTags.Contains("initSex") || ep.targetCOM.comTags.Contains("endSex")))
        {
            entry.MergeWithAll = true;
            entry.entryDescription = memInstance.description;
        }
        else
        {
            entry.MergeWithAll = mergeWithAll;
        }

        return identity.Memory.StoreOrMerge(entry);
    }



}

