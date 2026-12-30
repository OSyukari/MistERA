using System.Collections.Generic;
using UnityEngine;
using System;
using Newtonsoft.Json;
using System.Linq;

public class ExpeditionMessageEntry
{
    public string EventDescription = "";
    public List<string> Tooltips = new List<string>();
    public List<string> Tags = new List<string>();
    public List<int> Characters = new List<int>();

    [JsonIgnore]
    public string FullDescription
    {
        get
        {
            var names = new List<string>();
            foreach (var i in Characters) names.Add(scr_System_CampaignManager.current.FindInstanceByID(i).CallName);
            var newstring = EventDescription.Replace("$names$", String.Join(", ", names));
            return newstring;

        }
    }

    public SerializableEventPackage unresolved = null;
    /// <summary> an auto (silent) result event waiting for the job's next update (Job_Expedition.QueueSilentRun) - cleared when it plays </summary>
    public SerializableEventPackage pendingSilent = null;
    public string resolveEventName = "";
    public string resolveMessage = "";
    public List<string> resolveTooltips = new List<string>();

    /// <summary> a party member's memory entry mirroring this log entry (Job_Expedition.SyncLogMemory) </summary>
    public class MemoryLink
    {
        /// <summary> MemoryManager key of the entry </summary>
        public long key = -1;
        /// <summary> Tooltips lines already mirrored </summary>
        public int tooltips = 0;
        /// <summary> title last mirrored </summary>
        public string title = "";
        /// <summary> the memory's title is this log entry's (false: merged into an entry titled otherwise - title goes to the tooltip lines) </summary>
        public bool ownsTitle = true;
    }
    /// <summary> party member refID -> memory entry mirroring this log entry </summary>
    public Dictionary<int, MemoryLink> memoryLinks = new Dictionary<int, MemoryLink>();
    /// <summary> false: never mirrored into memory (ExpResults.logCharaMemory off) </summary>
    public bool mirrorMemory = true;

    public void NotifyCharaExit(int refID)
    {
        if (unresolved == null || unresolved.isResolved) return;
        // the self release keeps its victims while they are off the job (asleep/eating) - releasing needs no job, and
        // NotifyCharaReturn would only restore the "party" key, losing "victims". Off-time events were banked while
        // their targets were off the job already, and keep them the same way.
        if (unresolved.isSelfRelease || unresolved.keepTargetsOffJob) return;
        if (Characters.Remove(refID))
        {
            //Debug.LogError($"NotifyCharaExit {scr_System_CampaignManager.current.FindInstanceByID(refID).CallName} in {FullDescription} original {EventDescription}");
            unresolved.NotifyCharaExit(refID);
        }
    }
    public bool NotifyCharaReturn(int refID)
    {
        if (unresolved == null || unresolved.isResolved) return false;
        if (!Characters.Contains(refID))
        {
            Characters.Add(refID);
        }
        //Debug.LogError($"NotifyCharaReturn {refID}");
        return true;
    }
}


public class SerializableEventPackage
{
/* 
 * this package will remain dormant until player click
 * this package will only preserve 
 */
    public string eventID = "";
    public string eventLabel = "";
    public Dictionary<string, List<int>> Targets = new Dictionary<string, List<int>>();
    public Dictionary<int, List<PartyMemberSnapshot>> PartyMemberSnapshots = new Dictionary<int, List<PartyMemberSnapshot>>();
    public Dictionary<string, List<string>> AppendStrings = new Dictionary<string, List<string>>();
    public bool overrideTargetScope = false;
    public List<EventScope_Target> targetScopes = new List<EventScope_Target>();
    public bool overrideTargetGen = false;
    public List<Event.GenerationParameters> targetGens = new List<Event.GenerationParameters>();
    [JsonIgnore]
    public bool isValid
    { get
        {
            return eventID != "";
        }
    }

    /// <summary>
    /// Unique only for rescue events
    /// </summary>
    public int rescueJobID = -1;

    /// <summary>
    /// Expedition.selfReleaseEventID entry of an MIA party (Job_Expedition.TickSelfRelease): its button stays blocked while
    /// any other banked entry of the job is unresolved, and its targets survive the victims leaving the job.
    /// </summary>
    public bool isSelfRelease = false;

    /// <summary>
    /// Banked by an off-time event (Job_Expedition.TickOffTimeEvents): its targets are kept while they are off the job
    /// (asleep/eating), so the entry stays clickable then. Waking them is up to the event (DisruptSleep).
    /// </summary>
    public bool keepTargetsOffJob = false;

    [JsonIgnore]
    public string DisplayName { get { return LocalizeDictionary.QueryThenParse(eventID); } }
    public void NotifyCharaExit(int refID)
    {
        foreach(var i in Targets)
        {
            i.Value.Remove(refID);
        }
    }
    public bool isResolved = false;

}


public class Job_Expedition : Job
{
    [JsonIgnore]
    public override string DisplayName
    {
        get
        {
            return LocalizeDictionary.QueryThenParse($"ui_management_expeditionJob_{this.status}")
                    .Replace("$expName$", this.Expedition == null ? "-" : Expedition.Base.DisplayName);
        }
    }
    public override List<string> JobTypeTag(Character_Trainable c)
    {
        var results = new List<string>();
        if (!this.actorRefID.Contains(c.RefID)) return results;
        results.Add("expedition");
        return results;
    }
    [JsonIgnore]
    public string RemainingTime
    {
        get
        {
            if (this.RemainingMinutes < 0) return "";
            else return LocalizeDictionary.QueryThenParse("ui_management_expeditionJob_remainingTime")
                    .Replace("$time$", $"{((double)this.RemainingMinutes / 60.0).ToString("F1")}");
        }
    }
    [JsonIgnore]
    public string RemainingProgress
    {
        get
        {
            if (Expedition == null || Expedition.ExploreRate < 0 || Expedition.MaxExplorationRate <= 0) return "";
            
            return LocalizeDictionary.QueryThenParse("ui_management_expeditionJob_remainingProgress")
                    .Replace("$rate$", ((double)(Expedition.MaxExplorationRate - Expedition.ExploreRate) / Expedition.MaxExplorationRate).ToString("P1"));
        }
    }
    [JsonIgnore]
    public string DisplayName_EndJob
    {
        get
        {
            if (this.status == ExpeditionStatus.returning)
            {
                if (canReturn) return LocalizeDictionary.QueryThenParse("ui_management_expeditionJob_resolving");
                else return LocalizeDictionary.QueryThenParse("ui_management_expeditionJob_requireManualresolve");
            }
            if (isActive) return LocalizeDictionary.QueryThenParse("ui_management_expeditionJob_abort");
            return LocalizeDictionary.QueryThenParse("ui_management_expeditionJob_cancel");

        }
    }

    public override void OnAfterDeserialize()
    {
        base.OnAfterDeserialize();
        // silent runs banked before the save play at the next update
        RebuildPendingSilentRuns();
    }

    void RebuildPendingSilentRuns()
    {
        pendingSilentRuns.Clear();
        foreach (var list in ExpeditionResults.Values)
            foreach (var entry in list)
                if (entry != null && entry.pendingSilent != null && !pendingSilentRuns.Contains(entry)) pendingSilentRuns.Add(entry);
    }

    // ── silent exploration events (ExpResults.eventMode auto, ExpeditionSilentRunner) ──
    [JsonIgnore] protected List<ExpeditionMessageEntry> pendingSilentRuns = new List<ExpeditionMessageEntry>();

    /// <summary>
    /// Banks package on m (its log entry) for ExpeditionSilentRunner, played at this job's next UpdateStatus - never inside
    /// the exploration action that rolled it. m.pendingSilent is saved with the log, so a save in between keeps the run.
    /// </summary>
    public void QueueSilentRun(ExpeditionMessageEntry m, SerializableEventPackage package)
    {
        if (m == null || package == null) return;
        // AddResult hands back an unstored entry when it merged into an identical line of the same minute - keep ours
        bool stored = false;
        foreach (var list in ExpeditionResults.Values) if (list.Contains(m)) { stored = true; break; }
        if (!stored)
        {
            var now = scr_System_Time.current.getCurrentTime();
            if (ExpeditionResults.TryGetValue(now, out var atNow)) atNow.Add(m);
            else ExpeditionResults.Add(now, new List<ExpeditionMessageEntry>() { m });
        }
        m.pendingSilent = package;
        if (!pendingSilentRuns.Contains(m)) pendingSilentRuns.Add(m);
    }

    protected void RunPendingSilentEvents()
    {
        if (pendingSilentRuns.Count == 0) return;
        // Execution order must match reconstruction from the persisted, timestamp-sorted log after reload.
        RebuildPendingSilentRuns();
        var runs = new List<ExpeditionMessageEntry>(pendingSilentRuns);
        pendingSilentRuns.Clear();
        foreach (var m in runs)
        {
            // A preceding run can transfer the remaining log entries to another job reentrantly.
            if (OwnsLogEntry(m)) ExpeditionSilentRunner.Run(this, m);
        }
    }

    internal bool OwnsLogEntry(ExpeditionMessageEntry entry)
    {
        return entry != null && ExpeditionResults.Values.Any(entries => entries.Contains(entry));
    }

    [JsonIgnore] public override bool CanBeInterrupted { get { return true; } }

    public SortedDictionary<DateTime, List<ExpeditionMessageEntry>> ExpeditionResults = new SortedDictionary<DateTime, List<ExpeditionMessageEntry>>();

    /// <returns> the stored entry: ExpeditionResult, or the identical line it merged into </returns>
    protected ExpeditionMessageEntry TryMerge(DateTime time, ExpeditionMessageEntry ExpeditionResult)
    {
        var stored = ExpeditionResult;
        if (ExpeditionResults.ContainsKey(time))
        {
            bool merged = false;
            foreach (var i in ExpeditionResults[time])
            {
                if (i.EventDescription == ExpeditionResult.EventDescription)
                {
                    i.Tags.AddRange(ExpeditionResult.Tags);
                    i.Tags = i.Tags.Distinct().ToList();
                    i.Characters.AddRange(ExpeditionResult.Characters);
                    i.Characters = i.Characters.Distinct().ToList();
                    if (!merged) stored = i;
                    merged = true;
                }
            }
            if (!merged) ExpeditionResults[time].Add( ExpeditionResult );
        }
        else
        {
            ExpeditionResults.Add(scr_System_Time.current.getCurrentTime(), new List<ExpeditionMessageEntry>() { ExpeditionResult });
        }
        return stored;
    }

