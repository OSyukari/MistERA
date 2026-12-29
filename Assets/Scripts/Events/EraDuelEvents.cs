using System;
using System.Collections.Generic;

// Temporary main-thread diagnostics. Buffer timestamps so Console output doesn't stall the measured frame.
internal static class EraDuelTiming
{
    static readonly List<(string label, double time, int frame, int count)> marks = new(32);
    static double Now => UnityEngine.Time.realtimeSinceStartupAsDouble;
    static int sequence, depth;
    static readonly WeakReference pendingBot = new(null);
    static bool active, notified, drawn, parsed;
    static MessageLog firstLog;
    static EventInstance owner;
    static readonly List<Run> runs = new();
    [ThreadStatic] static Run current;

    internal enum Phase
    {
        Other, Preview, APSetup, Round, MakePackage, Validate, Request, Execute, Effects,
        Kojo, AfterKojo, Relationship, MaintainRelationship, Climax, Skills, Experience,
        CollectLogs, Flush, Callbacks, ExecutionOther, Difficulty, Permissions, RegisterInteraction,
        ResultCheck, ResultText, ResultActors, ResultMessages, CommandExperience, ApplyResults,
        ResolveEvent, Attitude, PostExecution, AfterMessages, Cleanup, Count
    }

    // Charge time to the innermost instrumented phase only. Round durations include
    // all nested work and are recorded separately, even on refusal or early return.
    internal sealed class Run : IDisposable
    {
        readonly string id;
        readonly long[] ticks = new long[(int)Phase.Count];
        readonly int[] calls = new int[(int)Phase.Count];
        readonly long[] roundTicks = new long[(int)Phase.Count];
        readonly long[] firstTicks = new long[(int)Phase.Count];
        readonly long[] peakTicks = new long[(int)Phase.Count];
        readonly int[] peakRound = new int[(int)Phase.Count];
        int roundDepth;
        readonly List<long> rounds = new();
        readonly long start;
        long last;
        internal Phase phase;

        internal Run(string id)
        {
            this.id = id;
            start = last = System.Diagnostics.Stopwatch.GetTimestamp();
        }

        internal long Switch(Phase next, bool entering)
        {
            long now = System.Diagnostics.Stopwatch.GetTimestamp();
            long elapsed = now - last;
            ticks[(int)phase] += elapsed;
            if (roundDepth > 0) roundTicks[(int)phase] += elapsed;
            if (entering && next == Phase.Round) roundDepth++;
            last = now;
            phase = next;
            if (entering) calls[(int)next]++;
            return now;
        }

        internal void FinishRound(long elapsed)
        {
            // Attribute any nested work to the enclosing AP attempt.
            if (--roundDepth != 0) return;
            rounds.Add(elapsed);
            for (int i = 0; i < roundTicks.Length; i++)
            {
                if (rounds.Count == 1) firstTicks[i] = roundTicks[i];
                if (roundTicks[i] > peakTicks[i])
                {
                    peakTicks[i] = roundTicks[i];
                    peakRound[i] = rounds.Count;
                }
                roundTicks[i] = 0;
            }
        }

        public void Dispose()
        {
            Switch(Phase.Other, false);
            current = null;
        }

        internal void Append(System.Text.StringBuilder log, int index)
        {
            var culture = System.Globalization.CultureInfo.InvariantCulture;
            double ms = 1000d / System.Diagnostics.Stopwatch.Frequency;
            log.AppendFormat(culture, "\nRun {0} {1} {2:F2} ms | exclusive ms (calls)", index, id, (last - start) * ms);
            for (int i = 0; i < ticks.Length; i++)
            {
                if (calls[i] == 0 && i != 0) continue;
                log.AppendFormat(culture, "\n  {0} {1:F2} ({2})", (Phase)i, ticks[i] * ms, i == 0 ? 1 : calls[i]);
                if (peakRound[i] != 0)
                    log.AppendFormat(culture, " first={0:F2} peak={1:F2} round={2}", firstTicks[i] * ms, peakTicks[i] * ms, peakRound[i]);
            }
            log.AppendFormat(culture, "\n  AP rounds attempted={0}, inclusive ms in completion order", rounds.Count);
            foreach (long elapsed in rounds) log.AppendFormat(culture, " {0:F2}", elapsed * ms);
        }
    }

    internal readonly struct Scope : IDisposable
    {
        readonly Run run;
        readonly Phase parent;
        readonly long start;
        readonly bool round;

        internal Scope(Run run, Phase phase)
        {
            this.run = run;
            parent = run.phase;
            round = phase == Phase.Round;
            start = run.Switch(phase, true);
        }

        public void Dispose()
        {
            if (run == null) return;
            long end = run.Switch(parent, false);
            if (round) run.FinishRound(end - start);
        }
    }

    internal static Scope Measure(Phase phase) => current == null ? default : new Scope(current, phase);

    internal static Run BeginRun(EventInstance instance)
    {
        if (!active || !notified || current != null) return null;
        current = new Run(instance.CurrentEventID);
        runs.Add(current);
        return current;
    }

    internal static void Begin(string action, object bot = null)
    {
        if (++depth > 1) { Mark(action); return; }
        if (bot != null && ContinueBot(bot, action)) return;
        pendingBot.Target = null;
        if (active && notified) Report("next action");
        marks.Clear();
        runs.Clear();
        sequence++;
        active = true;
        notified = drawn = parsed = false;
        firstLog = null;
        owner = null;
        Mark(action);
    }

    internal static void Mark(string label, int count = -1)
    {
        if (active) marks.Add((label, Now, UnityEngine.Time.frameCount, count));
    }

    internal static void Notified(string trigger)
    {
        if (!active) return;
        notified = true;
        Mark(trigger);
    }

    internal static void Started(EventInstance instance)
    {
        if (!active || !notified || owner != null) return;
        owner = instance;
        Mark("event accepted");
    }

    internal static void LineReady(EventInstance instance)
    {
        if (parsed || owner == null || owner != instance) return;
        parsed = true;
        Mark("first line parsed");
    }

    internal static void Publishing(EventInstance instance, MessageLog message)
    {
        if (owner == null || owner != instance || firstLog != null || message == null) return;
        firstLog = message;
        Mark(message is Message_Question ? "question published" : "first line published");
    }

    internal static void Queued(MessageLog message, int queueDepth)
    {
        if (message == firstLog) Mark("first log queued", queueDepth);
    }

    internal static void Drawing(MessageLog message)
    {
        if (firstLog == message && !drawn) Mark("first draw begin");
    }

    internal static void Drawn(MessageLog message)
    {
        if (firstLog != message || drawn) return;
        drawn = true;
        Mark("first draw returned");
    }

    // Keep the original click across automatic replies without retaining the duel.
    internal static bool ContinueBot(object host, string label)
    {
        if (!ReferenceEquals(pendingBot.Target, host)) return false;
        active = true;
        Mark(label);
        return true;
    }

    internal static void End(object nextBot)
    {
        if (--depth > 0) { Mark("nested handler exit"); return; }
        Mark("board handler exit");
        pendingBot.Target = !notified && marks.Count < 128 ? nextBot : null;
        if (!notified) { active = false; return; }
        var campaign = scr_System_CampaignManager.current;
        if (campaign != null && campaign.isActiveAndEnabled) campaign.StartCoroutine(Finish(sequence));
        else Report("no campaign");
    }

    static System.Collections.IEnumerator Finish(int id)
    {
        double deadline = Now + 5;
        yield return null;
        if (sequence != id) yield break;
        Mark("next frame");
        while (sequence == id && owner != null && !drawn && Now < deadline) yield return null;
        if (sequence == id) Report(drawn ? "drawn" : owner == null ? "no event accepted" : "draw timeout");
    }

    static void Report(string result)
    {
        active = false;
        firstLog = null;
        owner = null;
        double start = marks[0].time, previous = start;
        var log = new System.Text.StringBuilder("[EraDuelTiming] #").Append(sequence).Append(' ').Append(result);
        foreach (var m in marks)
        {
            log.AppendFormat(System.Globalization.CultureInfo.InvariantCulture,
                "\n{0,8:F1} ms (+{1:F1}) f{2} {3}", (m.time - start) * 1000, (m.time - previous) * 1000, m.frame, m.label);
            if (m.count >= 0) log.Append(" count=").Append(m.count);
            previous = m.time;
        }
        for (int i = 0; i < runs.Count; i++) runs[i].Append(log, i + 1);
        UnityEngine.Debug.Log(log.ToString());
    }
}

/// <summary>Unity-only handoff for a committed duel interaction. No planner or replay calls this.</summary>
public static class EraDuelEvents
{
    static EventInstance CreateDuelEvent(Character_Trainable actor, string id, MistEra.Duels.EraDuelRoster roster)
        => new EventInstance(actor, id, "", immediateInit: false)
        {
            displayOverride = true,
            playerDuel = roster?.HasPlayerDuelist == true,
            corruptedDuelActorRefs = roster?.CorruptedActorRefs != null ? new HashSet<int>(roster.CorruptedActorRefs) : null
        };

    // Per duel. Effect 4 resets each turn, D1 remains spent until the duel ends.
    public struct ShadowHistory
    {
        int lastTurn, turnMask, duelMask;

        public bool Prepare(int card, string trigger, int owner, int damage, int turn,
            Dictionary<string, List<string>> values)
        {
            int bit = (card, trigger) switch
            {
                (59530, "doll") => 1,
                (59535, "flame") => 2,
                (59532, "torment") => 4,
                _ => 0
            };
            if (bit == 0) return true;
            if (damage <= 0 || (owner != 0 && card != 59532)) return false;
            if (lastTurn != turn)
            {
                lastTurn = turn;
                turnMask = 0;
            }
            string scene;
            if (owner != 0) scene = "master";
            else if (damage < (card == 59532 ? 2000 : 500)) scene = "low";
            else if (damage < (card == 59532 ? 6000 : 2000)) scene = "medium";
            else if (card != 59532 && damage >= 8000)
            {
                scene = (duelMask & bit) == 0 ? "extreme" : "silent";
                duelMask |= bit;
            }
            // 59532 L325–327 jumps directly inside the normal block in release mode.
            else
            {
                scene = (turnMask & bit) == 0 || (card == 59532 && damage >= 15000) ? "high" : "silent";
                turnMask |= bit;
            }
            values["shadowScene"] = new List<string> { scene };
            return true;
        }
    }

    public const string EventId = "EraDuel_Interaction";

    // Goblin ERBs use submission mark 3 for the receiver's alternate dialogue.
    static bool GoblinLowPride(Character_Trainable receiver) =>
        receiver?.SocialIdentity?.Relationships?.CurrentPride <= PrideLevel.Low;

    static bool IsDefined(Character_Trainable actor, MistEra.Duels.EraDuelRoster roster)
    {
        if (actor == null) return false;
        if (roster != null) return roster.HasDefinedActor(actor);
        var identity = actor.SocialIdentity;
        return identity != null && (!identity.isTemporaryActor || MistEra.Duels.EraDuelActors.IsDedicatedCharacter(identity));
    }

    internal static bool CanApplyPilicaStageEight(Character_Trainable source, Character_Trainable recipient,
        MistEra.Duels.EraDuelRoster roster)
    {
        bool Defined(Character_Trainable actor) => IsDefined(actor, roster);
        return source != null && recipient != null && source.SocialIdentity != recipient.SocialIdentity &&
            (Defined(source) || Defined(recipient)) && recipient.Body?.HasBodyTag("anus") == true &&
            source.Body?.HasBodyTag("arm") == true;
    }

    // A machine's printed body is never a second participant in its solo actions.
    // MASTER is the exception: a controlled, defined host must be present as well.
    static bool Eligible(int card, string trigger, Dictionary<string, List<Character_Trainable>> scopes,
        MistEra.Duels.EraDuelRoster roster)
        => ResolveEligibility(card, trigger, scopes, roster, out _);

