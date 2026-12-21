using System;
using System.Collections.Generic;

/// <summary>Unity-only handoff for a committed duel interaction. No planner or replay calls this.</summary>
public static class EraDuelEvents
{
    public const string EventId = "EraDuel_Interaction";

    // A machine's printed body is never a second participant in its solo actions.
    // MASTER is the exception: a controlled, defined host must be present as well.
    static bool Eligible(int card, string trigger, Dictionary<string, List<Character_Trainable>> scopes,
        MistEra.Duels.EraDuelRoster roster)
    {
        bool Defined(string key)
        {
            if (!scopes.TryGetValue(key, out var actors) || actors == null || actors.Count != 1) return false;
            return roster != null ? roster.HasDefinedActor(actors[0]) : actors[0]?.SocialIdentity?.isTemporaryActor == false;
        }
        Character_Trainable Single(string key) => scopes.TryGetValue(key, out var actors) && actors?.Count == 1 ? actors[0] : null;
        bool Pair(string a, string b)
        {
            var first = Single(a);
            var second = Single(b);
            return first != null && second != null && first.SocialIdentity != second.SocialIdentity && (Defined(a) || Defined(b));
        }
        bool HasPenis(string key) => Single(key)?.Body?.HasBodyTag("penis") == true;
        if (card is >= 39960 and <= 39963)
        {
            string partner = trigger == "transform_other" ? "duelOpponent" : "duelOwner";
            return Pair("duelTargets", partner) && HasPenis(partner);
        }
        if (card is >= 59565 and <= 59568)
            return trigger == "capture" ? Pair("duelSource", "duelTargets") : Defined("duelTargets");
        if (card is >= 179556 and <= 179559 or 99555)
            return trigger == "milk" ? Pair("duelOwner", "duelTargets") : Defined("duelTargets");
        if (card is >= 88001 and <= 88005 or >= 88008 and <= 88011 or 188005 or 188009)
        {
            if (card == 88005 && trigger == "awaken") return true;
            if (card == 188009) return trigger == "generate" ? Defined("duelOwner")
                : Pair("duelOwner", "duelOpponent") && HasPenis("duelOpponent");
            if (card == 188005 && trigger == "return") return Pair("duelSource", "duelTargets");
            if (card == 88001 || (card == 88002 && trigger == "bind") || (card == 88010 && trigger == "expose"))
                return Pair("duelTargets", "duelOwner");
            if (card == 88003) return Pair("duelTargets", "duelOwner") && HasPenis("duelOwner");
            if (card == 88008 || (card == 88010 && trigger == "reveal")) return Defined("duelOpponent");
            return Defined("duelTargets");
        }
        if (card is >= 39891 and <= 39894 or 59770 or 59771 or >= 79742 and <= 79744 or 99616)
            return trigger is "transform" or "rebirth" or "intercept"
                ? Defined("duelTargets") : Pair("duelSource", "duelTargets");
        if (card is >= 59865 and <= 59869 or 79875 or 99720 or 99721)
        {
            if (trigger == "chain") return Pair("duelSource", "duelTargets");
            if (trigger == "capture") return Pair("duelOwner", "duelTargets");
            if (trigger is "lock" or "edict_master" or "edict_unit" or "feast")
                return Defined("duelTargets") || Pair("duelOwner", "duelTargets");
            return Defined("duelTargets");
        }
        if (card is 59840 or 99737) return Defined("duelOpponent");
        if (card == 99730) return trigger is "take_oral" or "take_breast" or "take_ride"
            ? Pair("duelTargets", "duelOwner") && HasPenis("duelOwner") : Defined("duelTargets");
        if (card is 79840 or >= 79842 and <= 79846 || (card == 79885 && trigger == "contaminate"))
            return Defined("duelOwner");
        if (card is 79841 or 79847 or 79848 or 79853 or 79854 or 79855 or 79857)
            return Pair("duelOwner", "duelOpponent") && HasPenis("duelOpponent");
        if (card == 79850) return Pair("duelOwner", "duelOpponent") && HasPenis("duelOwner");
        if (card == 79885) return Pair("duelOwner", "duelOpponent");
        if (card is 39550 or 39669 or 59560 or 39682 or 79702 or 99710 or 79920) return Defined("duelTargets");
        // Generic material pairs are reported under card 0 regardless of the cards used.
        if (card == 0 && trigger is ("mat_generic_mf" or "mat_generic_ff" or "mat_generic_mm"))
            return Defined("duelSource") || Defined("duelTargets");
        if (card == 0 && (trigger == "arousal_set" || trigger == "aphrodisiac_counter"))
            return Defined("duelTargets");
        if (card == 39913 && trigger == "avatar")
            return Defined("duelSource") && Defined("duelOpponent");
        if (card is >= 79640 and <= 79644 or 99700) return Defined("duelOpponent");
        if (trigger is "slime_birth" or "slime_seedbed" or "slime_shield" or "sugar_drug")
            return Defined("duelTargets");
        if (card is 39760 or >= 59760 and <= 59762 or 79760 or 79761 or 99760 or 99761)
            return Defined("duelTargets");
        if (card is 39700 or 39703 or 39705 or 39706 or 59701 or 59704)
            return Defined("duelTargets") || Defined("duelSource");
        if (card is 39702 or 39707 or 79770 or 99703 || (card == 99831 && trigger == "tentacle_wall"))
            return Defined("duelTargets");
        if (card is 39930 or 39931 or >= 59930 and <= 59932 or 79940 or 79941 or 99830 or 199700
            || (card == 99831 && trigger == "wall_owner")) return Defined("duelOwner");
        if (card is >= 39901 and <= 39913 or >= 79891 and <= 79894 or 99665 or 99666)
            return Defined("duelTargets");
        return true;
    }