    public override void AddActor(int charaRef, string priorityCOMID = "", string priorityCOMTag = "")
    {
        base.AddActor(charaRef, priorityCOMID, priorityCOMTag);

        if (isActive && hasUnresolvedResult && FactionOwner_Party.GetMemberType(scr_System_CampaignManager.current.FindInstanceByID(charaRef))?.isHidden != true)
        {
            foreach (var i in ExpeditionResults)
            {
                foreach (var result in i.Value)
                {
                    if (!result.NotifyCharaReturn(charaRef)) continue;
                    if (result.unresolved.Targets.TryGetValue("party", out var partyList))
                    {
                        if (!partyList.Contains(charaRef))   partyList.Add(charaRef);
                    }
                    else result.unresolved.Targets.Add("party", new List<int> { charaRef });

                    string key = "";

                    switch (FactionOwner_Party.GetTeamComp(charaRef))
                    {
                        case Manageable_Party.PartyComposition.frontline:
                            key = "teamA_frontline";
                            break;
                        case Manageable_Party.PartyComposition.backline:
                            key = "teamA_backline";
                            break;
                        default: break;
                    }
                    
                    if (key != "")
                    {
                        if (result.unresolved.Targets.TryGetValue(key, out var formation))
                        {
                            if (!formation.Contains(charaRef)) formation.Add(charaRef);
                        }
                        else result.unresolved.Targets.Add(key, new List<int> { charaRef });
                    }
                }
            }
        }

        UpdateStatus(-1, -1, false);
    }
    internal void SnapshotPendingEventFeatures()
    {
        foreach (var entries in ExpeditionResults.Values)
        {
            foreach (var entry in entries)
            {
                foreach (var package in new[] { entry.unresolved, entry.pendingSilent })
                {
                    if (package == null) continue;
                    if (!package.AppendStrings.ContainsKey(ExpeditionUtility.JobRefKey)) ExpeditionUtility.InjectJobRef(package.AppendStrings, this);
                    if (package.AppendStrings.ContainsKey(ExpeditionUtility.FeatureKeywordsKey)) continue;
                    var source = package.rescueJobID < 0 ? Expedition
                        : (scr_System_CampaignManager.current.FindJobInstanceByID(package.rescueJobID) as Job_Expedition)?.Expedition;
                    ExpeditionUtility.InjectFeatureKeywords(package.AppendStrings, source);
                }
            }
        }
    }

    public void DumpLogInto(Job_Expedition other)
    {
        // re-kidnapped into the same party: nothing to move (and adding into the dictionary being iterated would throw)
        if (other == null || other == this) return;
        SnapshotPendingEventFeatures();
        foreach(var i in this.ExpeditionResults)
        {
            // both logs can hold the same timestamp (e.g. this party's MIA notice and the new party's capture line)
            if (!other.ExpeditionResults.TryGetValue(i.Key, out var existing))
                other.ExpeditionResults.Add(i.Key, existing = new List<ExpeditionMessageEntry>());
            foreach (var entry in i.Value)
            {
                if (!existing.Contains(entry)) existing.Add(entry);
                foreach (var package in new[] { entry.unresolved, entry.pendingSilent })
                {
                    if (package == null) continue;
                    // Job ownership follows the log; actor IDs and feature/location snapshots stay captured.
                    if (!package.AppendStrings.TryGetValue(ExpeditionUtility.JobRefKey, out var refs)
                        || refs == null || refs.Count == 0 || !int.TryParse(refs[0], out var jobRef) || jobRef == RefID)
                        ExpeditionUtility.InjectJobRef(package.AppendStrings, other);
                }
            }
        }
        pendingSilentRuns.Clear();
        this.ExpeditionResults.Clear();
        other.RebuildPendingSilentRuns();
    }

    public ExpeditionMessageEntry AddResult(string s, List<string> tags, List<Character_Trainable> chara, bool registerMemory = true)
    {
        var charaRefs = new List<int>();
        foreach (var c in chara)
        {
            charaRefs.Add(c.RefID);
        }

        return AddResult(s, tags, charaRefs, registerMemory);
    }

    /// <param name="registerMemory">mirror the stored log entry into the party members' memory (SyncLogMemory) - off only
    /// for placeholder lines whose real text arrives later (their caller syncs then)</param>
    public ExpeditionMessageEntry AddResult(string s, List<string> tags, List<int> chara, bool registerMemory = true, bool merge = true)
    {
        var result = new ExpeditionMessageEntry();
        result.EventDescription = s;
        result.Tags = tags;
        result.Characters = chara;

        var now = scr_System_Time.current.getCurrentTime();
        var stored = result;
        if (merge) stored = TryMerge(now, result);
        else if (ExpeditionResults.TryGetValue(now, out var entries)) entries.Add(result);
        else ExpeditionResults.Add(now, new List<ExpeditionMessageEntry> { result });
        if (registerMemory) SyncLogMemory(stored);
        return result;
    }

    // ── log -> memory mirror (Docs/Expeditions/Plan_ExpLogMemoryMirror.md) ──

    /// <summary>
    /// Mirrors log entry m into the memory of every non-hidden party member: one memory entry per log entry and member, found
    /// again through m.memoryLinks (never by timestamp). Log title (FullDescription, resolveMessage below it once resolved)
    /// -> memory title (entryDescription), log Tooltips -> memory tooltip lines (memInstanceDescription). Idempotent - call
    /// it after every change of m. A title set explicitly (SetMemoryNameOverride, departure) is kept.
    /// </summary>
    public void SyncLogMemory(ExpeditionMessageEntry m)
    {
        if (m == null || !m.mirrorMemory) return;
        var title = LogMemoryTitle(m);
        if (string.IsNullOrWhiteSpace(title)) return;
        foreach (var c in LogMemoryRecipients())
        {
            m.memoryLinks.TryGetValue(c.RefID, out var link);
            var entry = link == null || link.key < 0 ? null : c.Memory.FindEntryByDateTime(new DateTime(link.key));
            if (entry == null)
            {
                link = new ExpeditionMessageEntry.MemoryLink();
                m.memoryLinks[c.RefID] = link;
                entry = CreateLogMemory(c, m, title, link);
                if (entry == null) continue;
            }
            else if (title != link.title)
            {
                if (!link.ownsTitle && !entry.explicitTitleOverride && entry.descriptionOverride == null) entry.memInstanceDescription.Add(title);
                // kept when set explicitly since the last sync
                else if (link.ownsTitle && !entry.explicitTitleOverride && entry.descriptionOverride == null && entry.entryDescription == link.title) entry.entryDescription = title;
                link.title = title;
            }

            for (int i = link.tooltips; i < m.Tooltips.Count; i++)
            {
                if (!string.IsNullOrWhiteSpace(m.Tooltips[i])) entry.memInstanceDescription.Add(m.Tooltips[i]);
            }
            link.tooltips = m.Tooltips.Count;
            entry.RefreshCache();
        }
    }

    /// <summary>
    /// Before a scene of m plays: tries to move each member's memory to now so AP COM memories can join it.
    /// Explicit overrides use the event's identity resolver, not this best-effort timestamp move.
    /// </summary>
    public void TouchLogMemory(ExpeditionMessageEntry m)
    {
        if (m == null) return;
        foreach (var c in LogMemoryRecipients())
        {
            if (!m.memoryLinks.TryGetValue(c.RefID, out var link) || link.key < 0) continue;
            var entry = c.Memory.FindEntryByDateTime(new DateTime(link.key));
            if (entry == null) continue;
            long key = c.Memory.MoveToNow(entry);
            if (key >= 0) link.key = key;
            else
            {
                // Another entry can own now. Keep the original identity/timestamps; the event resolver
                // still targets this link, while ordinary COM merging retains its existing behavior.
                link.key = c.Memory.KeyOf(entry);
            }
        }
    }

    internal Memory_Entry ResolveLogMemory(ExpeditionMessageEntry m, Character_Trainable actor, bool createIfMissing)
    {
        if (m == null || !m.mirrorMemory || actor?.Memory == null) return null;
        m.memoryLinks.TryGetValue(actor.RefID, out var link);
        var entry = link == null || link.key < 0 ? null : actor.Memory.FindEntryByDateTime(new DateTime(link.key));
        if (entry != null || !createIfMissing) return entry;

        // Create through the original log mapping, including explicitly targeted actors no longer on the job.
        link = new ExpeditionMessageEntry.MemoryLink();
        m.memoryLinks[actor.RefID] = link;
        entry = CreateLogMemory(actor, m, LogMemoryTitle(m), link);
        if (entry != null)
        {
            // The explicitly targeted actor may no longer be included in the party-wide sync.
            foreach (var tooltip in m.Tooltips)
                if (!string.IsNullOrWhiteSpace(tooltip)) entry.memInstanceDescription.Add(tooltip);
            link.tooltips = m.Tooltips.Count;
            entry.RefreshCache();
        }
        SyncLogMemory(m);
        return entry;
    }

    static string LogMemoryTitle(ExpeditionMessageEntry m)
    {
        var title = m.FullDescription;
        // the expedition log shows resolveMessage below the title once the banked event is resolved
        if (!string.IsNullOrEmpty(m.resolveMessage) && (m.unresolved == null || m.unresolved.isResolved))
            title = string.IsNullOrEmpty(title) ? m.resolveMessage : $"{title}\n{m.resolveMessage}";
        return title;
    }

    IEnumerable<Character_Trainable> LogMemoryRecipients()
    {
        var party = FactionOwner_Party;
        if (party == null) yield break;
        foreach (var c in party.ManagedChara)
        {
            if (c == null || c.Memory == null || party.GetMemberType(c)?.isHidden == true) continue;
            yield return c;
        }
    }