    static bool ResolveEligibility(int card, string trigger, Dictionary<string, List<Character_Trainable>> scopes,
        MistEra.Duels.EraDuelRoster roster, out string swarmStages)
    {
        swarmStages = null;
        bool Defined(string key)
        {
            if (!scopes.TryGetValue(key, out var actors) || actors == null || actors.Count != 1) return false;
            return IsDefined(actors[0], roster);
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
            return Pair("duelTargets", partner) && HasPenis(partner)
                && Has("duelTargets", card <= 39961 ? "anus" : "vagina");
        }
        if (card is >= 59565 and <= 59568)
        {
            // The notification covers both stages. A defined source qualifies only the pair.
            bool pair = Pair("duelSource", "duelTargets") && (card switch
            {
                59565 => Has("duelSource", "mouth") && Has("duelTargets", "mouth"),
                59567 => Single("duelMaster") != null,
                _ => COM_EraDuelPair.CanReceive(Single("duelTargets"))
            });
            bool mist = Defined("duelTargets") && COM_EraDuelPair.CanReceive(Single("duelTargets"), "CB");
            if (trigger != "capture" || !(pair || mist)) return false;
            swarmStages = pair ? (mist ? "both" : "pair") : "mist";
            return true;
        }
        bool Has(string key, string part) => Single(key)?.Body?.HasBodyTag(part) == true;
        if (card is >= 39920 and <= 39923 or 79896)
            return OrcActions(card, trigger, Single("duelSource"), Single("duelTargets"),
                Pair("duelSource", "duelTargets"), Defined("duelTargets")) != OrcAction.None;
        bool HasOrNoBody(string key, string part) => Single(key)?.Body == null || Has(key, part);
        if (card is >= 179556 and <= 179559 or 99554 or 99555 or 99556)
            return trigger == "milk"
                ? Pair("duelOwner", "duelTargets") && HasOrNoBody("duelOwner", "arm") && HasOrNoBody("duelTargets", "breast")
                : trigger == "impression"
                    ? Pair("duelSource", "duelTargets") && HasOrNoBody("duelSource", "arm") && HasOrNoBody("duelTargets", "breast")
                    : Defined("duelTargets");
        if (card is >= 88001 and <= 88005 or >= 88008 and <= 88011 or 188005 or 188009)
        {
            if ((card == 88005 && trigger == "awaken")
                || (card == 88009 && trigger == "generate")
                || (card == 188005 && trigger is "banish_other" or "shield"))
                return true;
            if (card == 188009) return trigger == "generate" ? Defined("duelOwner")
                : Pair("duelOwner", "duelOpponent") && HasPenis("duelOpponent");
            if (card == 188005 && trigger == "return") return Pair("duelOwner", "duelTargets");
            if (card == 88001 || (card == 88002 && trigger == "bind") || (card == 88010 && trigger == "expose"))
                return Pair("duelTargets", "duelOwner");
            if (card == 88003) return Pair("duelTargets", "duelOwner") && HasPenis("duelOwner");
            if (card == 88008 || (card == 88010 && trigger == "reveal")) return Defined("duelOpponent");
            return Defined("duelTargets");
        }
        if (card is >= 39891 and <= 39894 or 59770 or 59771 or >= 79742 and <= 79744 or 99616)
            return trigger is "transform" or "rebirth" or "intercept" or "battle"
                ? Defined("duelTargets") : Pair("duelSource", "duelTargets");
        if (card is >= 59865 and <= 59869 or 79875 or 99720 or 99721)
        {
            if (trigger == "chain") return Pair("duelSource", "duelTargets");
            if (trigger == "capture") return Pair("duelOwner", "duelTargets");
            if (trigger is "lock" or "edict_master" or "edict_unit" or "feast")
                return Defined("duelTargets") || Pair("duelOwner", "duelTargets");
            return Defined("duelTargets");
        }
        if (card is 59840 or 99737 or 179717) return Defined("duelOpponent");
        if (card is 99790 or 99791 or 99792)
        {
            if (trigger == "attack")
                return Pair("duelSource", "duelTargets") && (card != 99790 || (Has("duelSource", "mouth") && Has("duelTargets", "mouth")));
            if (trigger == "attack_direct")
                return Pair("duelSource", "duelOpponent") && (card != 99790 || (Has("duelSource", "mouth") && Has("duelOpponent", "mouth")));
            if (card == 99792)
                return trigger switch
                {
                    "endPhase_1" => Defined("duelTargets"),
                    "endPhase_2" => Pair("duelTargets", "duelOwner") && Has("duelTargets", "mouth") && HasPenis("duelOwner"),
                    "endPhase_3" => Pair("duelTargets", "duelOwner") && Has("duelTargets", "vagina") && HasPenis("duelOwner"),
                    _ => false
                };
            return false;
        }
        if (card is 79500 or 79501 or 79503 or 79504 or 99500)
        {
            if ((card == 79501 && trigger == "standby") || (card == 99500 && trigger == "dance"))
                return Defined("duelTargets");
            if ((card == 79500 && trigger == "capture") || (card == 79504 && trigger == "ritual"))
                return Pair("duelOwner", "duelTargets") && HasPenis("duelOwner")
                    && Has("duelTargets", "vagina") && Has("duelTargets", "anus") && Has("duelTargets", "mouth") && Has("duelOwner", "arm");
            return Pair("duelOwner", "duelTargets") && HasPenis("duelOwner") && Has("duelTargets", "vagina");
        }
        if (card is (>= 39721 and <= 39725) or 59720)
        {
            if (card == 39725 && trigger == "endPhase")
                return Defined("duelOpponent") && Has("duelOpponent", "vagina");
            return trigger == "attack_monster" ? Defined("duelTargets") : Defined("duelOpponent");
        }
        if (card is >= 39620 and <= 39624)
        {
            return card switch
            {
                39620 => Pair("duelSource", "duelOwner") && HasPenis("duelSource") && Has("duelOwner", "vagina"),
                39621 => Pair("duelSource", "duelOwner") && Has("duelSource", "arm") && Has("duelOwner", "anus"),
                39622 or 39623 => Defined("duelOwner"),
                39624 => Pair("duelSource", "duelOwner") && Has("duelSource", "arm") && Has("duelOwner", "breast"),
                _ => false
            };
        }
        if (card is >= 39690 and <= 39693)
        {
            string scope = trigger == "battle_direct" ? "duelOpponent" : "duelTargets";
            if (!Defined(scope)) return false;
            return card switch
            {
                39690 => HasOrNoBody(scope, "breast"),
                39691 => Has(scope, "vagina"),
                39692 => HasOrNoBody(scope, "mouth"),
                39693 => HasOrNoBody(scope, "anus"),
                _ => false
            };
        }
        if (card is >= 39940 and <= 39944 or 59940 or 79950 or 79953)
        {
            if (card == 59940 && trigger == "birth") return Defined("duelTargets");
            if (trigger == "direct_attack")
                return Pair("duelSource", "duelOpponent") && HasPenis("duelSource") && Has("duelOpponent", "vagina");
            return Pair("duelSource", "duelTargets") && HasPenis("duelSource") && Has("duelTargets", "vagina");
        }
        if (card is 39730 or 39735 or 79730)
        {
            if (card == 39730 && trigger == "breed") return Defined("duelTargets");
            if (card == 79730 && trigger == "nest")
                return Pair("duelSource", "duelTargets") && HasPenis("duelSource") && Has("duelTargets", "vagina");
            return Pair("duelSource", "duelTargets") && HasPenis("duelSource") && Has("duelTargets", "mouth");
        }
        if (card is 79806 or 79807 or 79809) return Defined("duelTargets");
        if (card == 79808)
            return trigger == "harem_destroy"
                ? Pair("duelOwner", "duelSource") && Pair("duelOwner", "duelTargets")
                : Pair("duelOwner", "duelTargets") || Defined("duelTargets");
        if (card == 79821 && trigger == "endPhase") return Defined("duelTargets");
        if (card is (>= 39800 and <= 39804) or 39807 or (>= 59800 and <= 59803) or 79800)
        {
            if (trigger is "attack_monster" or "summonArouse" or "react") return Defined("duelTargets");
            if (trigger == "arouse") return card is 39800 or 39801 or 39802 or 39807 or 59803 ? Defined("duelTargets") : Defined("duelOpponent");
            if (trigger == "endPhase") return card is 39800 or 79800 ? Defined("duelTargets") : Defined("duelOwner");
            if (trigger == "spellDraw") return Defined("duelOwner");
            return Defined("duelOpponent");
        }
        if (card == 39643) return Pair("duelTargets", "duelOwner") && Has("duelTargets", "vagina") && HasPenis("duelOwner");
        if (card == 59643 && trigger == "counter") return Defined("duelTargets");
        if ((card == 79626 && trigger == "breast") || (card == 79628 && trigger == "suck_breast"))
            return Pair("duelOwner", "duelTargets") && Has("duelOwner", "mouth") && Has("duelTargets", "breast");
        if (card == 79627)
            return trigger == "angel_arrow"
                ? Pair("duelOpponent", "duelOwner") && Has("duelOpponent", "mouth") && Has("duelOwner", "mouth")
                : trigger == "devil_arrow_self" ? Pair("duelOwner", "duelTargets") : Defined("duelTargets");
        if ((card == 79628 && trigger == "oral") || (card == 99642 && trigger == "oral"))
            return Pair("duelTargets", "duelOwner") && Has("duelTargets", "mouth") && HasPenis("duelOwner");
        if (card == 99640)
            return trigger == "anal"
                ? Pair("duelTargets", "duelOwner") && Has("duelTargets", "anus") && HasPenis("duelOwner")
                : Pair("duelTargets", "duelOwner") && Has("duelTargets", "vagina") && HasPenis("duelOwner");
        if (card == 99641)
            return trigger == "kiss"
                ? Pair("duelTargets", "duelOwner") && Has("duelTargets", "mouth") && Has("duelOwner", "mouth")
                : Defined("duelTargets");
        if (card == 99642)
            return trigger == "paizuri_oral"
                ? Pair("duelTargets", "duelOwner") && Has("duelTargets", "breast") && Has("duelTargets", "mouth") && Has("duelTargets", "arm") && HasPenis("duelOwner")
                : Pair("duelTargets", "duelOwner") && Has("duelTargets", "breast") && Has("duelTargets", "arm") && HasPenis("duelOwner");
        if (card is 99580 or 99581) return Defined("duelTargets");
        if (card is >= 39570 and <= 39574 or >= 59810 and <= 59813)
        {
            if (trigger is "spsummon" or "hole_milk") return Pair("duelSource", "duelOwner");
            if (trigger == "predation") return Pair("duelSource", "duelTargets");
            if (card == 59812 && trigger == "predate_player") return Defined("duelOpponent");
            return false;
        }
        if (card == 99823 && trigger == "squeeze_honey") return Pair("duelTargets", "duelOwner");
        if (card is 59520 or 59521 or 59524 or 59525) return Defined("duelOpponent");
        if (card is 59850 or 59851 or 59852 or 59853 or 59854 or 79900 or 79901 or 79902 or 79903 or 79904 or 79905 or 99625 or 99626)
        {
            if (card == 79905 || (card == 99626 && trigger == "coffin_start"))
                return Defined("duelOwner") || Defined("duelSource");
            if (card == 99625 || (card == 99626 && trigger == "coffin_end"))
                return Defined("duelOwner");
            if (card == 79902)
                return Pair("duelSource", "duelOwner") && HasPenis("duelOwner") && Has("duelSource", "breast") && Has("duelSource", "arm");
            if (card == 79903)
                return Pair("duelSource", "duelOwner") && HasPenis("duelOwner") && Has("duelSource", "mouth");
            if (card is 59850 or 59851 or 59852 or 59853 or 59854 && trigger == "price")
                return Pair("duelSource", "duelOwner") && HasPenis("duelOwner") && (Has("duelSource", "arm") || Has("duelSource", "mouth") || (Has("duelSource", "breast") && Has("duelSource", "arm")) || Has("duelSource", "vagina"));
            return Pair("duelSource", "duelOwner") && HasPenis("duelOwner") && Has("duelSource", "vagina");
        }
        if (card is (>= 39830 and <= 39836) or (>= 59884 and <= 59886))
        {
            if (trigger == "fans_attack") return Defined("duelSource");
            if (trigger == "business")
            {
                bool solo = card == 39834;
                return solo ? Defined("duelSource") : Pair("duelSource", "duelOwner");
            }
        }
        if (card is 59660 or 59661)
        {
            if (trigger == "battle_female")
                return Pair("duelSource", "duelTargets") && Has("duelSource", "mouth") && (card == 59660 ? Has("duelTargets", "breast") : Has("duelTargets", "vagina"))
                    && Pair("duelSource", "duelOwner") && Has("duelOwner", "mouth");
            return Pair("duelSource", "duelOwner") && Has("duelSource", "mouth") && Has("duelOwner", "mouth");
        }
        if (card == 59662 && trigger == "petrify_win") return Defined("duelOpponent");
        if (card == 79597 && trigger == "lure") return Pair("duelSource", "duelTargets") && Has("duelSource", "mouth") && Has("duelTargets", "mouth");
        if (card is 59900 or 59901 or 59902 or 59909 or 59910 or 59911 && trigger == "service") return Pair("duelOwner", "duelOpponent");
        if (card == 59903 && trigger == "service") return Defined("duelOpponent");
        if (card == 59901 && trigger == "summon_fortress") return Defined("duelOwner");
        if (card is 59904 or 159904)
        {
            if (trigger is "enslave" or "ep_service" or "ep_service_male" or "ep_blessing" or "ep_blessing_male") return Pair("duelOwner", "duelTargets");
            if (trigger == "ep_damage") return Defined("duelOpponent");
            if (card == 59904 && trigger == "awaken") return Defined("duelOwner");
        }
        if (card == 99320 && trigger == "protect") return Defined("duelOwner");
        if (card == 99321 && trigger is "baptism" or "baptism_male") return Pair("duelOwner", "duelTargets");
        if (card is >= 40070 and <= 40084 or 77510 or 99071 or 99072)
        {
            if (card == 40076 && trigger == "scent") return true;
            if (card == 99072 && trigger == "rehide") return true;
            if (card == 40078 && trigger is "direct_capture" or "direct_harass") return Defined("duelOpponent");
            if (trigger == "conquered"
                || (card is 40070 or 40071 or 40072 or 40073 or 40076 or 40081 or 40083 && trigger is "trap_f" or "trap_m")
                || (card == 40078 && trigger is "ally_attack_m" or "web_capture_f" or "web_capture_m")
                || (card == 99071 && trigger is "lure_m" or "wall_m"))
                return Pair("duelSource", "duelTargets");
            return Defined("duelTargets");
        }
        if (card is 39820 or 39821 or 39822 or 39824)
        {
            if (trigger == "zin_act_female")
                return Pair("duelSource", "duelTargets") && COM_EraDuelPair.CanReceive(Single("duelTargets"));
            if (trigger is "zin_act_male" or "zin_act_futanari")
                return Pair("duelSource", "duelTargets") && HasPenis("duelSource") && Has("duelTargets", "vagina");
            return Defined("duelTargets");
        }
        if (card is 59710 or 59711 or 79701 or 79703 or 79704 or 79705) return Defined("duelTargets");
        if (card is 59870 or 59871 or 59872 or 59873 or 79921 or 79922 or 79923 or 79924 or 79926 or 79927) return Defined("duelTargets");
        if (card is 39860 or 39861 or 39862 or 39863 or 59836 or 79810) return Defined("duelTargets");
        if (card is 59833)
        {
            if (trigger is "drain" or "drain_mega")
                return Pair("duelTargets", "duelOwner") && HasPenis("duelOwner");
            if (trigger is "transform" or "transform_mega")
                return Pair("duelTargets", "duelOwner") && HasPenis("duelOwner") && Has("duelTargets", "vagina");
        }
        if (card is 59834)
        {
            if (trigger is "heal_oral")
                return Pair("duelTargets", "duelOwner") && HasPenis("duelOwner");
            if (trigger is "heal_caress")
                return Pair("duelTargets", "duelOwner");
        }
        if (card is 59835 or 159837)
            return Pair("duelTargets", "duelOwner") && HasPenis("duelOwner") && Has("duelTargets", "vagina");
        if (card is 59837)
        {
            if (trigger is "harem_monster")
                return Pair("duelTargets", "duelOwner") && HasPenis("duelOwner") && Has("duelTargets", "vagina");
            if (trigger is "harem_duelist")
                return Pair("duelOpponent", "duelOwner") && HasPenis("duelOwner") && Has("duelOpponent", "vagina");
        }
        if (card is 79812 or 79813)
        {
            if (trigger is "boost_sex" or "capture_sex" or "capture_sex_mega" or "harvest_sex" or "harvest_sex_mega")
                return Pair("duelTargets", "duelOwner") && HasPenis("duelOwner") && Has("duelTargets", "vagina");
            return Defined("duelTargets");
        }
        if (card is 99630)
            return trigger == "ray_duelist" ? Defined("duelOpponent") : Defined("duelTargets");
        if (card is 8006 or 8007 or 55551 or 55552)
            return trigger is "gen_master" or "caress_master" ? Defined("duelOwner") : Defined("duelTargets");
        if (card is 39601 or 39602 or 39603 or 39604 or 39605)
            return Defined("duelTargets");
        if (card == 79880) return Pair("duelOwner", "duelTargets");
        if (card == 79881) return Defined("duelOwner");
        if (card == 79882) return Defined("duelOpponent");
        if (card == 79883) return trigger == "no_target" ? Defined("duelOwner") : Pair("duelOwner", "duelOpponent");
        if (card is 139547 or 139548 or 139549) return Defined("duelOwner");
        if (card == 59450 && trigger is "kantai_start" or "kantai_tick" or "kantai_complete" or "kantai_birth" or "kantai_emergency" or "kantai_cancel" or "kantai_fail")
            return Defined("duelTargets");
        if (card == 179450 && trigger is "player_start" or "player_tick" or "player_complete" or "player_birth" or "player_cancel")
            return Defined("duelOwner");
        if (card == 59451) return trigger == "kiss_player" ? Defined("duelOwner") : Defined("duelTargets");
        if (card == 99452 && trigger is "player_damaged" or "player_defeated") return Defined("duelOwner");
        if (card is >= 59570 and <= 59574)
        {
            if (card == 59573) return Defined("duelTargets");
            if (!Pair("duelSource", "duelTargets")) return false;
            if (trigger == "prank_m")
                return HasPenis("duelTargets") && (card != 59570 || Has("duelSource", "vagina"));
            return card switch
            {
                59571 => Has("duelTargets", "vagina"),
                59572 => Has("duelTargets", "clit") && Has("duelTargets", "vagina"),
                59574 => Has("duelTargets", "breast"),
                _ => true
            };
        }
        if (card is 39952 or 39953 or 39954 or 39955 or 39956) return Defined("duelTargets");
        if (card == 79798) return Pair("duelOwner", "duelTargets") && HasPenis("duelOwner") && Has("duelTargets", "vagina");
        if (card == 59670 && trigger == "ride")
            return Pair("duelTargets", "duelOwner") && Has("duelTargets", "vagina") && HasPenis("duelOwner");
        if (card == 59678)
        {
            if (trigger == "breast") return Pair("duelTargets", "duelOwner") && Has("duelTargets", "breast") && HasPenis("duelOwner");
            return Pair("duelTargets", "duelOwner") && HasPenis("duelOwner");
        }
        if (card == 79736)
            return trigger == "feast_female" ? Defined("duelTargets") : Defined("duelOwner");
        if (card is 24070 or 24071 or 24072 or 52004 or 52005 or 52113 or 52114
            or 27100 or 27106 or 32407 or 33005 or 35252 or 36102 or 120021 or 120023)
            return Defined("duelTargets");
        if (card is 28060 or 28061)
            return trigger == "torture_opponent" ? Defined("duelOpponent") : Defined("duelTargets");
        if (card is 28062 or 28063)
            return Defined("duelOpponent");
        if (card is 51651 or 51652)
            return trigger switch
            {
                "squat_owner" => Defined("duelOwner"),
                "squat_opponent" => Defined("duelOpponent"),
                _ => Defined("duelTargets")
            };
        if (card == 179813) return Defined("duelTargets");
        bool NonMale(string key) => MistEra.Duels.EraDuelRoster.ExactGender(Single(key)) is "Female" or "Futanari";
        if (card == 79884) return Defined("duelOpponent") && (trigger != "room" || Has("duelOpponent", "anus"));
        if (card == 99631) return trigger == "convert_solo"
            ? Defined("duelTargets") && Has("duelTargets", "vagina")
            : Pair("duelTargets", "duelOwner") && HasPenis("duelOwner") && Has("duelTargets", "vagina");
        if (card == 199631)
        {
            if (trigger == "directSolo") return Defined("duelOwner") && Has("duelOwner", "vagina");
            if (!Pair("duelOwner", "duelOpponent")) return false;
            return trigger switch
            {
                "endPhase" => Has("duelOwner", "mouth") && Has("duelOpponent", "mouth"),
                "battle" => Has("duelOwner", "mouth") && HasPenis("duelOpponent"),
                "direct" or "directRide" => Has("duelOwner", "vagina") && HasPenis("duelOpponent"),
                _ => false
            };
        }
        if (card == 99730)
        {
            if (!NonMale("duelTargets")) return false;
            if (trigger == "flip") return Defined("duelTargets");
            if (!Pair("duelTargets", "duelOwner") || !HasPenis("duelOwner")) return false;
            return trigger switch
            {
                "take_oral" => Has("duelTargets", "mouth"),
                "take_breast" => Has("duelTargets", "breast") && Has("duelTargets", "arm"),
                "take_ride" => Has("duelTargets", "vagina"),
                _ => false
            };
        }
        if (IsMindControlCommand(card))
        {
            if (card is not (79846 or 79847) && !NonMale("duelOwner")) return false;
            if (card <= 79847)
            {
                if (!Defined("duelOwner")) return false;
                return card switch
                {
                    79843 => Has("duelOwner", "breast"),
                    79844 => Has("duelOwner", "clit"),
                    79845 => Has("duelOwner", "vagina"),
                    79846 => Has("duelOwner", "anus"),
                    79847 => Has("duelOwner", "mouth"),
                    _ => true
                };
            }
            if (!Pair("duelOwner", "duelOpponent") || !HasPenis("duelOpponent")) return false;
            return card switch
            {
                79848 => Has("duelOwner", "head") && Has("duelOpponent", "lower"),
                79853 => Has("duelOwner", "clit"),
                79854 => Has("duelOwner", "arm"),
                79855 => Has("duelOwner", "mouth"),
                79857 => Has("duelOwner", "breast") && Has("duelOwner", "arm"),
                _ => false
            };
        }
        if (card == 79850) return Pair("duelOwner", "duelOpponent") && HasPenis("duelOwner") && Has("duelOpponent", "vagina");
        if (card == 79885) return trigger == "contaminate" ? Defined("duelOwner")
            : Pair("duelOwner", "duelOpponent") && Defined("duelOpponent");
        if (card is >= 39551 and <= 39553 or 199551) return Defined("duelTargets");
        if (card == 99550)
            return Defined("duelOpponent") && (trigger == "wind" ||
                MistEra.Duels.EraDuelRoster.ExactGender(Single("duelOpponent")) != "Male"
                && Single("duelOpponent").Body?.HasBodyTag("anus") == true);
        if (card is 59554 or 79551)
        {
            var recipient = trigger.EndsWith("_opponent", StringComparison.Ordinal) ? "duelOpponent" : "duelTargets";
            if (card == 59554 && trigger is "stage8" or "stage8_opponent")
                return CanApplyPilicaStageEight(Single("duelSource"), Single(recipient), roster);
            if (card == 59554 && trigger is "stage2" or "stage2_opponent" or "stage6" or "stage6_opponent"
                or "stage9" or "stage9_opponent")
                return Pair("duelSource", recipient) && (trigger.StartsWith("stage2", StringComparison.Ordinal) ||
                    Single(recipient).Body?.HasBodyTag("anus") == true &&
                    Single("duelSource").Body?.HasBodyTag("arm") == true);
            return Defined(recipient);
        }
        if (card is 39550 or 39669 or 59560 or 39682 or 79702 or 99710 or 79920) return Defined("duelTargets");
        // Generic material pairs are reported under card 0 regardless of the cards used.
        if (card == 0 && trigger is ("mat_generic_mf" or "mat_generic_ff" or "mat_generic_mm" or "mat_aluber_ecclesia_slave"))
            return Pair("duelSource", "duelTargets");
        if (card == 0 && trigger is ("mat_catharsister_elistella" or "mat_catharsister_sophirene"))
            return Defined("duelSource") || Defined("duelTargets");
        if (card == 0 && trigger == "mat_catharsister_marfas")
            return Defined("duelSource") || Defined("matSister0") || Defined("matSister1")
                || Defined("matSister2") || Defined("matSister3");
        if (card == 0 && trigger is "arousal_set" or "aphrodisiac_counter" or "obtain_card")
            return Defined("duelTargets");
        if (card == 39913 && trigger == "avatar")
            return Defined("duelSource") && Defined("duelOpponent");
        if (card is >= 79640 and <= 79644 or 99700) return Defined("duelOpponent");
        if (trigger is "slime_birth" or "slime_seedbed" or "slime_shield" or "sugar_drug")
            return Defined("duelTargets");
        if (card is >= 39710 and <= 39716 or 39823 or 59500 or 99811 or 99813)
        {
            if (card == 39710 && trigger == "breast_grope")
                return Pair("duelSource", "duelTargets") && Has("duelSource", "arm") && Has("duelTargets", "breast");
            if (card == 39712 && trigger == "caress")
                return Pair("duelSource", "duelTargets") && COM_EraDuelPair.CanReceive(Single("duelTargets"));
            if (card == 39713 && trigger == "raye_service_f")
                return Pair("duelSource", "duelTargets") && COM_EraDuelPair.CanReceive(Single("duelTargets"));
            if (card == 39713 && trigger == "raye_service_p")
                return Pair("duelSource", "duelTargets") && Has("duelSource", "mouth") && HasPenis("duelTargets");
            if (card == 39714 && trigger == "roze_birth")
                return Pair("duelSource", "duelTargets") && Defined("duelSource");
            if (card is 39711 or 39715 or 39716 or 39823 or 59500 or 99811 or 99813
                || (card == 39713 && trigger == "raye_shield"))
                return Defined("duelTargets");
            return false;
        }
        if (card is 39760 or >= 59760 and <= 59762 or 79760 or 79761 or 99760 or 99761)
            return Defined("duelTargets");
        if (card == 39703)
            return (Pair("duelSource", "duelTargets") && HasPenis("duelSource") && Has("duelTargets", "vagina")) || Defined("duelTargets");
        if (card == 39705)
            return Pair("duelTargets", "duelSource") && Has("duelTargets", "mouth") && HasPenis("duelSource");
        if (card is 39700 or 39702 or 39706 or 39707 or 59701 or 59704 or 79770 or 99703 || (card == 99831 && trigger == "tentacle_wall"))
            return Defined("duelTargets");
        if (card is 39930 or 39931 or >= 59930 and <= 59932 or 79940 or 79941 or 99830 or 199700
            || (card == 99831 && trigger == "wall_owner")) return Defined("duelOwner");
        if (card is 39650 or 39651 or 39652 or 39653 or 59650 or 59651 or 59652 or 59655 or 66676 or 79651 or 79652 or 79653)
        {
            if (card == 39651 && trigger == "heal_master")
                return Pair("duelOwner", "duelTargets") && HasPenis("duelOwner") && Has("duelTargets", "vagina");
            if (card == 39651 && trigger == "capture")
                return Pair("duelTargets", "duelSource") && HasPenis("duelSource")
                    && Has("duelTargets", "breast") && Has("duelTargets", "arm");
            if (card == 59652 && trigger == "attach")
                return Pair("duelTargets", "duelSource") && HasPenis("duelSource") && Has("duelTargets", "vagina");
            if (card == 79651 && trigger == "den")
                return Pair("duelSource", "duelOpponent") && HasPenis("duelSource") && Has("duelOpponent", "vagina");
            if ((card == 39652 && trigger is "train" or "reaction")
                || (card == 59650 && trigger is "summon" or "stench")
                || (card == 59652 && trigger == "birth")
                || (card == 59655 && trigger is "summon" or "attach" or "reaction")
                || (card == 66676 && trigger is "summon" or "levelTwo" or "synchro")
                || (card == 79653 && trigger is "rope" or "shield" or "recover" or "reaction"))
                return Defined("duelTargets");
            if (card == 39653 && trigger == "stop")
                return Defined("duelTargets");
            return Pair("duelSource", "duelTargets") && HasPenis("duelSource")
                && (card == 39650 && trigger == "weaken"
                    ? Has("duelTargets", "mouth")
                    : (card is 59650 or 59652 && trigger is "equip" or "attack" or "boost")
                        ? Has("duelTargets", "vagina")
                        : (Has("duelTargets", "vagina") || Has("duelTargets", "anus")));
        }
        if (card is 39770 or 39771 or 39772 or 39774 or 39775 or 39776 or 59774 or 59775 or 79775 or 79777 or 99770 or 99771)
        {
            if (card is 39770 or 39772) return Defined("duelTargets") &&
                COM_EraDuelPair.CanReceive(Single("duelTargets"), card == 39770 ? "CV" : "CVABM");
            if (card is 39771 or 39776 or 79775 or 79777 or 99771) return Defined("duelTargets");
            if (card == 39774) return Pair("duelSource", "duelOwner") && COM_EraDuelPair.CanReceive(Single("duelSource"));
            if (card == 59774) return Pair("duelSource", "duelOwner") &&
                (Has("duelSource", "mouth") && Has("duelOwner", "mouth") || HasPenis("duelOwner") &&
                    (Has("duelSource", "mouth") || Has("duelSource", "vagina") || Has("duelSource", "breast") && Has("duelSource", "arm")));
            if (card == 39775) return Pair("duelSource", "duelOwner") && HasPenis("duelOwner")
                && (Has("duelSource", "mouth") || Has("duelSource", "vagina"));
            if (card == 59775 && trigger == "endPhase_pet") return Pair("duelSource", "duelTargets") && HasPenis("duelTargets") && Has("duelSource", "arm");
            if (card == 59775 && trigger == "endPhase_master") return Pair("duelSource", "duelOwner") && HasPenis("duelOwner") && Has("duelSource", "mouth");
            if (card == 99770 && trigger == "negate")
                return (Pair("duelSource", "duelTargets") && HasPenis("duelSource")) || Defined("duelTargets");
            return false;
        }
        if (card is 39630 or 39633 or 39634 or 59740 or 79779)
        {
            if (card == 39630 && trigger == "equip")
                return Pair("duelSource", "duelTargets") && HasPenis("duelTargets")
                    && (Has("duelSource", "mouth") || Has("duelSource", "breast") && Has("duelSource", "arm"));
            if ((card, trigger) is (39633, "place") or (39634, "seed"))
                return Pair("duelSource", "duelTargets") && HasPenis("duelTargets") && Has("duelSource", "vagina");
            if (card == 59740 && trigger == "reaction")
                return Pair("duelSource", "duelTargets") && COM_EraDuelPair.CanReceive(Single("duelTargets"));
            if (card is 39633 or 39634 && trigger == "birth")
                return Defined("duelTargets");
            if (card == 79779 && trigger == "feed")
                return Defined("duelTargets") && Has("duelTargets", "vagina");
            return false;
        }
        if (card is 59781 or 59782 or 59784)
        {
            if (card == 59784 && trigger == "summon")
                return Pair("duelSource", "duelTargets") && HasPenis("duelSource") && Has("duelTargets", "vagina");
            return Defined("duelTargets");
        }
        if (card is 59790 or 59791 or 59792 or 59793 or 59794 or 59795 or 79693)
        {
            if (card is 59790 or 59793 or 79693 || card == 59794 && trigger == "replace"
                || card == 59795 && trigger == "summon")
            {
                return Defined("duelTargets") && Single("duelTargets")?.Body != null;
            }
            if (card == 59791 && trigger == "milk")
                return Pair("duelSource", "duelTargets") && HasPenis("duelTargets") && Has("duelSource", "vagina");
            if (card is 59791 or 59794 && trigger == "endPhase")
                return Defined("duelTargets") && Has("duelTargets", "vagina") && Has("duelTargets", "arm");
            if (card is 59792 or 59795 && trigger == "endPhase")
                return Defined("duelSource") || Pair("duelSource", "duelOwner");
            return Defined("duelTargets");
        }
        if (card is 42501 or 42502 or 42503 or 42505 or 42506 or 42507)
            return trigger is "light" or "serve" && Pair("duelOwner", "duelTargets") && HasPenis("duelOwner")
                && (trigger == "serve" && card is 42501 or 42502 or 42506
                    ? Has("duelTargets", "mouth")
                    : Has("duelTargets", "vagina") || card == 42505 && trigger == "serve" && (Has("duelTargets", "anus") || Has("duelTargets", "mouth")));
        if (card is 59530 or 59532 or 59535 or 79530)
        {
            if (card == 59535 && trigger == "heal")
                return Defined("duelOwner") || Defined("duelOpponent");
            if (card == 79530 && trigger is "pulsate" or "reaction")
                return Defined("duelTargets");
            return Defined("duelOpponent");
        }
        if (card is >= 51961 and <= 51965)
            return trigger == "equip" && Pair("duelOwner", "duelTargets") && HasPenis("duelOwner")
                && Has("duelTargets", card switch { 51961 => "mouth", 51964 => "feet", 51965 => "vagina", _ => "arm" });
        if (card == 99674)
            return trigger is "bonus_heads" or "bonus_tails" && Pair("duelOwner", "duelTargets");
        if (card is 59596 or 79545 or 79546 && trigger == "train")
            return Pair("duelOwner", "duelTargets");
        if (card is >= 79720 and <= 79727)
        {
            if ((card == 79720 && trigger == "ex_sex") || card is 79721 or 79724)
                return Pair("duelOwner", "duelTargets") && Has("duelTargets", "vagina")
                    && (HasPenis("duelOwner") || Has("duelOwner", "arm"));
            if (card == 79725 && trigger == "male_sex")
                return Pair("duelSource", "duelTargets") && HasPenis("duelSource")
                    && (Has("duelTargets", "vagina") || Has("duelTargets", "mouth")
                        || (Has("duelTargets", "breast") && Has("duelTargets", "arm")));
            if ((card == 79723 && trigger == "drink") || (card == 79726 && trigger == "fansite"))
                return Defined("duelOwner");
            if (card == 79720 && trigger == "intro")
                return Defined("duelTargets") || Defined("duelSource");
            return Defined("duelTargets");
        }
        if (card == 59647 && trigger == "phantom")
            return Defined("duelOpponent");
        if ((card == 79695 && trigger is "channel_kisikil" or "channel_lilla" or "channel_captive")
            || (card == 79697 && trigger is "abduct" or "dump")
            || (card == 99697 && trigger == "tempt"))
            return Defined("duelTargets");
        if (card is 39726 or 39727 or 39728 or 59725 or 59726 or 59727 or 79746 or 79747 or 79748 or 99635 or 99636 or 99637)
        {
            if (card == 99636 && trigger == "negate") return Defined("duelOwner");
            if ((card == 39726 && trigger == "summon") || card is 39727 or 39728 or 79747 or 99635)
                return Defined("duelTargets");
            if ((card is 39726 or 79748) && trigger == "activate")
                return Defined("duelTargets")
                    || (Pair("duelOwner", "duelTargets") && HasPenis("duelOwner") && Has("duelTargets", "vagina"));
            if ((card == 59725 && trigger == "activate") || (card == 59726 && trigger == "negate")
                || (card == 59727 && trigger == "activate"))
                return Pair("duelSource", "duelTargets");
            if ((card == 59726 && trigger == "activate") || (card == 59727 && trigger == "turnend"))
                return Pair("duelOwner", "duelTargets") && HasPenis("duelOwner")
                    && (Has("duelTargets", "vagina") || Has("duelTargets", "mouth"));
            return Pair("duelOwner", "duelTargets") && HasPenis("duelOwner") && Has("duelTargets", "vagina");
        }
        if (card is >= 39785 and <= 39791 or 79690 or 79691 or 99690 or 99691)
        {
            if (card is >= 39785 and <= 39791 && trigger == "summon_self")
                return Defined("duelTargets");
            if ((card is >= 39785 and <= 39791 && trigger == "summon_other")
                || (card == 39785 && trigger == "recruit"))
                return Pair("duelOwner", "duelTargets")
                    && ((HasPenis("duelOwner") && (Has("duelTargets", "vagina") || Has("duelTargets", "anus") || Has("duelTargets", "mouth")))
                        || COM_EraDuelPair.CanReceive(Single("duelTargets")));
            if ((card is >= 39785 and <= 39791 && trigger == "feed")
                || (card == 79691 && trigger == "reward"))
                return Pair("duelTargets", "duelOwner") && Has("duelTargets", "mouth") && HasPenis("duelOwner");
            if (card == 79690 && trigger == "service")
                return Pair("duelTargets", "duelOwner") && Has("duelTargets", "vagina") && HasPenis("duelOwner");
            if (card == 99690 && trigger == "punish")
                return Pair("duelOwner", "duelTargets")
                    && ((HasPenis("duelOwner") && Has("duelTargets", "vagina"))
                        || COM_EraDuelPair.CanReceive(Single("duelTargets")));
            if (card == 99691 && trigger == "greeting")
                return Pair("duelTargets", "duelOwner") && HasPenis("duelOwner")
                    && (Has("duelTargets", "mouth") || (Has("duelTargets", "breast") && Has("duelTargets", "arm")));
            return false;
        }
        if (card is 39222 or 39614 or 79606 or 79608 or 99605 or 99607 or 99610)
            return Defined("duelOpponent");
        if (card is 139614 or 79490 or 79613)
            return Defined("duelOwner");
        if (card is 39600 or 39613 or 79549 or 79600 or 79603 or 79604 or 79605 or 79607 or 79611 or 79612
            or 79614 or 79616 or 79618 or 79630 or 79631 or 79650 or 79655 or 199602 or 99604 or 99620 or 99650)
            return card == 39613 && trigger == "reveal" ? true : Defined("duelTargets");
        if (card == 99655)
            return trigger == "place_hole" ? Defined("duelTargets")
                : Pair("duelSource", "duelTargets") && HasPenis("duelSource") && Has("duelTargets", "vagina");
        if (card is 79601 or 79620)
            return Pair("duelSource", "duelTargets") && HasPenis("duelSource") && Has("duelTargets", "vagina");
        if (card == 79602)
            return Pair("duelSource", "duelTargets") && Has("duelSource", "mouth") && Has("duelTargets", "mouth");
        if (card == 99608)
            return Pair("duelSource", "duelTargets");
        if (card is 79491 or 79520 or 79621)
            return Pair("duelOwner", "duelOpponent");
        if (card is 79609 or 79610 or 79672)
            return Pair("duelOwner", "duelTargets") && HasPenis("duelOwner") && Has("duelTargets", "vagina");
        if (card is 179671 or 279671 or 379671)
            return Pair("duelOwner", "duelTargets") && HasPenis("duelOwner");
        if (card == 79673)
            return Pair("duelOwner", "duelTargets") && HasPenis("duelTargets");
        if (card == 39903 && trigger == "legatia") return Pair("duelTargets", "duelTrudea");
        if (card is >= 39901 and <= 39913 or >= 79891 and <= 79894 or 99665 or 99666)
            return Defined("duelTargets");
        return true;
    }