    // ERB grants birth experience on the resolved event, independently of the subsequent AP.
    public static (int expansion, int climax) SeedbedExperience() =>
        (UnityEngine.Random.Range(1, 3), UnityEngine.Random.Range(1, 4));

    // One field resolution can include several units. Keep the limited choices
    // and multi-unit rolls together only for the duration of that resolution.
    sealed class RelicsGroup
    {
        public bool Kiss, Paired, Service;
        public int Caresses, Repeat;
        public string Previous;

        public string Pick(int remaining, bool master, bool hasPenis, bool pair, bool solo)
        {
            if (Repeat > 0)
            {
                Repeat--;
                if ((Previous == "paired" ? solo : pair)) return Previous;
            }
            var pool = new List<string>(7);
            if (solo)
            {
                pool.Add("self");
                if (remaining > 1 && !Paired) pool.Add("paired");
                if (master) pool.Add("tendril");
                if (master && Caresses < 2) pool.Add("caress");
            }
            if (master && pair)
            {
                if (!Kiss) pool.Add("kiss");
                if (!Service) pool.Add(hasPenis ? "oral" : "lick");
                if (!Service && hasPenis) pool.Add("breast");
            }
            if (pool.Count == 0) return "";
            Previous = pool[UnityEngine.Random.Range(0, pool.Count)];
            switch (Previous)
            {
                case "kiss": Kiss = true; break;
                case "caress": Caresses++; break;
                case "paired": Paired = true; Repeat = 1; break;
                case "lick": Service = true; break;
                case "oral":
                    Service = true;
                    if (remaining > 1)
                    {
                        int roll = UnityEngine.Random.Range(0, 100);
                        Repeat = roll < 50 ? 0 : roll < 85 || remaining == 2 ? 1 : 2;
                    }
                    break;
                case "breast":
                    Service = true;
                    if (remaining > 1) Repeat = UnityEngine.Random.Range(0, 2);
                    break;
            }
            return Previous;
        }
    }
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Character_Trainable, RelicsGroup> relics = new();