    static Memory_Entry CreateLogMemory(Character_Trainable c, ExpeditionMessageEntry m, string title, ExpeditionMessageEntry.MemoryLink link)
    {
        // the MemInstance only carries the involved characters - text lives in the entry's title / tooltip lines
        var targets = m.Characters == null ? new List<int>() : m.Characters.Where(x => x != c.RefID).Distinct().ToList();
        var mem = new MemInstance(targets, new List<string>(), "", -1, -1, true, Memory_Response.Accept, Memory_Attitude.Neutral, "");
        var entry = c.Memory.AddEntry(mem, new List<string>() { "forbidMerge" });
        if (entry == null) return null;
        link.key = c.Memory.KeyOf(entry);
        link.title = title;

        bool created = entry.interactions.Count == 1 && entry.interactions[0] == mem;
        // merged into an entry of the same tick: title it only if nothing did yet
        link.ownsTitle = !entry.explicitTitleOverride && entry.descriptionOverride == null && (created || entry.entryDescription == "");
        if (link.ownsTitle) entry.entryDescription = title;
        else if (!entry.explicitTitleOverride && entry.descriptionOverride == null) entry.memInstanceDescription.Add(title);
        if (created) entry.disableRoomName = true;
        return entry;
    }

    public enum ExpeditionStatus
    {
        inactive,
        queued,
        gathering,
        active,
        resting,
        returning
    }

    [JsonIgnore]
    public List<string> ActorNames
    {
        get
        {

                var _cachedNames = new List<string>();
                foreach (var i in this.actorRefID) _cachedNames.Add(scr_System_CampaignManager.current.FindInstanceByID(i).CallName);

            return _cachedNames;
        }
    }
    [JsonIgnore]
    public int ActorCount
    { get
        {
            return this.actorRefID.Count;
        } }


    public ExpeditionStatus status = ExpeditionStatus.inactive;

    public string statusTooltip = "";

    public void UpdateStatus(int currentHour = -1, int currentMinute = -1, bool tickPackage = true)
    {
        if (currentHour == -1 || currentMinute == -1)
        {
            var cur = scr_System_Time.current.getCurrentTime();
            currentHour = cur.Hour;
            currentMinute = cur.Minute;
        }

        if (tickPackage) this.packageCooldown = Math.Max(this.packageCooldown - 1, 0);
        // auto result events rolled since the last update - only on the regular tick: UpdateStatus(.., tickPackage false) is
        // also called from inside party operations (e.g. Manageable_Party kidnap handling), possibly mid-event
        if (tickPackage) RunPendingSilentEvents();
        if (tickPackage && FactionOwner_Party.TryRetirePreviousHiddenCast() && BeginEventPending)
        {
            beginEventPending = false;
            if (ExpeditionUtility.StartBeginEvent(this)) return;
        }
        if (!this.FactionOwner_Party.isPlayerFaction)
        {
            TickSelfRelease(tickPackage);
            // scheduled MIA (Expedition.followSchedule): only the rest/active switch - never the player path's
            // departure / returning / inventory hand-over below
            if (FactionOwner_Party.ScheduleExpedition != null
                && (this.status == ExpeditionStatus.active || this.status == ExpeditionStatus.resting))
                UpdateRestStatus(currentHour);
            TickOffTimeEvents(tickPackage);
            return;
        }
        bool begin = false;
        bool departed = false;
        var prevStatus = status;
        if (!ExpeditionActive || Expedition == null)
        {
            status = ExpeditionStatus.inactive;
            statusTooltip = "party is inactive";
        }
        else if (status == ExpeditionStatus.inactive)
        {
            status = ExpeditionStatus.queued;
            statusTooltip = "party expedition queued";
        }
        if (prevStatus != status && (status == ExpeditionStatus.queued || status == ExpeditionStatus.inactive))
        {
            RefreshMemberSchedules();
        }

        if (status != ExpeditionStatus.inactive)
        {
            if (status == ExpeditionStatus.gathering)
            {
                if (gatheringMinutesLeft > 0 && tickPackage) gatheringMinutesLeft--;
                bool timedOut = gatheringMinutesLeft >= 0 ? gatheringMinutesLeft <= 0 : currentHour != startHour;
                if (timedOut)
                {
                    var missingDetails = new List<string>();
                    var missingRefs = new List<int>();
                    foreach (var c in FactionOwner.ManagedChara)
                    {
                        if (c == null) continue;
                        bool notAtCamp = scr_System_CampaignManager.current.Map.FindRoomByChara(c.RefID) != this.FactionOwner_Party.MainExit;
                        if (!notAtCamp && !ShouldRest(c) && !c.isSleeping && c.canFight) continue;
                        string reason = GetMusterBlockerReason(c, true);
                        missingRefs.Add(c.RefID);
                        if (!string.IsNullOrEmpty(reason))
                            missingDetails.Add(LocalizeDictionary.QueryThenParse("ui_management_expedition_member_blocked")
                                .Replace("$name$", c.FirstName)
                                .Replace("$reason$", reason));
                        else
                            missingDetails.Add(c.FirstName);
                    }

                    status = ExpeditionStatus.queued;
                    gatheringMinutesLeft = -1;
                    statusTooltip = "gathering expedition members failed, retry tomorrow";
                    string detailText = String.Join("、", missingDetails);
                    string subLogText = missingDetails.Count > 0
                        ? LocalizeDictionary.QueryThenParse("ui_management_expeditionJob_cancel_missing_detail").Replace("$details$", detailText)
                        : LocalizeDictionary.QueryThenParse("ui_management_expeditionJob_cancel_missing");
                    var entry = AddResult(subLogText, new List<string>(), missingRefs);
                    if (missingDetails.Count > 0)
                    {
                        entry.Tooltips.AddRange(missingDetails);
                        if (OwnsLogEntry(entry)) SyncLogMemory(entry);
                    }
                    PostPlayerExpeditionLog(
                        LocalizeDictionary.QueryThenParse("ui_management_expedition_mainLog_musterFailed")
                            .Replace("$party$", FactionOwner_Party.FactionDisplayName)
                            .Replace("$expName$", ExpeditionName)
                            .Replace("$details$", detailText));
                }
            }
            else if (currentHour == startHour && status == ExpeditionStatus.queued
                && scr_System_Time.current?.TimeStopStrict != true
                && FactionOwner_Party.TryStartExpedition())
            {
                AddResult(LocalizeDictionary.QueryThenParse("ui_management_expeditionJob_start"), new List<string>(), new List<int>());
                properExitRefs.Clear();
                status = ExpeditionStatus.gathering;
                gatheringMinutesLeft = 60;
                statusTooltip = "gathering expedition members";
                begin = true;
            }
        }

        if (status == ExpeditionStatus.gathering)
        {
            bool wait = false;
            foreach(var c in FactionOwner.ManagedChara)
            {
                if (scr_System_CampaignManager.current.Map.FindRoomByChara(c.RefID) != this.FactionOwner_Party.MainExit) wait = true;
                else if (ShouldRest(c) || c.isSleeping || !c.canFight) wait = true;
            }
            if (!wait)
            {

                status = ExpeditionStatus.active;
                gatheringMinutesLeft = -1;
                departed = true;
                waitingResolveNotified = false;
                AddResult(LocalizeDictionary.QueryThenParse("ui_management_expeditionJob_start_final"), new List<string>(), new List<int>());
                StartCooldown();
                var departedNames = new List<string>();
                foreach (var c in FactionOwner_Party.ManagedChara_Displayables)
                {
                    if (c != null && !c.isTemporaryActor) departedNames.Add(c.FirstName);
                }
                foreach (var cref in this.actorRefID)
                {
                    var c = scr_System_CampaignManager.current.FindInstanceByID(cref);
                    var memstr = LocalizeDictionary.QueryThenParse("exp_event_departure_memory").Replace("$loc$", this.Expedition.Base.DisplayName);
                    var newMem = new MemInstance(new List<int>(), new List<string>(), "", -1, -1, true, Memory_Response.Accept, Memory_Attitude.Neutral, memstr);

                    var entry = c.Memory.AddEntry(newMem, new List<string>() { "forbidMerge" });
                    // the "Exploring ..." entry (status is active now): it merged into the start line's mirrored memory of
                    // this tick, whose title moves to the tooltip lines - later log lines get entries of their own
                    if (entry.entryDescription != "" && entry.entryDescription != DisplayName) entry.memInstanceDescription.Add(entry.entryDescription);
                    entry.entryDescription = DisplayName;
                    entry.disableRoomName = true;
                    entry.RefreshCache();
                }
                PostPlayerExpeditionLog(
                    LocalizeDictionary.QueryThenParse("ui_management_expedition_mainLog_departed")
                        .Replace("$party$", FactionOwner_Party.FactionDisplayName)
                        .Replace("$expName$", ExpeditionName)
                        .Replace("$names$", departedNames.Count > 0 ? String.Join("、", departedNames) : FactionOwner_Party.FactionDisplayName));
            }
        }


        if (begin)
        {
            hadMemberMIA = false;
            bool success = true;
            foreach (var i in this.FactionOwner.ManagedChara)
            {
                success = success && i.FactionManager.AddToParty(this.FactionOwner, FactionUtility.MemberType_Member, false);
                if (!success) break;
            }
            if (!success)
            {
                foreach (var i in this.FactionOwner.ManagedChara) i.FactionManager.RemoveFromParty(this.FactionOwner);
                status = ExpeditionStatus.queued;
            }
            else if (status == ExpeditionStatus.gathering)
            {
                RefreshMemberSchedules();
            }
        }
        else if (this.status == ExpeditionStatus.active || this.status == ExpeditionStatus.resting)
        {
            UpdateRestStatus(currentHour);
        }

        if (departed && (status == ExpeditionStatus.active || status == ExpeditionStatus.resting)
            && ExpeditionUtility.StartBeginEvent(this))
        {
            // Begin events may change/release the expedition or party synchronously during an update.
            return;
        }

        if (this.status == ExpeditionStatus.active)
        {
            if (RemainingMinutes != -1)
            {
                if (RemainingMinutes > 0 && tickPackage) RemainingMinutes = Math.Max(0, RemainingMinutes - 1);
                if (RemainingMinutes == 0) this.status = ExpeditionStatus.returning;
            }
            if (this.Expedition.ExploreRate == 0)
            {
                this.status = ExpeditionStatus.returning;
            }

            if (this.actorRefID.Count < 1 && scr_System_CampaignManager.current.CharaInRoom(this.ParentRoom.RefID).Count < 1)
            {
                this.status = ExpeditionStatus.returning;
                string interruptKey = hadMemberMIA ? "ui_management_expedition_jobInterruptMIA" : "ui_management_expedition_jobInterruptEmpty";
                this.AddResult(LocalizeDictionary.QueryThenParse(interruptKey), new List<string>(), new List<Character_Trainable>());
                this.NotifyEventFailure();
            }
        }

        TickOffTimeEvents(tickPackage);

        if (this.status == ExpeditionStatus.returning)
        {
            if (hasUnresolvedResult && !waitingResolveNotified)
            {
                waitingResolveNotified = true;
                PostPlayerExpeditionLog(
                    LocalizeDictionary.QueryThenParse("ui_management_expedition_mainLog_waitingResolve")
                        .Replace("$party$", FactionOwner_Party.FactionDisplayName)
                        .Replace("$expName$", ExpeditionName));
            }
            for(var i = packages_previous.Count - 1; i >= 0; i--)
            {
                var p = packages_previous[i];
                if (p.isTemporaryAP) continue;
                scr_System_CampaignManager.current.Unregister(p);
                RemovePackageAt_Previous(i);
            }

            if (!hasUnresolvedResult)
            {
                RecallCampMembersForReturn();
            }

            if (this.status == ExpeditionStatus.returning && (properExitRefs.Count > 0 || this.actorRefID.Count < 1))
            {
                var charaList = this.FactionOwner_Party.Room.RoomChara;
                var remaining = new List<int>();
                if (charaList.Count > 0)
                {
                    foreach (var c in charaList)
                    {
                        if (c.isTemporaryActor && (c.CurrentJob == null || c.CurrentJobRefID == -1) && !c.FactionManager.HasPlayerFaction)
                        {
                            // Debug.Log($"Checking Charalist {c.CallName} is removable");

                        }
                        else
                        {
                            remaining.Add(c.RefID);
                        }
                    }
                }

                if (remaining.Count < 1)
                {
                    ConcludeReturningExpedition();
                }
                else
                {
                    Debug.Log($"Actor remain [{String.Join("|", remaining)}]");
                }
            }
        }
        else if (waitingResolveNotified)
        {
            waitingResolveNotified = false;
        }
    }

