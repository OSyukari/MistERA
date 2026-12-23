using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace MistEra.Duels.Ocg
{
    public enum OcgGoalZone { None, Monster, BackRow, Hand, Graveyard, Banished, Attached }
    public enum OcgGoalPosition { Any, Attack, Defense, FaceUp, FaceDown }

    public sealed class OcgGoalRequirement
    {
        public int CardId;
        public int Count = 1;
        public OcgGoalZone Zone;
        public int Column = -1;
        public OcgGoalPosition Position;
        public int HostId;
        public bool Opponent;

        public int MirroredColumn => Column < 0 ? Column : Column < 5 ? 4 - Column :
            Zone == OcgGoalZone.Monster ? 11 - Column : Column;

        public OcgGoalRequirement Copy(bool mirror = false)
        {
            var r = (OcgGoalRequirement)MemberwiseClone();
            if (mirror) r.Column = MirroredColumn;
            return r;
        }
    }

    public sealed class OcgActionHint
    {
        public int CardId;
        public string EffectId = "";
        public int TargetId;
        // Optional OCG Core extensions (backward-compatible with Unity DuelDecks.ActionHint)
        public string ActionKind;   // "SpSummon", "Summon", "Activate", "Set", "Attack", "Select"
        public uint Description;
        public bool Avoid;          // Penalize this action while chasing this endboard (e.g. avoid Zombie Vampire T1)

        public OcgActionHint Copy() => (OcgActionHint)MemberwiseClone();
    }

    public sealed class OcgGoal
    {
        public string Name = "";
        public bool Active = true;
        public bool Mirror = true;
        public int? MaxSummons;
        public readonly List<OcgGoalRequirement> Requirements = new List<OcgGoalRequirement>();
        public readonly List<OcgGoalRequirement> Placements = new List<OcgGoalRequirement>();
        public readonly List<OcgActionHint> Hints = new List<OcgActionHint>();
        public readonly List<OcgGoal> Alternatives = new List<OcgGoal>();

        public OcgGoal Copy()
        {
            var result = CopyBoard();
            foreach (var alt in Alternatives)
            {
                var copy = alt.CopyBoard();
                copy.MaxSummons = MaxSummons;
                result.Alternatives.Add(copy);
            }
            return result;
        }

        public OcgGoal CopyBoard(bool mirror = false)
        {
            var result = new OcgGoal { Name = Name, Active = Active, Mirror = Mirror, MaxSummons = MaxSummons };
            foreach (var req in Requirements) result.Requirements.Add(req.Copy(mirror));
            foreach (var p in Placements) result.Placements.Add(p.Copy(mirror));
            foreach (var h in Hints) result.Hints.Add(h.Copy());
            return result;
        }

        public bool MirrorExtraZone => Mirror && Alternatives.Count == 0 &&
            (Requirements.Exists(InExtraZone) || Placements.Exists(InExtraZone));

        static bool InExtraZone(OcgGoalRequirement item) => item.Zone == OcgGoalZone.Monster && item.Column >= 5;

        public static List<OcgGoal> ParseGoals(JToken token)
        {
            var result = new List<OcgGoal>();
            if (!(token is JArray arr)) return result;
            foreach (var item in arr)
            {
                if (!(item is JObject obj)) continue;
                var goal = ReadBoard(obj);
                goal.Name = (string)obj["name"] ?? "";
                goal.Active = obj["active"]?.Type == JTokenType.Boolean ? (bool)obj["active"] : true;
                goal.Mirror = obj["mirror"]?.Type == JTokenType.Boolean ? (bool)obj["mirror"] : false;
                if (obj["maxSummons"] != null && obj["maxSummons"].Type == JTokenType.Integer)
                    goal.MaxSummons = (int)obj["maxSummons"];
                if (obj["alternatives"] is JArray alts)
                {
                    foreach (var altToken in alts)
                    {
                        if (!(altToken is JObject altObj)) continue;
                        var alt = ReadBoard(altObj);
                        alt.Name = goal.Name;
                        alt.Active = goal.Active;
                        alt.Mirror = false;
                        alt.MaxSummons = goal.MaxSummons;
                        goal.Alternatives.Add(alt);
                    }
                }
                result.Add(goal);
            }
            return result;
        }

        public static JArray WriteGoals(IReadOnlyList<OcgGoal> goals)
        {
            var output = new JArray();
            if (goals == null) return output;
            foreach (var goal in goals)
            {
                var entry = new JObject { ["name"] = goal.Name ?? "", ["active"] = goal.Active, ["mirror"] = goal.Mirror };
                if (goal.MaxSummons.HasValue && goal.MaxSummons.Value >= 0)
                    entry["maxSummons"] = goal.MaxSummons.Value;
                WriteBoard(entry, goal);
                if (goal.Alternatives.Count > 0)
                {
                    var alts = new JArray();
                    foreach (var alt in goal.Alternatives)
                    {
                        var opt = new JObject();
                        WriteBoard(opt, alt);
                        alts.Add(opt);
                    }
                    entry["alternatives"] = alts;
                }
                output.Add(entry);
            }
            return output;
        }

        static OcgGoal ReadBoard(JObject obj)
        {
            var goal = new OcgGoal();
            ReadRows(obj["requirements"] as JArray, goal.Requirements);
            ReadRows(obj["placements"] as JArray, goal.Placements);
            if (obj["actionHints"] is JArray hints)
            {
                foreach (var h in hints)
                {
                    if (!(h is JObject row)) continue;
                    int cardId = row["cardId"]?.Type == JTokenType.Integer ? (int)row["cardId"] : 0;
                    string effectId = (string)row["effectId"] ?? "";
                    int targetId = row["targetId"]?.Type == JTokenType.Integer ? (int)row["targetId"] : 0;
                    string actionKind = (string)row["actionKind"];
                    uint desc = row["desc"]?.Type == JTokenType.Integer ? (uint)(long)row["desc"] : 0u;
                    bool avoid = row["avoid"]?.Type == JTokenType.Boolean && (bool)row["avoid"];
                    if (cardId <= 0) continue;
                    if (string.IsNullOrWhiteSpace(effectId))
                        effectId = !string.IsNullOrWhiteSpace(actionKind) ? actionKind.ToLowerInvariant()
                            : desc != 0 ? "desc:" + desc : "activate";
                    goal.Hints.Add(new OcgActionHint
                    {
                        CardId = cardId,
                        EffectId = effectId,
                        TargetId = targetId,
                        ActionKind = actionKind,
                        Description = desc,
                        Avoid = avoid
                    });
                }
            }
            return goal;
        }

        static void ReadRows(JArray arr, List<OcgGoalRequirement> dest)
        {
            if (arr == null) return;
            foreach (var entry in arr)
            {
                if (!(entry is JObject row)) continue;
                if (!Enum.TryParse((string)row["zone"], true, out OcgGoalZone zone) || zone == OcgGoalZone.None) continue;
                Enum.TryParse((string)row["position"] ?? "Any", true, out OcgGoalPosition pos);
                dest.Add(new OcgGoalRequirement
                {
                    CardId = row["cardId"]?.Type == JTokenType.Integer ? (int)row["cardId"] : 0,
                    Count = Math.Max(1, row["count"]?.Type == JTokenType.Integer ? (int)row["count"] : 1),
                    Zone = zone,
                    Column = row["column"]?.Type == JTokenType.Integer ? (int)row["column"] : -1,
                    Position = pos,
                    HostId = row["hostId"]?.Type == JTokenType.Integer ? (int)row["hostId"] : 0,
                    Opponent = row["opponent"]?.Type == JTokenType.Boolean && (bool)row["opponent"]
                });
            }
        }

        static void WriteBoard(JObject entry, OcgGoal goal)
        {
            entry["requirements"] = WriteRows(goal.Requirements);
            if (goal.Placements.Count > 0) entry["placements"] = WriteRows(goal.Placements);
            if (goal.Hints.Count > 0)
            {
                var hints = new JArray();
                foreach (var h in goal.Hints)
                {
                    if (h.CardId <= 0) continue;
                    string eff = !string.IsNullOrWhiteSpace(h.EffectId) ? h.EffectId
                        : !string.IsNullOrWhiteSpace(h.ActionKind) ? h.ActionKind.ToLowerInvariant()
                        : h.Description != 0 ? "desc:" + h.Description : "activate";
                    var row = new JObject { ["cardId"] = h.CardId, ["effectId"] = eff };
                    if (h.TargetId != 0) row["targetId"] = h.TargetId;
                    if (!string.IsNullOrWhiteSpace(h.ActionKind)) row["actionKind"] = h.ActionKind;
                    if (h.Description != 0) row["desc"] = h.Description;
                    if (h.Avoid) row["avoid"] = true;
                    hints.Add(row);
                }
                if (hints.Count > 0) entry["actionHints"] = hints;
            }
        }

        static JArray WriteRows(List<OcgGoalRequirement> items)
        {
            var rows = new JArray();
            foreach (var item in items)
            {
                var row = new JObject
                {
                    ["cardId"] = item.CardId,
                    ["count"] = item.Count,
                    ["zone"] = item.Zone.ToString(),
                    ["column"] = item.Column,
                    ["position"] = item.Position.ToString(),
                    ["hostId"] = item.HostId
                };
                if (item.Opponent) row["opponent"] = true;
                rows.Add(row);
            }
            return rows;
        }
    }

    public sealed class OcgGoalEvaluation
    {
        public string GoalName = "";
        public int MatchedCount;
        public int TotalCount;
        public bool Complete;
        public double ProgressRatio;
        public double BonusScore;
        public readonly List<string> Unmet = new List<string>();
    }

    // Evaluates OcgGoal requirements and action hints against live OcgBoard / OcgPrompt.
    public static class OcgGoalEvaluator
    {
        public const double RequirementWeight = 95.0;
        public const double CompleteBonusBase = 140.0;
        public const double CompleteBonusPerReq = 70.0;
        public const double PlacementBonus = 18.0;
        public const double IntermediateShaping = 24.0;
        public const double ActionHintWeight = 55.0;
        public const double AvoidHintPenalty = -220.0;

        public static OcgGoalEvaluation Evaluate(OcgBoard board, int corePlayer, IReadOnlyList<OcgGoal> goals)
        {
            if (goals == null || goals.Count == 0 || board == null) return null;
            OcgGoalEvaluation best = null;
            for (int i = 0; i < goals.Count; i++)
            {
                var g = goals[i];
                if (g == null || !g.Active) continue;
                var eval = EvaluateSingle(board, corePlayer, g, false);
                if (g.MirrorExtraZone)
                {
                    var mirrored = EvaluateSingle(board, corePlayer, g, true);
                    if (mirrored.BonusScore > eval.BonusScore) eval = mirrored;
                }
                for (int a = 0; a < g.Alternatives.Count; a++)
                {
                    var alt = EvaluateSingle(board, corePlayer, g.Alternatives[a], false);
                    alt.GoalName = g.Name;
                    if (alt.BonusScore > eval.BonusScore) eval = alt;
                }
                if (best == null || eval.BonusScore > best.BonusScore) best = eval;
            }
            return best;
        }

        static OcgGoalEvaluation EvaluateSingle(OcgBoard board, int corePlayer, OcgGoal goal, bool mirror)
        {
            var eval = new OcgGoalEvaluation { GoalName = goal.Name ?? "" };
            int total = 0, matched = 0;
            for (int i = 0; i < goal.Requirements.Count; i++)
            {
                var req = goal.Requirements[i];
                int need = Math.Max(1, req.Count);
                total += need;
                int found = CountMatching(board, corePlayer, req, mirror);
                int hit = Math.Min(need, found);
                matched += hit;
                if (hit < need)
                    eval.Unmet.Add($"{req.CardId}@{req.Zone} ({hit}/{need})");
            }
            eval.MatchedCount = matched;
            eval.TotalCount = total;
            eval.Complete = total > 0 && matched >= total;
            eval.ProgressRatio = total > 0 ? (double)matched / total : 0.0;
            double bonus = matched * RequirementWeight;
            if (eval.Complete) bonus += CompleteBonusBase + total * CompleteBonusPerReq;
            else
            {
                // Automatic intermediate shaping so minimal-hint endboards guide beam search toward unmet targets:
                // - Having an unmet Main/BackRow target in Hand or Banished earns partial shaping credit.
                // - Having >=2 monsters of the matching Level for an unmet Xyz target earns partial shaping credit.
                var p = board.Players[corePlayer];
                for (int i = 0; i < goal.Requirements.Count; i++)
                {
                    var req = goal.Requirements[i];
                    if (req.Opponent || req.CardId <= 0) continue;
                    if (CountMatching(board, corePlayer, req, mirror) >= Math.Max(1, req.Count)) continue;
                    if (HasInHandOrBanished(p, (uint)req.CardId))
                        bonus += IntermediateShaping;
                    else if (req.Zone == OcgGoalZone.Monster && OcgLibrary.TryGetCard((uint)req.CardId, out var row) && (row.type & OcgEraCards.TypeXyz) != 0)
                    {
                        uint rank = row.level & 0xff;
                        int readyMats = 0;
                        for (int m = 0; m < p.MZone.Length; m++)
                            if (p.MZone[m] != null && p.MZone[m].FaceUp && p.MZone[m].Level == rank) readyMats++;
                        if (readyMats >= 2) bonus += IntermediateShaping * 1.25;
                    }
                }
            }
            for (int i = 0; i < goal.Placements.Count; i++)
            {
                if (CountMatching(board, corePlayer, goal.Placements[i], mirror) > 0)
                    bonus += PlacementBonus;
            }
            eval.BonusScore = bonus;
            return eval;
        }

        static bool HasInHandOrBanished(OcgPlayerBoard p, uint code)
        {
            for (int i = 0; i < p.Hand.Count; i++) if (p.Hand[i].Code == code) return true;
            for (int i = 0; i < p.Removed.Count; i++) if (p.Removed[i].Code == code) return true;
            return false;
        }

        static int CountMatching(OcgBoard board, int corePlayer, OcgGoalRequirement req, bool mirror)
        {
            if (req.CardId <= 0) return 0;
            int side = req.Opponent ? 1 - corePlayer : corePlayer;
            var p = board.Players[side];
            int col = mirror ? req.MirroredColumn : req.Column;
            int count = 0;
            switch (req.Zone)
            {
                case OcgGoalZone.Monster:
                    for (int i = 0; i < p.MZone.Length; i++)
                    {
                        var c = p.MZone[i];
                        if (c == null || !MatchesCode(c, req.CardId)) continue;
                        if (col >= 0 && i != col) continue;
                        if (!MatchesPosition(c, req.Position, true)) continue;
                        count++;
                    }
                    break;
                case OcgGoalZone.BackRow:
                    for (int i = 0; i < p.SZone.Length; i++)
                    {
                        var c = p.SZone[i];
                        if (c == null || !MatchesCode(c, req.CardId)) continue;
                        if (col >= 0 && i != col) continue;
                        if (!MatchesPosition(c, req.Position, false)) continue;
                        count++;
                    }
                    break;
                case OcgGoalZone.Hand:
                    for (int i = 0; i < p.Hand.Count; i++)
                        if (MatchesCode(p.Hand[i], req.CardId)) count++;
                    break;
                case OcgGoalZone.Graveyard:
                    for (int i = 0; i < p.Grave.Count; i++)
                        if (MatchesCode(p.Grave[i], req.CardId)) count++;
                    break;
                case OcgGoalZone.Banished:
                    for (int i = 0; i < p.Removed.Count; i++)
                        if (MatchesCode(p.Removed[i], req.CardId)) count++;
                    break;
                case OcgGoalZone.Attached:
                    // Check Xyz overlay materials
                    for (int i = 0; i < p.MZone.Length; i++)
                    {
                        var host = p.MZone[i];
                        if (host == null) continue;
                        if (req.HostId > 0 && !MatchesCode(host, req.HostId)) continue;
                        for (int m = 0; m < host.Overlay.Count; m++)
                            if (host.Overlay[m] == (uint)req.CardId) count++;
                    }
                    // Also check Equip cards in SZone targeting host
                    for (int i = 0; i < p.SZone.Length; i++)
                    {
                        var eq = p.SZone[i];
                        if (eq == null || !eq.HasEquipTarget || !MatchesCode(eq, req.CardId)) continue;
                        if (req.HostId <= 0) { count++; continue; }
                        byte tc = (byte)(eq.EquipTarget & 0xff);
                        byte tl = (byte)((eq.EquipTarget >> 8) & 0xff);
                        byte ts = (byte)((eq.EquipTarget >> 16) & 0xff);
                        if (tc < 2 && tl == OcgLocation.MZone && ts < 7)
                        {
                            var host = board.Players[tc].MZone[ts];
                            if (host != null && MatchesCode(host, req.HostId)) count++;
                        }
                    }
                    break;
            }
            return count;
        }

        static bool MatchesCode(OcgCardInfo c, int cardId)
        {
            uint target = (uint)cardId;
            return c.Code == target || (c.CurrentCode != 0 && c.CurrentCode == target);
        }

        static bool MatchesPosition(OcgCardInfo c, OcgGoalPosition pos, bool isMonster)
        {
            switch (pos)
            {
                case OcgGoalPosition.Any: return true;
                case OcgGoalPosition.FaceUp: return c.FaceUp;
                case OcgGoalPosition.FaceDown: return !c.FaceUp;
                case OcgGoalPosition.Attack: return isMonster && c.FaceUp && c.Attacking;
                case OcgGoalPosition.Defense: return isMonster && c.FaceUp && !c.Attacking;
                default: return false;
            }
        }

        // Returns a search bonus when a candidate reply matches an active goal's ActionHint.
        public static double ActionHintBonus(OcgPrompt prompt, OcgReply reply, IReadOnlyList<OcgGoal> goals)
        {
            if (goals == null || goals.Count == 0 || prompt == null) return 0.0;
            uint cardCode = 0;
            uint desc = 0;
            string kind = null;
            uint targetCode = 0;

            if (prompt.Kind == OcgPromptKind.IdleCommand && !reply.IsBytes)
            {
                int cmd = reply.Value & 0xffff;
                int idx = reply.Value >> 16;
                switch (cmd)
                {
                    case 0: if ((uint)idx < prompt.Summonable.Count) { cardCode = prompt.Summonable[idx].Code; kind = "Summon"; } break;
                    case 1: if ((uint)idx < prompt.SpSummonable.Count) { cardCode = prompt.SpSummonable[idx].Code; kind = "SpSummon"; } break;
                    case 3: if ((uint)idx < prompt.MSettable.Count) { cardCode = prompt.MSettable[idx].Code; kind = "Set"; } break;
                    case 4: if ((uint)idx < prompt.SSettable.Count) { cardCode = prompt.SSettable[idx].Code; kind = "Set"; } break;
                    case 5:
                        if ((uint)idx < prompt.Activatable.Count)
                        {
                            cardCode = prompt.Activatable[idx].Card.Code;
                            desc = prompt.Activatable[idx].Description;
                            kind = "Activate";
                        }
                        break;
                }
            }
            else if (prompt.Kind == OcgPromptKind.SelectChain && !reply.IsBytes && reply.Value >= 0 && reply.Value < prompt.Activatable.Count)
            {
                cardCode = prompt.Activatable[reply.Value].Card.Code;
                desc = prompt.Activatable[reply.Value].Description;
                kind = "Activate";
            }
            else if (prompt.Kind == OcgPromptKind.SelectCard && reply.IsBytes && reply.Bytes != null && reply.Bytes.Length >= 2)
            {
                int idx = reply.Bytes[1];
                if ((uint)idx < prompt.Cards.Count)
                {
                    targetCode = prompt.Cards[idx].Card.Code;
                    kind = "Select";
                }
            }

            if (cardCode == 0 && targetCode == 0) return 0.0;
            double best = 0.0;
            bool matchedAny = false;
            for (int g = 0; g < goals.Count; g++)
            {
                var goal = goals[g];
                if (goal == null || !goal.Active) continue;
                // Automatic direct-goal bonus: summoning/activating/setting/searching any card in Requirements
                // gets strong search priority even with zero explicit actionHints!
                for (int r = 0; r < goal.Requirements.Count; r++)
                {
                    var req = goal.Requirements[r];
                    if (req.Opponent) continue;
                    if (cardCode != 0 && cardCode == (uint)req.CardId && (kind == "SpSummon" || kind == "Summon" || kind == "Activate" || kind == "Set"))
                    {
                        double direct = ActionHintWeight * 1.4;
                        if (!matchedAny || direct > best) { best = direct; matchedAny = true; }
                    }
                    else if (kind == "Select" && targetCode != 0 && targetCode == (uint)req.CardId)
                    {
                        double direct = ActionHintWeight * 0.8;
                        if (!matchedAny || direct > best) { best = direct; matchedAny = true; }
                    }
                }
                for (int i = 0; i < goal.Hints.Count; i++)
                {
                    var h = goal.Hints[i];
                    if (kind == "Select" && h.TargetId > 0 && targetCode == (uint)h.TargetId)
                    {
                        double w = h.Avoid ? AvoidHintPenalty : ActionHintWeight * 0.75;
                        if (!matchedAny || (h.Avoid ? w < best : w > best)) { best = w; matchedAny = true; }
                        continue;
                    }
                    if (cardCode == 0 || cardCode != (uint)h.CardId) continue;
                    if (h.Description != 0 && desc != h.Description) continue;
                    if (!string.IsNullOrEmpty(h.ActionKind) && !string.Equals(h.ActionKind, kind, StringComparison.OrdinalIgnoreCase)) continue;
                    double hw = h.Avoid ? AvoidHintPenalty : ActionHintWeight;
                    if (!matchedAny || (h.Avoid ? hw < best : hw > best)) { best = hw; matchedAny = true; }
                }
            }
            return matchedAny ? best : 0.0;
        }
    }
}