    // Sample after the represented bodies are resolved. These choices are
    // narration/AP decisions and must not advance the duel engine's RNG.
    static string RogueAction(string trigger, Dictionary<string, List<Character_Trainable>> scopes,
        MistEra.Duels.EraDuelRoster roster, Dictionary<string, List<string>> values)
    {
        if (trigger is not ("capture" or "lock" or "edict_master" or "edict_unit" or "feast")) return null;
        var owner = scopes.TryGetValue("duelOwner", out var owners) && owners?.Count == 1 ? owners[0] : null;
        var host = scopes.TryGetValue("duelTargets", out var targets) && targets?.Count == 1 ? targets[0] : null;
        if (host == null) return "";
        bool hasPenis = owner?.Body?.HasBodyTag("penis") == true;
        bool pair = owner != null && owner.SocialIdentity != host.SocialIdentity;
        bool solo = roster != null ? roster.HasDefinedActor(host) : host.SocialIdentity?.isTemporaryActor == false;
        string oral = hasPenis ? "oral" : "lick";
        if (trigger == "capture") return hasPenis ? "penetrate" : "caress";
        if (trigger == "feast")
        {
            if (!values.TryGetValue("duelCounters", out var data) || data.Count == 0 || !int.TryParse(data[0], out int batch)) return "";
            int remaining = batch & 255;
            int total = (batch >> 8) & 255;
            var key = owner ?? host;
            if (total == remaining) relics.Remove(key);
            var group = relics.GetValue(key, _ => new RelicsGroup());
            string pick = group.Pick(remaining, (batch & 0x10000) != 0, hasPenis, pair, solo);
            if (remaining == 1) relics.Remove(key);
            return pick;
        }
        var pool = new List<string>(5);
        if (trigger == "lock")
        {
            if (pair) pool.Add("milk");
            if (solo) pool.Add("mark");
            if (pair) pool.Add("insert");
            if (solo) { pool.Add("shock"); pool.Add("beam"); }
        }
        else
        {
            bool master = trigger == "edict_master";
            if (master && pair) pool.Add("milk");
            if (!master && solo) pool.Add("beam");
            if (pair)
            {
                pool.Add("kiss");
                pool.Add(oral);
                if (hasPenis) pool.Add(master ? "breast" : "ride");
            }
        }
        return pool.Count == 0 ? "" : pool[UnityEngine.Random.Range(0, pool.Count)];
    }

    public static string TentacleBirthScope(int card, string trigger) => (card, trigger) switch
    {
        (59930 or 59931 or 59932, "contact") or (79941, "hatch") or (99830, "assault")
            or (99831, "wall_owner") => "duelOwner",
        (99831, "tentacle_wall") => "duelTargets",
        _ => null
    };

    // Only the committed event samples a scene. The beast is the acting card,
    // including when a Spell/Trap or the Queen initiated the effect.
    static void KaikanjuRound(string trigger, Dictionary<string, List<string>> values,
        Dictionary<string, List<Character_Trainable>> scopes, MistEra.Duels.EraDuelRoster roster)
    {
        if (trigger is not ("capture" or "train" or "welcome" or "reward")) return;
        var host = scopes["duelTargets"][0];
        bool solo = roster != null ? roster.HasDefinedActor(host) : host.SocialIdentity?.isTemporaryActor == false;
        values["plantHostDefined"] = new List<string> { solo ? "1" : "0" };
        int beast = 0;
        if (trigger is "capture" or "train")
        {
            if (!values.TryGetValue("duelCounters", out var actors) || actors.Count == 0
                || !int.TryParse(actors[0], out beast) || beast is < 39891 or > 39894) return;
        }
        int count = trigger == "reward" || (trigger == "train" && beast == 39891) ? 4 : 3;
        int roll = UnityEngine.Random.Range(0, count);
        values["kaikanjuScene"] = new List<string> { beast + "_" + roll };
    }