    [JsonIgnore] private bool _recallingForReturn = false;

    private bool IsEligibleCampParticipant(Character_Trainable c, bool allowPrisoner)
    {
        var party = FactionOwner_Party;
        if (c == null || party == null || party.Room == null) return false;
        if (c.isTemporaryActor) return false;
        var campaign = scr_System_CampaignManager.current;
        if (campaign == null || c == campaign.Player) return false;
        if (party.GetMemberType(c)?.isHidden == true) return false;
        if (!allowPrisoner && party.isPrisoner(c)) return false;
        if (c.FactionManager != null && c.FactionManager.isPartyLocked && c.FactionManager.CurrentLockedParty != party) return false;
        if (c.InteractionJob != null && c.InteractionJob.isActive) return false;
        if (!c.canAct || c.isSleeping) return false;
        return campaign.Map?.FindRoomByChara(c.RefID) == party.MainExit;
    }

    public bool HasAwakeCampMembersForResolve(ExpeditionMessageEntry m)
    {
        var package = m?.unresolved;
        var party = FactionOwner_Party;
        if (party == null || package == null || package.isResolved || package.isSelfRelease || package.keepTargetsOffJob) return false;
        foreach (var c in party.ManagedChara)
        {
            if (IsEligibleCampParticipant(c, allowPrisoner: false)) return true;
        }
        return false;
    }

    public void RecallAwakeCampMembersForResolve(ExpeditionMessageEntry m)
    {
        var package = m?.unresolved;
        var party = FactionOwner_Party;
        if (party == null || package == null || package.isResolved || package.isSelfRelease || package.keepTargetsOffJob) return;
        foreach (var c in new List<Character_Trainable>(party.ManagedChara))
        {
            if (!IsEligibleCampParticipant(c, allowPrisoner: false)) continue;
            if (c.CurrentJob != this) c.ChangeCurrentJob(this);
            EnsureEntryHasParticipant(m, c);
        }
    }

    private void EnsureEntryHasParticipant(ExpeditionMessageEntry m, Character_Trainable c)
    {
        if (m?.unresolved == null || m.unresolved.isResolved || c == null) return;
        m.NotifyCharaReturn(c.RefID);
        if (m.unresolved.Targets.TryGetValue("party", out var partyList))
        {
            if (!partyList.Contains(c.RefID)) partyList.Add(c.RefID);
        }
        else m.unresolved.Targets.Add("party", new List<int> { c.RefID });

        string key = "";
        switch (FactionOwner_Party.GetTeamComp(c.RefID))
        {
            case Manageable_Party.PartyComposition.frontline:
                key = "teamA_frontline";
                break;
            case Manageable_Party.PartyComposition.backline:
                key = "teamA_backline";
                break;
            default: break;
        }
        if (key != "")
        {
            if (m.unresolved.Targets.TryGetValue(key, out var formation))
            {
                if (!formation.Contains(c.RefID)) formation.Add(c.RefID);
            }
            else m.unresolved.Targets.Add(key, new List<int> { c.RefID });
        }
    }

    private void RecallCampMembersForReturn()
    {
        if (_recallingForReturn || this.status != ExpeditionStatus.returning || hasUnresolvedResult) return;
        var party = FactionOwner_Party;
        if (party == null || !party.isPlayerFaction || party.Room == null) return;
        var campaign = scr_System_CampaignManager.current;
        if (campaign == null) return;

        _recallingForReturn = true;
        try
        {
            var roomSnapshot = new List<Character_Trainable>(party.Room.RoomChara);
            for (int i = 0; i < roomSnapshot.Count; i++)
            {
                var c = roomSnapshot[i];
                if (c == null || c.isTemporaryActor || c == campaign.Player) continue;
                if (party.GetMemberType(c)?.isHidden == true) continue;
                if (c.FactionManager != null && c.FactionManager.isPartyLocked && c.FactionManager.CurrentLockedParty != party) continue;
                if (c.InteractionJob != null && c.InteractionJob.isActive) continue;
                if (c.isSleeping) c.DisruptSleep();
            }

            for (int i = 0; i < roomSnapshot.Count; i++)
            {
                var c = roomSnapshot[i];
                if (!IsEligibleCampParticipant(c, allowPrisoner: false)) continue;
                if (properExitRefs.Contains(c.RefID)) continue;
                if (c.CurrentJob != this) c.ChangeCurrentJob(this);
                for (int idx = packages_current.Count - 1; idx >= 0; idx--)
                {
                    var p = packages_current[idx];
                    if (p.isTemporaryAP || p is ActionPackage_ExpeditionReturn) continue;
                    if (!p.actorRefs.Contains(c.RefID)) continue;
                    p.DisablePackage();
                    campaign.Unregister(p);
                    RemovePackageAt_Current(idx);
                }
            }
        }
        finally
        {
            _recallingForReturn = false;
        }
    }

    internal void ConcludeReturningExpedition()
    {
        if (this.status != ExpeditionStatus.returning) return;
        var party = FactionOwner_Party;
        if (party == null) return;
        var campaign = scr_System_CampaignManager.current;

        for (int idx = packages_current.Count - 1; idx >= 0; idx--)
        {
            var p = packages_current[idx];
            if (p is ActionPackage_ExpeditionReturn) continue;
            p.DisablePackage();
            campaign?.Unregister(p);
            RemovePackageAt_Current(idx);
        }

        foreach (var actorRef in new List<int>(this.actorRefID))
        {
            var c = campaign?.FindInstanceByID(actorRef);
            if (c == null) continue;
            c.FactionManager?.RemoveFromParty(party);
            if (c.CurrentJob == this) c.ChangeCurrentJob(null);
        }

        string concludedExpName = ExpeditionName;
        properExitRefs.Clear();
        waitingResolveNotified = false;
        this.ExpeditionActive = party.IsRecurring;
        this.status = this.ExpeditionActive ? ExpeditionStatus.queued : ExpeditionStatus.inactive;
        this.statusTooltip = "expedition concluded";
        var result = AddResult(LocalizeDictionary.QueryThenParse("ui_management_expeditionJob_end"), new List<string>(), new List<int>());
        List<string> obtained = new List<string>();
        if (party.Inventory != null && party.OwnerFaction?.Inventory != null)
            party.Inventory.Dump(party.OwnerFaction.Inventory, obtained);
        result.Tooltips.Add($"obtained {String.Join(", ", obtained)}");
        if (OwnsLogEntry(result)) SyncLogMemory(result);
        string returnLog = obtained.Count > 0
            ? LocalizeDictionary.QueryThenParse("ui_management_expedition_mainLog_returned")
                .Replace("$party$", party.FactionDisplayName)
                .Replace("$expName$", concludedExpName)
                .Replace("$items$", String.Join("、", obtained))
            : LocalizeDictionary.QueryThenParse("ui_management_expedition_mainLog_returned_empty")
                .Replace("$party$", party.FactionDisplayName)
                .Replace("$expName$", concludedExpName);
        PostPlayerExpeditionLog(returnLog);
        party.ExpeditionEnd();
        ReleaseCompletedExpedition();
        RefreshMemberSchedules();
    }

    /// <summary> Job RefIDs of the furniture this expedition added to the party room (Expedition.campFurniture). </summary>
    [JsonProperty] protected List<int> addedFurnitureJobRefs = new List<int>();
    /// <summary> Item ID -> count this expedition put into the party inventory (Expedition.provisions). </summary>
    [JsonProperty] protected Dictionary<string, int> addedProvisions = new Dictionary<string, int>();
    [JsonProperty] protected bool expeditionAdditionsApplied = false;