    static readonly string[] RelMarriage = { "relationship_marriage" };
    static readonly string[] RelCouple = { "relationship_couple" };
    static readonly string[] RelSlave = { "relationship_slave" };

    [Flags]
    enum OrcAction { None = 0, Solo = 1, Vaginal = 2, Anal = 4, Oral = 8, Full = 16, Double = 32 }

    // 39923's revival is carried out by a crowd under the Warboss's orders. Neither
    // the commander nor 79896 itself acts as a body for an anonymous group's AP.
    static OrcAction OrcActions(int card, string trigger, Character_Trainable source, Character_Trainable target,
        bool pair, bool definedTarget)
    {
        bool Has(string part) => target?.Body?.HasBodyTag(part) == true;
        if (card == 79896)
            return trigger is "capture" or "endPhase" && definedTarget && Has("vagina") ? OrcAction.Solo : OrcAction.None;
        if (card == 39923 && trigger == "revive") return definedTarget ? OrcAction.Solo : OrcAction.None;
        if (source == null || target == null || source.SocialIdentity == target.SocialIdentity) return OrcAction.None;
        bool active = pair && source.Body?.HasBodyTag("penis") == true;
        if (card == 39923 && trigger == "equip") return active && Has("vagina") ? OrcAction.Vaginal : OrcAction.None;
        var actions = definedTarget ? OrcAction.Solo : OrcAction.None;
        if (card == 39920 && trigger == "destroy")
        {
            if (active && source.Body.HasBodyTag("arm") && Has("mouth")) actions |= OrcAction.Oral;
            return actions;
        }
        if (trigger != "battle") return OrcAction.None;
        if (!active) return actions;
        if (Has("vagina")) actions |= OrcAction.Vaginal;
        if (Has("anus")) actions |= OrcAction.Anal;
        if (Has("vagina") && Has("anus")) actions |= OrcAction.Double;
        if (Has("vagina") && Has("anus") && Has("mouth") && source.Body.HasBodyTag("arm")) actions |= OrcAction.Full;
        return actions;
    }

    // Source line numbers are also the keys in EraOrc_Events_loc. A stage is a
    // single EROTIC_MOVE, each line a PRINTFORMW group. Each TEXTR is drawn once.
    static bool OrcNarration(int card, string trigger, int score, OrcAction actions, string name,
        Dictionary<string, List<string>> values, Func<int, int> roll, Func<string, string> localize)
    {
        int section = card;
        string Line(int n)
        {
            int id = section;
            // The four battle scripts match apart from the weapon and title.
            if (section == 39920 && trigger == "battle")
            {
                if (card is 39921 or 39922 && n is 242 or 247) { id = card; n -= 44; }
                if (card == 39923 && n is 242 or 247 or 253 or 255) { id = card; n += 96; }
            }
            return LocalizeDictionary.ExpandChoices(localize($"era_orc_{id}_{n}"), roll).Replace("$target$", name);
        }
        string Lines(int first, int last)
        {
            string line = Line(first);
            for (int i = first + 1; i <= last; i++) line += "\n" + Line(i);
            return line;
        }
        bool enabled = false;
        void Stage(int stage, string action, string first, string second = null, string third = null)
        {
            enabled = true;
            values["orcAction" + stage] = new List<string> { action };
            values[$"orcLine{stage}_1"] = new List<string> { first };
            if (second != null) values[$"orcLine{stage}_2"] = new List<string> { second };
            if (third != null) values[$"orcLine{stage}_3"] = new List<string> { third };
            values["orcCount" + stage] = new List<string> { third != null ? "3" : second != null ? "2" : "1" };
        }
        bool Can(OrcAction action) => (actions & action) != 0;
        if (trigger == "capture") Stage(1, "group", Line(205));
        else if (trigger == "endPhase")
        {
            string first = Line(230 + 3 * roll(10));
            string next = roll(10) switch
            {
                0 => Line(262), 1 => Line(265), 2 => Lines(268, 269), 3 => Line(272), 4 => Line(275),
                5 => Line(278), 6 => Line(281), 7 => Lines(284, 285), 8 => Line(288), _ => Lines(291, 292)
            };
            Stage(1, "group", first + "\n" + next, Line(299 + 4 * roll(10)));
        }
        else if (trigger == "equip") Stage(1, "v", Lines(299, 300));
        else if (trigger == "revive")
        {
            string intro = Lines(214, 215) + "\n";
            for (int i = 1; i <= 4; i++) Stage(i, "crowd", (i == 1 ? intro : "") + Line(220 + 3 * roll(10)));
            int close = 255 + 5 * roll(3);
            Stage(5, "expose", Lines(close, close + 2));
        }
        else if (trigger == "destroy")
        {
            if (score < 7)
            {
                if (!Can(OrcAction.Solo)) return false;
                int line = 169 + 5 * roll(3);
                Stage(1, "restrain", Lines(line, line + 1));
            }
            else
            {
                int choice = roll(3);
                if (choice == 1 && Can(OrcAction.Oral)) Stage(1, "oral", Lines(195, 198));
                if (choice == 0 && Can(OrcAction.Solo)) Stage(1, "restrain", Lines(188, 190));
                if (choice == 2 && Can(OrcAction.Solo))
                {
                    Stage(1, "restrain", Lines(203, 205) + "\n" + Line(207));
                    values["orcAfter"] = new List<string> { "1" };
                    values["orcLine2_1"] = new List<string> { Line(210) };
                }
            }
        }
        else if (trigger == "battle")
        {
            section = 39920;
            bool high = score >= 7;
            if (Can(OrcAction.Solo))
            {
                int opening = roll(3);
                if (high)
                {
                    int start = 364 + 6 * opening;
                    Stage(1, "expose", Line(start), Lines(start + 1, start + 2));
                }
                else if (opening == 0) Stage(1, "restrain", Line(241), Lines(242, 243));
                else Stage(1, "restrain", opening == 1 ? Lines(247, 249) : Lines(253, 255));
            }
            if (Can(OrcAction.Vaginal))
            {
                int intro = roll(3);
                if (high)
                {
                    int first = 386 + 6 * intro;
                    Stage(2, "v", Line(first), Line(first + 1), Line(first + 2));
                }
                else if (intro == 0) Stage(2, "v", Lines(262, 263), Line(264), Line(265));
                else if (intro == 1) Stage(2, "v", Line(269), Lines(270, 271), Line(272));
                else Stage(2, "v", Lines(276, 279));
            }
            // L284–353 / L404–472. Four independent action and text draws.
            // Never re-roll an ineligible move into a different action.
            if ((actions & ~OrcAction.Solo) != 0)
                for (int i = 3; i <= 6; i++)
                {
                    var move = roll(4) switch { 0 => OrcAction.Vaginal, 1 => OrcAction.Full, 2 => OrcAction.Double, _ => OrcAction.Anal };
                    if (!Can(move)) continue;
                    int n = roll(10);
                    int start = (high ? 407 : 287) + 2 * n + (n >= 6 ? 1 : 0) + (n >= 8 ? 1 : 0);
                    string line = n is 5 or 7 ? Lines(start, start + 1) : Line(start);
                    Stage(i, move switch { OrcAction.Vaginal => "v", OrcAction.Full => "full", OrcAction.Double => "double", _ => "a" },
                        line + "\n" + Line((high ? 431 : 312) + 3 * roll(10)));
                }
            if (Can(OrcAction.Solo)) Stage(7, "expose", high ? Lines(473, 475) : Lines(354, 355));
        }
        return enabled;
    }

    static void PrepareArgostarsTrain(Dictionary<string, List<Character_Trainable>> scopes,
        Dictionary<string, List<string>> values)
    {
        var owner = scopes.TryGetValue("duelOwner", out var os) && os?.Count == 1 ? os[0] : null;
        var athlete = scopes.TryGetValue("duelTargets", out var ts) && ts?.Count == 1 ? ts[0] : null;
        if (owner == null || athlete == null) return;

        var rel = athlete.Relationships?.PeekRelationshipWith(owner);
        float goodwill = rel?.Friendliness_Raw ?? 0f;
        int subMark = athlete.GetEraMark(EraMark.Submission, rel);
        int painMark = athlete.GetEraMark(EraMark.Pain, rel);
        int desire = athlete.GetEraABL(Character_Trainable.EraABL.Desire, owner);
        int service = athlete.GetEraABL(Character_Trainable.EraABL.Service, owner);
        int exposure = athlete.GetEraABL(Character_Trainable.EraABL.Exposure, owner);
        int mastAddict = athlete.GetEraABL(Character_Trainable.EraABL.Masturbation, owner);
        int masochism = athlete.GetEraABL(Character_Trainable.EraABL.Masochism, owner);
        int mSens = athlete.GetSkillLevel("skill_sensitivity_M");
        int aSens = athlete.GetSkillLevel("skill_sensitivity_A");
        int vSens = athlete.GetSkillLevel("skill_sensitivity_V");

        bool ownerPenis = owner.Body?.HasBodyTag("penis") == true;
        bool hasV = athlete.Body?.HasBodyTag("vagina") == true;
        bool hasA = athlete.Body?.HasBodyTag("anus") == true;
        bool vVirgin = hasV && EventUtility.IsVirginAt(athlete, "vagina");
        bool canV = hasV && !vVirgin;
        bool canA = hasA && aSens >= 4;
        bool affection = rel?.HasRelationshipType(RelMarriage) == true
            || (rel?.HasRelationshipType(RelCouple) == true && goodwill >= 3000f);
        bool love = affection || rel?.HasRelationshipType(RelCouple) == true;
        bool submitted = rel?.HasRelationshipType(RelSlave) == true || (subMark >= 3 && rel?.HasPermission_Intimacy_High() == true);
        bool pureLove = love || (!submitted && goodwill > 1500f && painMark == 0);
        bool consensual = subMark >= 2 || pureLove || submitted;

        void Set(string k, string v) => values[k] = new List<string> { v };
        Set("argoOwnerPenis", ownerPenis ? "1" : "0");
        Set("argoPureLove", pureLove ? "1" : "0");
        Set("argoConsensual", consensual ? "1" : "0");
        Set("argoPenisInsert", ownerPenis && (submitted || pureLove) ? "1" : "0");
        Set("argoCanDual", canV && canA && submitted && ownerPenis ? "1" : "0");
        Set("argoCanKiss", !pureLove && mSens >= 1 && service >= 1 ? "1" : "0");
        Set("argoMastAddict", mastAddict >= 1 ? "1" : "0");

        string opening = affection ? "affection"
            : love ? "love"
            : submitted && goodwill >= 10000f ? "submitted_high"
            : submitted ? "submitted"
            : subMark >= 3 ? "sub3"
            : subMark == 2 ? "sub2"
            : subMark == 1 ? "sub1" : "none";
        Set("argoOpening", opening);
        Set("argoPreMenu", pureLove && affection ? "affection" : pureLove ? "pure" : "default");

        Set("argoM0Beg", subMark >= 3 && desire >= 3 ? "1" : "0");
        Set("argoM0Hole", !canV && !canA ? "breast" : aSens > vSens ? "anal" : "vaginal");
        Set("argoM10Branch", pureLove ? "pure" : submitted && service >= 4 ? "sub_high" : submitted ? "submitted" : service >= 1 || mSens >= 1 ? "used" : "none");
        Set("argoM11Branch", affection ? "affection" : pureLove ? "pure" : submitted ? "submitted" : service >= 2 || mSens >= 2 ? "used" : "none");
        Set("argoM20Branch", submitted && exposure >= 4 ? "sub_exp" : submitted ? "submitted" : "none");
        Set("argoM21Branch", submitted && masochism >= 5 ? "masochist5" : submitted && masochism >= 4 ? "masochist4" : submitted ? "submitted" : "none");
        Set("argoM30Branch", affection ? "affection" : love && goodwill >= 3000f ? "love_high" : love ? "love" : "pure");
    }

    static bool IsMindControlCommand(int card) => card is >= 79840 and <= 79848 or 79853 or 79854 or 79855 or 79857;

    internal static int MindControlSegments(int intensity) => intensity switch
    {
        >= 500 => 5, >= 300 => 4, >= 200 => 3, >= 100 => 2, > 0 => 1, _ => 0
    };

    static int MindControlRank(int card, Character_Trainable actor, Character_Trainable partner) => card switch
    {
        79840 => actor.GetEraABL(Character_Trainable.EraABL.Exposure, partner),
        79841 => actor.GetEraABL(Character_Trainable.EraABL.Desire, partner),
        79842 => actor.GetEraABL(Character_Trainable.EraABL.Masturbation, partner),
        79843 => actor.GetSkillLevel("skill_sensitivity_B"),
        79844 => actor.GetSkillLevel("skill_sensitivity_C"),
        79845 => actor.GetSkillLevel("skill_sensitivity_V"),
        79846 => actor.GetSkillLevel("skill_sensitivity_A"),
        79847 => actor.GetEraABL(Character_Trainable.EraABL.CumAddiction, partner),
        _ => actor.GetEraABL(Character_Trainable.EraABL.Obedience, partner)
    };

    // Reverse the ERA import bands using the acting body at command start.
    static void MindControlBust(int card, Character_Body body, Dictionary<string, List<string>> values)
    {
        string band = body?.Size_B?.ID switch
        {
            "trait_Size_B_AAA" or "trait_Size_B_AA" => "-2",
            "trait_Size_B_A" or "trait_Size_B_B" => "-1",
            "trait_Size_B_C" or "trait_Size_B_D" => "0",
            "trait_Size_B_E" or "trait_Size_B_F" or "trait_Size_B_G" => "1",
            "trait_Size_B_H" => "2",
            "trait_Size_B_I" => "3",
            "trait_Size_B_J" => "4",
            _ => null
        };
        if (band == null) return;
        values["mcBust"] = new List<string> { band };
        if (band == "3" && card is 79841 or 79857)
            RollText(values, "mcBustSound", 2);
    }

    static void CommandNarration(int card, Character_Trainable commandUser, int commandRank,
        Dictionary<string, List<string>> appendStrings)
    {
        appendStrings["mcRank"] = new List<string> { Math.Min(5, commandRank).ToString() };
        if (card is 79841 or 79843 or 79857)
            MindControlBust(card, commandUser.Body, appendStrings);
        if ((card is 79840 or 79841 or 79844) && MistEra.Duels.EraDuelRoster.ExactGender(commandUser) == "Futanari")
            appendStrings["mcBody"] = new List<string> { "futa" };
        if (card == 79840 && commandRank < 3)
        {
            // 79840 L141–146. Pride and self-esteem belong to the represented duelist.
            var actor = commandUser.SocialIdentity;
            bool angry = actor.Relationships?.CurrentPride > PrideLevel.Low &&
                (actor.Stats.HasTrait("trait_SelfEsteem_high") || actor.Stats.HasTrait("trait_SelfEsteem_veryhigh"));
            string reaction = angry ? "angry" :
                (UnityEngine.Random.Range(0, 3) * 2 + UnityEngine.Random.Range(0, 2)).ToString();
            appendStrings["mcShame"] = new List<string> { reaction };
        }
        if (card == 79841)
        {
            RollText(appendStrings, "mcDance", 2);
            if (appendStrings["mcDance"][0] == "1") RollText(appendStrings, "mcHips", 8);
            RollText(appendStrings, "mcAppeal", 4);
        }
        if (card == 79845 && EventUtility.IsVirginAt(commandUser, "vagina"))
            appendStrings["mcVirgin"] = new List<string> { "1" };
        if (card == 79846)
            appendStrings["mcAnal"] = new List<string> {
                commandUser.Skills.GetExperience("experience_sex_A") == 0 ? "first" :
                commandRank >= 3 ? "used" : "wince" };
        if (card == 79847 && commandRank == 3) RollText(appendStrings, "mcDrink", 2);
        if (card == 79847 && commandRank >= 5) RollText(appendStrings, "mcApproach", 2);
    }

    // S1-B1/S1-B2, Pulsate L639-707. Compare represented characters, not physical bodies or card owners.
    // Bit 0 identifies an ordinary captive; bit 1 confirms a counter actually landed (for either captive or Meshachrer).
    public static void PulsateCaptive(Dictionary<string, List<string>> values, int frame,
        Character_Trainable captive, Character_Trainable opponent)
    {
        if ((frame & 2) != 0) values["pulsateGain"] = new List<string> { "1" };
        if ((frame & 1) == 0) return;
        values["pulsateCaptive"] = new List<string> { "1" };
        if (captive != null && opponent != null && captive.SocialIdentity == opponent.SocialIdentity)
            values["pulsateMirror"] = new List<string> { "1" };
    }

    // S1-B2, 影牢の呪縛_特殊テキスト.ERB L36-153. Obedience level = granted permissions / 3 (0..3);
    // strength is positively/negatively modified by (goodwill + desire + fear + trust - badwill),
    // target masochism, obedience level, and owner technique/sadism, then soft-capped above 1000 (max 1900).
    public static void PulsateMeshachrerProfile(Character_Trainable target, Character_Trainable owner,
        out int obedience, out int strength, out string closing, out bool gain)
    {
        var identity = target?.SocialIdentity;
        var ownerId = owner?.SocialIdentity;
        int perms = identity != null && ownerId != null
            ? PermissionService.CountGrantedPermissions(identity, ownerId)
            : 0;
        obedience = Math.Clamp(perms / 3, 0, 3);

        int val = 50;
        var rel = identity != null && ownerId != null ? identity.Relationships?.PeekRelationshipWith(ownerId) : null;
        if (rel != null)
        {
            float mood = (rel.Goodwill + rel.Desire + rel.Fear + rel.Trust - rel.Badwill) / 4f;
            val += Math.Clamp((int)Math.Round(mood), -100, 350);
        }
        int SafeSkillLevel(Character_Trainable c, string id) =>
            c != null && scr_System_Serializer.current != null ? c.GetSkillLevel(id) : 0;

        if (identity != null)
        {
            val += Math.Clamp(SafeSkillLevel(identity, "skill_sexSkill_maso"), 0, 10) * 50;
            if (identity.Stats?.HasTrait("trait_Singular_Masochist") == true) val += 100;
        }
        if (ownerId != null)
        {
            val += Math.Clamp(SafeSkillLevel(ownerId, "skill_sexSkill_service"), 0, 10) * 50;
            val += Math.Clamp(SafeSkillLevel(ownerId, "skill_sexSkill_sado"), 0, 10) * 25;
        }
        if (obedience > 0) val = val * (10 + obedience * 3) / 10;
        if (ownerId?.Stats?.HasTrait("trait_Singular_Sadist") == true) val *= 2;

        val = Math.Clamp(val, 50, 10000);
        if (val >= 1000) val = 900 + (val / 10);
        strength = val;

        switch (obedience)
        {
            case 3:
                if (strength >= 1200) { closing = "3_hi"; gain = true; }
                else if (strength >= 800) { closing = "3_mid"; gain = true; }
                else if (strength >= 400) { closing = "3_low"; gain = false; }
                else { closing = "3_min"; gain = false; }
                break;
            case 2:
                if (strength >= 1000) { closing = "2_hi"; gain = true; }
                else if (strength >= 500) { closing = "2_mid"; gain = true; }
                else if (strength >= 250) { closing = "2_low"; gain = false; }
                else { closing = "2_min"; gain = false; }
                break;
            case 1:
                if (strength >= 600) { closing = "1_hi"; gain = true; }
                else if (strength >= 300) { closing = "1_mid"; gain = true; }
                else if (strength >= 150) { closing = "1_low"; gain = false; }
                else { closing = "1_min"; gain = false; }
                break;
            default:
                closing = "0";
                gain = true;
                break;
        }
    }

    // ShadDOLL >= 8000 damage trait loss on female targets:
    // 59530 [気丈] -> High pride drops to Medium; 59532 [痛みに強い] -> lose trait_PainSensitivity_insensitive;
    // 59535 [自制心] -> lose trait_Chastity_caring.
    internal static bool ApplyShadowTraitLoss(int card, Character_Trainable recipient, bool apply)
    {
        var identity = recipient?.SocialIdentity;
        if (identity == null) return false;
        bool female = scr_System_CentralControl.current != null && scr_System_Serializer.current != null
            ? (card == 59532
                ? MistEra.Duels.EraDuelRoster.ExactGender(recipient) is "Female" or "Futanari"
                : MistEra.Duels.EraDuelRoster.ExactGender(recipient) == "Female")
            : recipient.Appearance == Humanoid_GenderAppearance.Female;
        if (!female) return false;
        switch (card)
        {
            case 59530:
                if (identity.Relationships == null || identity.Relationships.CurrentPride != PrideLevel.High)
                    return false;
                if (apply) identity.Relationships.ReduceHighPrideToMedium();
                return true;
            case 59532:
                if (identity.Stats == null || !identity.Stats.HasTrait("trait_PainSensitivity_insensitive"))
                    return false;
                if (apply)
                {
                    var neutral = scr_System_Serializer.current?.MasterList?.Traits_Groups?.GetTraitByID("trait_PainSensitivity_default");
                    if (neutral != null) identity.Stats.AddTrait(neutral);
                    else
                    {
                        var cur = identity.Stats.Traits.Find(t => t != null && t.ID == "trait_PainSensitivity_insensitive");
                        if (cur != null) identity.Stats.RemoveTrait(cur);
                    }
                }
                return true;
            case 59535:
                if (identity.Stats == null || !identity.Stats.HasTrait("trait_Chastity_caring"))
                    return false;
                if (apply)
                {
                    var neutral = scr_System_Serializer.current?.MasterList?.Traits_Groups?.GetTraitByID("trait_Chastity_normal");
                    if (neutral != null) identity.Stats.AddTrait(neutral);
                    else
                    {
                        var cur = identity.Stats.Traits.Find(t => t != null && t.ID == "trait_Chastity_caring");
                        if (cur != null) identity.Stats.RemoveTrait(cur);
                    }
                }
                return true;
            default:
                return false;
        }
    }

    // S1-A follows the release ERBs. Keep raw damage for LP, dialogue and ShadowHistory.
    // Apply card-specific bounds before halving intensity for everyone and again for male recipients.
    static int ShadowIntensity(int card, int damage, bool male, bool master,
        Character_Trainable attacker, Character_Trainable recipient)
    {
        if (damage <= 0) return 0;
        switch (card)
        {
            case 59530:
            case 59535:
                damage = Math.Min(damage, 10000);
                break;
            case 59532:
                // Construct L243-244, 559. MASTER's Mercy bypasses both reductions. Fight Back skips the AP.
                if (master) return damage;
                // L322-327 resets only hits of 15000+ to 10000. Hits from 10001 through 14999 stand.
                if (damage >= 15000) damage = 10000;
                break;
            case 79530:
                // Pulsate L485-508. Only a duelist facing their own captured form gets the floor.
                // The attacking body and duelist have different physical IDs even for the same character.
                if (attacker != null && recipient != null && attacker.SocialIdentity == recipient.SocialIdentity)
                    damage = Math.Max(damage, 4000);
                break;
            default:
                return damage;
        }
        return damage / (male ? 4 : 2);
    }

    internal static bool SetToyRange(Dictionary<string, List<string>> values)
    {
        // T1. Both hosts count distinct face-up names. Preserve the common intensity thresholds
        // so 1-5 names yield 1/2/2/3/3 segments. The five finale actions have separate fixed budgets.
        if (!values.TryGetValue("duelCounters", out var counts) || counts?.Count != 1
            || !int.TryParse(counts[0], out int distinct) || distinct is < 1 or > 5) return false;
        SetActionRange(values, "toySegments", distinct * 50);
        return true;
    }

    static void SetActionRange(Dictionary<string, List<string>> values, string key, int intensity)
    {
        int segments = MindControlSegments(intensity);
        values[key] = new List<string> { segments.ToString(), "0" };
        values[key + "Repeat"] = new List<string> { (segments * 3).ToString() };
    }

    internal static int MindControlPayout(int card, int intensity, int rank) =>
        intensity * 10 * (card == 79842 ? Math.Min(5, rank) + 1 : 1);

    // A narration-only stub. Normal AP experience is independent of these ERB rank awards.
    internal static string MindControlBonusPreview(int card, int copies, bool climaxed)
        => copies < 3 ? null : card == 79847 && climaxed ? "2" : "1";

    // Pending fees are displayed only. No currency changes during the duel.
    static void PendingBroadcast(Dictionary<string, List<string>> values, int amount)
    {
        values["mcPayoutEnabled"] = new List<string> { "1" };
        values["duelPayout"] = new List<string> { amount.ToString(System.Globalization.CultureInfo.InvariantCulture) };
    }

    // JP COMMON.ERB's RECOVER_PERMIL uses a flat amount at normal recovery speed.
    // ModValue caps both bars independently at their current maximum.
    static void RecoverAfterKiss(Character_Trainable duelist)
    {
        duelist.Stats?.Stamina?.ModValue(500);
        duelist.Stats?.Energy?.ModValue(500);
    }

    // The primary AP, voluntary continuations and Channel recording are separate ERB calls.
    // Resolve each with a fresh segment budget, without advancing the duel RNG.
    internal static string MindControlContinuation(int card, int rank, bool climaxed, bool lustful)
    {
        if (card == 79842) return rank > 0 ? "mcSelf" : null;
        if (rank < 5) return null;
        return card switch
        {
            79840 => "mcSelf",
            79841 => "mcRide",
            >= 79843 and <= 79846 => climaxed ? "mcAgain" : null,
            79847 => climaxed ? "mcOral" : null,
            79848 => lustful ? "mcRide" : UnityEngine.Random.Range(0, 2) == 0 ? "mcSelf" : "mcOral",
            79853 => lustful ? "mcRide" : "mcSelf",
            79854 or 79855 or 79857 => lustful ? "mcDeep" : "mcSelf",
            _ => null
        };
    }