    // Roll once per round before visiting any branches. Re-opening a preview must
    // not resample the pool or change the shared budget for another round.
    static void MachineRounds(int card, string trigger, Dictionary<string, List<string>> values)
    {
        switch (card, trigger)
        {
            case (39901 or 39902, "revive"): Roll(1, 4, 2, 6); break;
            case (39902, "call"): Roll(1, 3, 2, 6); break;
            case (39903, "pulse"): Roll(1, 2, 2, 6); break;
            case (39906, "defeated"): Roll(1, 3, 2, 9); break;
            case (39907, "guard"): Roll(1, 2, 3, 6); Roll(3, 2, 4, 9); break;
            case (39907 or 39908 or 39909 or 39911, "conversion"): Roll(1, 4, 4, 9); break;
            case (39910, "tow"): Roll(1, 3, 6, 6); break;
        }

        void Roll(int first, int rounds, int options, int total)
        {
            Span<int> choices = stackalloc int[4];
            for (int i = 0; i < rounds; i++)
            {
                int pick = UnityEngine.Random.Range(0, options);
                // Two of the guard's three slots denote the same action.
                choices[i] = options == 3 && pick == 1 ? 0 : pick;
            }
            for (int i = 0; i < rounds; i++)
            {
                int index = first + i;
                values["mmChoice" + index] = new List<string> { choices[i].ToString() };
                int budget = card == 39910 && choices[i] == 0 ? 9 : total;
                // Distribute whole three-attempt segments. A partial share must
                // never create an extra climax in a later matching round.
                var range = SegmentRange(choices.Slice(0, rounds), i, budget / 3);
                values["mmRepeat" + index] = new List<string>(2) { range.count.ToString(), range.start.ToString() };
                if (card == 39910 && choices[i] != 0)
                {
                    var accompanying = SegmentRange(choices.Slice(0, rounds), i, 2, true);
                    values["mmBreastRepeat" + index] = new List<string>(2) { accompanying.count.ToString(), accompanying.start.ToString() };
                }
            }
        }
    }

    public static int RoundShare(ReadOnlySpan<int> choices, int round, int budget, bool accompanying = false)
        => SegmentRange(choices, round, budget, accompanying).count;

    public static (int start, int count) SegmentRange(ReadOnlySpan<int> choices, int round, int budget, bool accompanying = false)
    {
        int count = 0, previous = 0;
        for (int i = 0; i < choices.Length; i++)
        {
            if (accompanying ? choices[i] == 0 : choices[i] != choices[round]) continue;
            count++;
            if (i < round) previous++;
        }
        if (count == 0) return (0, 0);
        int share = budget / count, remainder = budget % count;
        return (previous * share + Math.Min(previous, remainder), share + (previous < remainder ? 1 : 0));
    }

    /// <summary>
    /// True means the event was accepted, including when the participants subsequently decline.
    /// Completion can occur inline. A rejected event never invokes the callback.
    /// </summary>
    public static bool TryStart(Character_Trainable actor, Character_Trainable target, string commandId,
        Action onCompleted = null, Action<string> onLine = null, Action<string> onDebug = null)
    {
        if (actor == null || target == null || actor == target || actor.RefID == target.RefID ||
            string.IsNullOrEmpty(commandId) || !commandId.StartsWith("com_sex_", StringComparison.Ordinal))
            return false;

        var control = scr_System_CentralControl.current;
        var campaign = scr_System_CampaignManager.current;
        var manager = scr_UpdateHandler.current?.EventHandler;
        var serializer = scr_System_Serializer.current;
        if (control == null || control.isSafeMode || campaign == null || manager == null ||
            serializer == null || serializer.MasterList == null ||
            campaign.FindInstanceByID(actor.RefID) != actor || campaign.FindInstanceByID(target.RefID) != target)
            return false;

        var definition = serializer.GetEventByID(EventId);
        var command = serializer.GetByNameOrID_COM(commandId);
        if (definition == null || command == null || command.ActionPackageClass != "ActionPackage_Sex" ||
            command.ExitJobOnExecution || command.comTags.Contains("initSex")) return false;

        var ev = new EventInstance(actor, EventId, "", immediateInit: false) { displayOverride = true };
        ev.duelLine = onLine;
        ev.duelDebug = onDebug;
        ev.Targets["doer"] = new List<Character_Trainable> { actor };
        ev.Targets["receiver"] = new List<Character_Trainable> { target };
        ev.AppendStrings["duelCommand"] = new List<string> { commandId };
        ev.LoadNext(definition, "start");
        if (!ev.isValid) return false;
        if (onCompleted != null) ev.OnCompleted(onCompleted);
        if (!manager.StartEvent(ev, false)) return false;
        campaign.ChangeCurrentViewMode(ViewMode.View_Logs);
        manager.Run();
        campaign.NotifyUpdate(false);
        return true;
    }

