using System;
using System.Collections.Generic;

/// <summary>Unity-only handoff for a committed duel interaction. No planner or replay calls this.</summary>
public static class EraDuelEvents
{
    public const string EventId = "EraDuel_Interaction";

    internal static bool CanApplyPilicaStageEight(Character_Trainable source, Character_Trainable recipient,
        MistEra.Duels.EraDuelRoster roster)
    {
        bool Defined(Character_Trainable actor) => roster?.HasDefinedActor(actor) ?? !actor.SocialIdentity.isTemporaryActor;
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
        if (card == 179813) return Defined("duelTargets");
        bool Has(string key, string part) => Single(key)?.Body?.HasBodyTag(part) == true;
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
        if (card is 39650 or 39651 or 39652 or 39653 or 59650 or 59651 or 59652 or 59655 or 66676 or 79651 or 79652 or 79653)
        {
            if (card == 39651 && trigger == "heal_master")
                return Pair("duelOwner", "duelTargets") && HasPenis("duelOwner");
            if (card == 39651 && trigger == "capture")
                return Pair("duelTargets", "duelSource") && HasPenis("duelSource");
            if (card == 59652 && trigger == "attach")
                return Pair("duelTargets", "duelSource") && HasPenis("duelSource");
            if (card == 79651 && trigger == "den")
                return Pair("duelSource", "duelOpponent") && HasPenis("duelSource");
            if ((card == 39652 && trigger == "train") || (card == 59650 && trigger == "stench")
                || (card == 59652 && trigger == "birth") || (card == 66676 && trigger == "levelTwo")
                || (card == 79653 && trigger == "rope"))
                return Defined("duelTargets");
            if (card == 39653 && trigger == "stop")
                return Pair("duelSource", "duelTargets");
            return Pair("duelSource", "duelTargets") && HasPenis("duelSource");
        }
        if (card is 39770 or 39771 or 39772 or 39774 or 39775 or 39776 or 59774 or 59775 or 79775 or 79777 or 99770 or 99771)
        {
            if (card is 39770 or 39772) return Pair("duelSource", "duelTargets") && HasPenis("duelSource");
            if (card is 39771 or 39776 or 79775 or 79777 or 99771) return Defined("duelTargets");
            if (card == 39774 || card == 59774) return Pair("duelSource", "duelOwner");
            if (card == 39775) return Pair("duelSource", "duelOwner") && HasPenis("duelOwner");
            if (card == 59775 && trigger == "endPhase_pet") return Pair("duelSource", "duelTargets") && HasPenis("duelTargets");
            if (card == 59775 && trigger == "endPhase_master") return Pair("duelSource", "duelOwner") && HasPenis("duelOwner");
            if (card == 99770 && trigger == "negate")
                return (Pair("duelSource", "duelTargets") && HasPenis("duelSource")) || Defined("duelTargets");
            return false;
        }
        if (card is 39630 or 39633 or 39634 or 59740 or 79779)
        {
            if (card is 39630 or 39633 or 39634 && trigger is "equip" or "place" or "seed")
                return Pair("duelSource", "duelTargets") && HasPenis("duelTargets");
            if (card == 59740 && trigger == "revive")
                return Pair("duelSource", "duelTargets");
            if ((card is 39633 or 39634 && trigger == "birth") || (card == 79779 && trigger == "feed"))
                return Defined("duelTargets");
            return false;
        }
        if (card is 59781 or 59782 or 59784)
        {
            if (card == 59784 && trigger == "summon")
                return Pair("duelSource", "duelTargets") && HasPenis("duelSource");
            return Defined("duelTargets");
        }
        if (card is 59791 or 59792 or 59794 or 79693)
        {
            if (card == 59791 && trigger == "milk")
                return Pair("duelSource", "duelTargets") && HasPenis("duelTargets");
            if (card == 59792 && trigger == "endPhase")
                return Defined("duelTargets") || Pair("duelSource", "duelOwner");
            return Defined("duelTargets");
        }
        if (card is 42501 or 42502 or 42503 or 42505 or 42506 or 42507)
            return Pair("duelOwner", "duelTargets") && HasPenis("duelOwner");
        if (card is 59530 or 59532 or 59535 or 79530)
        {
            if (card == 59535 && trigger == "heal")
                return Defined("duelOwner") || Defined("duelOpponent");
            if (card == 79530 && trigger is "pulsate" or "reaction")
                return Defined("duelTargets");
            return Defined("duelOpponent");
        }
        if (card is >= 51961 and <= 51965)
            return Pair("duelOwner", "duelTargets") && HasPenis("duelOwner");
        if (card is >= 39901 and <= 39913 or >= 79891 and <= 79894 or 99665 or 99666)
            return Defined("duelTargets");
        return true;
    }