    /// <summary>
    /// Non-player (MIA) party, at the expedition's start (Manageable_Party.ForceStartExpedition): adds the definition's
    /// campFurniture to the party room (on top of what is there - nothing is replaced) and its provisions to the party
    /// inventory, recording exactly what was added. Once per expedition; UndoExpeditionAdditions takes it back from the
    /// record (never from the definition, which may have changed since).
    /// </summary>
    public void ApplyExpeditionAdditions()
    {
        var party = this.FactionOwner_Party;
        var def = this.Expedition?.Base;
        if (expeditionAdditionsApplied || party == null || party.isPlayerFaction || def == null) return;
        expeditionAdditionsApplied = true;

        var room = party.Room;
        if (room != null && def.campFurniture != null)
        {
            foreach (var id in def.campFurniture)
            {
                if (string.IsNullOrEmpty(id)) continue;
                var inst = room.AddFurniture(id);
                if (inst == null)
                {
                    Debug.LogError($"Expedition [{def.ExpeditionID}] campFurniture [{id}] not found");
                    continue;
                }
                if (inst.JobGiver == null)
                {   // gives no commands - useless here and not trackable by job
                    room.RemoveFurniture(inst);
                    Debug.LogError($"Expedition [{def.ExpeditionID}] campFurniture [{id}] gives no commands, skipped");
                    continue;
                }
                addedFurnitureJobRefs.Add(inst.JobGiver.RefID);
            }
        }

        if (def.provisions != null)
        {
            foreach (var entry in def.provisions)
            {
                if (entry == null || string.IsNullOrEmpty(entry.itemID)) continue;
                var item = WorldManager.Instantiate(entry);
                if (item == null)
                {
                    Debug.LogError($"Expedition [{def.ExpeditionID}] provision [{entry.itemID}] not found");
                    continue;
                }
                int count = item.Count;
                if (!party.Inventory.AddItem(item)) continue;
                addedProvisions.TryGetValue(item.BaseID, out var had);
                addedProvisions[item.BaseID] = had + count;
            }
        }
    }

    /// <summary>
    /// Takes back what ApplyExpeditionAdditions recorded: the added furniture (Room.RemoveFurniture also evicts its
    /// actors and drops the party's job posts) and up to the added provision counts (what was looted or eaten is simply
    /// gone). A deleted party (CleanupDetection - room and inventory already gone) only drops the record.
    /// </summary>
    public void UndoExpeditionAdditions()
    {
        if (!expeditionAdditionsApplied && addedFurnitureJobRefs.Count == 0 && addedProvisions.Count == 0) return;
        var party = this.FactionOwner_Party;
        if (party != null && !party.isDeleted)
        {
            var room = party.Room;
            if (room != null)
            {
                foreach (var jobRef in addedFurnitureJobRefs)
                {
                    var inst = room.Furnitures.Find(x => x.JobGiver != null && x.JobGiver.RefID == jobRef);
                    if (inst != null) room.RemoveFurniture(inst);
                }
            }
            foreach (var kvp in addedProvisions) party.Inventory.RemoveOwnStock(kvp.Key, kvp.Value);
        }
        addedFurnitureJobRefs.Clear();
        addedProvisions.Clear();
        expeditionAdditionsApplied = false;
    }

    /// <summary>
    /// active <-> resting by the party's schedule: meal hours, and (overnight trips) its sleep window and inactive hours.
    /// Hours come from the party (Manageable_Party.isMealHourAt / IsScheduleActiveHour / SleepHours - the scheduled MIA
    /// expedition's own hours, else the owner faction). Resting releases members from this job (UpdateActorPackage).
    /// </summary>
    void UpdateRestStatus(int currentHour)
    {
        var party = this.FactionOwner_Party;
        var previous = this.status;
        if (party.isMealHourAt(currentHour)
                || ((party.AllowPassNight || party.BaseDuration > 23)
                        && (party.SleepHours.Contains(currentHour) || !party.IsScheduleActiveHour(currentHour)))) this.status = ExpeditionStatus.resting;
        else this.status = ExpeditionStatus.active;

        // rest begins: members put away the party-gear layers not kept for rest (OutfitSet.restKeepLayers); Redress
        // leaves them off while resting and puts them back once the party is active again
        if (previous != ExpeditionStatus.resting && this.status == ExpeditionStatus.resting)
        {
            foreach (var c in this.FactionOwner.ManagedChara) c?.Wardrobe?.OnPartyRestStart();
        }
    }

    internal void ReleaseCompletedExpedition()
    {
        var finished = Expedition;
        var definition = finished?.Base;
        if (definition == null || definition.isUnique || !definition.removeOnComplete
            || (!finished.IsComplete && RemainingMinutes != 0)) return;
        finished.CompleteProgress();
        ExpeditionActive = false;
        status = ExpeditionStatus.inactive;
        // Preserve the instance until every banked entry has resolved, but never recur a consumed expedition.
        if (hasUnresolvedResult) return;
        FactionOwner_Party.SetExpedition(null);
        scr_System_CampaignManager.current.TryCleanupExpedition(finished);
    }

    /// <summary> set once the self release entry was banked (reset when a new expedition is set). No new exploration
    /// events are started after that. </summary>
    [JsonProperty] protected bool selfReleaseFired = false;

    /// <summary>
    /// Non-player (MIA) parties only - their UpdateStatus stops before the countdown/returning logic. Opt-in through
    /// Expedition.selfReleaseEventID: counts DurationHour down on game time (called every minute by Manage; tickPackage
    /// false for the out-of-cycle calls) and, once progress or countdown reaches 0, banks the release event like an
    /// exploration result (isSelfRelease: clickable only after every other banked entry is resolved). The event itself
    /// moves and releases the captives. immediateRunExpeditionEvent runs it at once if nothing else is pending.
    /// </summary>
    protected void TickSelfRelease(bool tickPackage)
    {
        if (BeginEventPending || FactionOwner_Party.HasRetiringHiddenCast) return;
        if (selfReleaseFired || this.Expedition == null || this.Expedition.Base == null || !this.Expedition.Base.CanSelfRelease) return;

        if (RemainingMinutes > 0 && tickPackage) RemainingMinutes = Math.Max(0, RemainingMinutes - 1);
        if (RemainingMinutes != 0 && this.Expedition.ExploreRate != 0) return;
        if (!tickPackage) return;   // fire from the regular minute tick only

        var victims = new List<Character_Trainable>();
        foreach (var c in FactionOwner_Party.ManagedChara)
        {
            if (c == null || c.isTemporaryActor || FactionOwner_Party.GetMemberType(c).isHidden) continue;
            victims.Add(c);
        }
        if (victims.Count < 1)
        {
            selfReleaseFired = true;
            return;
        }

        var expBase = this.Expedition.Base;
        var victimRefs = new List<int>();
        foreach (var c in victims) victimRefs.Add(c.RefID);

        var package = new SerializableEventPackage();
        package.eventID = expBase.selfReleaseEventID;
        package.eventLabel = expBase.selfReleaseEventLabel;
        package.isSelfRelease = true;
        package.Targets.Add("victims", new List<int>(victimRefs));
        ExpeditionUtility.InjectFeatureKeywords(package.AppendStrings, Expedition);

        var entry = AddResult(LocalizeDictionary.QueryThenParse("ui_management_expedition_selfReleaseText"), new List<string>(), new List<int>(victimRefs), merge: false);
        entry.unresolved = package;
        selfReleaseFired = true;

        if (ExpeditionUtility.ImmediateRunEnabled && !ExpeditionUtility.HasOtherUnresolved(this, entry)) ExpeditionUtility.RunBankedEventNow(this, entry);
    }

    /// <summary>
    /// Per member: minutes left before her next off-time roll (the last off-time event's DurationMinutes). Only members
    /// currently off time have an entry.
    /// </summary>
    [JsonProperty] protected Dictionary<int, int> offTimeCooldown = new Dictionary<int, int>();

    /// <summary>
    /// Off-time events (Expedition.offTimeEventRate > 0), every party, minute tick only: each of this party's own members
    /// who is off time - asleep, or off this job while the party rests / she needs rest (non-player parties: whenever she
    /// is off this job) - rolls offTimeEventRate per minute for an event from the current day/night list
    /// (ExpeditionUtility.RandOffTimeEvent). The result is applied at once like an exploration result but costs no
    /// progress; a banked scene keeps her as target while she stays off the job. Her state is untouched - an event that
    /// needs her awake wakes her itself (DisruptSleep).
    /// </summary>
    protected void TickOffTimeEvents(bool tickPackage)
    {
        if (!tickPackage) return;
        var exp = this.Expedition;
        if (exp == null || exp.Base == null || exp.Base.offTimeEventRate <= 0f || !isActive
            || selfReleaseFired || RemainingMinutes == 0 || exp.ExploreRate == 0)
        {
            offTimeCooldown.Clear();
            return;
        }
        bool playerParty = FactionOwner_Party.isPlayerFaction;
        if (playerParty ? (status != ExpeditionStatus.active && status != ExpeditionStatus.resting) : status == ExpeditionStatus.returning)
        {
            offTimeCooldown.Clear();
            return;
        }

        var offTime = new List<Character_Trainable>();
        foreach (var c in FactionOwner_Party.ManagedChara)
        {
            if (c == null || c.isTemporaryActor || c == scr_System_CampaignManager.current.Player) continue;
            var memberType = FactionOwner_Party.GetMemberType(c);
            if (memberType == null || memberType.isHidden) continue;
            if (c.InteractionJob != null && c.InteractionJob.isActive) continue;   // already in an interaction (e.g. a scene's command)

            bool offJob = c.CurrentJob != this;
            bool isOffTime = c.isSleeping
                || (offJob && (!playerParty || status == ExpeditionStatus.resting || ShouldRest(c)));
            if (isOffTime) offTime.Add(c);
        }

        // members back on the job (or gone) lose their wait
        var stale = new List<int>();
        foreach (var refID in offTimeCooldown.Keys) if (!offTime.Exists(x => x.RefID == refID)) stale.Add(refID);
        foreach (var refID in stale) offTimeCooldown.Remove(refID);

        foreach (var c in offTime)
        {
            if (offTimeCooldown.TryGetValue(c.RefID, out var wait) && wait > 0)
            {
                offTimeCooldown[c.RefID] = wait - 1;
                continue;
            }
            if (!Utility.RandomChance(exp.Base.offTimeEventRate)) continue;

            var ev = ExpeditionUtility.RandOffTimeEvent(c, exp, FactionOwner_Party);
            if (ev == null) continue;
            if (ExpeditionUtility.ApplyResult(this, ev, new List<Character_Trainable>() { c }, this.DisplayName, true) != null)
                offTimeCooldown[c.RefID] = Math.Max(0, ev.DurationMinutes);
        }
    }