    /// <summary>
    /// Dispatches a JSON-defined EventTrigger.OnDuelEffect event for a committed duel trigger.
    /// All duel-scoped actor lists are provided uniformly in <paramref name="duelScopes"/> so each
    /// JSON event selects and randomly picks its own participants via TargetValidators (ScopeWithinRef).
    /// </summary>
    public static bool TryStartTrigger(Character_Trainable selfActor,
        Dictionary<string, List<Character_Trainable>> duelScopes,
        Dictionary<string, List<string>> appendStrings,
        Action onCompleted = null, Action<string> onLine = null, Action<string> onDebug = null,
        bool allowSafeMode = false, MistEra.Duels.EraDuelRoster roster = null)
    {
        if (selfActor == null || duelScopes == null || appendStrings == null) return false;
        Character_Trainable birthActor = null;
        Character_Trainable seedbedActor = null;
        if (appendStrings.TryGetValue("duelCardId", out var ids) && ids.Count > 0 && int.TryParse(ids[0], out int card)
            && appendStrings.TryGetValue("duelTrigger", out var triggers) && triggers.Count > 0)
        {
            if (!Eligible(card, triggers[0], duelScopes, roster)) return false;
            if (card is >= 39891 and <= 39894 or 59770 or 59771 or >= 79742 and <= 79744 or 99616)
                KaikanjuRound(triggers[0], appendStrings, duelScopes, roster);
            if (card is >= 59865 and <= 59869 or 79875 or 99720 or 99721)
            {
                var action = RogueAction(triggers[0], duelScopes, roster, appendStrings);
                if (action == "") return false;
                if (action != null) appendStrings["rogueAction"] = new List<string> { action };
            }
            if (card == 59560 && triggers[0] == "seedbed_copy") seedbedActor = duelScopes["duelTargets"][0];
            var birthScope = TentacleBirthScope(card, triggers[0]);
            if (birthScope != null)
            {
                birthActor = duelScopes[birthScope][0];
                if (MistEra.Duels.EraDuelRoster.ExactGender(birthActor) is not ("Female" or "Futanari")) return false;
            }
            MachineRounds(card, triggers[0], appendStrings);
        }

        var control = scr_System_CentralControl.current;
        var campaign = scr_System_CampaignManager.current;
        var manager = scr_UpdateHandler.current?.EventHandler;
        var serializer = scr_System_Serializer.current;
        if (control == null || (!allowSafeMode && control.isSafeMode) || campaign == null || manager == null ||
            serializer == null || serializer.MasterList == null ||
            campaign.FindInstanceByID(selfActor.RefID) != selfActor)
            return false;

        var candidates = serializer.MasterList.Events.GetByTrigger(EventTrigger.OnDuelEffect);
        if (candidates == null || candidates.Count == 0) return false;

        EventInstance best = null;
        int bestPriority = int.MinValue;
        for (int i = 0; i < candidates.Count; i++)
        {
            var def = candidates[i];
            if (def == null) continue;
            if (best != null && def.priority < bestPriority) continue;

            var ev = new EventInstance(selfActor, def.ID, "", immediateInit: false) { displayOverride = true };
            ev.duelLine = onLine;
            ev.duelDebug = onDebug;
            foreach (var kv in duelScopes)
            {
                if (kv.Value != null && kv.Value.Count > 0)
                    ev.Targets[kv.Key] = new List<Character_Trainable>(kv.Value);
            }
            foreach (var kv in appendStrings)
            {
                if (kv.Value != null && kv.Value.Count > 0)
                    ev.AppendStrings[kv.Key] = new List<string>(kv.Value);
            }
            ev.LoadNext(def, "start");
            if (!ev.isValid) continue;
            if (best == null || def.priority > bestPriority)
            {
                best = ev;
                bestPriority = def.priority;
            }
        }

        if (best == null) return false;
        if (onCompleted != null) best.OnCompleted(onCompleted);
        if (!manager.StartEvent(best, false)) return false;
        if (birthActor != null) birthActor.SocialIdentity.tentacleBirths++;
        // These two ERB awards precede the action and do not depend on its availability.
        if (seedbedActor != null)
        {
            var awards = SeedbedExperience();
            seedbedActor.Skills.AddExperienceByID("experience_sex_A_expansion", awards.expansion);
            seedbedActor.Skills.AddExperienceByID("experience_sex_A_climax", awards.climax);
        }
        campaign.ChangeCurrentViewMode(ViewMode.View_Logs);
        manager.Run();
        campaign.NotifyUpdate(false);
        return true;
    }
}