    static bool IsMindControlCommand(int card) => card is >= 79840 and <= 79848 or 79853 or 79854 or 79855 or 79857;

    internal static int MindControlSegments(int intensity) => intensity switch
    {
        >= 500 => 5, >= 300 => 4, >= 200 => 3, >= 100 => 2, > 0 => 1, _ => 0
    };

    static string MindControlSkill(int card) => card switch
    {
        79840 => "skill_sexSkill_exposure",
        79841 => "skill_addiction_sex",
        79842 => "skill_addiction_masturbation",
        79843 => "skill_sensitivity_B",
        79844 => "skill_sensitivity_C",
        79845 => "skill_sensitivity_V",
        79846 => "skill_sensitivity_A",
        79847 => "skill_addiction_cum",
        _ => "skill_sexSkill_service"
    };

    static List<string> MindControlRange(int intensity) => new() { MindControlSegments(intensity).ToString(), "0" };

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

    // Sample ERB random branches for EraIndecenturion (59792 Trudea End Phase) once per committed event.
    static void IndecenturionBranch(int card, string trigger, Dictionary<string, List<Character_Trainable>> scopes,
        Dictionary<string, List<string>> values)
    {
        if (card != 59792 || trigger != "endPhase") return;
        bool hasOwner = scopes.TryGetValue("duelOwner", out var owners) && owners?.Count == 1 && owners[0] != null;
        bool hasSrc = scopes.TryGetValue("duelSource", out var srcs) && srcs?.Count == 1 && srcs[0] != null;
        bool pair = hasOwner && hasSrc && owners[0].SocialIdentity != srcs[0].SocialIdentity;
        bool hasPenis = hasOwner && owners[0].Body?.HasBodyTag("penis") == true;
        var pool = new List<string>(4) { "masturbate" };
        if (pair) pool.Add("kiss");
        if (pair && hasPenis) { pool.Add("handjob"); pool.Add("oral"); }
        values["indecenturionBranch"] = new List<string> { pool[UnityEngine.Random.Range(0, pool.Count)] };
    }