    protected void NotifyEventFailure()
    {
        foreach(var eventry in this.ExpeditionResults)
        {
            foreach(var entry in eventry.Value)
            {
                if (entry.unresolved == null) continue;
                if (entry.unresolved.isResolved) continue;
                if (entry.unresolved.rescueJobID != -1)
                {
                    entry.resolveMessage = "rescue event failure";
                    entry.unresolved.isResolved = true;
                    var job = scr_System_CampaignManager.current.FindJobInstanceByID(entry.unresolved.rescueJobID) as Job_Expedition;
                    var kexp = job == null ? null : job.Expedition;
                    if (kexp != null)
                    {
                        kexp.ModProgressRate(0.2);
                        entry.resolveMessage += " (reset)";
                    }
                }

            }
        }
    }



    /// <summary>
    /// Return Parent FactionOwner (Party) Main Exit (camp room)
    /// </summary>
    [JsonIgnore]
    public override Room_Instance ParentRoom
    {
        get
        {
            return FactionOwner_Party.MainExit;
        }
    }

    [JsonProperty] string activePartyID = "";
    [JsonProperty] string activePartyOwnerID = "";

    [JsonProperty] bool _expeditionActive = false;
    [JsonIgnore] public bool ExpeditionActive
    {
        get
        {
            return _expeditionActive;
        }
        set
        {
            
            if (value == true)
            {
                if (this.Expedition != null)
                {
                    _expeditionActive = true;
                    FactionOwner_Party.OnDayUpdate_0(); // wipe recurring
                    this.startHour = FactionOwner_Party.FinalStartHour;
                }
            }
            else
            {
                _expeditionActive = value;
            }
        }
    }


    public int startHour = -1;

    public Job_Expedition() : base() { }

    public Job_Expedition(Manageable_Party p) : base() 
    {
        this.FactionOwner = p;
    }

    public List<ActionPackage_Expedition> storedResults = new List<ActionPackage_Expedition>();

    public void StoreResult(ActionPackage_Expedition res)
    {
        storedResults.Add(res);
    }

    public int RemainingMinutes = -1;


    [JsonProperty] protected int expeditionRefID = -1;

    ExpeditionInstance _exp = null;
    [JsonProperty] protected bool hadMemberMIA = false;
    [JsonProperty] protected bool waitingResolveNotified = false;
    [JsonProperty] protected int gatheringMinutesLeft = -1;

    public void MarkMemberMIA() => hadMemberMIA = true;

    internal void RefreshMemberSchedules()
    {
        var party = FactionOwner_Party;
        if (party == null || !party.isPlayerFaction) return;
        var msg = new List<string>();
        foreach (var c in party.ManagedChara)
        {
            if (c == null || c.isTemporaryActor) continue;
            c.FactionManager?.UpdateSchedule(ref msg);
            if (status == ExpeditionStatus.queued || status == ExpeditionStatus.gathering)
                RecreationUtility.WakeForExpeditions(c);
        }
    }

    internal void PostPlayerExpeditionLog(string message)
    {
        if (string.IsNullOrEmpty(message) || FactionOwner_Party == null || !FactionOwner_Party.isPlayerFaction) return;
        var campaign = scr_System_CampaignManager.current;
        if (campaign == null || campaign.Player == null) return;
        var desc = new DescriptionCollector(message, VisibilityLevel.Global);
        campaign.AddLog(desc, campaign.Player, false);
    }

    public string GetMusterBlockerReason(Character_Trainable c, bool checkCampRoom)
    {
        if (c == null) return "";
        var party = FactionOwner_Party;
        if (c.FactionManager != null && c.FactionManager.isPartyLocked && c.FactionManager.CurrentLockedParty != party)
            return LocalizeDictionary.QueryThenParse("ui_management_expedition_reason_mia");
        if (c.FactionManager?.CurrentActiveParty != null && c.FactionManager.CurrentActiveParty != party)
            return LocalizeDictionary.QueryThenParse("ui_management_expedition_reason_occupied");
        return GetPersonalMusterBlockerReason(c, checkCampRoom);
    }

    private string GetPersonalMusterBlockerReason(Character_Trainable c, bool checkCampRoom)
    {
        if (c == null) return "";
        var party = FactionOwner_Party;
        if (!Manageable_Party.CanFightWhenAwake(c) && party != null && party.GetTeamComp(c.RefID) != Manageable_Party.PartyComposition.none)
            return LocalizeDictionary.QueryThenParse("ui_management_expedition_reason_cannotFight");
        if (c.requireBedRest)
            return LocalizeDictionary.QueryThenParse("ui_management_expedition_reason_bedRest");
        if (c.isSleeping || c.shouldSleep)
            return LocalizeDictionary.QueryThenParse("ui_management_expedition_reason_sleeping");
        if (!c.canAct || !c.canMove)
            return LocalizeDictionary.QueryThenParse("ui_management_expedition_reason_cannotAct");
        if (c.Stats?.HP != null && c.Stats.HP.Value < 1)
            return LocalizeDictionary.QueryThenParse("ui_management_expedition_reason_lowHP");
        if (party != null && party.PrioritizeResting && c.Stats?.HP != null && c.Stats.HP.ValuePercentile < 1.0)
            return LocalizeDictionary.QueryThenParse("ui_management_expedition_reason_hpNotFull");
        if (c.Stats != null && c.Stats.hasStatusTag(StatsUtility.Stat_Tag_NeedRest))
            return LocalizeDictionary.QueryThenParse("ui_management_expedition_reason_needRest");
        if (c.Stats != null && c.Stats.hasStatusEXTag(StatsUtility.Stat_Tag_ConsReduced))
            return LocalizeDictionary.QueryThenParse("ui_management_expedition_reason_consReduced");
        if (c.Stats?.Stamina != null && c.Stats.Stamina.ValuePercentile < 0.5)
            return LocalizeDictionary.QueryThenParse("ui_management_expedition_reason_lowStamina");
        if (c.Stats?.Energy != null && c.Stats.Energy.ValuePercentile < 0.5)
            return LocalizeDictionary.QueryThenParse("ui_management_expedition_reason_lowEnergy");

        if (checkCampRoom && party != null && scr_System_CampaignManager.current?.Map?.FindRoomByChara(c.RefID) != party.MainExit)
        {
            if (c.CurrentJob == this)
                return LocalizeDictionary.QueryThenParse("ui_management_expedition_reason_enRoute");
            if (c.CurrentJob != null)
            {
                string jobDesc = c.CurrentJob.GetJobDescription(c.RefID);
                if (!string.IsNullOrWhiteSpace(jobDesc))
                    return LocalizeDictionary.QueryThenParse("ui_management_expedition_reason_busyJob").Replace("$job$", jobDesc);
                return LocalizeDictionary.QueryThenParse("ui_management_expedition_reason_busy");
            }
            return LocalizeDictionary.QueryThenParse("ui_management_expedition_reason_notAtCamp");
        }
        return "";
    }

    private List<string> GetOtherNonActivePartyNames(Character_Trainable c)
    {
        var names = new List<string>();
        var tracked = c?.FactionManager?.TrackedPartyRef;
        var campaign = scr_System_CampaignManager.current;
        if (tracked == null || tracked.Count == 0 || campaign == null) return names;

        var party = FactionOwner_Party;
        var activeParty = c.FactionManager.CurrentActiveParty;
        for (int i = 0; i < tracked.Count; i++)
        {
            var job = campaign.FindJobInstanceByID(tracked[i]) as Job_Expedition;
            var other = job?.FactionOwner_Party;
            if (other == null || other == party || other == activeParty) continue;
            if (other.isDeleted || !other.isPlayerFaction || other.isActive) continue;
            if (!other.ManagedRefs.Contains(c.RefID)) continue;
            string displayName = other.FactionDisplayName;
            if (!string.IsNullOrWhiteSpace(displayName) && !names.Contains(displayName))
                names.Add(displayName);
        }
        return names;
    }

    public string GetMemberSelectLabel(Character_Trainable c)
    {
        if (c == null) return "";
        var party = FactionOwner_Party;
        var tags = new List<string>();

        if (c.FactionManager != null && c.FactionManager.isPartyLocked && c.FactionManager.CurrentLockedParty != party)
        {
            tags.Add(LocalizeDictionary.QueryThenParse("ui_management_expedition_reason_mia"));
        }
        else
        {
            var activeParty = c.FactionManager?.CurrentActiveParty;
            if (activeParty != null && activeParty != party)
            {
                string activeName = activeParty.FactionDisplayName;
                if (!string.IsNullOrWhiteSpace(activeName))
                    tags.Add(LocalizeDictionary.QueryThenParse("ui_management_expedition_reason_activeParty").Replace("$party$", activeName));
                else
                    tags.Add(LocalizeDictionary.QueryThenParse("ui_management_expedition_reason_occupied"));
            }

            var otherNonActive = GetOtherNonActivePartyNames(c);
            if (otherNonActive.Count > 0)
            {
                string sep = LocalizeDictionary.QueryThenParse("ui_management_expedition_partyList_sep");
                tags.Add(LocalizeDictionary.QueryThenParse("ui_management_expedition_reason_assignedParty").Replace("$parties$", String.Join(sep, otherNonActive)));
            }

            string personalBlocker = GetPersonalMusterBlockerReason(c, false);
            if (!string.IsNullOrEmpty(personalBlocker))
                tags.Add(personalBlocker);
        }

        if (tags.Count == 0) return c.FirstName;
        return LocalizeDictionary.QueryThenParse("ui_management_expedition_member_blocked")
            .Replace("$name$", c.FirstName)
            .Replace("$reason$", String.Join(" · ", tags));
    }

