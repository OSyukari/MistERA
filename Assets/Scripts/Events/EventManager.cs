using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public class EventManager
{
    public class EventCooldown
    {
        public class CooldownCounter
        {
            public int selfRef = -1;
            public List<int> targetRef = new List<int>();
            public int cooldownTime = 0;

            public CooldownCounter() { }
            public CooldownCounter(EventInstance ev)
            {
                this.selfRef = ev.Self == null ? -1 : ev.Self.RefID;
                this.cooldownTime = ev.EventCooldown;
                foreach(var tref in ev.Targets)
                {
                    foreach(var target in tref.Value)
                    {
                        if (!targetRef.Contains(target.RefID)) targetRef.Add(target.RefID);
                    }
                }
            }
        }

        public List<CooldownCounter> cooldowns = new List<CooldownCounter>();

        public bool hasCooldown(EventInstance ev)
        {
            if (cooldowns.Count == 0) return false;
            if (!ev.allowDuplicate) return true;

            bool restrictSelf = ev.CooldownRestrictSelf, restrictTarget = ev.CooldownRestrictTarget;
            bool restrictAND = ev.CooldownRestrictAND && restrictSelf && restrictTarget;
            int selfRef = ev.Self != null ? ev.Self.RefID : -1;
            bool hasSelf = ev.Self != null;

            for (int i = 0; i < cooldowns.Count; i++)
            {
                var cd = cooldowns[i];
                bool selfMatch = restrictSelf && hasSelf && cd.selfRef == selfRef;
                // AND needs both - skip the target scan when self already failed
                if (restrictAND && !selfMatch) continue;
                if (!restrictAND && selfMatch) return true;

                if (restrictTarget && anyTargetIn(ev.Targets, cd.targetRef)) return true;
            }
            return false;
        }

        /// <summary>hasCooldown's verdict when it needs no targets (EventManager.BlockedWithoutTargets): any cooldown blocks a
        /// non-duplicate event; a self match blocks a self-restricted one unless AND also needs a target match.</summary>
        public bool BlocksWithoutTargets(Event def, Character_Trainable self)
        {
            if (cooldowns.Count == 0) return false;
            if (!def.allowDuplicate) return true;
            if (!def.cooldownRestrictSelf || self == null || (def.cooldownRestrictAND && def.cooldownRestrictTarget)) return false;
            int selfRef = self.RefID;
            for (int i = 0; i < cooldowns.Count; i++)
            {
                if (cooldowns[i].selfRef == selfRef) return true;
            }
            return false;
        }

        /// <summary>Any chara in targets has its RefID in refs - non-allocating.</summary>
        static bool anyTargetIn(Dictionary<string, List<Character_Trainable>> targets, List<int> refs)
        {
            if (refs.Count == 0) return false;
            foreach (var tref in targets)
            {
                var list = tref.Value;
                for (int i = 0; i < list.Count; i++)
                {
                    var target = list[i];
                    if ((object)target != null && refs.Contains(target.RefID)) return true;
                }
            }
            return false;
        }
        public void AddCooldown(EventInstance ev)
        {
            var cd = new CooldownCounter(ev);
            cooldowns.Add(cd);

        }
        /// <summary>
        /// Registers a cooldown from an explicit self/target pair instead of an EventInstance's own
        /// Self/Targets - lets a manualCooldown event register its cooldown from within a
        /// differently-rooted follow-up EventInstance (e.g. a chained Question whose Self/Targets are
        /// reversed relative to the original triggering event).
        /// </summary>
        public void AddCooldown(int cooldownTime, Character_Trainable self, List<Character_Trainable> targets)
        {
            var cd = new CooldownCounter();
            cd.selfRef = self == null ? -1 : self.RefID;
            cd.cooldownTime = cooldownTime;
            if (targets != null)
            {
                foreach (var target in targets)
                {
                    if (target != null && !cd.targetRef.Contains(target.RefID)) cd.targetRef.Add(target.RefID);
                }
            }
            cooldowns.Add(cd);
        }
        public void TickCooldown()
        {
            for(int i = cooldowns.Count - 1; i >= 0; i--)
            {
                if (cooldowns[i].cooldownTime > 1) cooldowns[i].cooldownTime -= 1;
                else cooldowns.RemoveAt(i);
            }
        }
    }

    public void AddCooldown(EventInstance ev)
    {
        if (ev.EventCooldown < 1) return;
        if (!eventCooldowns.ContainsKey(ev.CurrentEventID)) eventCooldowns.Add(ev.CurrentEventID, new EventCooldown());
        eventCooldowns[ev.CurrentEventID].AddCooldown(ev);
    }

    /// <summary>
    /// Explicit-outcome cooldown registration for manualCooldown events (see Event.manualCooldown) -
    /// registers against eventDef's own cooldownTime, keyed by eventDef.ID, using the given self/target
    /// pair rather than whatever EventInstance happens to be resolving at the call site.
    /// cooldownTime overrides eventDef's own when >= 0 (e.g. a shorter cooldown for one outcome).
    /// </summary>
    public void AddCooldown(Event eventDef, Character_Trainable self, List<Character_Trainable> targets, int cooldownTime = -1)
    {
        if (eventDef == null) return;
        if (cooldownTime < 0) cooldownTime = eventDef.cooldownTime;
        if (cooldownTime < 1) return;
        if (!eventCooldowns.ContainsKey(eventDef.ID)) eventCooldowns.Add(eventDef.ID, new EventCooldown());
        eventCooldowns[eventDef.ID].AddCooldown(cooldownTime, self, targets);
    }

    /// <summary>An active cooldown of eventID registered with self as self and target among its targets.
    /// Lets a target validator drop just the targets already on cooldown (chara condition isOnEventCooldownWithSelf).</summary>
    public bool hasCooldownWith(string eventID, Character_Trainable self, Character_Trainable target)
    {
        if (self == null || target == null || !eventCooldowns.TryGetValue(eventID, out var cd)) return false;
        int selfRef = self.RefID, targetRef = target.RefID;
        var cooldowns = cd.cooldowns;
        for (int i = 0; i < cooldowns.Count; i++)
        {
            if (cooldowns[i].selfRef == selfRef && cooldowns[i].targetRef.Contains(targetRef)) return true;
        }
        return false;
    }

    public bool hasCooldown(EventInstance ev)
    {
        if (!eventCooldowns.ContainsKey(ev.CurrentEventID)) return false;
        var cd = eventCooldowns[ev.CurrentEventID];
        return cd.hasCooldown(ev);
    }

    internal bool HasCooldownForSelf(string eventID, int selfRef)
    {
        if (!eventCooldowns.TryGetValue(eventID, out var cooldown)) return false;
        for (int i = 0; i < cooldown.cooldowns.Count; i++)
        {
            var entry = cooldown.cooldowns[i];
            if (entry.selfRef == selfRef && entry.cooldownTime > 0) return true;
        }
        return false;
    }

    public void TickCooldown()
    {
        foreach(var evcd in eventCooldowns)
        {
            evcd.Value.TickCooldown();
        }
    }

    public List<EventInstance> activeEvents = new List<EventInstance>();
    public Dictionary<string, EventCooldown> eventCooldowns = new Dictionary<string, EventCooldown>();

    // ── Event chains (see EventChain) ─────────────────────────────────────

    /// <summary>
    /// One active chain on one character: the next event to run and the minutes until it runs. nextEventID is "" while
    /// the chain's current event runs - the event itself sets the next one (SetChainNext) or ends the chain; finishing
    /// without either ends it. Saved (SaveFile.EventChains); the running event is runtime only.
    /// </summary>
    public class ActiveEventChain
    {
        public string chainID = "";
        public int selfRef = -1;
        public string nextEventID = "";
        public int minutesUntilNext = 0;
        /// <summary>
        /// AppendStrings snapshot injected by the event that started the chain (StartEventChain's source
        /// event, see StartChain) - every event the chain later starts inherits these entries
        /// (TickEventChains), so a chain-delayed event keeps the string context ($amount$, $sourceName$,
        /// $factionName$, ...) of whatever fired the chain. Saved with the chain (SaveFile.EventChains).
        /// </summary>
        public Dictionary<string, List<string>> appendStrings = new Dictionary<string, List<string>>();
        [Newtonsoft.Json.JsonIgnore] public EventInstance running = null;
    }

    public List<ActiveEventChain> activeChains = new List<ActiveEventChain>();
    [Newtonsoft.Json.JsonIgnore] ActiveEventChain[] _chainSnapshot = new ActiveEventChain[0];

    [System.Serializable]
    public class DevicePulseEntry
    {
        public int itemRefID = -1;
        public int minutesUntilNext = 1;
    }

    [System.Serializable]
    public class ActiveDeviceChain
    {
        public int selfRef = -1;
        public List<DevicePulseEntry> entries = new List<DevicePulseEntry>();
    }

    public List<ActiveDeviceChain> activeDeviceChains = new List<ActiveDeviceChain>();
    [Newtonsoft.Json.JsonIgnore] ActiveDeviceChain[] _deviceChainSnapshot = new ActiveDeviceChain[0];

    public ActiveEventChain FindChain(string chainID, Character_Trainable self)
    {
        if (self == null) return null;
        int selfRef = self.RefID;
        for (int i = 0; i < activeChains.Count; i++)
        {
            var ac = activeChains[i];
            if (ac.chainID == chainID && ac.selfRef == selfRef) return ac;
        }
        return null;
    }

    public bool HasChain(string chainID, Character_Trainable self) { return FindChain(chainID, self) != null; }

    bool IsChainEvent(string chainID, string eventID)
    {
        var def = scr_System_Serializer.current.MasterList.Events.GetChainByID(chainID);
        if (def == null || !def.events.Contains(eventID))
        {
            Debug.LogError($"event chain [{chainID}] unknown, or [{eventID}] is not one of its events");
            return false;
        }
        return true;
    }

    /// <summary>Starts chainID on self with eventID running after delay minutes. False if unknown or already
    /// active on self. If source is given, its AppendStrings are copied into the chain's dictionary (per-key
    /// replace) so the chain's delayed events inherit that context - e.g. an obligation notice's
    /// $amount$/$sourceName$ surviving the delay between the kicker event and the chain's event.</summary>
    public bool StartChain(string chainID, Character_Trainable self, string eventID, int delay, EventInstance source = null)
    {
        if (self == null || !IsChainEvent(chainID, eventID)) return false;
        if (HasChain(chainID, self)) return false;
        var ac = new ActiveEventChain() { chainID = chainID, selfRef = self.RefID, nextEventID = eventID, minutesUntilNext = Mathf.Max(1, delay) };
        if (source != null)
        {
            foreach (var kvp in source.AppendStrings)
            {
                ac.appendStrings[kvp.Key] = new List<string>(kvp.Value);
            }
        }
        activeChains.Add(ac);
        if (scr_System_CentralControl.current.LogPrefs.DLog_Events) Debug.Log($"event chain [{chainID}] started on {self.FirstName}, next [{eventID}] in {delay} min, appendStrings [{string.Join(", ", ac.appendStrings.Keys)}]");
        return true;
    }

    /// <summary>
    /// Schedules the next event of the chain. Only the chain's own running event (requester) may do this - false otherwise.
    /// </summary>
    public bool SetChainNext(string chainID, Character_Trainable self, string eventID, int delay, EventInstance requester)
    {
        var ac = FindChain(chainID, self);
        if (ac == null || requester == null || ac.running != requester) return false;
        if (!IsChainEvent(chainID, eventID)) return false;
        ac.nextEventID = eventID;
        ac.minutesUntilNext = Mathf.Max(1, delay);
        return true;
    }

    public void EndChain(string chainID, Character_Trainable self)
    {
        if (self == null) return;
        int selfRef = self.RefID;
        for (int i = activeChains.Count - 1; i >= 0; i--)
        {
            var ac = activeChains[i];
            if (ac.chainID == chainID && ac.selfRef == selfRef) activeChains.RemoveAt(i);
        }
    }

    /// <summary>
    /// Once per simulated minute (scr_UpdateHandler.PreUpdate, next to TickCooldown). Per chain: gone self ends it; while
    /// its event runs it waits; a finished event that set no next event ends it; otherwise the timer counts down and
    /// then nextEventID starts on self (failing to start ends the chain).
    /// </summary>
    public void TickEventChains()
    {
        // The resume transition also advances zero world minutes. Keep both schedules intact.
        if (scr_System_Time.current.TimeStop) return;

        int count = activeChains.Count;
        if (count > 0)
        {
            if (_chainSnapshot.Length < count) _chainSnapshot = new ActiveEventChain[Math.Max(count, _chainSnapshot.Length * 2)];
            activeChains.CopyTo(0, _chainSnapshot, 0, count);
            for (int i = 0; i < count; i++)
            {
                var ac = _chainSnapshot[i];
                _chainSnapshot[i] = null;
                if (ac == null || !activeChains.Contains(ac)) continue;
                var self = scr_System_CampaignManager.current.FindInstanceByID(ac.selfRef);
                if (self == null)
                {
                    activeChains.Remove(ac);
                    continue;
                }
                if (ac.running != null)
                {
                    if (activeEvents.Contains(ac.running)) continue;
                    ac.running = null;
                }
                if (ac.nextEventID == "")
                {
                    activeChains.Remove(ac);
                    continue;
                }
                ac.minutesUntilNext -= 1;
                if (ac.minutesUntilNext > 0) continue;

                var ev = new EventInstance(self, ac.nextEventID, "", immediateInit: false);
                foreach (var kvp in ac.appendStrings)
                {
                    if (!ev.AppendStrings.ContainsKey(kvp.Key)) ev.AppendStrings.Add(kvp.Key, new List<string>(kvp.Value));
                }
                ev.LoadNext(ac.nextEventID, "");
                string startedID = ac.nextEventID;
                ac.nextEventID = "";
                ac.running = ev;
                if (!ev.isValid || !StartEvent(ev, false))
                {
                    Debug.LogWarning($"event chain [{ac.chainID}] on {self.FirstName}: event [{startedID}] could not start, chain ended");
                    activeChains.Remove(ac);
                }
            }
        }
        TickDeviceChains();
    }

    /// <summary>
    /// Arms, updates in-place, or removes one fitted vibrating device's pulse schedule on wearer (fit, removal, level change).
    /// </summary>
    public void SyncDeviceSchedule(Character_Trainable wearer, Item_Instance item, bool resetTimer = false)
    {
        if (wearer == null || item == null) return;
        int selfRef = wearer.RefID;
        int itemRef = item.RefID;
        var vib = item.Comp_Vibrator;
        bool shouldRun = !wearer.Deleted && wearer.Body != null && wearer.Body.IsEquipped(itemRef)
            && vib != null && vib.IsActive;

        ActiveDeviceChain chain = null;
        int chainIdx = -1;
        for (int i = 0; i < activeDeviceChains.Count; i++)
        {
            if (activeDeviceChains[i].selfRef == selfRef) { chain = activeDeviceChains[i]; chainIdx = i; break; }
        }

        if (!shouldRun)
        {
            if (chain == null) return;
            for (int e = chain.entries.Count - 1; e >= 0; e--)
                if (chain.entries[e].itemRefID == itemRef) chain.entries.RemoveAt(e);
            if (chain.entries.Count == 0) activeDeviceChains.RemoveAt(chainIdx);
            return;
        }

        int interval = Math.Max(1, vib.CurrentLevelDef.intervalMinutes);
        if (chain == null)
        {
            chain = new ActiveDeviceChain { selfRef = selfRef };
            activeDeviceChains.Add(chain);
        }
        for (int e = 0; e < chain.entries.Count; e++)
        {
            if (chain.entries[e].itemRefID == itemRef)
            {
                if (resetTimer || chain.entries[e].minutesUntilNext > interval || chain.entries[e].minutesUntilNext < 1)
                    chain.entries[e].minutesUntilNext = interval;
                return;
            }
        }
        chain.entries.Add(new DevicePulseEntry { itemRefID = itemRef, minutesUntilNext = interval });
    }

    /// <summary>
    /// Per-minute device vibration tick: zero managed allocation between pulses.
    /// </summary>
    void TickDeviceChains()
    {
        int count = activeDeviceChains.Count;
        if (count < 1) return;
        if (_deviceChainSnapshot.Length < count) _deviceChainSnapshot = new ActiveDeviceChain[Math.Max(count, _deviceChainSnapshot.Length * 2)];
        activeDeviceChains.CopyTo(0, _deviceChainSnapshot, 0, count);

        for (int i = 0; i < count; i++)
        {
            var chain = _deviceChainSnapshot[i];
            _deviceChainSnapshot[i] = null;
            if (chain == null || chain.entries == null || chain.entries.Count < 1)
            {
                activeDeviceChains.Remove(chain);
                continue;
            }
            bool anyDue = false;
            for (int e = 0; e < chain.entries.Count; e++)
            {
                var entry = chain.entries[e];
                entry.minutesUntilNext -= 1;
                if (entry.minutesUntilNext <= 0) anyDue = true;
            }
            if (!anyDue) continue;

            var wearer = scr_System_CampaignManager.current.FindInstanceByID(chain.selfRef);
            if (wearer == null || wearer.Deleted || wearer.Body == null)
            {
                activeDeviceChains.Remove(chain);
                continue;
            }
            for (int e = chain.entries.Count - 1; e >= 0; e--)
            {
                var entry = chain.entries[e];
                if (entry.minutesUntilNext > 0) continue;
                var item = wearer.Body.ResolveEquip(entry.itemRefID);
                var organ = wearer.Body.GetInternalByEquipRef(entry.itemRefID);
                var vib = item?.Comp_Vibrator;
                if (item == null || organ == null || vib == null || !vib.IsActive)
                {
                    chain.entries.RemoveAt(e);
                    continue;
                }
                var levelDef = vib.CurrentLevelDef;
                entry.minutesUntilNext = Math.Max(1, levelDef.intervalMinutes);
                string levelLabel = !string.IsNullOrEmpty(levelDef.labelKey)
                    ? LocalizeDictionary.QueryThenParse(levelDef.labelKey)
                    : levelDef.level.ToString();
                string comID = ResolveDeviceVibrationCOMID(organ);
                string pulseEventID = vib.PulseEventID;
                if (!string.IsNullOrEmpty(pulseEventID) && !string.IsNullOrEmpty(comID))
                {
                    var evDef = scr_System_Serializer.current.GetEventByID(pulseEventID);
                    if (evDef != null && !BlockedWithoutTargets(evDef, wearer))
                    {
                        var ev = new EventInstance(wearer, pulseEventID, "", immediateInit: false);
                        ev.Parameters[EquipmentEventUtility.ItemParam] = item.RefID;
                        ev.Parameters[EquipmentEventUtility.VibrationLevelParam] = vib.vibrationLevel;
                        ev.AppendStrings["item"] = new List<string> { item.DisplayName };
                        ev.AppendStrings["organ"] = new List<string> { organ.DisplayNameFull };
                        ev.AppendStrings["level"] = new List<string> { levelLabel };
                        ev.AppendStrings["deviceVibrateCOM"] = new List<string> { comID };
                        ev.LoadNext(evDef, "");
                        if (ev.isValid) StartEvent(ev, false);
                    }
                }
            }
            if (chain.entries.Count == 0) activeDeviceChains.Remove(chain);
        }
    }

    static string ResolveDeviceVibrationCOMID(BodyInternal_Instance organ)
    {
        if (organ == null) return "";
        if (organ.hasTag("vagina")) return "com_device_vibrate_V";
        if (organ.hasTag("anus")) return "com_device_vibrate_A";
        if (organ.hasTag("breast") || organ.hasTag("nipple")) return "com_device_vibrate_B";
        if (organ.hasTag("clit")) return "com_device_vibrate_C";
        return "";
    }

    /// <summary>
    /// Reconciles saved device schedules against fitted devices and rebuilds per-character decay holds after load.
    /// </summary>
    public void ReconcileDeviceSchedules()
    {
        var campaign = scr_System_CampaignManager.current;
        if (campaign == null) return;
        for (int i = activeDeviceChains.Count - 1; i >= 0; i--)
        {
            var chain = activeDeviceChains[i];
            var wearer = chain != null ? campaign.FindInstanceByID(chain.selfRef) : null;
            if (wearer == null || wearer.Deleted || wearer.Body == null || chain.entries == null)
            {
                activeDeviceChains.RemoveAt(i);
                continue;
            }
            for (int e = chain.entries.Count - 1; e >= 0; e--)
            {
                var entry = chain.entries[e];
                var item = wearer.Body.ResolveEquip(entry.itemRefID);
                var vib = item?.Comp_Vibrator;
                if (item == null || !wearer.Body.IsEquipped(entry.itemRefID) || vib == null || !vib.IsActive)
                {
                    chain.entries.RemoveAt(e);
                    continue;
                }
                int interval = Math.Max(1, vib.CurrentLevelDef.intervalMinutes);
                if (entry.minutesUntilNext < 1 || entry.minutesUntilNext > interval)
                    entry.minutesUntilNext = interval;
            }
            if (chain.entries.Count == 0) activeDeviceChains.RemoveAt(i);
        }

        foreach (var chara in campaign.AllCharacters)
        {
            if (chara == null || chara.Deleted || chara.Body == null) continue;
            chara.Stats?.RefreshDeviceHolds();
            var equipped = chara.Body.EquippedItemRefs;
            for (int i = 0; i < equipped.Count; i++)
            {
                var item = chara.Body.ResolveEquip(equipped[i]);
                if (item?.Comp_Vibrator != null && item.Comp_Vibrator.IsActive)
                    SyncDeviceSchedule(chara, item, resetTimer: false);
            }
        }
    }


    protected scr_UpdateHandler _updateHandler = null;
    public scr_UpdateHandler updateHandler { get
        {
            if (_updateHandler == null) _updateHandler = scr_UpdateHandler.current;
            return _updateHandler;
        } }


    /// <summary>
    /// The part of CheckConflict that needs no resolved targets, run before an instance is built and validated (Trigger,
    /// StartEvent Result): true only when CheckConflict would reject every instance of def on self (non-duplicate on
    /// cooldown or running, self match on a self-restricted cooldown or running duplicate). Target-restricted checks
    /// stay in CheckConflict.
    /// </summary>
    internal bool BlockedWithoutTargets(Event def, Character_Trainable self)
    {
        if (def.cooldownTime > 0)
        {
            if (eventCooldowns.TryGetValue(def.ID, out var cd) && cd.BlocksWithoutTargets(def, self)) return true;
            return def.manualCooldown && ActiveBlocksWithoutTargets(def, self);
        }
        return ActiveBlocksWithoutTargets(def, self);
    }

    /// <summary>conflictsWithActive's verdict when it needs no targets (see EventInstance.ConflictWith).</summary>
    bool ActiveBlocksWithoutTargets(Event def, Character_Trainable self)
    {
        for (int i = 0; i < activeEvents.Count; i++)
        {
            var active = activeEvents[i];
            if (active.Definition != def) continue;
            if (!def.allowDuplicate) return true;
            if (def.cooldownRestrictSelf && self != null && active.Self == self) return true;
        }
        return false;
    }

    // reused by Trigger: a candidate is validated on it and only a valid one that is kept becomes a real instance
    EventInstance triggerProbe = null;

    /// <summary>
    /// Validates def for chara on the reused probe. Valid and keep: the probe is promoted and handed out as instance
    /// (the next call builds a new probe). Otherwise the probe goes back for reuse. The probe leaves the slot while in
    /// use, so a nested Trigger (e.g. OnEnterRoom of a character generated during validation) builds its own.
    /// </summary>
    bool ProbeTrigger(Character_Trainable chara, Event def, bool forbidGeneration, bool keep, out EventInstance instance)
    {
        instance = null;
        var probe = triggerProbe ?? new EventInstance(null, "", "", immediateInit: false);
        triggerProbe = null;
        probe.ResetForProbe(chara, forbidGeneration);
        probe.LoadNext(def, "");
        bool valid = probe.isValid;
        if (valid && keep)
        {
            probe.PromoteProbe();
            instance = probe;
        }
        else triggerProbe = probe;
        return valid;
    }

    public void Trigger(Character_Trainable chara, EventTrigger trigger)
    {
        if (trigger <= EventTrigger.None) return;
        var candidates = scr_System_Serializer.current.MasterList.Events.GetByTrigger(trigger);
        for (int n = 0; n < candidates.Count; n++)
        {
            var def = candidates[n];
            // cooldown / already running for this self: rejected by StartEvent anyway, skip before validating
            if (BlockedWithoutTargets(def, chara)) continue;
            // check chara satisfy event self condition
            if (!ProbeTrigger(chara, def, false, true, out var newinstance)) continue;
            // if condition satisfy, launch event
#if UNITY_EDITOR
            if (scr_System_CentralControl.current.LogPrefs.DLog_Events) Debug.Log($"Trigger {trigger} Hit event {newinstance.Name} on {chara.FirstName}");
#endif
            StartEvent(newinstance, false); // trigger is not called from main thread, so calling event start would cause error
        }
    }

    /// <summary>
    /// Exclusive dispatch: collects every Event with matching trigger that validates for chara,
    /// but starts only the single highest-priority one (see Event.priority), instead of starting
    /// every match like Trigger(chara, trigger) does. Used by OnDialogue so a character-specific
    /// event beats a generic fallback. Returns the started EventInstance, or null if none validated.
    /// </summary>
    public EventInstance Trigger(Character_Trainable chara, EventTrigger trigger, bool exclusive)
    {
        if (!exclusive)
        {
            Trigger(chara, trigger);
            return null;
        }
        if (trigger <= EventTrigger.None) return null;

        EventInstance best = null;
        Event bestDef = null;
        bool tie = false;
        // no BlockedWithoutTargets here: a winner on cooldown must still win (and be refused by StartEvent), not hand the
        // dispatch to a lower-priority event
        var candidates = scr_System_Serializer.current.MasterList.Events.GetByTrigger(trigger);
        for (int n = 0; n < candidates.Count; n++)
        {
            var i = candidates[n];
            // below the current best it can neither win nor tie - not validated
            if (bestDef != null && i.priority < bestDef.priority) continue;
            bool better = bestDef == null || i.priority > bestDef.priority;
            // a same-priority candidate is validated only for the tie warning, never kept
            if (!ProbeTrigger(chara, i, true, better, out var candidate)) continue;

            if (better) { best = candidate; bestDef = i; tie = false; }
            else tie = true;
        }
        if (tie) Debug.LogWarning($"EventManager.Trigger exclusive: multiple {trigger} events tied at priority {bestDef.priority}; picked {bestDef.ID}");
        if (best != null)
        {
#if UNITY_EDITOR
            if (scr_System_CentralControl.current.LogPrefs.DLog_Events) Debug.Log($"Trigger {trigger} exclusive Hit event {best.Name} on {chara.FirstName}");
#endif
            StartEvent(best, false);
        }
        return best;
    }



    scr_System_CampaignManager _cnManager = null;
    public scr_System_CampaignManager cnManager { get
        {
            if (_cnManager == null) _cnManager = scr_System_CampaignManager.current;
            return _cnManager;
        } }

    protected bool CheckConflict(EventInstance ev)
    {        

        if (ev.EventCooldown > 0)
        {   // if has cooldowntime, then it must be in cooldowns
            if (hasCooldown(ev)) return true;
            // a manualCooldown event registers nothing on start, so only the in-flight instance stops a same-tick repeat
            if (ev.ManualCooldown && conflictsWithActive(ev)) return true;
        }
        else
        {   // forbid repeat trigger
            if (conflictsWithActive(ev)) return true;
        }


        // manualCooldown events (see Event.manualCooldown) decide for themselves, via the AddCooldown
        // executor, whether/when their cooldown actually gets registered (e.g. only on refusal) -
        // registering it here unconditionally on every start would defeat that.
        if (!ev.ManualCooldown) AddCooldown(ev);
        return false;
    }

    /// <summary>
    /// Read-only mirror of CheckConflict for menu validators (tab_dialogue.Button_PermissionEvent): same cooldown /
    /// already-running rules, but never registers a cooldown. reasonKey = localization key of the refusal, "" when startable.
    /// </summary>
    public bool CanStart(EventInstance ev, out string reasonKey)
    {
        reasonKey = "";
        if (ev.EventCooldown > 0)
        {
            if (hasCooldown(ev)) reasonKey = "ui_eventDiag_cooldown";
            else if (ev.ManualCooldown && conflictsWithActive(ev)) reasonKey = "ui_eventDiag_running";
        }
        else if (conflictsWithActive(ev)) reasonKey = "ui_eventDiag_running";
        return reasonKey == "";
    }

    bool conflictsWithActive(EventInstance ev)
    {
        for (int i = 0; i < activeEvents.Count; i++)
        {
            if (activeEvents[i].ConflictWith(ev)) return true;
        }
        return false;
    }

    public void StartEvent(Character_Trainable target, string eventID, string label, bool startImmediate)
    {
        startImmediate = startImmediate || scr_UpdateHandler.current.Updating;

        var newEvent = new EventInstance(target, eventID, label);
        if (CheckConflict(newEvent)) return;
        //newEvent.LoadNext(true, eventID, label);
        this.activeEvents.Add(newEvent);
        if (scr_System_CentralControl.current.LogPrefs.DLog_Events) Debug.Log($"startevent {eventID} on {(target == null ? "null" : target.FirstName)}, startImmediate? {startImmediate}");
        if (startImmediate) Run();
        
    }

    /// <summary>Returns false if the event was rejected (cooldown / duplicate).</summary>
    public bool StartEvent(EventInstance ev, bool startImmediate)
    {
        startImmediate = startImmediate || scr_UpdateHandler.current.Updating;
        ev.RelevantActors = null;
        // check if allow duplicate
        if (CheckConflict(ev)) return false;

        this.activeEvents.Add(ev);
        if (scr_System_CentralControl.current.LogPrefs.DLog_Events) Debug.Log($"startevent {ev.Name} on {(ev.Self == null ? "null" : ev.Self.FirstName)}, isValid? {ev.isValid} isVisible? {ev.isVisible}");
        if (startImmediate)
        {
            Run();
        }
        return true;
    }

    public void StartEventAuto(EventInstance ev)
    {
        if (CheckConflict(ev)) return;

        this.activeEvents.Add(ev);
        if (scr_System_CentralControl.current.LogPrefs.DLog_Events) Debug.Log($"startevent {ev.Name} on {(ev.Self == null ? "null" : ev.Self.FirstName)}, isValid? {ev.isValid} isVisible? {ev.isVisible}");
        if (!scr_UpdateHandler.current.Updating)
        {
            Run();
        }
    }

    protected bool running = false;
    protected EventInstance runningEV = null;

    public void Run (bool resumeWaiting = false, bool ignoreUpdate = false)
    {
        var ev = activeEvents.Count > 0 ? activeEvents[0] : null;// actinew List<EventInstance>(activeEvents);
        if (ev == null || ev.Status == EventStatus.waiting) return;
        else if (ev != runningEV)
        {
            // one run call should resolve most if not all events, and leave waiting events
            RemoveInvalidEvents(false);
            RemoveInvalidEvents(true);
            ev = activeEvents.Count > 0 ? activeEvents[0] : null;// actinew List<EventInstance>(activeEvents);

            runningEV = ev;
            if (ev != null) ev.Start();
        }
    }

    public void Remove(EventInstance ev)
    {
        this.activeEvents.Remove(ev);
        ev.CompleteCallbacks();
        if (!updateHandler.Updating) updateHandler.FlushCollectedLogs(true, false, true);
        Run();
    }

    void RemoveInvalidEvents(bool validate)
    {
        List<EventInstance> removed = null;
        activeEvents.RemoveAll(ev =>
        {
            if (ev.Status == EventStatus.waiting || (validate ? ev.Validate() : ev.canRun)) return false;
            (removed ??= new List<EventInstance>()).Add(ev);
            return true;
        });
        if (removed != null) foreach (var ev in removed) ev.CompleteCallbacks();
    }

    public bool Active { get { return this.activeEvents.Count > 0; } }

    public bool hasVisibleEvents { get { return this.activeEvents.Find(x => x.isVisible) != null; } }

    public bool Waiting { get { return this.activeEvents.Find(x=> x.isVisible && x.Status == EventStatus.waiting) != null; } }
}