    // Sample 50/50 ERB branches for EraDogmarra once per committed event.
    static void DogmarraBranch(int card, string trigger, Dictionary<string, List<Character_Trainable>> scopes,
        Dictionary<string, List<string>> values)
    {
        bool HasPenis(string key) => scopes.TryGetValue(key, out var list) && list?.Count == 1
            && list[0]?.Body?.HasBodyTag("penis") == true;
        string pick = null;
        if (card == 39774 && trigger == "callPet")
            pick = HasPenis("duelOwner") && UnityEngine.Random.Range(0, 2) == 1 ? "paizuri" : "caress";
        else if (card == 39775 && trigger == "knight")
            pick = UnityEngine.Random.Range(0, 2) == 0 ? "oral" : "ride";
        else if (card == 39776 && trigger == "convert")
            pick = UnityEngine.Random.Range(0, 2) == 0 ? "masturbate" : "squat";
        else if (card == 59774 && trigger == "endPhase")
        {
            if (!HasPenis("duelOwner")) pick = "kiss_caress";
            else pick = UnityEngine.Random.Range(0, 2) == 0 ? "kiss_sex" : "service";
        }
        else if (card == 99770 && trigger == "negate")
        {
            bool paired = scopes.TryGetValue("duelSource", out var src) && src?.Count == 1
                && scopes.TryGetValue("duelTargets", out var tgt) && tgt?.Count == 1
                && src[0].SocialIdentity != tgt[0].SocialIdentity && HasPenis("duelSource");
            pick = !paired ? "solo" : UnityEngine.Random.Range(0, 2) == 0 ? "oral" : "vaginal";
        }
        if (pick != null) values["dogmarraBranch"] = new List<string> { pick };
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
        Character_Trainable windActor = null;
        Character_Trainable finisherTarget = null;
        Character_Trainable sugarDrugTarget = null;
        Character_Trainable commandUser = null;
        bool recoveryKiss = false;
        int commandId = 0, commandRank = 0, commandIntensity = 0;
        bool channel = false;
        bool windArousal = false, windFollowup = false;
        int copies = 0;
        if (appendStrings.TryGetValue("duelCardId", out var ids) && ids.Count > 0 && int.TryParse(ids[0], out int card)
            && appendStrings.TryGetValue("duelTrigger", out var triggers) && triggers.Count > 0)
        {
            if (!ResolveEligibility(card, triggers[0], duelScopes, roster, out string swarmStages)) return false;
            recoveryKiss = card == 199631 && triggers[0] == "endPhase";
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
                    appendStrings["mcMain"] = MindControlRange(broadcast && triggers[0] == "room" ? amount / 20 : amount);
                }
                else if (card == 199631) appendStrings["mcMain"] = MindControlRange(count / 5);
                else if (card == 79885)
                {
                    int intensity = Math.Min(count & 0xffff, 300) * 10;
                    appendStrings["mcMain"] = MindControlRange(intensity);
                    // The fallback restores no stamina or energy, so the ERB fee uses its minimum.
                    if ((count & 0x20000) != 0)
                    {
                        appendStrings["mcCandle"] = new List<string> { "1" };
                        appendStrings["duelMassageFee"] = new List<string> { (1000 + intensity).ToString(System.Globalization.CultureInfo.InvariantCulture) };
                    }
                    if ((count & 0x10000) != 0)
                    {
                        appendStrings["mcChannel"] = MindControlRange(100);
                        PendingBroadcast(appendStrings, MindControlPayout(card, intensity, 0));
                    }
                }
                else if (!IsMindControlCommand(card)) appendStrings["mcMain"] = MindControlRange(count * 50);
                else if (!appendStrings.ContainsKey("mcContinuation"))
                {
                    commandId = card;
                    commandUser = duelScopes["duelOwner"][0];
                    commandRank = commandUser.GetSkillLevel(MindControlSkill(card));
                    channel = (count & 0x10000) != 0;
                    copies = count & 0xffff;
                    int sensitivity = card == 79847 ? commandUser.GetSkillLevel("skill_sensitivity_M") : 0;
                    commandIntensity = 50 * (commandRank + sensitivity + copies + 1);
                    appendStrings["mcMain"] = MindControlRange(commandIntensity);
                }
            }
            if (card is 199551 or 99550)
            {
                if (appendStrings.TryGetValue("duelCounters", out var counts) && counts?.Count == 1)
                    int.TryParse(counts[0], out copies);
                if (card == 199551)
                {
                    int segments = AnusphereSegments(triggers[0], copies);
                    if (segments == 0) return false;
                    appendStrings["anusphereSegments"] = new List<string> { "0", segments.ToString() };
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
            var birthScope = TentacleBirthScope(card, triggers[0]);
            if (birthScope != null)
            {
                birthActor = duelScopes[birthScope][0];
                if (MistEra.Duels.EraDuelRoster.ExactGender(birthActor) is not ("Female" or "Futanari")) return false;
            }
            if (card is 39774 or 39775 or 39776 or 59774 or 99770)
                DogmarraBranch(card, triggers[0], duelScopes, appendStrings);
            if (card == 59792)
                IndecenturionBranch(card, triggers[0], duelScopes, appendStrings);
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
                bool solo = roster != null ? roster.HasDefinedActor(commandUser) : !commandUser.SocialIdentity.isTemporaryActor;
                var partner = duelScopes.TryGetValue("duelOpponent", out var opponents) && opponents.Count == 1 ? opponents[0] : null;
                bool paired = partner != null && partner.SocialIdentity != commandUser.SocialIdentity &&
                    partner.Body?.HasBodyTag("penis") == true;
                string action = MindControlContinuation(commandId, commandRank, climaxed,
                    commandUser.GetSkillLevel("skill_addiction_sex") >= 3);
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
                            next[action] = MindControlRange(commandIntensity * multiplier);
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
                            next["mcChannel"] = MindControlRange(100 * (commandId == 79842 ? multiplier + 1 : 1));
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
        if (windArousal) roster?.ApplyWind(windActor);
        else if (windActor != null)
        {
            if (!windFollowup) COM_MadMachine.ApplyAphrodisiac(windActor.Stats);
            windActor.Skills.AddExperienceByID("experience_sex_A_expansion", UnityEngine.Random.Range(1, 3));
        }
        finisherTarget?.Skills.AddExperienceByID("experience_sex_A_expansion", UnityEngine.Random.Range(1, 3));
        if (birthActor != null) birthActor.SocialIdentity.tentacleBirths++;
        if (sugarDrugTarget?.Stats != null) COM_MadMachine.ApplyAphrodisiac(sugarDrugTarget.Stats);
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