    public string GetMemberReadinessTooltip(Character_Trainable c)
    {
        if (c == null) return "";
        var lines = new List<string>();
        string blocker = GetMusterBlockerReason(c, false);
        if (string.IsNullOrEmpty(blocker))
            lines.Add(LocalizeDictionary.QueryThenParse("ui_management_expedition_readiness_ready"));
        else
            lines.Add(LocalizeDictionary.QueryThenParse("ui_management_expedition_readiness_blocked").Replace("$reason$", blocker));

        if (c.FactionManager == null || !c.FactionManager.isPartyLocked)
        {
            var otherNonActive = GetOtherNonActivePartyNames(c);
            if (otherNonActive.Count > 0)
            {
                string sep = LocalizeDictionary.QueryThenParse("ui_management_expedition_partyList_sep");
                lines.Add(LocalizeDictionary.QueryThenParse("ui_management_expedition_readiness_otherParties").Replace("$parties$", String.Join(sep, otherNonActive)));
            }
        }

        if (c.Stats != null)
        {
            int hp = c.Stats.HP != null ? (int)Math.Round(c.Stats.HP.Value) : 0;
            int maxHp = c.Stats.HP != null ? (int)Math.Round(c.Stats.HP.MaxValue) : 0;
            int stPct = c.Stats.Stamina != null ? (int)Math.Round(c.Stats.Stamina.ValuePercentile * 100.0) : 0;
            int enPct = c.Stats.Energy != null ? (int)Math.Round(c.Stats.Energy.ValuePercentile * 100.0) : 0;
            lines.Add(LocalizeDictionary.QueryThenParse("ui_management_expedition_readiness_stats")
                .Replace("$hp$", hp.ToString())
                .Replace("$maxHp$", maxHp.ToString())
                .Replace("$st$", stPct.ToString())
                .Replace("$en$", enPct.ToString()));
        }

        if (c.CurrentJob != null)
        {
            string jobDesc = c.CurrentJob.GetJobDescription(c.RefID);
            if (!string.IsNullOrWhiteSpace(jobDesc))
                lines.Add(LocalizeDictionary.QueryThenParse("ui_management_expedition_readiness_current").Replace("$job$", jobDesc));
        }
        return String.Join("\n", lines);
    }

    public override void RemoveActor(int charaRef)
    {

        if (this.hasUnresolvedResult)
        {
            foreach (var i in this.ExpeditionResults)
            {
                foreach (var result in i.Value)
                {
                    if (result.unresolved == null) continue;
                    result.NotifyCharaExit(charaRef);
                }
            }
        }

        for (int index = packages_previous.Count - 1; index >= 0; index--)
        {
            var p = packages_previous[index];
            if (p.actorRefs.Contains(charaRef))
            {
                p.DisablePackage();
                if (! scr_System_CampaignManager.current.Unregister(p))
                {
                   // Debug.LogError($"EXPEDITION REMOVEACTOR Unregister ERROR package {p.DisplayName}");
                }
                else
                {
                    //Debug.Log($"EXPEDITION REMOVEACTOR disabling package {p.DisplayName}");
                }
                RemovePackageAt_Previous(index);
            }
        }
        for (int index = packages_current.Count - 1; index >= 0; index--)
        {
            var p = packages_current[index];
            if (p.actorRefs.Contains(charaRef))
            {
                p.DisablePackage();
                if (!scr_System_CampaignManager.current.Unregister(p))
                {
                    //Debug.LogError($"EXPEDITION REMOVEACTOR Unregister ERROR package {p.DisplayName}");
                }
                else
                {
                    //Debug.Log($"EXPEDITION REMOVEACTOR disabling package {p.DisplayName}");
                }
                RemovePackageAt_Current(index);
            }
        }
        base.RemoveActor(charaRef);
    }
    /// <summary>
    /// Please call this from Party
    /// </summary>
    public void SetExpedition(ExpeditionInstance exp)
    {
        var previous = Expedition;
        if (previous != exp && previous != null) FactionOwner_Party?.MarkPreviousHiddenCastForRetirement();
        beginEventPending = false;
        hadMemberMIA = false;
        waitingResolveNotified = false;
        gatheringMinutesLeft = -1;
        // the previous expedition's room / inventory extras go before anything else (MIA -> MIA reuse, release, cleanup)
        UndoExpeditionAdditions();
        SnapshotPendingEventFeatures();
        _exp = null;
        // A new assignment has not departed; the previous trip's zero timer must not complete it.
        RemainingMinutes = -1;
        selfReleaseFired = false;
        offTimeCooldown.Clear();
        if (exp == null) this.expeditionRefID = -1;
        else this.expeditionRefID = exp.RefID;
        if (previous != exp) scr_System_CampaignManager.current.TryCleanupExpedition(previous);

        //Debug.LogError($"SetExpedition! {this.expeditionRefID}");
    }

    [JsonProperty] bool beginEventPending = false;
    [JsonIgnore] public bool BeginEventPending { get { return beginEventPending; } }
    internal void DeferBeginEvent() { beginEventPending = true; }

    [JsonIgnore]
    public ExpeditionInstance Expedition
    {
        get
        {
            if (_exp == null && expeditionRefID != -1)
            {
                _exp = scr_System_CampaignManager.current.FindExpeditionByID(expeditionRefID);
            }
            return _exp;
        }
    }

    [JsonIgnore]
    public string ExpeditionName
    {
        get
        {
            if (this.Expedition == null || this.Expedition.Base == null) return "no exp";
            else return this.Expedition.Base.DisplayName;
        }
    }

    [JsonIgnore]
    public bool hasUnresolvedResult
    {
        get
        {
            foreach(var i in this.ExpeditionResults.Values)
            {
                foreach (var j in i) if (j.unresolved != null || j.pendingSilent != null) return true;
            }
            return false;
        }
    }
    [JsonIgnore] public bool canReturn { get { return isActive && this.status == ExpeditionStatus.returning && !hasUnresolvedResult; } }
    [JsonIgnore] public bool isResting { get { return isActive && this.status == ExpeditionStatus.resting; } }
    [JsonIgnore] public bool isActive { get {
            return this.Expedition != null && this.status > ExpeditionStatus.queued; } }

    [JsonIgnore]
    public Manageable_Party FactionOwner_Party { get { return FactionOwner as  Manageable_Party; } }

    [JsonIgnore]
    public string DescriptionString
    { get
        {
            var names = new List<string>();
            switch(this.status)
            {
                case ExpeditionStatus.active:
                    if (Expedition != null && Expedition.DescriptionText.Count > 0) return LocalizeDictionary.QueryThenParse(Utility.GetRandomElement(Expedition.DescriptionText)).Replace("$names$", String.Join(", ", ActorNames));
                    else return LocalizeDictionary.QueryThenParse("ui_management_expeditionJob_team_active").Replace("$names$", String.Join(", ", ActorNames));
                case ExpeditionStatus.resting:
                    return LocalizeDictionary.QueryThenParse("ui_management_expeditionJob_team_resting").Replace("$names$", String.Join(", ", ActorNames));
                case ExpeditionStatus.gathering:
                    return LocalizeDictionary.QueryThenParse("ui_management_expeditionJob_start");
                case ExpeditionStatus.returning:
                    return LocalizeDictionary.QueryThenParse("ui_management_expeditionJob_team_returning").Replace("$names$", String.Join(", ", ActorNames));
                default:
                    return "?";
            }
        } }

    public bool canExit(int charaRef)
    {
        return properExitRefs.Contains(charaRef);
    }
    public List<int> properExitRefs = new List<int>();


    public Dictionary<int, DateTime> startTime = new Dictionary<int, DateTime>();