    // ERB grants birth experience on the resolved event, independently of the subsequent AP.
    public static (int expansion, int climax) SeedbedExperience() =>
        (UnityEngine.Random.Range(1, 3), UnityEngine.Random.Range(1, 4));

    // 199551 counts existing copies for the first action, then all attached copies for the ray.
    internal static int AnusphereSegments(string trigger, int copies)
    {
        if (copies <= 0) return 0;
        if (trigger is "burst" or "attack_burst") return copies == 1 ? 3 : copies == 2 ? 4 : 5;
        return copies == 1 ? 4 : 5;
    }

    internal static bool WindRaisesRank(int rank, int copies, bool first) =>
        first || rank == 0 || rank == 1 && copies >= 1 || rank == 2 && copies >= 2 ||
        rank == 3 && copies >= 5 || rank == 4 && copies >= 7 || rank == 5 && copies >= 9;

    // In the source the extra rounds depend only on the first action. The approved rank-3
    // substitute for the addiction trait is already met by everyone in the rank-5 branch.
    internal static int WindExtraRounds(int rank, int occurrences) =>
        rank < 5 ? 0 : occurrences == 0 ? 3 : occurrences + 5;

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
        var ownerRel = owner?.SocialIdentity != null
            ? host.SocialIdentity?.Relationships?.PeekRelationshipWith(owner.SocialIdentity) : null;
        bool fallen = ownerRel != null && host.GetEraMarkScore(ownerRel) >= 3;
        values["rogueFallen"] = new List<string> { fallen ? "1" : "0" };
        string bust = host.Body?.Size_B?.ID switch
        {
            "trait_Size_B_AAA" or "trait_Size_B_AA" or "trait_Size_B_A" or "trait_Size_B_B" => "small",
            "trait_Size_B_C" or "trait_Size_B_D" => "mid",
            _ => "large"
        };
        values["rogueBust"] = new List<string> { bust };
        bool hasPenis = owner?.Body?.HasBodyTag("penis") == true;
        bool pair = owner != null && owner.SocialIdentity != host.SocialIdentity;
        bool solo = IsDefined(host, roster);
        string oral = hasPenis ? "oral" : "lick";
        if (trigger == "capture") return hasPenis ? "penetrate" : "caress";
        if (trigger == "feast")
        {
            if (!values.TryGetValue("duelCounters", out var data) || data.Count == 0 || !int.TryParse(data[0], out int batch)) return "";
            int remaining = batch & 255;
            int total = (batch >> 8) & 255;
            bool masterPresent = (batch & 0x10000) != 0;
            values["rogueMasterPresent"] = new List<string> { masterPresent ? "1" : "0" };
            if (total == remaining) values["rogueFeastOpen"] = new List<string> { "1" };
            if (remaining == 1) values["rogueFeastClose"] = new List<string> { "1" };
            var key = owner ?? host;
            if (total == remaining) relics.Remove(key);
            var group = relics.GetValue(key, _ => new RelicsGroup());
            string pick = group.Pick(remaining, masterPresent, hasPenis, pair, solo);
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
        if (!scopes.TryGetValue("duelTargets", out var targets) || targets == null || targets.Count == 0 || targets[0] == null)
            return;
        var host = targets[0];
        bool solo = IsDefined(host, roster);
        values["plantHostDefined"] = new List<string> { solo ? "1" : "0" };
        if (trigger is "transform" or "battle")
        {
            int desire = host.GetEraABL(Character_Trainable.EraABL.Desire);
            values["kaikanjuDesireBand"] = new List<string> { desire <= 3 ? "low" : desire <= 5 ? "mid" : "high" };
        }
        if (trigger == "battle")
        {
            values["kaikanjuScene"] = new List<string> { "0_" + UnityEngine.Random.Range(0, 2) };
            string bust = host.Body?.Size_B?.ID switch
            {
                "trait_Size_B_AAA" or "trait_Size_B_AA" or "trait_Size_B_A" or "trait_Size_B_B" => "flat",
                "trait_Size_B_C" or "trait_Size_B_D" => "normal",
                "trait_Size_B_E" or "trait_Size_B_F" or "trait_Size_B_G" => "big",
                "trait_Size_B_H" => "huge",
                "trait_Size_B_I" => "gigantic",
                "trait_Size_B_J" => "lewd",
                _ => "normal"
            };
            values["kaikanjuBustBand"] = new List<string> { bust };
            return;
        }
        if (trigger is not ("capture" or "train" or "welcome" or "reward")) return;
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

    // 59791 L192–251. Commit both waits once. Only opening 0 draws a TEXTR phrase.
    static void PrimeraMilk(string source, string target, string master,
        Dictionary<string, List<string>> values, Func<int, int> roll, Func<string, string> localize)
    {
        if (string.IsNullOrEmpty(master)) master = localize("ed_59791_milk_master");
        values["primeraOpen"] = new List<string> { Line("open", 3) };
        // RAND:9 cannot reach CASE 9.
        values["primeraSpeech"] = new List<string> { Line("voice", 9) + "\n" + Line("end", 4) };

        string Line(string group, int count) => LocalizeDictionary.ExpandChoices(
            localize($"ed_59791_milk_{group}{roll(count)}"), roll)
            .Replace("$doer.firstname$", source)
            .Replace("$receiver.firstname$", target)
            .Replace("$master.firstname$", master);
    }

    // 59791 L152–179, 59794 L163–192. Draw the two RAND:3 groups separately,
    // then expand only the selected TEXTR phrases. One wait after the speech.
    static string BeastKnightReaction(int card, string knight, string master, Func<int,int> roll,
        Func<string,string> localize)
    {
        string Line(string part) => LocalizeDictionary.ExpandChoices(
            localize($"ed_{card}_reaction_{part}{roll(3)}"), roll)
            .Replace("$receiver.firstname$", knight).Replace("$knightMaster$", master);
        return Line("open") + "\n" + Line("voice");
    }

    // Trudea and Chimerea use the same two End Phase pools, with different partners.
    static bool IndecenturionBranch(string trigger, Dictionary<string, List<Character_Trainable>> scopes,
        Dictionary<string, List<string>> values, MistEra.Duels.EraDuelRoster roster, Func<int, int> roll)
    {
        if (trigger != "endPhase") return true;
        bool hasOwner = scopes.TryGetValue("duelOwner", out var owners) && owners?.Count == 1 && owners[0] != null;
        bool hasSrc = scopes.TryGetValue("duelSource", out var srcs) && srcs?.Count == 1 && srcs[0] != null;
        bool pair = hasOwner && hasSrc && owners[0].SocialIdentity != srcs[0].SocialIdentity;
        bool hasPenis = hasOwner && owners[0].Body?.HasBodyTag("penis") == true;
        if (!hasSrc) return false;
        bool Defined(Character_Trainable actor) => IsDefined(actor, roster);
        bool solo = Defined(srcs[0]) && srcs[0].Body?.HasBodyTag("vagina") == true && srcs[0].Body.HasBodyTag("arm");
        bool mouth = srcs[0].Body?.HasBodyTag("mouth") == true;
        bool hand = pair && hasPenis && srcs[0].Body?.HasBodyTag("arm") == true;
        bool oral = pair && hasPenis && mouth;
        // 59792 L244–379 and 59795 L300–443. The Beast Knight acts first.
        // A missing, aliased or unusable target keeps the Magic Knight's four-way pool.
        string partnerCode = values.TryGetValue("duelCardId", out var cards) && cards?.Count == 1 && cards[0] == "59795"
            ? "59794" : "59791";
        if (values.TryGetValue("duelTargetCardId", out var ids) && ids?.Count == 1 && ids[0] == partnerCode
            && scopes.TryGetValue("duelTargets", out var targets) && targets?.Count == 1
            && targets[0] is { } knight && Defined(knight)
            && knight.SocialIdentity != srcs[0].SocialIdentity
            && (!hasOwner || knight.SocialIdentity != owners[0].SocialIdentity)
            && knight.Body?.HasBodyTag("vagina") == true && knight.Body.HasBodyTag("arm"))
        {
            var paired = new List<string>(3);
            if (hand) paired.Add("pairHand");
            if (oral) paired.Add("pairOral");
            if (solo) paired.Add("pairMutual");
            if (paired.Count > 0)
            {
                values["indecenturionBranch"] = new List<string> { paired[roll(paired.Count)] };
                return true;
            }
        }
        var pool = new List<string>(4);
        if (solo) pool.Add("masturbate");
        if (pair && mouth && owners[0].Body?.HasBodyTag("mouth") == true) pool.Add("kiss");
        if (hand) pool.Add("handjob");
        if (oral) pool.Add("oral");
        if (pool.Count == 0) return false;
        values["indecenturionBranch"] = new List<string> { pool[roll(pool.Count)] };
        return true;
    }

    static void RollText(Dictionary<string, List<string>> values, string key, int count) =>
        values[key] = new List<string> { UnityEngine.Random.Range(0, count).ToString() };

    // Sample 50/50 ERB branches for EraDogmarra once per committed event.
    static void DogmarraBranch(int card, string trigger, Dictionary<string, List<Character_Trainable>> scopes,
        Dictionary<string, List<string>> values)
    {
        bool HasPenis(string key) => scopes.TryGetValue(key, out var list) && list?.Count == 1
            && list[0]?.Body?.HasBodyTag("penis") == true;
        string pick = null;
        bool SourceHas(string part) => scopes.TryGetValue("duelSource", out var srcs) && srcs?.Count == 1
            && srcs[0]?.Body?.HasBodyTag(part) == true;
        string Choose(string a, bool first, string b, bool second) =>
            first && (!second || UnityEngine.Random.Range(0, 2) == 0) ? a : b;
        if (card == 39774 && trigger == "callPet")
            pick = Choose("caress", true, "paizuri", HasPenis("duelOwner") && SourceHas("breast") && SourceHas("arm"));
        else if (card == 39775 && trigger == "knight")
            pick = Choose("oral", SourceHas("mouth"), "ride", SourceHas("vagina"));
        else if (card == 39776 && trigger == "convert")
            pick = UnityEngine.Random.Range(0, 2) == 0 ? "masturbate" : "squat";
        else if (card == 59774 && trigger == "endPhase")
        {
            if (!HasPenis("duelOwner")) pick = "kiss_caress";
            else pick = Choose("kiss_sex", SourceHas("vagina") || SourceHas("mouth") &&
                scopes["duelOwner"][0].Body?.HasBodyTag("mouth") == true,
                "service", SourceHas("mouth") || SourceHas("breast") && SourceHas("arm"));
        }
        else if (card == 99770 && trigger == "negate")
        {
            bool paired = scopes.TryGetValue("duelSource", out var src) && src?.Count == 1
                && scopes.TryGetValue("duelTargets", out var tgt) && tgt?.Count == 1
                && src[0].SocialIdentity != tgt[0].SocialIdentity && HasPenis("duelSource");
            bool oral = UnityEngine.Random.Range(0, 2) == 0;
            pick = paired ? (oral ? "oral" : "vaginal") : (oral ? "solo_oral" : "solo_vaginal");
        }
        if (card == 99771 && trigger == "inspect" && values.TryGetValue("duelCounters", out var counts)
            && counts.Count == 1 && int.TryParse(counts[0], out int copies))
            pick = copies >= 2 ? "all" : "hand";
        if (card == 39776 && trigger == "convert") RollText(values, "albazTerm", 3);
        if (card == 59774 && pick == "service") RollText(values, "quemTerm", 4);
        if (card == 59775 && trigger == "endPhase_pet")
        {
            RollText(values, "ecclesiaOrder", 3);
            // Independent noun and adverb draws, combined for localized word order.
            int gesture = UnityEngine.Random.Range(0, 5) * 4 + UnityEngine.Random.Range(0, 4);
            values["ecclesiaGesture"] = new List<string> { gesture.ToString() };
        }
        if (card == 59775 && trigger == "endPhase_master") RollText(values, "ecclesiaWish", 3);
        if (pick != null) values["dogmarraBranch"] = new List<string> { pick };
    }

    // D2. JP 39902 L338–425 checks the captive once, before the four rounds.
    // This is autonomous machinery. The card controller is not a relationship target.
    static void ChainsawRevive(Character_Trainable captive, Dictionary<string, List<string>> values,
        Func<string, string> localize)
    {
        bool advanced = captive.GetEraMarkScore() >= 8;
        values["mmAdvanced"] = new List<string> { advanced ? "1" : "0" };
        RollText(values, "mmOpen", 3);
        for (int round = 1; round <= 4; round++)
        {
            // Both source helper calls precede the move even if another round used
            // the last mechanical segment. Keep the same choice for prose and action.
            int choice = values["mmChoice" + round][0] == "0" ? 0 : 1;
            values["mmSaw" + round] = new List<string> { Line(choice) };
            values["mmReply" + round] = new List<string> { Line(advanced ? 4 + choice : 2) };
        }
        RollText(values, "mmClose", 3);

        // MADORGASM_CHAINSAW_TXT L1574. Commit each TEXTR group once per helper call.
        string Line(int pattern) => LocalizeDictionary.ExpandChoices(localize(
            $"ed_39902_revive_saw{pattern}_{UnityEngine.Random.Range(0, 10)}"));
    }

    // D2. 39901 L189–307 (Drill Vibe Golem call). No mark check.
    // Opening RAND:3 has 2/3/4 PRINTFORMW entries. Three processing rounds each print
    // drill narration + DRILLVIBERAPE_TXT(1, 2 or 3) before MM06, then brainwash narration +
    // GIANTBRAINWASH_TXT(1, 0) before MM20 (round 3 has 0 mechanical share so total budget
    // stays 2 segments of MM06 + 2 segments of MM20). Closing RAND:10 has CASE 0–2 (3 entries)
    // and silent CASE 3–9, followed by 3 final PRINTFORMW entries before MM21.
    static void DrillGolemCall(string receiverName, string masterName,
        Dictionary<string, List<string>> values, Func<int, int> roll, Func<string, string> localize)
    {
        string resolvedMaster = string.IsNullOrEmpty(masterName)
            ? localize("ed_39901_call_master")
            : masterName;

        int opening = roll(3);
        int openCount = opening + 2; // 0 -> 2, 1 -> 3, 2 -> 4
        for (int i = 0; i < openCount; i++)
            values["mmCallOpen" + i] = new List<string> { Line($"ed_39901_call_open{opening}_{i}") };
        values["mmCallHasOpen2"] = new List<string> { openCount >= 3 ? "1" : "0" };
        values["mmCallHasOpen3"] = new List<string> { openCount >= 4 ? "1" : "0" };

        for (int round = 1; round <= 3; round++)
        {
            string drillNar = Line($"ed_39901_call_drill_{roll(10)}");
            int dvPattern = roll(2) == 0 ? 2 : 3;
            string drillVoice = Line($"ed_39901_call_dv{dvPattern}_{roll(10)}");
            values["mmCallDrill" + round] = new List<string> { drillNar + "\n" + drillVoice };

            string washNar = Line($"ed_39901_call_wash_{roll(10)}");
            string washVoice = Line($"ed_39901_call_bw0_{roll(10)}");
            values["mmCallWash" + round] = new List<string> { washNar + "\n" + washVoice };
        }

        int closing = roll(10);
        values["mmCallHasClose"] = new List<string> { closing < 3 ? "1" : "0" };
        if (closing < 3)
        {
            for (int i = 0; i < 3; i++)
                values["mmCallClose" + i] = new List<string> { Line($"ed_39901_call_close{closing}_{i}") };
        }

        for (int i = 0; i < 3; i++)
            values["mmCallEnd" + i] = new List<string> { Line($"ed_39901_call_end_{i}") };

        string Line(string key) => LocalizeDictionary.ExpandChoices(localize(key), roll)
            .Replace("$receiver.firstname$", receiverName)
            .Replace("$master.firstname$", resolvedMaster);
    }

    // D2. 39901 L324–420 and DRILLVIBE* helpers (L1124–1560). Global mark score (<8 vs >=8)
    // is sampled once before four MM04/MM05 rounds. Approved user decisions:
    // (1) Extra solo MM09 (intensity 500, 5 segments, repeat 15) runs at the 4 helper sites
    //     for Raye (2000, <8 end) and Primera (2130, <8 end non-59791, >=8 opening and end);
    //     MASTER in ERB is source-side attribution only.
    // (2) Card 59791 (Beast Knight Primera) routes to its dedicated 59791 lines in both
    //     opening and ending <8 helpers; other 2130 cards use regular Primera lines.
    static void DrillGolemRevive(string identity, string targetCardId, int markScore,
        string receiverName, string masterName, Dictionary<string, List<string>> values,
        Func<int, int> roll, Func<string, string> localize)
    {
        bool advanced = markScore >= 8;
        int tier = advanced ? 1 : 0;
        bool is59791 = targetCardId == "59791";
        string resolvedMaster = string.IsNullOrEmpty(masterName)
            ? localize("ed_39901_call_master")
            : masterName;

        values["mmRevOpen"] = new List<string> { Line($"ed_39901_revive_open{tier}_{roll(3)}") };

        // Optional opening character helper (+ solo MM09 for >=8 Primera).
        bool openMm09 = advanced && identity == "era_duel_2130";
        values["mmRevHasOpenMm09"] = new List<string> { openMm09 ? "1" : "0" };
        int openCharaCount = 0;
        if (!advanced)
        {
            string tag = is59791 ? "59791"
                : identity == "era_duel_1000" ? "1000"
                : identity == "era_duel_2000" ? "2000"
                : identity == "era_duel_2130" ? "2130" : null;
            if (tag != null)
            {
                values["mmRevOpenChara0"] = new List<string> { Line($"ed_39901_revive_ch_{tag}_{roll(3)}") };
                openCharaCount = 1;
            }
        }
        else if (identity == "era_duel_1000")
        {
            values["mmRevOpenChara0"] = new List<string> { Line($"ed_39901_revive_fc_1000_{roll(2)}") };
            openCharaCount = 1;
        }
        else if (identity == "era_duel_2130")
        {
            if (roll(2) == 0)
            {
                values["mmRevOpenChara0"] = new List<string> { Line("ed_39901_revive_fc_2130_0") };
                openCharaCount = 1;
            }
            else
            {
                for (int i = 0; i < 4; i++)
                    values["mmRevOpenChara" + i] = new List<string> { Line($"ed_39901_revive_fc_2130_1_{i}") };
                openCharaCount = 4;
            }
        }
        values["mmRevOpenCharaCount"] = new List<string> { openCharaCount.ToString() };

        // Four rounds: DRILLVIBERAPE_TXT(1, choice) + (1, (advanced ? 4 : 2) + choice) before each MM04/MM05.
        for (int round = 1; round <= 4; round++)
        {
            int choice = values["mmChoice" + round][0] == "0" ? 0 : 1;
            string actionLine = Line($"ed_39901_revive_dv{choice}_{roll(10)}");
            string voiceKey = advanced
                ? $"ed_39901_revive_dv{4 + choice}_{roll(10)}"
                : $"ed_39901_call_dv{2 + choice}_{roll(10)}";
            values["mmRevRound" + round] = new List<string> { actionLine + "\n" + Line(voiceKey) };
        }

        values["mmRevClose"] = new List<string> { Line($"ed_39901_revive_close{tier}_{roll(3)}") };

        // Optional ending character helper (+ solo MM09 for <8 Raye/non-59791 Primera and >=8 Primera).
        bool endMm09 = (!advanced && (identity == "era_duel_2000" || (identity == "era_duel_2130" && !is59791)))
            || (advanced && identity == "era_duel_2130");
        values["mmRevHasEndMm09"] = new List<string> { endMm09 ? "1" : "0" };
        int endCharaCount = 0;
        if (!advanced)
        {
            string tag = is59791 ? "59791"
                : identity == "era_duel_1000" ? "1000"
                : identity == "era_duel_2000" ? "2000"
                : identity == "era_duel_2130" ? "2130" : null;
            if (tag != null)
            {
                values["mmRevEndChara0"] = new List<string> { Line($"ed_39901_revive_ec_{tag}_{roll(3)}") };
                endCharaCount = 1;
            }
        }
        else if (identity == "era_duel_1000")
        {
            values["mmRevEndChara0"] = new List<string> { Line($"ed_39901_revive_ef_1000_{roll(2)}") };
            endCharaCount = 1;
        }
        else if (identity == "era_duel_2130")
        {
            int pick = roll(2);
            endCharaCount = pick == 0 ? 3 : 4;
            for (int i = 0; i < endCharaCount; i++)
                values["mmRevEndChara" + i] = new List<string> { Line($"ed_39901_revive_ef_2130_{pick}_{i}") };
        }
        values["mmRevEndCharaCount"] = new List<string> { endCharaCount.ToString() };

        string Line(string key) => LocalizeDictionary.ExpandChoices(localize(key), roll)
            .Replace("$receiver.firstname$", receiverName)
            .Replace("$master.firstname$", resolvedMaster);
    }

    // D2. 39901 L453–496 & 39902 L455–496 (end-phase stored biological unit). SELECTCASE RAND:6
    // chooses one arm (0..5) shared by the PRINTFORMW opening, three PRINTFORML helpers
    // (MACHINESEXTOY_TXT + reused DRILLVIBERAPE_TXT p4/5 or CHAINSAW_TXT p4), and the matching
    // solo action (MM01, MM02, MM01, MM10, MM17, MM12).
    static void DrillGolemHostEnd(string receiverName, Dictionary<string, List<string>> values,
        Func<int, int> roll, Func<string, string> localize)
        => GolemHostEnd("ed_39901_host_end_open", receiverName, values, roll, localize);

    static void ChainsawGolemHostEnd(string receiverName, Dictionary<string, List<string>> values,
        Func<int, int> roll, Func<string, string> localize)
        => GolemHostEnd("ed_39902_host_end_open", receiverName, values, roll, localize);

    static void GolemHostEnd(string openPrefix, string receiverName, Dictionary<string, List<string>> values,
        Func<int, int> roll, Func<string, string> localize)
    {
        int arm = roll(6);
        values["mmHostEndArm"] = new List<string> { arm.ToString() };
        values["mmHostEndOpen"] = new List<string> { Line(openPrefix + (arm / 2)) };
        string h1, h2, h3;
        switch (arm)
        {
            case 0:
                h1 = Line($"ed_39901_host_end_toy0_{roll(10)}");
                h2 = Line($"ed_39901_host_end_toy1_{roll(10)}");
                h3 = Line($"ed_39901_revive_dv4_{roll(10)}");
                break;
            case 1:
                h1 = Line($"ed_39901_host_end_toy0_{roll(10)}");
                h2 = Line($"ed_39901_host_end_toy2_{roll(10)}");
                h3 = Line($"ed_39901_revive_dv5_{roll(10)}");
                break;
            case 2:
                h1 = Line($"ed_39901_host_end_toy3_{roll(10)}");
                h2 = Line($"ed_39901_host_end_toy4_{roll(10)}");
                h3 = Line($"ed_39902_revive_saw4_{roll(10)}");
                break;
            case 3:
                h1 = Line($"ed_39901_host_end_toy6_{roll(10)}");
                h2 = Line($"ed_39901_host_end_toy7_{roll(10)}");
                h3 = Line($"ed_39901_host_end_toy10_{roll(10)}");
                break;
            case 4:
                h1 = Line($"ed_39901_host_end_toy6_{roll(10)}");
                h2 = Line($"ed_39901_host_end_toy8_{roll(10)}");
                h3 = Line($"ed_39901_host_end_toy10_{roll(10)}");
                break;
            default:
                h1 = Line($"ed_39901_host_end_toy6_{roll(10)}");
                h2 = Line($"ed_39901_host_end_toy9_{roll(10)}");
                h3 = Line($"ed_39901_host_end_toy10_{roll(10)}");
                break;
        }
        values["mmHostEndHelper"] = new List<string> { h1 + "\n" + h2 + "\n" + h3 };

        string Line(string key) => LocalizeDictionary.ExpandChoices(localize(key), roll)
            .Replace("$receiver.firstname$", receiverName);
    }

    // D2. 39902 L197–319 (Silicone Chainsaw Golem call). No mark check.
    // Opening RAND:3 has 2/3/4 PRINTFORMW entries. Three processing rounds each print
    // chainsaw narration + DRILLVIBERAPE_TXT(1, 2 or 3 matching mmChoice1..3) before MM04/MM07,
    // then brainwash narration + GIANTBRAINWASH_TXT(1, 0) before MM20 (round 3 prints full
    // narration at zero mechanical share so the existing 2-segment MM20 budget is preserved).
    // Closing RAND:10 has CASE 0–2 (3 entries) and silent CASE 3–9, followed by 3 final
    // PRINTFORMW entries before MM21.
    static void ChainsawGolemCall(string receiverName, string masterName,
        Dictionary<string, List<string>> values, Func<int, int> roll, Func<string, string> localize)
    {
        string resolvedMaster = string.IsNullOrEmpty(masterName)
            ? localize("ed_39901_call_master")
            : masterName;

        int opening = roll(3);
        int openCount = opening + 2; // 0 -> 2, 1 -> 3, 2 -> 4
        for (int i = 0; i < openCount; i++)
            values["mmCallOpen" + i] = new List<string> { Line($"ed_39902_call_open{opening}_{i}") };
        values["mmCallHasOpen2"] = new List<string> { openCount >= 3 ? "1" : "0" };
        values["mmCallHasOpen3"] = new List<string> { openCount >= 4 ? "1" : "0" };

        for (int round = 1; round <= 3; round++)
        {
            string sawNar = Line($"ed_39902_call_saw_{roll(10)}");
            int dvPattern = values.TryGetValue("mmChoice" + round, out var ch) && ch?.Count > 0 && ch[0] == "1" ? 3 : 2;
            string sawVoice = Line($"ed_39901_call_dv{dvPattern}_{roll(10)}");
            values["mmCallSaw" + round] = new List<string> { sawNar + "\n" + sawVoice };

            string washNar = Line($"ed_39902_call_wash_{roll(10)}");
            string washVoice = Line($"ed_39901_call_bw0_{roll(10)}");
            values["mmCallWash" + round] = new List<string> { washNar + "\n" + washVoice };
        }

        int closing = roll(10);
        values["mmCallHasClose"] = new List<string> { closing < 3 ? "1" : "0" };
        if (closing < 3)
        {
            for (int i = 0; i < 3; i++)
                values["mmCallClose" + i] = new List<string> { Line($"ed_39902_call_close{closing}_{i}") };
        }

        values["mmCallEnd0"] = new List<string> { Line("ed_39901_call_end_0") };
        values["mmCallEnd1"] = new List<string> { Line("ed_39901_call_end_1") };
        values["mmCallEnd2"] = new List<string> { Line("ed_39902_call_end_2") };

        string Line(string key) => LocalizeDictionary.ExpandChoices(localize(key), roll)
            .Replace("$receiver.firstname$", receiverName)
            .Replace("$master.firstname$", resolvedMaster);
    }

    // D2. 39904 L242–285 (Laser Soldier defeated target). No mark check.
    // Opening RAND:3 (3 PRINTFORMW entries), 3 rounds of ORGASMLASER_TXT(1,0)+(1,1)+(1,3)
    // before MM10 (1 segment each), and closing RAND:3 (3 PRINTFORMW entries).
    static void LaserSoldierDefeated(string receiverName, Dictionary<string, List<string>> values,
        Func<int, int> roll, Func<string, string> localize)
    {
        int opening = roll(3);
        for (int i = 0; i < 3; i++)
            values["mmLaserDefOpen" + i] = new List<string> { Line($"ed_39904_defeated_open{opening}_{i}") };

        for (int round = 1; round <= 3; round++)
        {
            string l0 = Line($"ed_39904_laser_L{3367 + 2 * roll(10)}_v{roll(3)}");
            string l1 = Line($"ed_39904_laser_L{3391 + 2 * roll(10)}_helperlaserB");
            string l3 = Line($"ed_39904_defeated_p3_{roll(10)}");
            values["mmLaserDefRound" + round] = new List<string> { l0 + "\n" + l1 + "\n" + l3 };
        }

        int closing = roll(3);
        for (int i = 0; i < 3; i++)
            values["mmLaserDefClose" + i] = new List<string> { Line($"ed_39904_defeated_close{closing}_{i}") };

        string Line(string key) => localize(key).Replace("$receiver.firstname$", receiverName);
    }

    // D2. 39906 L282–335 (Were Dog Golem defeated target). No mark check.
    // Opening RAND:3 (3 PRINTFORMW entries), 3 MachineRounds-driven rounds each printing
    // FEMALEDOGRAPE_TXT(1,0) + (1,1 or 2 matching mmChoice1..3) + RAND_ROB_TXT(1,6) before
    // MM01/MM02 (even at zero mechanical share), and closing RAND:3 (3 PRINTFORMW entries).
    static void WereDogDefeated(string receiverName, Dictionary<string, List<string>> values,
        Func<int, int> roll, Func<string, string> localize)
    {
        int opening = roll(3);
        for (int i = 0; i < 3; i++)
            values["mmDogDefOpen" + i] = new List<string> { Line($"ed_39906_defeated_open{opening}_{i}") };

        for (int round = 1; round <= 3; round++)
        {
            int choice = values.TryGetValue("mmChoice" + round, out var ch) && ch?.Count > 0 && ch[0] == "1" ? 1 : 0;
            string r0 = Line($"ed_39906_defeated_rape0_{roll(10)}");
            string r1 = Line($"ed_39906_defeated_rape{1 + choice}_{roll(10)}");
            string beg = Line($"ed_39906_defeated_beg_{roll(20)}");
            values["mmDogDefRound" + round] = new List<string> { r0 + "\n" + r1 + "\n" + beg };
        }

        int closing = roll(3);
        for (int i = 0; i < 3; i++)
            values["mmDogDefClose" + i] = new List<string> { Line($"ed_39906_defeated_close{closing}_{i}") };

        string Line(string key) => localize(key).Replace("$receiver.firstname$", receiverName);
    }

    // D2. 39906 L336–361 (Were Dog Golem end-phase stored biological unit).
    // SELECTCASE RAND:3 chooses one arm (0..2) shared by FEMALEDOG_TXT(1,0)+(1,1+arm)+(1,4)
    // and the matching solo action (MM01, MM02, MM10). Patterns 1–3 share cases 0–2.
    static void WereDogHostEnd(Dictionary<string, List<string>> values,
        Func<int, int> roll, Func<string, string> localize)
    {
        int arm = roll(3);
        values["mmHostEndArm"] = new List<string> { arm.ToString() };
        string d0 = Line($"ed_39906_host_end_dog0_{roll(10)}");
        int midRoll = roll(10);
        int midPat = midRoll < 3 ? 1 : 1 + arm;
        string d1 = Line($"ed_39906_host_end_dog{midPat}_{midRoll}");
        string d4 = Line($"ed_39906_host_end_dog4_{roll(10)}");
        values["mmHostEndHelper"] = new List<string> { d0 + "\n" + d1 + "\n" + d4 };

        string Line(string key) => LocalizeDictionary.ExpandChoices(localize(key), roll);
    }

    // JP 39907 L257–585. Hold the tier and all draws through redisplay. The identity
    // prelude has its own MM09 at 500. Neither helper's unused return shortens the loop.
    static void MaidRestore(int id, int score, bool virgin, string receiver, string master,
        Dictionary<string, List<string>> values, Func<int, int> roll, Func<string, string> localize)
    {
        const string prefix = "ed_39907_restore_";
        bool fallen = score >= 8;
        if (string.IsNullOrEmpty(master)) master = localize("ed_39901_call_master");
        string Text(string key) => LocalizeDictionary.ExpandChoices(localize(key), roll)
            .Replace("$receiver.firstname$", receiver).Replace("$master.firstname$", master);
        string L(int line) => Text(prefix + "L" + line);
        string H(int line) => Text(prefix + "h" + line);
        string Join(params string[] lines) => string.Join("\n", lines);
        void Set(string key, string value) => values["mmRestore" + key] = new List<string> { value };
        void Entries(string name, params string[] lines)
        {
            Set(name + "Count", lines.Length.ToString());
            for (int i = 0; i < lines.Length; i++) Set(name + i, lines[i]);
        }

        switch (roll(3) + (fallen ? 3 : 0))
        {
            case 0: Entries("Open", Join(L(260), L(261)), L(262), L(263), Join(L(264), L(265)), L(266), L(267)); break;
            case 1: Entries("Open", Join(L(269), L(270)), L(271), L(272), L(273), L(274), L(275)); break;
            case 2: Entries("Open", L(277), L(278), L(279), L(280), L(281), L(282), L(283), L(284)); break;
            case 3: Entries("Open", Join(L(430), L(431), L(432)), L(433), L(434)); break;
            case 4: Entries("Open", Join(L(436), L(437), L(438)), L(439), Join(L(440), L(441))); break;
            case 5: Entries("Open", Join(L(443), L(444), L(445)), Join(L(446), L(447)), L(448)); break;
        }

        // LUXURY / LUXURYFALL L3879–4199 branch on NO, not the duel copy's instance ID.
        bool magician = id is 1000 or 11000 or 41001 or 41002 or 20032 or 39820;
        if (fallen)
        {
            int first = magician ? 4156 + 6 * roll(2)
                : id is 2130 or 12131 or 42130 or 59791 ? 4175 + 6 * roll(3) : 0;
            if (first == 0) Entries("Helper");
            else if (first == 4187) Entries("Helper", H(4187), H(4188), H(4189), H(4190), H(4191), H(4192));
            else Entries("Helper", H(first), H(first + 1), H(first + 2), H(first + 3), H(first + 4));
        }
        else
        {
            string helper = id switch
            {
                1882 or 39773 or 59773 or 159773 => Join(H(3897), H(3898)),
                1890 or 1891 or 11891 => roll(2) == 0 ? Join(H(3905), H(3906)) : H(3908),
                2241 => Join(H(3913), H(3914)),
                >= 1950 and <= 1953 or 11950 or 41950 or 41951 or 54661 => roll(3) switch
                {
                    0 => Join(H(3920), H(3921)), 1 => Join(H(3923), H(3924)), _ => H(3926)
                },
                _ when magician => roll(3) switch
                {
                    0 => H(3934), 1 => Join(H(3936), H(3939 + 2 * roll(2))), _ => Join(H(3944), H(3945))
                },
                1263 => H(3953 + 2 * roll(2)),
                1290 => roll(3) switch
                {
                    0 => H(3965), 1 => Join(H(3967), virgin ? H(3969) + H(3972 + 2 * roll(2)) : H(3977)), _ => H(3980)
                },
                >= 1340 and <= 1346 or 41340 or 41341 => Join(H(3988), H(3989)),
                >= 1390 and <= 1399 or >= 41390 and <= 41399 or >= 2150 and <= 2160 => Join(H(3995), H(3996)),
                >= 1370 and <= 1385 => roll(3) switch
                {
                    0 => Join(H(4004), H(4005)), 1 => H(4007), _ => H(4009)
                },
                1350 => Join(H(4015), H(4016)),
                1445 => Join(H(4022), H(4023)),
                // L4033 tests an unset local card ID, so L4034 is unreachable.
                >= 2055 and <= 2061 or >= 2111 and <= 2114 => roll(2) == 0 ? H(4029) : Join(H(4031), H(4036)),
                2110 or 12110 => H(4046 + 2 * roll(3)),
                >= 2075 and <= 2080 or 12075 or >= 12077 and <= 12079 or 42075 => roll(3) switch
                {
                    0 => Join(H(4058) + H(virgin ? 4060 : 4062) + H(4064),
                        roll(2) == 0 ? H(4066) + H(virgin ? 4068 : 4070) : H(4073)),
                    1 => Join(H(4076), H(4077)), _ => Join(H(4079), H(4081 + 2 * roll(2)))
                },
                >= 2100 and <= 2104 or >= 42100 and <= 42106 => roll(3) switch
                {
                    0 => Join(H(4093), H(4094)), 1 => H(4096), _ => Join(H(4098), H(4099), H(4100))
                },
                1252 or 11252 or 20402 or 41252 or 1637 or >= 1825 and <= 1827 => Join(H(4108), H(4109)),
                1920 => roll(2) == 0 ? H(4116) : Join(H(4118), H(4119)), // RAND:2 excludes L4121
                _ => null
            };
            if (helper == null) Entries("Helper");
            else Entries("Helper", helper);
        }

        // CSV/00.CHARA talents 123 and 124 for imported ERA templates. Generic human
        // bodies do not imply either feature. Horns take priority in both CASE 23s.
        bool horns = id is 1260 or 1312 or 1442 or 1445 or 1922 or 1934 or 1967 or >= 2055 and <= 2061
            or >= 2110 and <= 2113 or 2237;
        bool ears = id is 1263 or 1280 or 1281 or 1890 or 1891 or >= 2171 and <= 2173 or 2177;
        string Voice(int p) => Text(fallen ? p == 6 ? "ed_39912_cycle_voice" : prefix + "f" + p
            : p switch
            {
                1 => $"ed_39904_laser_L{69 + roll(20) * 2}_helpervoice",
                4 => "ed_79893_attack_voice1",
                6 => $"ed_39906_defeated_beg_{roll(20)}",
                _ => prefix + "r" + p
            });
        // REPEAT 2 prepends the second draw to the first in a single PRINTFORML.
        string Twice(int p)
        {
            string first = Voice(p);
            return Voice(p) + " " + first;
        }
        for (int i = 1; i <= 4; i++)
        {
            string line = (roll(24) + (fallen ? 24 : 0)) switch
            {
                0 => Join(L(292), Twice(0), Voice(1), Voice(2)),
                1 => Join(L(297), Voice(4), Voice(3)),
                2 => Join(L(301), Twice(2), Voice(4)),
                3 => Join(L(305), Voice(4), Voice(5)),
                4 => Join(L(309), Voice(5), Voice(6)),
                5 => Join(L(313), Twice(4), Voice(1)),
                6 => Join(L(317), Voice(3), Voice(5)),
                7 => Join(L(321), Voice(4), Twice(5), Voice(6)),
                8 => Join(L(326), Voice(5), Voice(6)),
                9 => Join(L(330), Voice(1), Voice(4), Voice(2)),
                10 => Join(L(335), Voice(4), Voice(6), Voice(7)),
                11 => virgin ? L(341) : Join(L(343), Voice(2), Voice(4), Voice(5)),
                12 => Join(L(349), L(350), Voice(1), Voice(0), Voice(4)),
                13 => Join(L(356), Voice(0), Voice(3)),
                14 => Join(L(360), Voice(0), Voice(3), Voice(4)),
                15 => Join(L(365), Voice(4), L(367), Twice(3), Voice(5), Voice(6)),
                16 => Join(L(372), Voice(4)),
                17 => Join(L(375), Voice(7), Voice(4), Twice(7)),
                18 => Join(L(380), Voice(4), L(382), Twice(6), Voice(7)),
                19 => Join(L(386), Voice(5), Voice(6), Voice(3)),
                20 => Join(L(391), Voice(6), Voice(5)),
                21 => Join(L(395), L(396), Twice(6), Voice(7)),
                22 => Join(L(400), Voice(4), Voice(6)),
                23 => horns ? Join(L(405), Voice(4), L(407), Voice(5), Voice(6))
                    : ears ? Join(L(411), Voice(7), L(414), Voice(5), Voice(6))
                    : Join(L(411), Voice(7), Voice(5), Voice(6)),
                24 => Join(L(292), Voice(0), Voice(3)),
                25 => Join(L(460), Voice(1), Voice(4)),
                26 => Join(L(464), Voice(5), Voice(6), Voice(7)),
                27 => Join(L(469), Voice(2), Voice(5)),
                28 => Join(L(309), Voice(4), Voice(5)),
                29 => Join(L(477), Voice(2), Voice(0), Voice(6)),
                30 => Join(L(482), Voice(6), Voice(7)),
                31 => Join(L(486), Voice(4), Voice(6)),
                32 => Join(L(490), Voice(5), Voice(4)),
                33 => Join(L(494), Voice(4), Voice(3), Voice(6)),
                34 => "", // L499 is intentionally silent
                35 => virgin ? Join(L(502), Voice(5), Voice(6)) : Join(L(506), Voice(6), Voice(7)),
                36 => Join(L(511), L(512), Voice(6), Voice(5)),
                37 => Join(L(517), Voice(2), Voice(4), Voice(6)),
                38 => Join(L(522), Voice(0), Voice(5), Voice(2)),
                39 => Join(L(527), L(528), Voice(1), Voice(2), Voice(4)),
                40 => Join(L(533), L(534), Voice(7), Voice(6), Voice(7)),
                41 => Join(L(539), L(540), Voice(6), Voice(7)),
                42 => Join(L(544), L(545), Voice(5), Voice(7)),
                43 => Join(L(549), Voice(5), Voice(2), Voice(7)),
                44 => Join(L(554), Voice(5), Voice(6)),
                45 => Join(L(558), L(559), L(560), Voice(6), Voice(7)),
                46 => Join(L(400), Voice(5), Voice(4)),
                _ => horns ? Join(L(569), L(570))
                    : ears ? Join(L(572), Voice(5), Voice(3), L(576))
                    : Join(L(572), Voice(5), Voice(3))
            };
            Set("Round" + i, line);
            Set("Silent" + i, line.Length == 0 ? "1" : "0");
        }
        if (values.ContainsKey("mmPossession"))
        {
            Set("Praise", L(421));
            Set("End", fallen ? Join(L(425), Voice(6), Voice(7)) : Join(Voice(7), Voice(5), Voice(7), L(425)));
        }
    }

    // D2. 39907 L595–700 (Tasteful Maid guard -> generate 139907).
    // Opening RAND:3 (3 PRINTFORMW entries), 2 machine rounds (mmChoice1..2: 0=50/50 chainsaw/drill
    // before MM04, 2=laser before MM10), brainwash start line, 2 hypnosis rounds (mmChoice3..4:
    // BRAINWASHING_TXT(1,0) + nar + (1,1+c) before MM15/16/14/17), closing RAND:3 (3 PRINTFORMW) +
    // salute line before MM21.
    static void MaidGuard(string receiverName, string masterName, Dictionary<string, List<string>> values,
        Func<int, int> roll, Func<string, string> localize)
    {
        string resolvedMaster = string.IsNullOrEmpty(masterName)
            ? localize("ed_39901_call_master") : masterName;

        int opening = roll(3);
        for (int i = 0; i < 3; i++)
            values["mmGuardOpen" + i] = new List<string> { Line($"ed_39907_guard_open{opening}_{i}") };

        for (int r = 1; r <= 2; r++)
        {
            string ch = values.TryGetValue("mmChoice" + r, out var list) && list?.Count > 0 ? list[0] : "0";
            if (ch == "2")
            {
                values["mmGuardMach" + r] = new List<string>
                {
                    Line("ed_39907_guard_m2") + "\n"
                        + Line($"ed_39904_laser_L{3367 + 2 * roll(10)}_v{roll(3)}") + "\n"
                        + Line($"ed_39904_laser_L{3391 + 2 * roll(10)}_helperlaserB") + "\n"
                        + Line($"ed_39904_laser_L{3415 + 2 * roll(10)}_helperlaserC")
                };
            }
            else if (roll(2) == 0)
            {
                values["mmGuardMach" + r] = new List<string>
                {
                    Line("ed_39907_guard_m0") + "\n"
                        + Line($"ed_39902_revive_saw0_{roll(10)}") + "\n"
                        + Line($"ed_39902_revive_saw2_{roll(10)}")
                };
            }
            else
            {
                values["mmGuardMach" + r] = new List<string>
                {
                    Line("ed_39907_guard_m1") + "\n"
                        + Line($"ed_39901_revive_dv0_{roll(10)}") + "\n"
                        + Line($"ed_39901_call_dv2_{roll(10)}")
                };
            }
        }

        values["mmBwStart"] = new List<string> { Line("ed_mm_bw_start") };
        for (int r = 1; r <= 2; r++)
        {
            int c = values.TryGetValue("mmChoice" + (r + 2), out var list) && list?.Count > 0 && int.TryParse(list[0], out int v)
                ? Math.Clamp(v, 0, 3) : 0;
            values["mmGuardHyp" + r] = new List<string>
            {
                Line($"ed_mm_bw0_{roll(10)}") + "\n"
                    + Line($"ed_mm_bw_nar{c}") + "\n"
                    + Line($"ed_mm_bw{1 + c}_{roll(10)}")
            };
        }

        int closing = roll(3);
        for (int i = 0; i < 3; i++)
            values["mmGuardClose" + i] = new List<string> { Line($"ed_39907_guard_close{closing}_{i}") };
        values["mmGuardSalute"] = new List<string> { Line("ed_39907_guard_salute") };

        string Line(string key) => LocalizeDictionary.ExpandChoices(localize(key), roll)
            .Replace("$receiver.firstname$", receiverName)
            .Replace("$master.firstname$", resolvedMaster);
    }

    // D2. Shared 4-round conversion helper for 39907 L705–783, 39909 L398–476, and 39911 L305–367.
    // Opening RAND:3 (3 PRINTFORMW entries; cases 1–2 and case 0 lines 1–2 are shared) + ed_mm_bw_start,
    // 4 hypnosis rounds (BRAINWASHING_TXT(1,0)+nar+(1,1+c)), closing RAND:3 (3 PRINTFORMW) + salute before MM21.
    static void MachineConversion(int card, string receiverName, string masterName,
        Dictionary<string, List<string>> values, Func<int, int> roll, Func<string, string> localize)
    {
        string resolvedMaster = string.IsNullOrEmpty(masterName)
            ? localize("ed_39901_call_master") : masterName;

        int opening = roll(3);
        for (int i = 0; i < 3; i++)
        {
            string key = opening == 0 && i == 0
                ? $"ed_{card}_conv_open0_0"
                : $"ed_mm_conv_open{opening}_{i}";
            values["mmConvOpen" + i] = new List<string> { Line(key) };
        }
        values["mmBwStart"] = new List<string> { Line("ed_mm_bw_start") };

        for (int r = 1; r <= 4; r++)
        {
            int c = values.TryGetValue("mmChoice" + r, out var list) && list?.Count > 0 && int.TryParse(list[0], out int v)
                ? Math.Clamp(v, 0, 3) : 0;
            values["mmConvRound" + r] = new List<string>
            {
                Line($"ed_mm_bw0_{roll(10)}") + "\n"
                    + Line($"ed_mm_bw_nar{c}") + "\n"
                    + Line($"ed_mm_bw{1 + c}_{roll(10)}")
            };
        }

        int closing = roll(3);
        string closePrefix = card == 39911 ? "ed_39907_conv_close" : $"ed_{card}_conv_close";
        for (int i = 0; i < 3; i++)
            values["mmConvClose" + i] = new List<string> { Line($"{closePrefix}{closing}_{i}") };
        values["mmConvSalute"] = new List<string> { Line($"ed_{card}_conv_salute") };

        string Line(string key) => LocalizeDictionary.ExpandChoices(localize(key), roll)
            .Replace("$receiver.firstname$", receiverName)
            .Replace("$master.firstname$", resolvedMaster);
    }

    // D2. 39907 L801–825 (Tasteful Maid end-phase). SELECTCASE RAND:3 chooses arm 0..2:
    // opening (arm 0 vs arm 1–2), TASTEFULMAID_TXT(1,0)+(1,1+2*arm)+(1,2+2*arm), action
    // (MM01 / MM03 / lust_mark_pulse+fallback), and arm-0 closing (L809–810).
    static void MaidHostEnd(string receiverName, string masterName, Dictionary<string, List<string>> values,
        Func<int, int> roll, Func<string, string> localize)
    {
        string resolvedMaster = string.IsNullOrEmpty(masterName)
            ? localize("ed_39901_call_master") : masterName;
        int arm = roll(3);
        values["mmHostEndArm"] = new List<string> { arm.ToString() };
        values["mmHostEndOpen"] = new List<string> { Line(arm == 0 ? "ed_39907_host_end_open0" : "ed_39907_host_end_open1") };
        values["mmHostEndHelper"] = new List<string>
        {
            Line($"ed_39907_host_end_maid0_{roll(10)}") + "\n"
                + Line($"ed_39907_host_end_maid{1 + 2 * arm}_{roll(10)}") + "\n"
                + Line($"ed_39907_host_end_maid{2 + 2 * arm}_{roll(10)}")
        };
        if (arm == 0)
            values["mmHostEndClose"] = new List<string> { Line("ed_39907_host_end_close0") };

        string Line(string key) => LocalizeDictionary.ExpandChoices(localize(key), roll)
            .Replace("$receiver.firstname$", receiverName)
            .Replace("$master.firstname$", resolvedMaster);
    }

    // D2. 39908 L236–604 (Sword Maid conversion: Raye 2000, Roze 2001, generic).
    // Raye/Roze have 4/5/4 opening PRINTFORMW entries + ed_mm_bw_start, 4 hypnosis rounds with
    // character-specific dialogue (RAND:8 for choice 0, RAND:6 for choices 1–3), and 4 closing
    // PRINTFORMW entries + salute before MM21 + MM23. Generic uses 3 opening + ed_mm_bw_start,
    // shared BRAINWASHING_TXT rounds, and 3 closing + salute before MM21 + MM23.
    static void SwordMaidConversion(string identity, string receiverName, string masterName,
        Dictionary<string, List<string>> values, Func<int, int> roll, Func<string, string> localize)
    {
        string resolvedMaster = string.IsNullOrEmpty(masterName)
            ? localize("ed_39901_call_master") : masterName;
        string branch = identity == "era_duel_2000" ? "2000" : identity == "era_duel_2001" ? "2001" : "gen";

        int opening = roll(3);
        int openCount = branch == "gen" ? 3 : (opening == 1 ? 5 : 4);
        for (int i = 0; i < openCount; i++)
        {
            string key = branch == "gen"
                ? (opening == 0 && i == 0 ? "ed_39907_conv_open0_0" : $"ed_mm_conv_open{opening}_{i}")
                : $"ed_39908_conv_{branch}_open{opening}_{i}";
            values["mmConvOpen" + i] = new List<string> { Line(key) };
        }
        values["mmConvHasOpen3"] = new List<string> { openCount >= 4 ? "1" : "0" };
        values["mmConvHasOpen4"] = new List<string> { openCount >= 5 ? "1" : "0" };
        values["mmBwStart"] = new List<string> { Line("ed_mm_bw_start") };

        for (int r = 1; r <= 4; r++)
        {
            int c = values.TryGetValue("mmChoice" + r, out var list) && list?.Count > 0 && int.TryParse(list[0], out int v)
                ? Math.Clamp(v, 0, 3) : 0;
            string voice;
            if (branch == "gen")
            {
                voice = Line($"ed_mm_bw{1 + c}_{roll(10)}");
            }
            else
            {
                // Preserve JP RAND:8 for choice 0 and RAND:6 for choices 1–3 (cases 5–7 shared across choices).
                int pick = roll(c == 0 ? 8 : 6);
                string voiceKey = pick >= 5
                    ? $"ed_39908_conv_{branch}_vshared_{pick}"
                    : $"ed_39908_conv_{branch}_v{c}_{pick}";
                voice = Line(voiceKey);
            }
            values["mmConvRound" + r] = new List<string>
            {
                Line($"ed_mm_bw0_{roll(10)}") + "\n"
                    + Line($"ed_mm_bw_nar{c}") + "\n"
                    + voice
            };
        }

        int closing = roll(3);
        int closeCount = branch == "gen" ? 3 : 4;
        for (int i = 0; i < closeCount; i++)
            values["mmConvClose" + i] = new List<string> { Line($"ed_39908_conv_{branch}_close{closing}_{i}") };
        values["mmConvHasClose3"] = new List<string> { closeCount >= 4 ? "1" : "0" };
        values["mmConvSalute"] = new List<string> { Line($"ed_39908_conv_{branch}_salute") };

        string Line(string key) => LocalizeDictionary.ExpandChoices(localize(key), roll)
            .Replace("$receiver.firstname$", receiverName)
            .Replace("$master.firstname$", resolvedMaster);
    }

    // D2. 39908 L644–758 (Sword Maid defeated target). No mark check.
    // Opening RAND:3 (3 PRINTFORMW), 3 rounds each printing (RAND:10 L + RAND:10 W) + (RAND:10 W)
    // before solo MM10 (1 segment each), and closing RAND:3 (3 PRINTFORMW).
    static void SwordMaidDefeated(string receiverName, string masterName, Dictionary<string, List<string>> values,
        Func<int, int> roll, Func<string, string> localize)
    {
        string resolvedMaster = string.IsNullOrEmpty(masterName)
            ? localize("ed_39901_call_master") : masterName;
        int opening = roll(3);
        for (int i = 0; i < 3; i++)
            values["mmSwordDefOpen" + i] = new List<string> { Line($"ed_39908_defeated_open{opening}_{i}") };
        for (int r = 1; r <= 3; r++)
        {
            values["mmSwordDefA" + r] = new List<string>
            {
                Line($"ed_39908_defeated_a_{roll(10)}") + "\n" + Line($"ed_39908_defeated_b_{roll(10)}")
            };
            values["mmSwordDefV" + r] = new List<string> { Line($"ed_39908_defeated_v_{roll(10)}") };
        }
        int closing = roll(3);
        for (int i = 0; i < 3; i++)
            values["mmSwordDefClose" + i] = new List<string> { Line($"ed_39908_defeated_close{closing}_{i}") };

        string Line(string key) => localize(key)
            .Replace("$receiver.firstname$", receiverName)
            .Replace("$master.firstname$", resolvedMaster);
    }

    // D2. 39908 L758–945 (Sword Maid end-phase). Raye (2000) and Roze (2001) print the sheath
    // opening (L765–766), shared Sky Striker action/effect rolls (RAND:10 + RAND:10) and their own
    // voice roll (RAND:10) before MM14. Generic skips the opening and uses generic action/effect/voice.
    static void SwordMaidHostEnd(string identity, string receiverName, string masterName,
        Dictionary<string, List<string>> values, Func<int, int> roll, Func<string, string> localize)
    {
        string resolvedMaster = string.IsNullOrEmpty(masterName)
            ? localize("ed_39901_call_master") : masterName;
        bool skyStriker = identity is "era_duel_2000" or "era_duel_2001";
        values["mmSwordHasOpen"] = new List<string> { skyStriker ? "1" : "0" };
        if (skyStriker)
            values["mmHostEndOpen"] = new List<string> { Line("ed_39908_host_end_ss_open") };

        int a = roll(10);
        int b = roll(10);
        string aKey = skyStriker && a is 0 or 5 ? $"ed_39908_host_end_ss_a_{a}" : $"ed_39908_host_end_gen_a_{a}";
        string bKey = skyStriker && b is 0 or 1 or 6 ? $"ed_39908_host_end_ss_b_{b}" : $"ed_39908_host_end_gen_b_{b}";
        values["mmSwordEndBody"] = new List<string> { Line(aKey) + "\n" + Line(bKey) };
        string vPrefix = identity == "era_duel_2000" ? "2000" : identity == "era_duel_2001" ? "2001" : "gen";
        values["mmSwordEndVoice"] = new List<string> { Line($"ed_39908_host_end_v_{vPrefix}_{roll(10)}") };

        string Line(string key) => localize(key)
            .Replace("$receiver.firstname$", receiverName)
            .Replace("$master.firstname$", resolvedMaster);
    }

    // D2. 39909 L484–525 (Sex Toy Engineer end-phase). SELECTCASE RAND:5 chooses arm 0..4:
    // opening, reused machine helper(s) + SEXTOYENGINEER_TXT(1,arm), action (MM03/02/01/10/09), then MM21.
    static void EngineerHostEnd(string receiverName, Dictionary<string, List<string>> values,
        Func<int, int> roll, Func<string, string> localize)
    {
        int arm = roll(5);
        values["mmHostEndArm"] = new List<string> { arm.ToString() };
        values["mmHostEndOpen"] = new List<string> { Line($"ed_39909_host_end_open{arm}") };
        string helper = arm switch
        {
            0 => Line($"ed_39902_revive_saw1_{roll(10)}") + "\n" + Line($"ed_39909_host_end_eng0_{roll(10)}"),
            1 => Line($"ed_39901_revive_dv1_{roll(10)}") + "\n" + Line($"ed_39909_host_end_eng1_{roll(10)}"),
            2 => Line($"ed_39903_counter_txt_p2_{roll(10)}") + "\n" + Line($"ed_39903_counter_txt_p3_{roll(10)}") + "\n" + Line($"ed_39909_host_end_eng2_{roll(10)}"),
            3 => Line($"ed_39904_laser_L{3367 + 2 * roll(10)}_v{roll(3)}") + "\n" + Line($"ed_39904_laser_L{3391 + 2 * roll(10)}_helperlaserB") + "\n" + Line($"ed_39909_host_end_eng3_{roll(10)}"),
            _ => Line($"ed_39906_defeated_rape0_{roll(10)}") + "\n" + Line($"ed_39906_defeated_rape1_{roll(10)}") + "\n" + Line($"ed_39909_host_end_eng4_{roll(10)}")
        };
        values["mmHostEndHelper"] = new List<string> { helper };

        string Line(string key) => LocalizeDictionary.ExpandChoices(localize(key), roll)
            .Replace("$receiver.firstname$", receiverName);
    }

    // D2. 39903 L380–551, 621. Attack target with attacker ATK >= defender ATK
    // (excluding 59791/59792/52320). Autonomous machinery: global mark score without relationship.
    // Primera (2130) uses tiers <3, <6, >=6 and _2130_TXT patterns 0–2 (tiers 0–1) or 3–6 (tier 2).
    // Other targets use tiers <8, >=8, _TXT patterns 0–1 + RAND_ROB_TXT(1,1) (tier 0) or
    // _TXT patterns 2–3 + RAND_FALL_TXT(1,3) (tier 1). Openings have 3 or 4 PRINTFORMW entries.
    // All helper lines are PRINTFORML and share one entry. Resolve once at commit so redisplay
    // keeps the draws and expands $receiver.firstname$.
    static void PawnCounter(bool isPrimera, int markScore, string receiverName,
        Dictionary<string, List<string>> values, Func<int, int> roll, Func<string, string> localize)
    {
        int opening = roll(3);
        string openPrefix;
        int openCount;
        if (isPrimera)
        {
            int tier = markScore < 3 ? 0 : markScore < 6 ? 1 : 2;
            openPrefix = $"ed_39903_counter_p{tier}_{opening}_";
            openCount = (tier == 0 && opening == 2) || (tier == 2 && opening != 0) ? 4 : 3;
            values["mmCounterHelper"] = new List<string>
            {
                tier < 2
                    ? Line($"ed_39903_counter_2130_p0_{roll(10)}") + "\n"
                        + Line($"ed_39903_counter_2130_p1_{roll(10)}") + "\n"
                        + Line($"ed_39903_counter_2130_p2_{roll(10)}")
                    : Line($"ed_39903_counter_2130_p3_{roll(10)}") + "\n"
                        + Line($"ed_39903_counter_2130_p4_{roll(10)}") + "\n"
                        + Line($"ed_39903_counter_2130_p5_{roll(10)}") + "\n"
                        + Line($"ed_39903_counter_2130_p6_{roll(10)}")
            };
        }
        else
        {
            int tier = markScore < 8 ? 0 : 1;
            openPrefix = $"ed_39903_counter_g{tier}_{opening}_";
            openCount = 3;
            values["mmCounterHelper"] = new List<string>
            {
                tier == 0
                    ? Line($"ed_39903_counter_txt_p0_{roll(10)}") + "\n"
                        + Line($"ed_39903_counter_txt_p1_{roll(10)}") + "\n"
                        + Line($"ed_39904_laser_L{69 + 2 * roll(20)}_helpervoice")
                    : Line($"ed_39903_counter_txt_p2_{roll(10)}") + "\n"
                        + Line($"ed_39903_counter_txt_p3_{roll(10)}") + "\n"
                        + Line($"ed_39903_counter_fall3_{roll(20)}")
            };
        }

        for (int i = 0; i < openCount; i++)
            values["mmCounterOpen" + i] = new List<string> { Line(openPrefix + i) };
        values["mmCounterHasOpen3"] = new List<string> { openCount == 4 ? "1" : "0" };

        string Line(string key) => localize(key).Replace("$receiver.firstname$", receiverName);
    }

    // D2. 39903 L552–652. Attack target when attacker ATK < defender ATK.
    // Autonomous machinery: global GetEraMarkScore() without relationship (resistance is 0).
    // Openings and helpers branch on <8 vs >=8; closing narration branches on <5 vs >=5.
    // Opening entry counts follow PRINTFORMW boundaries: case 0 -> 2, case 1 -> 3, case 2 -> 1.
    // Helper arms roll RAND:3 before choosing _TXT (4–5 or 6–7) + RAND_FALL_TXT (0/1/4 or 0/4/5).
    // Resolve once at commit so redisplay keeps the draws and expands $receiver.firstname$ / $master.firstname$.
    static void PawnCounterWeak(int markScore, string receiverName, string masterName,
        Dictionary<string, List<string>> values, Func<int, int> roll, Func<string, string> localize)
    {
        bool advanced = markScore >= 8;
        int tier = advanced ? 1 : 0;
        int opening = roll(3);
        int openCount = opening == 1 ? 3 : opening == 0 ? 2 : 1;
        string resolvedMaster = string.IsNullOrEmpty(masterName)
            ? localize("ed_39903_counter_weak_master")
            : masterName;

        for (int i = 0; i < openCount; i++)
            values["mmWeakOpen" + i] = new List<string> { Line($"ed_39903_counter_weak_g{tier}_{opening}_{i}") };
        values["mmWeakHasOpen1"] = new List<string> { openCount >= 2 ? "1" : "0" };
        values["mmWeakHasOpen2"] = new List<string> { openCount >= 3 ? "1" : "0" };

        int voiceArm = roll(3);
        int fallPattern = advanced
            ? (voiceArm == 0 ? 0 : voiceArm == 1 ? 4 : 5)
            : (voiceArm == 0 ? 0 : voiceArm == 1 ? 1 : 4);
        int txtFirst = advanced ? 6 : 4;
        values["mmWeakHelper"] = new List<string>
        {
            Line($"ed_39903_counter_weak_txt_p{txtFirst}_{roll(10)}") + "\n"
                + Line($"ed_39903_counter_weak_txt_p{txtFirst + 1}_{roll(10)}") + "\n"
                + Line($"ed_39903_counter_weak_fall{fallPattern}_{roll(20)}")
        };

        int closeTier = markScore >= 5 ? 1 : 0;
        values["mmWeakClose0"] = new List<string> { Line($"ed_39903_counter_weak_c{closeTier}_0") };
        values["mmWeakClose1"] = new List<string> { Line($"ed_39903_counter_weak_c{closeTier}_1") };

        string Line(string key) => localize(key)
            .Replace("$receiver.firstname$", receiverName)
            .Replace("$master.firstname$", resolvedMaster);
    }

    // JP 39903 L150–313. One opening per pair and four fresh helper draws
    // before each round. Both characters receive the same action in order.
    static void LegatiaPulse(int primera, int trudea, Dictionary<string, List<string>> values,
        Func<int, int> roll, Func<string, string> localize)
    {
        int tier = (primera > 5 ? 1 : 0) | (trudea > 5 ? 2 : 0);
        int arm = roll(tier == 3 ? 4 : 3);
        int waits = tier == 3 ? (arm == 1 ? 5 : 6) : (tier != 0 && arm == 2 ? 5 : 4);
        values["mmLegWaits"] = new List<string> { waits.ToString() };
        for (int i = 0; i < waits; i++)
            values["mmLegOpen" + i] = new List<string> { localize($"ed_39903_leg_open{tier}_{arm}_{i}") };
        string Line(int pattern) => localize($"ed_39903_leg_p{pattern}_{roll(10)}");
        for (int i = 1; i <= 2; i++)
            values["mmLegRound" + i] = new List<string> {
                tier == 3 ? string.Join("\n", Line(6), Line(7), Line(8), Line(9))
                    : string.Join("\n", Line(0), Line(1), Line(tier == 1 ? 4 : 2), Line(tier == 2 ? 5 : 3))
            };
    }

    // D2. 39903 L348–378 (59792 Demon Knight Trudea).
    // SELECTCASE RAND:4 has CASE 0–2 (three PRINTFORMW lines each) and silent CASE 3.
    // Both RAND:2 arms call _59792_TXT patterns 0–2 before solo MM01 or MM02.
    static void TrudeaPulse(Dictionary<string, List<string>> values, Func<int, int> roll, Func<string, string> localize)
    {
        int opening = roll(4);
        values["mmTrudeaHasOpen"] = new List<string> { opening < 3 ? "1" : "0" };
        if (opening < 3)
        {
            for (int i = 0; i < 3; i++)
                values["mmTrudeaOpen" + i] = new List<string> { localize($"ed_39903_pulse_open{opening}_{i}") };
        }
        for (int round = 1; round <= 2; round++)
            values["mmTrudeaRound" + round] = new List<string> { Line(0) + "\n" + Line(1) + "\n" + Line(2) };

        string Line(int pattern) => localize($"ed_39903_pulse_p{pattern}_{roll(10)}");
    }

    // D2. 39903 L315–346 shares one opening roll across three PRINTFORMW lines.
    // Both RAND:2 arms call the same helpers and MM01. Sample the three PRINTFORML
    // lines independently each round, once at commit so redisplay keeps the draws.
    static void PrimeraPulse(Dictionary<string, List<string>> values, Func<int, int> roll, Func<string, string> localize)
    {
        int opening = roll(3);
        for (int i = 0; i < 3; i++)
            values["mmPulseOpen" + i] = new List<string> { localize($"ed_39903_pulse_v_open{opening}_{i}") };
        for (int round = 1; round <= 2; round++)
            values["mmPulseRound" + round] = new List<string> { Line(0) + "\n" + Line(1) + "\n" + Line(2) };

        string Line(int pattern) => localize($"ed_39903_pulse_v_p{pattern}_{roll(10)}");
    }

    // JP 39912 L548–640 adds resistance, which is zero for an autonomous global check.
    // Commit the tier and RAND:10 together. Only high arms 2, 4 and 5 include MM13.
    public static int PoisonBoxSpreadArm(int globalScore, int draw) => (globalScore < 7 ? 0 : 10) + draw;

    // JP 39910 L198–576. The AP budget already owns each arm. Draw both reports even
    // on zero shares, expanding each independent TOWINGSLAVE fragment once for redisplay.
    static void TowNarration(string receiver, string master, Dictionary<string, List<string>> values,
        Func<int, int> roll, Func<string, string> localize)
    {
        string Line(string suffix) => LocalizeDictionary.ExpandChoices(localize("ed_39910_tow_" + suffix), roll)
            .Replace("$receiver.firstname$", receiver).Replace("$master.firstname$", master);
        void Set(string key, string value) => values["mmTow" + key] = new List<string> { value };
        int opening = roll(3);
        Set("HasOpen2", opening == 0 ? "0" : "1");
        for (int i = 0; i < (opening == 0 ? 2 : 3); i++)
            Set("Open" + i, Line($"open{opening}_{i}"));
        for (int r = 1; r <= 3; r++)
        {
            int arm = int.Parse(values["mmChoice" + r][0]);
            Set("Scene" + r, Line($"scene{arm}_{roll(arm == 0 ? 10 : arm <= 2 ? 6 : 4)}"));
            string voice = Line(arm == 5 ? $"gulp_{roll(5)}" : $"voice_{roll(10)}");
            int thought = roll(10);
            Set("Reply" + r, voice + "\n" + Line(thought < 5 ? $"thought{arm}_{thought}" : $"inner_{thought}"));
            Set("Remodel" + r, Line($"remodel_{roll(10)}"));
            voice = Line($"voice_{roll(10)}");
            thought = roll(10);
            Set("After" + r, voice + "\n" + Line(thought < 5 ? $"thought0_{thought}" : $"fixed_{thought}"));
        }
    }

    // Roll once per round before visiting any branches. Re-opening a preview must
    // not resample the pool or change the shared budget for another round.
    static void MachineRounds(int card, string trigger, Dictionary<string, List<string>> values)
    {
        switch (card, trigger)
        {
            case (39901 or 39902, "revive"): Roll(1, 4, 2, 6); break;
            case (39902, "call"): Roll(1, 3, 2, 6); break;
            case (39903, "pulse" or "legatia"): Roll(1, 2, 2, 6); break;
            case (39905, "defeated"):
                values["mmHypnosisText"] = new List<string> { UnityEngine.Random.Range(0, 5).ToString() };
                break;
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
        Action onCompleted = null, Action<string> onLine = null, Action<string> onDebug = null,
        MistEra.Duels.EraDuelRoster roster = null)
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

        var ev = CreateDuelEvent(actor, EventId, roster);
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
    static int EffectOwner(Dictionary<string, List<string>> values) =>
        values.TryGetValue("duelEffectOwner", out var owners) && owners.Count == 1 &&
        int.TryParse(owners[0], out int seat) && (uint)seat <= 1 ? seat : -1;

    // Composite cards (e.g. 59781 Elistella -> 2100 Elis + 2101 Stella, 59782 Sophirene -> 2102 Sophia + 2103 Irene)
    // expand all linked slots from EraDuelRoster in source order and filter each constituent independently.
    public static bool ExpandCompositeTargets(int card,
        Dictionary<string, List<Character_Trainable>> duelScopes,
        Dictionary<string, List<string>> appendStrings,
        MistEra.Duels.EraDuelRoster roster)
    {
        var eligible = new List<Character_Trainable>();
        void AddIfEligible(Character_Trainable actor)
        {
            if (actor == null) return;
            if (roster != null && !roster.HasDefinedActor(actor)) return;
            for (int i = 0; i < eligible.Count; i++)
                if (ReferenceEquals(eligible[i], actor) || eligible[i].SocialIdentity == actor.SocialIdentity) return;
            eligible.Add(actor);
        }

        duelScopes.TryGetValue("duelTargets", out var incoming);
        if (roster != null && roster.Count(card) > 1)
        {
            int count = roster.Count(card);
            int ownerSeat = EffectOwner(appendStrings);
            for (int slot = 0; slot < count; slot++)
            {
                var identity = roster.Resolve(card, slot, ownerSeat);
                if (identity == null) continue;
                Character_Trainable existing = null;
                if (slot == 0 && incoming != null)
                {
                    for (int i = 0; i < incoming.Count; i++)
                        if (incoming[i] != null && incoming[i].SocialIdentity == identity.SocialIdentity)
                        {
                            existing = incoming[i];
                            break;
                        }
                }
                AddIfEligible(existing ?? roster.UnnumberedActor(card, identity));
            }
        }
        else if (incoming != null)
        {
            for (int i = 0; i < incoming.Count; i++) AddIfEligible(incoming[i]);
        }

        if (eligible.Count == 0) return false;
        duelScopes["duelTargets"] = new List<Character_Trainable> { eligible[0] };
        duelScopes["duelSister2"] = eligible.Count > 1
            ? new List<Character_Trainable> { eligible[1] }
            : new List<Character_Trainable>();
        appendStrings["hasSecondSister"] = new List<string> { eligible.Count > 1 ? "1" : "0" };
        return true;
    }

    public static bool TryStartTrigger(Character_Trainable selfActor,
        Dictionary<string, List<Character_Trainable>> duelScopes,
        Dictionary<string, List<string>> appendStrings,
        Action onCompleted = null, Action<string> onLine = null, Action<string> onDebug = null,
        bool allowSafeMode = false, MistEra.Duels.EraDuelRoster roster = null,
        Action onNephilimFightBack = null)
    {
        if (selfActor == null || duelScopes == null || appendStrings == null) return false;
        Character_Trainable birthActor = null;
        Character_Trainable seedbedActor = null;
        Character_Trainable windActor = null;
        Character_Trainable finisherTarget = null;
        Character_Trainable sugarDrugTarget = null;
        Character_Trainable commandUser = null;
        Character_Trainable abnormalExpTarget = null;
        Character_Trainable shadowTraitTarget = null;
        int shadowTraitCard = 0;
        bool recoveryKiss = false;
        int commandId = 0, commandRank = 0, commandIntensity = 0;
        bool channel = false;
        bool windArousal = false, windFollowup = false;
        int copies = 0;
        if (appendStrings.TryGetValue("duelCardId", out var ids) && ids.Count > 0 && int.TryParse(ids[0], out int card)
            && appendStrings.TryGetValue("duelTrigger", out var triggers) && triggers.Count > 0)
        {
            bool sharedGroupOpening = (card == 59740 && triggers[0] == "reaction")
                 || (card == 39633 && triggers[0] == "place")
                 || (card == 39634 && triggers[0] == "seed")
                 || (card == 59500 && triggers[0] is "zero_torture" or "zero_battle")
                 || (card == 79808 && triggers[0] == "harem")
                 || (card == 99674 && triggers[0] is "bonus_heads" or "bonus_tails")
                 || (card == 79746 && triggers[0] == "turnend");
            bool perTargetGroup = (card == 39711 && triggers[0] == "expose")
                 || (card == 39716 && triggers[0] == "living_parts");
            if (card == 79746 && triggers[0] == "turnend" && !appendStrings.ContainsKey("pinzhenMulti")
                && duelScopes.TryGetValue("duelTargets", out var pzGroup) && pzGroup != null && pzGroup.Count > 1)
                appendStrings["pinzhenMulti"] = new List<string> { "1" };
            if ((sharedGroupOpening || perTargetGroup) &&
                duelScopes.TryGetValue("duelTargets", out var groupTargets) && groupTargets.Count > 1)
            {
                // Each pairing/recipient must pass its own gate. Only sharedGroupOpening suppresses repeat openings.
                int index = 0;
                bool Next(bool opened)
                {
                    while (index < groupTargets.Count)
                    {
                        var scopes = new Dictionary<string, List<Character_Trainable>>(duelScopes)
                        {
                            ["duelTargets"] = new List<Character_Trainable> { groupTargets[index++] }
                        };
                        var values = new Dictionary<string, List<string>>(appendStrings);
                        if (opened && sharedGroupOpening) values["skipOpening"] = new List<string> { "1" };
                        if (TryStartTrigger(selfActor, scopes, values, AdvanceGroupTarget, onLine, onDebug, allowSafeMode, roster))
                            return true;
                    }
                    return false;
                }
                void AdvanceGroupTarget()
                {
                    if (!Next(true)) onCompleted?.Invoke();
                }
                return Next(false);
            }
            if (card == 39903 && triggers[0] == "legatia" && roster != null)
            {
                const int trudea = 42493140;
                var actor = roster.UnnumberedActor(trudea, roster.Resolve(trudea, ownerSeat: EffectOwner(appendStrings)));
                if (actor == null) return false;
                duelScopes["duelTrudea"] = new List<Character_Trainable> { actor };
            }
            if (card is 59781 or 59782 && triggers[0] is "capture" or "service" or "endPhase" or "attack"
                && !ExpandCompositeTargets(card, duelScopes, appendStrings, roster)) return false;
            if (!ResolveEligibility(card, triggers[0], duelScopes, roster, out string swarmStages)) return false;
            if (card is >= 39920 and <= 39923 or 79896)
            {
                var target = duelScopes["duelTargets"][0];
                var source = duelScopes.TryGetValue("duelSource", out var orcs) && orcs.Count == 1 ? orcs[0] : null;
                bool Defined(Character_Trainable c) => IsDefined(c, roster);
                bool solo = Defined(target);
                var actions = OrcActions(card, triggers[0], source, target, solo || Defined(source), solo);
                // Only 39920's destruction subtracts directed resistance. Battle
                // uses the three positive marks and is checked before any AP.
                int score = 0;
                if (triggers[0] is "destroy" or "battle")
                {
                    var rel = target.SocialIdentity?.Relationships?.PeekRelationshipWith(source.SocialIdentity);
                    score = triggers[0] == "destroy" ? target.GetEraMarkScore(rel)
                        : target.GetEraMark(EraMark.Pleasure, rel) + target.GetEraMark(EraMark.Pain, rel)
                        + target.GetEraMark(EraMark.Submission, rel);
                }
                if (!OrcNarration(card, triggers[0], score, actions, target.FirstName ?? "", appendStrings,
                    static n => UnityEngine.Random.Range(0, n), static key => LocalizeDictionary.QueryThenParse(key))) return false;
            }
            if (card is 59596 or 79545 or 79546 && triggers[0] == "train")
                PrepareArgostarsTrain(duelScopes, appendStrings);
            if (card == 79808 && triggers[0] == "harem" && !appendStrings.ContainsKey("aaHaremBranch"))
                appendStrings["aaHaremBranch"] = new List<string> { UnityEngine.Random.Range(0, 5).ToString() };
            if (card == 79808 && triggers[0] == "harem_destroy" && !appendStrings.ContainsKey("aa3pBranch"))
                appendStrings["aa3pBranch"] = new List<string> { UnityEngine.Random.Range(0, 4).ToString() };
            if (card == 79809 && triggers[0] == "prep" && !appendStrings.ContainsKey("aaPrepBranch"))
                appendStrings["aaPrepBranch"] = new List<string> { UnityEngine.Random.Range(0, 3).ToString() };
            if (card is 59520 or 59521 or 59524 or 59525
                && duelScopes.TryGetValue("duelOpponent", out var ppOpps) && ppOpps?.Count == 1 && ppOpps[0] != null)
            {
                var opp = ppOpps[0];
                int expAbl = opp.GetEraABL(Character_Trainable.EraABL.Exposure);
                int score = Math.Min(20, expAbl * 2)
                    + Math.Min(10, opp.GetEraABL(Character_Trainable.EraABL.Desire))
                    + (expAbl >= 3 ? 10 : 0)
                    + (opp.GetEraABL(Character_Trainable.EraABL.Masochism) >= 3 ? 5 : 0)
                    + Math.Min(30, opp.GetEraABL(Character_Trainable.EraABL.Lust) * 3)
                    + UnityEngine.Random.Range(1, 26);
                if (!appendStrings.ContainsKey("ppTier"))
                    appendStrings["ppTier"] = new List<string> { (score >= 76 ? 4 : score >= 51 ? 3 : score >= 26 ? 2 : 1).ToString() };
                if (score >= 90 && !appendStrings.ContainsKey("ppBodyShuffle"))
                    appendStrings["ppBodyShuffle"] = new List<string> { "1" };
                if (!appendStrings.ContainsKey("ppMast"))
                    appendStrings["ppMast"] = new List<string> { new[] { "b", "c", "m" }[UnityEngine.Random.Range(0, 3)] };
            }
            if (card is 59850 or 59851 or 59852 or 59853 or 59854 or 79900 or 79901 or 79902 or 79903 or 79904 or 79905 or 99626)
            {
                bool isDmg = card is 59850 or 59854;
                if (!isDmg && duelScopes.TryGetValue("duelSource", out var sgSrc) && sgSrc?.Count == 1 && sgSrc[0]?.SocialIdentity?.BaseID == "era_duel_1000")
                    isDmg = true;
                if (!isDmg && duelScopes.TryGetValue("duelTargets", out var sgTgt) && sgTgt != null && sgTgt.Exists(t => t?.SocialIdentity?.BaseID == "era_duel_1000"))
                    isDmg = true;
                if (!appendStrings.ContainsKey("sgIsDmg"))
                    appendStrings["sgIsDmg"] = new List<string> { isDmg ? "1" : "0" };
                if (card is 79900 or 79901 && duelScopes.TryGetValue("duelSource", out var sgGirls) && sgGirls?.Count == 1 && sgGirls[0] != null)
                {
                    var girl = sgGirls[0];
                    var owner = duelScopes.TryGetValue("duelOwner", out var sgOwn) && sgOwn?.Count == 1 ? sgOwn[0] : null;
                    var rel = owner != null ? girl.SocialIdentity?.Relationships?.PeekRelationshipWith(owner.SocialIdentity) : null;
                    bool love = rel?.HasRelationshipType(RelCouple) == true;
                    int desire = girl.GetEraABL(Character_Trainable.EraABL.Desire, owner);
                    if (!appendStrings.ContainsKey("sgLove"))
                        appendStrings["sgLove"] = new List<string> { love ? "1" : "0" };
                    if (!appendStrings.ContainsKey("sgDesire"))
                        appendStrings["sgDesire"] = new List<string> { desire < 3 ? "low" : desire < 5 ? "mid" : "high" };
                }
                if (card is 79903 or 79905 && !appendStrings.ContainsKey("sgCountTier"))
                {
                    int ct = appendStrings.TryGetValue("duelCounters", out var dc) && dc.Count > 0 && int.TryParse(dc[0], out int v) ? v : 1;
                    appendStrings["sgCountTier"] = new List<string> { card == 79903 ? (ct >= 4 ? "4" : ct >= 2 ? "2" : "1") : (ct >= 3 ? "3" : ct >= 2 ? "2" : "1") };
                }
                if (card is 59850 or 59851 or 59852 or 59853 or 59854 && triggers[0] == "price" && !appendStrings.ContainsKey("sgPriceAct"))
                    appendStrings["sgPriceAct"] = new List<string> { UnityEngine.Random.Range(0, 4).ToString() };
                if (card == 59854 && triggers[0] == "summon_magia" && !appendStrings.ContainsKey("sgMagiaPos1"))
                {
                    var pool = new List<int> { 0, 1, 2, 3, 4 };
                    for (int k = 1; k <= 3; k++)
                    {
                        int idx = UnityEngine.Random.Range(0, pool.Count);
                        appendStrings["sgMagiaPos" + k] = new List<string> { pool[idx].ToString() };
                        pool.RemoveAt(idx);
                    }
                }
            }
            if (card is (>= 39830 and <= 39836) or (>= 59884 and <= 59886) && triggers[0] == "business" && !appendStrings.ContainsKey("doremiOwnerHasPenis"))
            {
                var dOwner = duelScopes.TryGetValue("duelOwner", out var dOwns) && dOwns?.Count == 1 ? dOwns[0] : null;
                appendStrings["doremiOwnerHasPenis"] = new List<string> { dOwner?.Body?.HasBodyTag("penis") == true ? "1" : "0" };
            }
            if (card is 59900 or 59901 or 59902 or 59903 or 59904 or 159904 or 59909 or 59910 or 59911 or 99320 or 99321)
            {
                int raw = appendStrings.TryGetValue("duelCounters", out var cv) && cv.Count > 0 && int.TryParse(cv[0], out int n) ? n : 0;
                appendStrings["phaBranch"] = new List<string> { (raw % 10).ToString() };
                var pOwner = duelScopes.TryGetValue("duelOwner", out var ol) && ol.Count > 0 ? ol[0] : null;
                bool ownerFemale = pOwner != null && pOwner.Body?.HasBodyTag("penis") != true;
                appendStrings["phaOwnerFemale"] = new List<string> { ownerFemale ? "1" : "0" };
                var pTarget = duelScopes.TryGetValue("duelTargets", out var tl) && tl.Count > 0 ? tl[0] : null;
                bool targetMale = pTarget != null && pTarget.Body?.HasBodyTag("penis") == true && pTarget.Body?.HasBodyTag("vagina") != true;
                appendStrings["phaTargetMale"] = new List<string> { targetMale ? "1" : "0" };
                appendStrings["phaRoll3"] = new List<string> { UnityEngine.Random.Range(0, 3).ToString() };
                appendStrings["phaRoll4"] = new List<string> { UnityEngine.Random.Range(0, 4).ToString() };
            }
            if (card == 79882 && triggers[0] == "react" && !appendStrings.ContainsKey("youReactBranch"))
            {
                var yOpp = duelScopes.TryGetValue("duelOpponent", out var yOpps) && yOpps?.Count == 1 ? yOpps[0] : null;
                int desire = yOpp != null ? yOpp.GetEraABL(Character_Trainable.EraABL.Desire) : 0;
                string branch;
                if (desire >= 5) branch = "throat";
                else
                {
                    int r = UnityEngine.Random.Range(0, 3);
                    branch = r == 0 ? "resist" : r == 1 ? "riveted" : "masturbate";
                }
                appendStrings["youReactBranch"] = new List<string> { branch };
            }
            if (card is 59450 or 59451 or 99452 or 179450)
            {
                int raw = appendStrings.TryGetValue("duelCounters", out var cv) && cv.Count > 0 && int.TryParse(cv[0], out int n) ? n : 0;
                if (card == 59450)
                {
                    appendStrings["wpIsTheme"] = new List<string> { (raw % 10) == 1 ? "1" : "0" };
                    if (triggers[0] == "kantai_start")
                    {
                        appendStrings["wpAge"] = new List<string> { (raw / 100).ToString() };
                        appendStrings["wpRevisit"] = new List<string> { ((raw / 10) % 10 == 1) ? "1" : "0" };
                    }
                    else if (triggers[0] == "kantai_tick")
                        appendStrings["wpRemain"] = new List<string> { (raw / 10).ToString() };
                    else if (triggers[0] is "kantai_birth" or "kantai_fail")
                        appendStrings["wpAge"] = new List<string> { (raw / 10).ToString() };
                    var wpT = duelScopes.TryGetValue("duelTargets", out var wtl) && wtl.Count > 0 ? wtl[0] : null;
                    bool wpFuta = wpT?.Body != null && wpT.Body.HasBodyTag("penis") && wpT.Body.HasBodyTag("vagina");
                    appendStrings["wpFuta"] = new List<string> { wpFuta ? "1" : "0" };
                }
                else if (card == 179450)
                {
                    if (triggers[0] == "player_start")
                    {
                        int srcIdx = raw / 100;
                        appendStrings["wpSource"] = new List<string> { srcIdx == 1 ? "59451" : (srcIdx == 2 ? "99452" : "79450") };
                        appendStrings["wpCompleted"] = new List<string> { ((raw / 10) % 10).ToString() };
                        appendStrings["wpAge"] = new List<string> { (raw % 10).ToString() };
                    }
                    else if (triggers[0] == "player_tick")
                    {
                        appendStrings["wpCompleted"] = new List<string> { (raw / 10).ToString() };
                        appendStrings["wpRemain"] = new List<string> { (raw % 10).ToString() };
                    }
                    else if (triggers[0] == "player_complete")
                        appendStrings["wpCompleted"] = new List<string> { raw.ToString() };
                    else if (triggers[0] == "player_birth")
                        appendStrings["wpAge"] = new List<string> { raw.ToString() };
                }
            }
            if (card == 39955 && triggers[0] == "equip" && !appendStrings.ContainsKey("fallenNekrozDesireBand"))
            {
                var fnT = duelScopes.TryGetValue("duelTargets", out var fnTl) && fnTl?.Count == 1 ? fnTl[0] : null;
                int desire = fnT != null ? fnT.GetEraABL(Character_Trainable.EraABL.Desire) : 0;
                appendStrings["fallenNekrozDesireBand"] = new List<string> { desire <= 3 ? "low" : desire <= 5 ? "mid" : "high" };
            }
            else if (card == 39956 && triggers[0] == "milk" && !appendStrings.ContainsKey("fallenNekrozMilkBranch"))
            {
                var fnO = duelScopes.TryGetValue("duelOwner", out var fnOl) && fnOl?.Count == 1 ? fnOl[0] : null;
                var fnT = duelScopes.TryGetValue("duelTargets", out var fnTl) && fnTl?.Count == 1 ? fnTl[0] : null;
                bool canMaster = fnO != null && fnT != null && fnO.SocialIdentity != fnT.SocialIdentity
                    && fnO.Body?.HasBodyTag("penis") == true && fnT.Body?.HasBodyTag("vagina") == true;
                appendStrings["fallenNekrozMilkBranch"] = new List<string> { (canMaster && UnityEngine.Random.Range(0, 2) == 0) ? "master" : "machine" };
            }
            if (card == 79500 && triggers[0] == "capture"
                && duelScopes.TryGetValue("duelOwner", out var mkOwners) && mkOwners?.Count == 1 && mkOwners[0] != null
                && duelScopes.TryGetValue("duelSource", out var mkHelpers) && mkHelpers?.Count == 1 && mkHelpers[0] != null
                && duelScopes.TryGetValue("duelTargets", out var mkTargets) && mkTargets?.Count == 1 && mkTargets[0] != null
                && mkHelpers[0].SocialIdentity != mkTargets[0].SocialIdentity
                && mkHelpers[0].SocialIdentity != mkOwners[0].SocialIdentity
                && (roster != null ? (roster.HasDefinedActor(mkOwners[0]) || roster.HasDefinedActor(mkHelpers[0])) : true)
                && mkHelpers[0].Body?.HasBodyTag("mouth") == true && mkHelpers[0].Body?.HasBodyTag("vagina") == true
                && UnityEngine.Random.Range(0, 4) == 0)
            {
                appendStrings["mikankoCleanup"] = new List<string> { "1" };
            }
            if (card == 79723 && triggers[0] == "condom"
                && duelScopes.TryGetValue("duelTargets", out var ecmTargets) && ecmTargets?.Count == 1 && ecmTargets[0] != null)
            {
                int exp = ecmTargets[0].GetEraABL(Character_Trainable.EraABL.Exposure);
                appendStrings["ecmExposureHigh"] = new List<string> { exp >= 2 ? "1" : "0" };
            }
            if (card == 79725 && triggers[0] == "male_sex"
                && duelScopes.TryGetValue("duelTargets", out var ecmGirls) && ecmGirls?.Count == 1 && ecmGirls[0] != null)
            {
                var g = ecmGirls[0];
                var acts = new List<string>(4);
                if (g.Body?.HasBodyTag("vagina") == true) { acts.Add("missionary"); acts.Add("cowgirl"); }
                if (g.Body?.HasBodyTag("breast") == true && g.Body?.HasBodyTag("arm") == true) acts.Add("paizuri");
                if (g.Body?.HasBodyTag("mouth") == true) acts.Add("blowjob");
                if (acts.Count > 0)
                    appendStrings["ecmMaleAct"] = new List<string> { acts[UnityEngine.Random.Range(0, acts.Count)] };
            }
            if ((card is 39726 or 79748) && triggers[0] == "activate")
            {
                bool s1 = duelScopes.TryGetValue("duelTargets", out var pt) && pt?.Count == 1
                    && IsDefined(pt[0], roster);
                var po = duelScopes.TryGetValue("duelOwner", out var owners) && owners?.Count == 1 ? owners[0] : null;
                var pj = pt?.Count == 1 ? pt[0] : null;
                bool poDef = IsDefined(po, roster);
                bool s2 = po != null && pj != null && po.SocialIdentity != pj.SocialIdentity && (s1 || poDef)
                    && po.Body?.HasBodyTag("penis") == true && pj.Body?.HasBodyTag("vagina") == true;
                appendStrings["pinzhenStage1"] = new List<string> { s1 ? "1" : "0" };
                appendStrings["pinzhenOwnerPair"] = new List<string> { s2 ? "1" : "0" };
            }
            if ((card == 59725 && triggers[0] == "activate") || (card == 59726 && triggers[0] == "negate")
                || (card == 59727 && triggers[0] == "activate"))
                RollText(appendStrings, "pinzhenAct", 4);
            if ((card == 59726 && triggers[0] == "activate") || (card == 59727 && triggers[0] == "turnend"))
                RollText(appendStrings, "pinzhenAct", 2);
            if (card == 59726 && triggers[0] == "summon")
            {
                int a = UnityEngine.Random.Range(0, 3), b = UnityEngine.Random.Range(0, 3);
                string rite = (a == 0 && b == 0) ? "ww_kiss"
                    : (a == 1 && b == 1) ? "ww_breast"
                    : (a == 2 && b == 2) ? "ww_master"
                    : (a == 0 || b == 0) ? ((a == 1 || b == 1) ? "kiss_breast" : "kiss_master")
                    : "breast_master";
                appendStrings["pinzhenRite"] = new List<string> { rite };
            }
            if (card == 99637 && triggers[0] == "graveactivate")
                RollText(appendStrings, "pinzhenRite", 3);
            if (card == 99691 && triggers[0] == "greeting"
                && duelScopes.TryGetValue("duelTargets", out var dmTargets) && dmTargets?.Count == 1 && dmTargets[0] != null)
            {
                bool canPaizuri = dmTargets[0].Body?.HasBodyTag("breast") == true && dmTargets[0].Body?.HasBodyTag("arm") == true;
                bool canOral = dmTargets[0].Body?.HasBodyTag("mouth") == true;
                if (canPaizuri && canOral)
                    RollText(appendStrings, "dmGreetingBranch", 2);
                else if (canPaizuri)
                    appendStrings["dmGreetingBranch"] = new List<string> { "1" };
                else
                    appendStrings["dmGreetingBranch"] = new List<string> { "0" };
                MindControlBust(card, dmTargets[0].Body, appendStrings);
            }
            if (card == 39714 && triggers[0] == "roze_birth")
            {
                bool donorHasPenis = duelScopes.TryGetValue("duelTargets", out var donors) && donors?.Count == 1
                    && donors[0]?.Body?.HasBodyTag("penis") == true;
                appendStrings["rozeDonor"] = new List<string> { donorHasPenis ? "penis" : "vagina" };
            }
            if (card == 59500 && triggers[0] == "zero_battle")
            {
                if (!appendStrings.TryGetValue("duelCounters", out var dmg) || dmg?.Count != 1
                    || !int.TryParse(dmg[0], out int battleDamage) || battleDamage <= 0) return false;
                SetActionRange(appendStrings, "zeroSegments", battleDamage);
            }
            if (card is >= 79640 and <= 79644 && triggers[0] is not ("break_duelist" or "discard" or "negate" or "negate_attack")
                && !SetToyRange(appendStrings)) return false;
            recoveryKiss = card == 199631 && triggers[0] == "endPhase";
            if ((card, triggers[0]) is (59530, "doll") or (59532, "torment") or (59535, "flame") or (79530, "slave_torment")
                or (79651, "den"))
            {
                if (!appendStrings.TryGetValue("duelCounters", out var damage) || damage?.Count != 1
                    || !int.TryParse(damage[0], out int amountDealt) || amountDealt <= 0) return false;
                int intensity = amountDealt;
                // S1-A applies only to the four ShadDOLL hits. Goblin Den shares the JSON keys
                // and still uses raw damage. Never write the reduced value back to duelCounters.
                if (card != 79651)
                {
                    var recipient = duelScopes["duelOpponent"][0];
                    bool master = card == 59532 && appendStrings.TryGetValue("shadowScene", out var scene)
                        && scene.Count == 1 && scene[0] == "master";
                    duelScopes.TryGetValue("duelSource", out var sources);
                    var attacker = sources?.Count == 1 ? sources[0] : null;
                    intensity = ShadowIntensity(card, amountDealt,
                        MistEra.Duels.EraDuelRoster.ExactGender(recipient) == "Male", master,
                        attacker, recipient);
                    if (card == 79530)
                    {
                        bool selfCopy = attacker != null && recipient != null && attacker.SocialIdentity == recipient.SocialIdentity;
                        bool stolen = appendStrings.TryGetValue("pulsateStolen", out var st) && st.Count == 1 && st[0] == "1";
                        appendStrings["pulsateAttacker"] = new List<string> { selfCopy ? "self" : stolen ? "stolen" : "own" };
                        if (selfCopy) abnormalExpTarget = recipient.SocialIdentity;
                    }
                    else if (amountDealt >= 8000 && !master && ApplyShadowTraitLoss(card, recipient, apply: false))
                    {
                        appendStrings["shadowTraitLost"] = new List<string> { "1" };
                        shadowTraitCard = card;
                        shadowTraitTarget = recipient;
                    }
                }
                SetActionRange(appendStrings, "damageSegments", intensity);
            }
            if (card == 79530 && triggers[0] == "pulsate")
            {
                var stolenTarget = duelScopes.TryGetValue("duelTargets", out var pt) && pt.Count == 1 ? pt[0] : null;
                var oppDuelist = duelScopes.TryGetValue("duelOpponent", out var po) && po.Count == 1 ? po[0] : null;
                bool selfCopy = stolenTarget != null && oppDuelist != null && stolenTarget.SocialIdentity == oppDuelist.SocialIdentity;
                appendStrings["pulsateSelfCopy"] = new List<string> { selfCopy ? "1" : "0" };
            }
            if (card == 79530 && triggers[0] == "reaction"
                && !(appendStrings.TryGetValue("pulsateCaptive", out var pc) && pc.Count == 1 && pc[0] == "1"))
            {
                var target = duelScopes.TryGetValue("duelTargets", out var rt) && rt.Count == 1 ? rt[0] : null;
                var owner = duelScopes.TryGetValue("duelOwner", out var ro) && ro.Count == 1 ? ro[0] : null;
                PulsateMeshachrerProfile(target, owner, out int obedience, out int strength, out string closing, out _);
                appendStrings["meshachrerObedience"] = new List<string> { obedience.ToString(System.Globalization.CultureInfo.InvariantCulture) };
                appendStrings["meshachrerClosing"] = new List<string> { closing };
                SetActionRange(appendStrings, "meshachrerSegments", strength);
            }
            if (IsMindControlCommand(card) || card is 59840 or 99737 or 79884 ||
                card == 79885 && triggers[0] == "massage" || card == 199631 && triggers[0] == "direct")
            {
                int count = 0;
                if (appendStrings.TryGetValue("duelCounters", out var data) && data.Count == 1)
                    int.TryParse(data[0], out count);
                if (card == 79884)
                {
                    bool broadcast = (count & 0x10000) != 0;
                    int amount = count & 0xffff;
                    if (broadcast) PendingBroadcast(appendStrings, amount);
                    SetActionRange(appendStrings, "mcMain", broadcast && triggers[0] == "room" ? amount / 20 : amount);
                    if (duelScopes.TryGetValue("duelOpponent", out var sqTargets) && sqTargets.Count == 1)
                    {
                        string g = MistEra.Duels.EraDuelRoster.ExactGender(sqTargets[0]);
                        if (g == "Male") appendStrings["mcBody"] = new List<string> { "male" };
                        else if (g == "Futanari") appendStrings["mcBody"] = new List<string> { "futa" };
                        MindControlBust(card, sqTargets[0].Body, appendStrings);
                    }
                }
                else if (card == 199631) SetActionRange(appendStrings, "mcMain", count / 5);
                else if (card == 79885)
                {
                    int intensity = Math.Min(count & 0xffff, 300) * 10;
                    SetActionRange(appendStrings, "mcMain", intensity);
                    // The fallback restores no stamina or energy, so the ERB fee uses its minimum.
                    if ((count & 0x20000) != 0)
                    {
                        appendStrings["mcCandle"] = new List<string> { "1" };
                        appendStrings["duelMassageFee"] = new List<string> { (1000 + intensity).ToString(System.Globalization.CultureInfo.InvariantCulture) };
                    }
                    if ((count & 0x10000) != 0)
                    {
                        SetActionRange(appendStrings, "mcChannel", 100);
                        PendingBroadcast(appendStrings, MindControlPayout(card, intensity, 0));
                    }
                }
                else if (!IsMindControlCommand(card)) SetActionRange(appendStrings, "mcMain", count * 50);
                else if (!appendStrings.ContainsKey("mcContinuation"))
                {
                    commandId = card;
                    commandUser = duelScopes["duelOwner"][0];
                    var mcPartner = duelScopes.TryGetValue("duelOpponent", out var mcOpps) && mcOpps.Count == 1 ? mcOpps[0] : null;
                    commandRank = MindControlRank(card, commandUser, mcPartner);
                    CommandNarration(card, commandUser, commandRank, appendStrings);
                    channel = (count & 0x10000) != 0;
                    copies = count & 0xffff;
                    int sensitivity = card == 79847 ? commandUser.GetSkillLevel("skill_sensitivity_M") : 0;
                    commandIntensity = 50 * (commandRank + sensitivity + copies + 1);
                    SetActionRange(appendStrings, "mcMain", commandIntensity);
                }
            }
            if (card == 79850 && triggers[0] == "overload"
                && duelScopes.TryGetValue("duelOpponent", out var ovTargets) && ovTargets.Count == 1
                && duelScopes.TryGetValue("duelOwner", out var ovOwners) && ovOwners.Count == 1)
            {
                var victim = ovTargets[0];
                var master = ovOwners[0];
                RollText(appendStrings, "mcPos", 3);
                if (master.SocialIdentity?.Stats?.HasTrait("trait_Singular_Sadist") == true)
                {
                    appendStrings["mcSadist"] = new List<string> { "1" };
                    RollText(appendStrings, "mcSadistVar", 2);
                }
                if (victim.Body?.HasBodyTrait("trait_BodyType_petite") == true)
                    appendStrings["mcSmall"] = new List<string> { "1" };
                MindControlBust(card, victim.Body, appendStrings);
            }
            if (card == 99631 && triggers[0] is "convert" or "convert_solo")
            {
                int total = appendStrings.TryGetValue("duelCounters", out var cv) && cv.Count == 1 && int.TryParse(cv[0], out int n) ? n : 1;
                if (total > 1) appendStrings["mcConvertMulti"] = new List<string> { "1" };
                if (triggers[0] == "convert") RollText(appendStrings, "mcConvertStage1", 2);
            }
            if (card == 99730 && triggers[0] == "take_breast"
                && duelScopes.TryGetValue("duelTargets", out var tbTargets) && tbTargets.Count == 1)
                MindControlBust(card, tbTargets[0].Body, appendStrings);
            if (card is 199551 or 99550)
            {
                if (appendStrings.TryGetValue("duelCounters", out var counts) && counts?.Count == 1)
                    int.TryParse(counts[0], out copies);
                if (card == 199551)
                {
                    int segments = AnusphereSegments(triggers[0], copies);
                    if (segments == 0) return false;
                    appendStrings["anusphereSegments"] = new List<string> { segments.ToString(System.Globalization.CultureInfo.InvariantCulture), "0" };
                    appendStrings["anusphereSegmentsRepeat"] = new List<string> { (segments * 3).ToString(System.Globalization.CultureInfo.InvariantCulture) };
                }
                else
                {
                    windActor = duelScopes["duelOpponent"][0];
                    windArousal = triggers[0] == "wind";
                    windFollowup = triggers[0] == "rewrite_repeat";
                }
            }
            if (card == 59554 && triggers[0] is "finish" or "finish_opponent")
                finisherTarget = duelScopes[triggers[0] == "finish" ? "duelTargets" : "duelOpponent"][0];
            if (card is >= 39891 and <= 39894 or 59770 or 59771 or >= 79742 and <= 79744 or 99616)
                KaikanjuRound(triggers[0], appendStrings, duelScopes, roster);
            if (card is >= 59865 and <= 59869 or 79875 or 99720 or 99721)
            {
                var action = RogueAction(triggers[0], duelScopes, roster, appendStrings);
                if (action == "") return false;
                if (action != null) appendStrings["rogueAction"] = new List<string> { action };
            }
            if (card == 59560 && triggers[0] == "seedbed_copy") seedbedActor = duelScopes["duelTargets"][0];
            if (triggers[0] == "sugar_drug" && duelScopes.TryGetValue("duelTargets", out var sugarTargets) && sugarTargets?.Count == 1)
                sugarDrugTarget = sugarTargets[0];
            if (swarmStages != null)
            {
                appendStrings["swarmStages"] = new List<string> { swarmStages };
                if (swarmStages != "pair") sugarDrugTarget = duelScopes["duelTargets"][0];
            }
            if (card == 79885 && triggers[0] == "contaminate" && duelScopes.TryGetValue("duelOwner", out var drugOwners) && drugOwners?.Count == 1)
                sugarDrugTarget = drugOwners[0];
            if (card is 39930 or 39931 or >= 59930 and <= 59932 or 79940 or 79941 or 99830
                || (card == 99831 && triggers[0] == "wall_owner"))
            {
                var bedroomActor = duelScopes["duelOwner"][0];
                if (MistEra.Duels.EraDuelRoster.ExactGender(bedroomActor) is not ("Female" or "Futanari")) return false;
                int births = bedroomActor.SocialIdentity.tentacleBirths;
                appendStrings["tentacleTier"] = new List<string> { births > 100 ? "2" : births > 50 ? "1" : "0" };
            }
            var birthScope = TentacleBirthScope(card, triggers[0]);
            if (birthScope != null)
            {
                birthActor = duelScopes[birthScope][0];
                if (MistEra.Duels.EraDuelRoster.ExactGender(birthActor) is not ("Female" or "Futanari")) return false;
            }
            if (card is 39774 or 39775 or 39776 or 59774 or 59775 or 99770 or 99771)
                DogmarraBranch(card, triggers[0], duelScopes, appendStrings);
            if (card == 39650 && triggers[0] == "regroup")
            {
                int gobCount = appendStrings.TryGetValue("duelCounters", out var gc) && gc?.Count == 1
                    && int.TryParse(gc[0], out int parsed) ? Math.Clamp(parsed, 1, 5) : 1;
                appendStrings["goblinRegroupSegments"] = new List<string> { gobCount.ToString(System.Globalization.CultureInfo.InvariantCulture), "0" };
                appendStrings["goblinRegroupSegmentsRepeat"] = new List<string> { (gobCount * 3).ToString(System.Globalization.CultureInfo.InvariantCulture) };
            }
            if ((card, triggers[0]) is (66676, "summon") or (66676, "synchro")
                or (79653, "rope") or (79653, "shield") or (79653, "reaction"))
            {
                if (GoblinLowPride(duelScopes["duelTargets"][0]))
                    appendStrings["goblinLowPride"] = new List<string> { "1" };
                else appendStrings.Remove("goblinLowPride");
            }
            if ((card, triggers[0]) is (59655, "summon") or (59655, "attach") or (59655, "reaction") or (79653, "rope"))
            {
                var rider = duelScopes["duelTargets"][0];
                string identity = rider.baseTemplateID ?? rider.BaseID;
                if (identity is "era_duel_1920" or "era_duel_1921" or "era_duel_1934")
                    appendStrings["riderIdentity"] = new List<string> { identity };
            }
            // Atriisade's replacement loop consumes a positive counter one round at a time.
            if (card == 59794 && triggers[0] == "replace" &&
                (!appendStrings.TryGetValue("duelCounters", out var materialCounts) || materialCounts?.Count != 1 ||
                 !int.TryParse(materialCounts[0], out int materialsBeforeDetach) || materialsBeforeDetach <= 0))
                return false;
            if (card == 59795 && triggers[0] == "summon")
                for (int round = 1; round <= 3; round++)
                    RollText(appendStrings, "chimereaVoice" + round, 10);
            if (card == 79693 && triggers[0] == "brand")
            {
                // ERB 79693 L145–165. Rolls 5–8 still perform the action in silence.
                for (int round = 1; round <= 4; round++)
                    RollText(appendStrings, "markReaction" + round, 9);
            }
            if (card == 59791 && triggers[0] == "milk")
                PrimeraMilk(duelScopes["duelSource"][0].FirstName, duelScopes["duelTargets"][0].FirstName,
                    duelScopes.TryGetValue("duelOwner", out var milkOwners) && milkOwners?.Count == 1
                        ? milkOwners[0]?.FirstName : null, appendStrings,
                    static count => UnityEngine.Random.Range(0, count),
                    static key => LocalizeDictionary.QueryThenParse(key));
            if (card is 59792 or 59795 && !IndecenturionBranch(triggers[0], duelScopes, appendStrings, roster,
                static count => UnityEngine.Random.Range(0, count))) return false;
            // The knights address the duelist even during solo actions. A title
            // can stand in for the name, but never supply a missing AP participant.
            if (card is 59791 or 59794 && triggers[0] == "endPhase")
                appendStrings["knightEnding"] = new List<string> { UnityEngine.Random.Range(0, 4).ToString() };
            if (card is 59790 or 59792 or 59793 or 59794 or 59795 || card == 59791 && triggers[0] is "reaction" or "endPhase")
            {
                string name = duelScopes.TryGetValue("duelOwner", out var knightOwners) && knightOwners?.Count == 1
                    ? knightOwners[0]?.FirstName : null;
                appendStrings["knightMaster"] = new List<string> {
                    string.IsNullOrEmpty(name) ? LocalizeDictionary.QueryThenParse("ed_59791_milk_master") : name
                };
                if (triggers[0] == "reaction")
                    appendStrings["knightReaction"] = new List<string> { BeastKnightReaction(card,
                        duelScopes["duelTargets"][0].FirstName, appendStrings["knightMaster"][0],
                        static count => UnityEngine.Random.Range(0, count),
                        static key => LocalizeDictionary.QueryThenParse(key)) };
            }
            if (card == 39904 && triggers[0] == "laser")
            {
                var target = duelScopes["duelTargets"][0];
                // JP 39904 L193. Copies must use the same identity for the voice and the event's MM10 budget.
                bool primera = (target.baseTemplateID ?? target.BaseID) == "era_duel_2130";
                appendStrings["mmLaserPrimera"] = new List<string> { primera ? "1" : "0" };
                if (primera)
                    RollText(appendStrings, "voice", 20);
                else
                {
                    RollText(appendStrings, "laserOpen", 3);
                    int line = UnityEngine.Random.Range(0, 10) * 3 + UnityEngine.Random.Range(0, 3);
                    appendStrings["laserA"] = new List<string> { line.ToString() };
                    RollText(appendStrings, "laserB", 10);
                    RollText(appendStrings, "laserC", 10);
                }
            }
            if (card == 39912 && triggers[0] == "spread")
            {
                int score = duelScopes["duelTargets"][0].GetEraMarkScore();
                appendStrings["mmBoxArm"] = new List<string> { PoisonBoxSpreadArm(score, UnityEngine.Random.Range(0, 10)).ToString() };
            }
            MachineRounds(card, triggers[0], appendStrings);
            if (card == 39910 && triggers[0] is ("tow" or "host_end"))
            {
                // JP L202, L650. MASTER is the owner, never the stored or equipped body.
                string owner = duelScopes.TryGetValue("duelOwner", out var towOwners) && towOwners?.Count == 1
                    ? towOwners[0]?.FirstName : null;
                if (string.IsNullOrEmpty(owner)) owner = LocalizeDictionary.QueryThenParse("ed_39901_call_master");
                if (triggers[0] == "host_end") appendStrings["mmTowMaster"] = new List<string> { owner };
                else TowNarration(duelScopes["duelTargets"][0].FirstName ?? "", owner, appendStrings,
                    static count => UnityEngine.Random.Range(0, count),
                    static key => LocalizeDictionary.QueryThenParse(key));
            }
            if (card == 39904 && triggers[0] == "defeated")
                LaserSoldierDefeated(duelScopes["duelTargets"][0].FirstName ?? "", appendStrings,
                    static count => UnityEngine.Random.Range(0, count),
                    static key => LocalizeDictionary.QueryThenParse(key));
            if (card == 39906 && triggers[0] == "defeated")
                WereDogDefeated(duelScopes["duelTargets"][0].FirstName ?? "", appendStrings,
                    static count => UnityEngine.Random.Range(0, count),
                    static key => LocalizeDictionary.QueryThenParse(key));
            if (card == 39906 && triggers[0] == "host_end")
                WereDogHostEnd(appendStrings,
                    static count => UnityEngine.Random.Range(0, count),
                    static key => LocalizeDictionary.QueryThenParse(key));
            if (card == 39907 && triggers[0] == "guard")
            {
                var target = duelScopes["duelTargets"][0];
                string masterName = duelScopes.TryGetValue("duelOwner", out var owners) && owners?.Count == 1
                    ? owners[0]?.FirstName ?? "" : "";
                MaidGuard(target.FirstName ?? "", masterName, appendStrings,
                    static count => UnityEngine.Random.Range(0, count),
                    static key => LocalizeDictionary.QueryThenParse(key));
            }
            if ((card == 39907 || card == 39909 || card == 39911) && triggers[0] == "conversion")
            {
                var target = duelScopes["duelTargets"][0];
                string masterName = duelScopes.TryGetValue("duelOwner", out var owners) && owners?.Count == 1
                    ? owners[0]?.FirstName ?? "" : "";
                MachineConversion(card, target.FirstName ?? "", masterName, appendStrings,
                    static count => UnityEngine.Random.Range(0, count),
                    static key => LocalizeDictionary.QueryThenParse(key));
            }
            if (card == 39908 && triggers[0] == "conversion")
            {
                var target = duelScopes["duelTargets"][0];
                string masterName = duelScopes.TryGetValue("duelOwner", out var owners) && owners?.Count == 1
                    ? owners[0]?.FirstName ?? "" : "";
                SwordMaidConversion(target.baseTemplateID ?? target.BaseID, target.FirstName ?? "", masterName,
                    appendStrings, static count => UnityEngine.Random.Range(0, count),
                    static key => LocalizeDictionary.QueryThenParse(key));
            }
            if (card == 39908 && triggers[0] == "defeated")
            {
                var target = duelScopes["duelTargets"][0];
                string masterName = duelScopes.TryGetValue("duelOwner", out var owners) && owners?.Count == 1
                    ? owners[0]?.FirstName ?? "" : "";
                SwordMaidDefeated(target.FirstName ?? "", masterName, appendStrings,
                    static count => UnityEngine.Random.Range(0, count),
                    static key => LocalizeDictionary.QueryThenParse(key));
            }
            if (card == 39908 && triggers[0] == "host_end")
            {
                var target = duelScopes["duelTargets"][0];
                string masterName = duelScopes.TryGetValue("duelOwner", out var owners) && owners?.Count == 1
                    ? owners[0]?.FirstName ?? "" : "";
                SwordMaidHostEnd(target.baseTemplateID ?? target.BaseID, target.FirstName ?? "", masterName,
                    appendStrings, static count => UnityEngine.Random.Range(0, count),
                    static key => LocalizeDictionary.QueryThenParse(key));
            }
            if (card == 39907 && triggers[0] == "host_end")
            {
                var target = duelScopes["duelTargets"][0];
                string masterName = duelScopes.TryGetValue("duelOwner", out var owners) && owners?.Count == 1
                    ? owners[0]?.FirstName ?? "" : "";
                MaidHostEnd(target.FirstName ?? "", masterName, appendStrings,
                    static count => UnityEngine.Random.Range(0, count),
                    static key => LocalizeDictionary.QueryThenParse(key));
            }
            if (card == 39909 && triggers[0] == "host_end")
                EngineerHostEnd(duelScopes["duelTargets"][0].FirstName ?? "", appendStrings,
                    static count => UnityEngine.Random.Range(0, count),
                    static key => LocalizeDictionary.QueryThenParse(key));
            if (card == 39901 && triggers[0] == "call")
            {
                var target = duelScopes["duelTargets"][0];
                string masterName = duelScopes.TryGetValue("duelOwner", out var owners) && owners?.Count == 1
                    ? owners[0]?.FirstName ?? "" : "";
                DrillGolemCall(target.FirstName ?? "", masterName, appendStrings,
                    static count => UnityEngine.Random.Range(0, count),
                    static key => LocalizeDictionary.QueryThenParse(key));
            }
            if (card == 39901 && triggers[0] == "revive")
            {
                var target = duelScopes["duelTargets"][0];
                string masterName = duelScopes.TryGetValue("duelOwner", out var owners) && owners?.Count == 1
                    ? owners[0]?.FirstName ?? "" : "";
                string targetCardId = appendStrings.TryGetValue("duelTargetCardId", out var tIds) && tIds?.Count > 0
                    ? tIds[0] : "";
                DrillGolemRevive(target.baseTemplateID ?? target.BaseID, targetCardId, target.GetEraMarkScore(),
                    target.FirstName ?? "", masterName, appendStrings,
                    static count => UnityEngine.Random.Range(0, count),
                    static key => LocalizeDictionary.QueryThenParse(key));
            }
            if (card == 39901 && triggers[0] == "host_end")
                DrillGolemHostEnd(duelScopes["duelTargets"][0].FirstName ?? "", appendStrings,
                    static count => UnityEngine.Random.Range(0, count),
                    static key => LocalizeDictionary.QueryThenParse(key));
            if (card == 39902 && triggers[0] == "call")
            {
                var target = duelScopes["duelTargets"][0];
                string masterName = duelScopes.TryGetValue("duelOwner", out var owners) && owners?.Count == 1
                    ? owners[0]?.FirstName ?? "" : "";
                ChainsawGolemCall(target.FirstName ?? "", masterName, appendStrings,
                    static count => UnityEngine.Random.Range(0, count),
                    static key => LocalizeDictionary.QueryThenParse(key));
            }
            if (card == 39902 && triggers[0] == "revive")
                ChainsawRevive(duelScopes["duelTargets"][0], appendStrings,
                    static key => LocalizeDictionary.QueryThenParse(key));
            if (card == 39902 && triggers[0] == "host_end")
                ChainsawGolemHostEnd(duelScopes["duelTargets"][0].FirstName ?? "", appendStrings,
                    static count => UnityEngine.Random.Range(0, count),
                    static key => LocalizeDictionary.QueryThenParse(key));
            if (card == 39903 && triggers[0] == "counter")
            {
                var target = duelScopes["duelTargets"][0];
                PawnCounter((target.baseTemplateID ?? target.BaseID) == "era_duel_2130",
                    target.GetEraMarkScore(), target.FirstName ?? "", appendStrings,
                    static count => UnityEngine.Random.Range(0, count),
                    static key => LocalizeDictionary.QueryThenParse(key));
            }
            if (card == 39903 && triggers[0] == "counter_weak")
            {
                var target = duelScopes["duelTargets"][0];
                string masterName = duelScopes.TryGetValue("duelOwner", out var owners) && owners?.Count == 1
                    ? owners[0]?.FirstName ?? "" : "";
                PawnCounterWeak(target.GetEraMarkScore(), target.FirstName ?? "", masterName, appendStrings,
                    static count => UnityEngine.Random.Range(0, count),
                    static key => LocalizeDictionary.QueryThenParse(key));
            }
            if (card == 39903 && triggers[0] == "legatia")
                LegatiaPulse(duelScopes["duelTargets"][0].GetEraMarkScore(), duelScopes["duelTrudea"][0].GetEraMarkScore(),
                    appendStrings, static count => UnityEngine.Random.Range(0, count),
                    static key => LocalizeDictionary.QueryThenParse(key));
            if (card == 39903 && triggers[0] == "pulse")
                TrudeaPulse(appendStrings, static count => UnityEngine.Random.Range(0, count),
                    static key => LocalizeDictionary.QueryThenParse(key));
            if (card == 39903 && triggers[0] == "pulse_v")
                PrimeraPulse(appendStrings, static count => UnityEngine.Random.Range(0, count),
                    static key => LocalizeDictionary.QueryThenParse(key));
            if (card == 39907 && triggers[0] == "restore")
            {
                var target = duelScopes["duelTargets"][0];
                var owner = duelScopes.TryGetValue("duelOwner", out var masters) && masters?.Count == 1
                    ? masters[0] : null;
                if (owner?.Body?.HasBodyTag("penis") == true && target.Body?.HasBodyTag("vagina") == true
                    && target.SocialIdentity != owner.SocialIdentity)
                    appendStrings["mmPossession"] = new List<string> { "yes" };
                string identity = target.baseTemplateID ?? target.BaseID;
                int no = identity?.StartsWith("era_duel_", StringComparison.Ordinal) == true
                    && int.TryParse(identity.Substring(9), out int parsed) ? parsed : 0;
                MaidRestore(no, target.GetEraMarkScore(), target.Body != null && EventUtility.IsVirginAt(target, "vagina"),
                    target.FirstName ?? "", owner?.FirstName, appendStrings,
                    static count => UnityEngine.Random.Range(0, count),
                    static key => LocalizeDictionary.QueryThenParse(key));
            }
        }

        var control = scr_System_CentralControl.current;
        var campaign = scr_System_CampaignManager.current;
        var manager = scr_UpdateHandler.current?.EventHandler;
        var serializer = scr_System_Serializer.current;
        if (control == null || (!allowSafeMode && control.isSafeMode) || campaign == null || manager == null ||
            serializer == null || serializer.MasterList == null ||
            campaign.FindInstanceByID(selfActor.RefID) != selfActor)
            return false;

        string FirstValue(string key) =>
            appendStrings.TryGetValue(key, out var values) && values != null && values.Count > 0 ? values[0] : "";
        var candidates = serializer.MasterList.Events.GetDuelCandidates(FirstValue("duelCardId"), FirstValue("duelTrigger"));
        EraDuelTiming.Mark("eligibility + lookup", candidates.Count);
        if (candidates.Count == 0) return false;

        EventInstance best = null;
        int bestPriority = int.MinValue;
        for (int i = 0; i < candidates.Count; i++)
        {
            var def = candidates[i];
            if (def == null) continue;
            if (best != null && def.priority < bestPriority) continue;

            // Rejected candidates were never queued. Clear must not flush logs or run callbacks.
            var ev = CreateDuelEvent(selfActor, def.ID, roster);
            ev.QuietDiscard = true;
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
        best.PromoteProbe();
        EraDuelTiming.Mark("validated " + best.CurrentEventID);
        if (onNephilimFightBack != null && best.CurrentEventID == "EraDuel_59532_torment")
        {
            var scene = best;
            best.OnCompleted(() =>
            {
                if (scene.AppendStrings.TryGetValue("nephilimChoice", out var choice)
                    && choice.Count == 1 && choice[0] == "fight")
                    onNephilimFightBack();
            });
        }
        if (recoveryKiss)
        {
            var done = onCompleted;
            onCompleted = () =>
            {
                if (best.AppendStrings.ContainsKey("mcKissed"))
                {
                    RecoverAfterKiss(duelScopes["duelOwner"][0]);
                    RecoverAfterKiss(duelScopes["duelOpponent"][0]);
                }
                done?.Invoke();
            };
        }
        if (commandUser != null)
        {
            long before = commandUser.Body.ClimaxOccurrenceCount;
            var done = onCompleted;
            onCompleted = () =>
            {
                if (!best.AppendStrings.ContainsKey("mcResolved")) { done?.Invoke(); return; }
                bool climaxed = commandUser.Body.ClimaxOccurrenceCount > before;
                bool solo = IsDefined(commandUser, roster);
                var partner = duelScopes.TryGetValue("duelOpponent", out var opponents) && opponents.Count == 1 ? opponents[0] : null;
                bool paired = partner != null && partner.SocialIdentity != commandUser.SocialIdentity &&
                    partner.Body?.HasBodyTag("penis") == true;
                string action = MindControlContinuation(commandId, commandRank, climaxed,
                    commandUser.GetEraABL(Character_Trainable.EraABL.Lust, partner) >= 3);
                bool allowed = action switch
                {
                    "mcSelf" or "mcAgain" => solo,
                    "mcRide" => paired && commandUser.Body.HasBodyTag("vagina"),
                    "mcDeep" or "mcOral" => paired && commandUser.Body.HasBodyTag("mouth"),
                    _ => false
                };
                int extra = allowed ? commandId == 79842 && commandRank >= 5 ? 2 : 1 : 0;
                int multiplier = commandId == 79842 ? Math.Min(5, commandRank) : 1;
                bool preview = copies >= 3;
                void Advance()
                {
                    while (extra > 0 || preview || channel && solo)
                    {
                        var next = new Dictionary<string, List<string>>(appendStrings)
                        {
                            ["mcContinuation"] = new List<string> { "1" }
                        };
                        next.Remove("mcMain");
                        if (extra > 0)
                        {
                            extra--;
                            if (commandId >= 79848)
                            {
                                next["mcFollow"] = new List<string> { action };
                                if (action == "mcSelf") RollText(next, "mcFantasy", 3);
                                if (action == "mcOral") RollText(next, "mcNoun", 2);
                            }
                            if (commandId == 79842 && commandRank >= 5 && extra == 0)
                                next["mcLastExtra"] = new List<string> { "1" };
                            if (commandId == 79845) RollText(next, "mcEnd", 2);
                            SetActionRange(next, action, commandIntensity * multiplier);
                        }
                        else if (preview)
                        {
                            preview = false;
                            next["mcBonusPreview"] = new List<string> {
                                MindControlBonusPreview(commandId, copies, climaxed)
                            };
                        }
                        else
                        {
                            channel = false;
                            if (commandId == 79847 && climaxed) next["mcClimaxed"] = new List<string> { "1" };
                            SetActionRange(next, "mcChannel", 100 * (commandId == 79842 ? multiplier + 1 : 1));
                            PendingBroadcast(next, MindControlPayout(commandId, commandIntensity, commandRank));
                        }
                        if (TryStartTrigger(selfActor, duelScopes, next, Advance, onLine, onDebug, allowSafeMode, roster)) return;
                    }
                    done?.Invoke();
                }
                Advance();
            };
        }
        if (windActor != null && !windArousal && !windFollowup)
        {
            int rank = windActor.GetSkillLevel("skill_sensitivity_A");
            bool first = windActor.Skills.GetExperience("experience_sex_A") == 0;
            long before = windActor.Body.ClimaxOccurrenceCount;
            var done = onCompleted;
            onCompleted = () =>
            {
                if (!best.AppendStrings.ContainsKey("windResolved")) { done?.Invoke(); return; }
                int remaining = WindExtraRounds(rank, (int)(windActor.Body.ClimaxOccurrenceCount - before));
                var next = new Dictionary<string, List<string>>(appendStrings)
                    { ["duelTrigger"] = new List<string> { "rewrite_repeat" } };
                void Advance()
                {
                    if (remaining-- > 0 && TryStartTrigger(selfActor, duelScopes, next, Advance,
                        onLine, onDebug, allowSafeMode, roster)) return;
                    if (WindRaisesRank(rank, copies, first))
                        windActor.GetSkill("skill_sensitivity_A")?.ForceLevel(rank + 1);
                    done?.Invoke();
                }
                Advance();
            };
        }
        if (onCompleted != null) best.OnCompleted(onCompleted);
        if (!manager.StartEvent(best, false)) return false;
        EraDuelTiming.Started(best);
        if (windArousal) roster?.ApplyWind(windActor);
        else if (windActor != null)
        {
            if (!windFollowup) COM_MadMachine.ApplyAphrodisiac(windActor.Stats);
            windActor.Skills.AddExperienceByID("experience_sex_A_expansion", UnityEngine.Random.Range(1, 3));
        }
        finisherTarget?.Skills.AddExperienceByID("experience_sex_A_expansion", UnityEngine.Random.Range(1, 3));
        if (birthActor != null) birthActor.SocialIdentity.tentacleBirths++;
        if (sugarDrugTarget?.Stats != null) COM_MadMachine.ApplyAphrodisiac(sugarDrugTarget.Stats);
        if (abnormalExpTarget != null)
            abnormalExpTarget.AddAbnormalExperience("shaddoll_pulsate_self_torment", "E.R.A.ShadDOLL.Pulsate self-copy whipping");
        if (shadowTraitTarget != null) ApplyShadowTraitLoss(shadowTraitCard, shadowTraitTarget, apply: true);
        // These two ERB awards precede the action and do not depend on its availability.
        if (seedbedActor != null)
        {
            var awards = SeedbedExperience();
            seedbedActor.Skills.AddExperienceByID("experience_sex_A_expansion", awards.expansion);
            seedbedActor.Skills.AddExperienceByID("experience_sex_A_climax", awards.climax);
        }
        EraDuelTiming.Mark("switch begin");
        campaign.ChangeCurrentViewMode(ViewMode.View_Logs);
        EraDuelTiming.Mark("switch returned");
        using (EraDuelTiming.BeginRun(best)) manager.Run();
        EraDuelTiming.Mark("event run returned");
        campaign.NotifyUpdate(false);
        EraDuelTiming.Mark("notify update returned");
        return true;
    }
}