    public override bool UpdateActorPackage(Character_Trainable c, out string ss)
    {
        /*
             if character hour has com setting, try get com setting job
            else get random
         */
       // RefreshValidCOMs(true);
        ss = "(Job Expedition): ";
        // actor have job but don't have a action package registeredDisplayName.
        //Character_Trainable c = scr_System_CampaignManager.current.FindInstanceByID(actorRefID[i]);

        // Check has ongoing package
        var temp = packages_current.FindAll(x => x.actorRefs.Contains(c.RefID));
        if (temp.Count > 0)
        {
            ss += c.FirstName + " already have package |";
            foreach (var i in temp) ss += i.DisplayName + "|";
            return true;
        }

        // check has ongoing package 2
        List<ActionPackage> tempList = packages_previous.FindAll(x => x.actorRefs.Contains(c.RefID) && x.Duration > 0);
        if (tempList.Count > 0)
        {
            List<int> durations = new List<int>();
            foreach (var i in tempList) durations.Add(i.Duration);

            ss += c.FirstName + $" already have ongoing previous package {tempList.Count} [{String.Join("|",durations)}] ";
            return true;
        }
        /* Expedition ignores jobcomplete
        else if (actorJobComplete.Contains(c.RefID) || c.RefID == 0)
        {
            ss += c.FirstName + " have completed job, releasing";
            return false;
        }*/

        // pathing
        var charaRoom = scr_System_CampaignManager.current.GetCharaRoomInstance(c.RefID);
        var desiredCOMID = this.actorRefIDStorage[c.RefID].comID;
        var desiredCOM = this.allusableCOMs.Find(x => x.ID == desiredCOMID);

        var parentFaction = FactionOwner_Party;
        var parentPlusFaction = FactionOwner.FactionOwnerRoot;

        if (!isActive)
        {
            ss += "expedition not active, waiting ||";
            return false;
        }
        else if (this.status == ExpeditionStatus.returning)
        {   // if existing exploration package, break existing '

            if (hasUnresolvedResult)
            {
                ss += "expedition hasUnresolvedResult, waiting ||";
                return true;
            }
            else // canreturn
            {
                int exitRef = -1;
                if (parentPlusFaction.MainExit != null && parentPlusFaction.isManagedChara(c.RefID)) exitRef = parentPlusFaction.MainExit.RefID;

                if (exitRef == -1)
                {
                    if (!this.Expedition.Base.CanBeRescued) Debug.LogError("ERROR!!!!");

                    ss += "actor require rescue ||";

                    // require rescue
                    return true;
                }
                else if (charaRoom == parentFaction.MainExit)
                {   // join or create the shared group-return teleport AP
                    ActionPackage_ExpeditionReturn existingReturn = null;
                    for (int i = 0; i < packages_current.Count; i++)
                    {
                        if (packages_current[i] is ActionPackage_ExpeditionReturn ret && ret.Duration > 0)
                        {
                            existingReturn = ret;
                            break;
                        }
                    }
                    if (existingReturn == null)
                    {
                        for (int i = 0; i < packages_previous.Count; i++)
                        {
                            if (packages_previous[i] is ActionPackage_ExpeditionReturn ret && ret.Duration > 0)
                            {
                                existingReturn = ret;
                                break;
                            }
                        }
                    }
                    if (existingReturn != null)
                    {
                        existingReturn.JoinReturn(c);
                        ss += "actor joined group return teleport ||";
                        return true;
                    }

                    AddResult(LocalizeDictionary.QueryThenParse("exp_event_returning"), new List<string>(), new List<int> { c.RefID });
                    ActionPackage_ExpeditionReturn package = new ActionPackage_ExpeditionReturn(this, c.RefID, exitRef);
                    if (!package.Validate())
                    {
                        ss += "actor group return package creation failed ||";
                        return false;
                    }
                    ss += "actor group return teleport created ||";
                    AddPackage(new List<ActionPackage>() { package });
                    return true;
                }
                else if (charaRoom.RefID == exitRef)
                {   // release chara
                    //Debug.LogError($"Error fail to return {c.CallName} from party {FactionOwner_Party.FullFactionDisplayName}");
                    ss += "actor at exit location, waiting for release ||";
                    properExitRefs.Add(c.RefID);
                    return true;
                }
            }
        }
        else if (parentFaction.MainExit != null && charaRoom != parentFaction.MainExit)
        {
            //Debug.Log("JobFurniture : trying to add pathing package to ["+c.FirstName+"]");
            // 1 - if actor not in job room, set go to room.
            // make movement package
            if (parentPlusFaction == null || parentPlusFaction.MainExit == null)
            {   // owner faction does not exist, teleporting
                //AddResult(LocalizeDictionary.QueryThenParse("exp_event_gathering"), new List<string>(), new List<int> { c.RefID });
                ActionPackage_TeleportTo package = new ActionPackage_TeleportTo(this, c.RefID, parentFaction.MainExit.RefID);
                if (!package.Validate())
                {
                    ss += "actor teleport package creation failed ||";
                    return false;
                }
                ss += "actor teleport departure pathing created ||";
                AddPackage(new List<ActionPackage>() { package });
                return true;
            }
            else
            {
                //AddResult(LocalizeDictionary.QueryThenParse("exp_event_gathering"), new List<string>(), new List<int> { c.RefID });
                ActionPackage_PathTo package = new ActionPackage_PathTo(this, c.RefID, parentFaction.MainExit.RefID);
                if (!package.Validate())
                {
                    ss += "actor pathing package creation failed ||";
                    return false;
                }
                ss += "actor departure pathing created ||";
                AddPackage(new List<ActionPackage>() { package });
                return true;
            }
        }
        else if (this.status == ExpeditionStatus.gathering)
        {
            ss += "waiting for team to gather ||";
            return true;
        }
        else if (NeedsPartyGearChange(c))
        {
            // under way and the party gear isn't on (yet / any more): let go, so the outfit change node sends the
            // character to the camp's changing spot; TryFindPartyExplorationJob puts them back into this job afterwards
            ss += "changing into party gear, liberating ||";
            return false;
        }
        else if (desiredCOM != null && c.NeedUndress(desiredCOM.requirements, true))
        {
            ActionPackage_Undress package = new ActionPackage_Undress(this, c.RefID, desiredCOM.requirements, true);
            if (!package.Validate())
            {
                ss += "actor undress package creation failed ||";
                return false;
            }
            ss += "actor undress created ||";
            AddPackage(new List<ActionPackage>() { package });
            return true;
        }
        else if (this.isResting)
        {
            ss += "expedition on break! ||";
            return false;
        }
        else if (ShouldRest(c))
        {
            ss += "should rest from exploration, liberating ||";
            return false;
        }
        else if (packageCooldown > 0)
        {
            ss += $"expedition active, exploring, cooldown {packageCooldown} no event ||";
            return true;
        }
        else if (FactionOwner_Party.isPlayerFaction && FactionOwner_Party.isPrisoner(c))
        {   // forbid player party captured prisoner from exploring
            ss += "is being imprisoned, cannot explore ||";
            return true;
        }
        else if (RemainingMinutes != 0 && Expedition.ExploreRate != 0 && !selfReleaseFired)
        {
            

            //Debug.Log("JobFurniture : [" + c.FirstName + "] at work location, adding job command with [" + validCOMs.Count + "] valid jobCOMs [" + String.Join(",", s) + "]");
            // 2 - if actor is in room, set COM package
            // make COM package
            var list1 = MakePackages(c,false,true);
            var list2 = MakePackagesJoinable(c);

            var pl1 = list1.Count > 0 ? Utility.GetRandomElement(list1) : null;
            var pl2 = list2.Count > 0 ? Utility.GetRandomElement(list2) : null;

            if (pl2 != null && pl2.JoinAP(c))
            {
                // do nothing
                ss += $"joining existing [{pl2.DescriptionText(c.RefID)}] among [{list2.Count}]";
                return true;
            }
            else if (pl1 != null)
            {
                AddPackage(new List<ActionPackage>() { pl1 });
                ss += $"creating package [{pl1.DescriptionText(c.RefID)}] among [{list1.Count}]";
                return true;
            }
            else
            {
                ss += "expedition actor has not valid command or has completed all commands";
                return false;
            }
        }

        ss += $"expedition no package, remaining minutes {RemainingMinutes}, explore rate {Expedition.ExploreRate}";
        return true;
        
    }

    public void StartCooldown()
    {
        if (this.Expedition == null || this.FactionOwner_Party == null) return;
        this.packageCooldown = ExpeditionUtility.Cooldown(Expedition, this.FactionOwner_Party);
        //Debug.Log($"Expedition cooldown set to: {packageCooldown}");
    }
    public bool HasCooldown()
    {
        return packageCooldown > 0;
    }
    /// <summary>
    /// An NPC member of this (unlocked) party has party gear set (Manageable_Party.GetOutfit) and the wardrobe wants a
    /// change. Party gear is changed into after departure, at the camp. Kidnapped (locked) characters get their outfit
    /// on the spot instead (EventUtility.Kidnap), the player is never auto-changed.
    /// </summary>
    bool NeedsPartyGearChange(Character_Trainable c)
    {
        if (c == null || c == scr_System_CampaignManager.current.Player || c.FactionManager.isPartyLocked) return false;
        if (this.status != ExpeditionStatus.active) return false;
        if (FactionOwner_Party == null || FactionOwner_Party.GetOutfit(c) == null) return false;
        return c.Wardrobe != null && c.Wardrobe.NeedsOutfitChange;
    }

    public bool ShouldRest(Character_Trainable c)
    {
        if (this.status == ExpeditionStatus.returning) return false;
        if (FactionOwner_Party.PrioritizeResting && c.Stats?.HP != null && c.Stats.HP.ValuePercentile < 1.0) return true;
        return (c.Stats?.HP != null && c.Stats.HP.Value < 1) || c.shouldRest;
    }


    [JsonProperty] protected int packageCooldown = 0;

    /// <summary>
    /// Make a single random package
    /// </summary>
    /// <param name="c"></param>
    /// <param name="allowInvalid"></param>
    /// <returns></returns>
    public override List<ActionPackage> MakePackages(Character_Trainable c, bool allowParent, bool allowChild, bool allowInvalid = false, COM filter = null, List<string> debug = null)
    {
        //Debug.Log("JobFurniture : [" + c.FirstName + "] at work location, adding job command with [" + validCOMs.Count + "] valid jobCOMs [" + String.Join(",", s) + "]");
        // 2 - if actor is in room, set COM package
        // make COM package
        List<ActionPackage> results = new List<ActionPackage>();

        int loop = 0;
        while (loop < 10)
        {
            loop++;
            // debug: the first roll lists every pool event's weight and why it can't be rolled
            var newAP = ExpeditionUtility.RandEvent(c, Expedition, this.FactionOwner_Party, loop == 1 ? debug : null);
            if (newAP == null) continue;
            if (!newAP.Actors.Contains(c)) continue;
            newAP.ReEstablishParent(this);// = this;
            if (newAP.Validate() || allowInvalid)
            {
                results.Add(newAP);
                break;
            }
        }

        return results;
    }
    protected List<ActionPackage> MakePackagesJoinable(Character_Trainable c, bool allowInvalid = false, List<string> debug = null)
    {
        List<ActionPackage> pkgs = new List<ActionPackage>();

        foreach (var pkg in this.ActivePackages)
        {
            if (!(pkg is ActionPackage_Expedition)) continue;
            if (pkg.Duration <= 1) continue;
            if (pkg.isPaused) continue;
            if (pkg.isTemporaryAP) continue;
            if (pkg.doer.Contains(c)) continue;
            //if (pkg.Duration * 2 < pkg.targetCOM.TimeScale) continue;

            ActionPackage_Expedition newpkg = pkg.Copy() as ActionPackage_Expedition;
            if (!newpkg.canJoinAP(c)) continue;
            else pkgs.Add(pkg);
        }
        return pkgs;
    }

    public override string GetJobDescription(int charaRef)
    {
        return LocalizeDictionary.QueryThenParse("chara_currentjob_expedition");
        //return base.GetJobDescription(charaRef);
    }
}
