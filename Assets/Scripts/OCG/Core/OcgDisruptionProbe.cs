using System;
using System.Collections.Generic;

namespace MistEra.Duels.Ocg
{
    public sealed class OcgDisruptionEvent
    {
        public uint CardCode;
        public byte Location;
        public uint Description;
        public bool Negated;
        public bool RemovedOpponentCard;
        public double Weight;
    }

    public sealed class OcgDisruptionReport
    {
        public double EffectiveDisruption;
        public int DistinctSources;
        public int Negates;
        public int Removals;
        public int IncomingDamage;
        public double ScoreBonus;
        public readonly List<OcgDisruptionEvent> Events = new List<OcgDisruptionEvent>();
    }

    // Evaluates a candidate endboard by fast-forwarding into a standardized opponent turn on an ocgcore snapshot
    // and observing which legal Quick Effects, negates, removals, traps, and handtraps actually fire and resolve.
    // Always restores the duel snapshot before returning.
    public static class OcgDisruptionProbe
    {
        // Standard universal OCG probe cards (only injected if supported by the loaded card/script library).
        const uint ProbeUpstartGoblin = 70368879;   // Normal Spell: draw from Deck (tests S/T negates, Ash, Droll)
        const uint ProbeKisikil = 36326160;         // Lv2: Normal Summon triggers SS from Deck (tests Photon Lord, Veiler, Ash, Fuwalos, Quick removals)
        const uint ProbeLilla = 32061192;           // Deck target for Ki-sikil
        const uint ProbeMst = 5318639;              // Quick-Play Spell: S/T destruction (tests S/T negates & backrow pressure)

        public const double DisruptionScoreScale = 90.0;

        public static OcgDisruptionReport Evaluate(OcgDuel duel, int me, byte[] initialPrompt = null, IList<uint> announceCodes = null, int maxSteps = 180)
        {
            var report = new OcgDisruptionReport();
            if (duel == null || duel.Ended) return report;

            var saved = duel.SaveState();
            try
            {
                int opp = 1 - me;
                var board = new OcgBoard();
                var prompt = new OcgPrompt();

                board.Read(duel);
                int startLpMe = board.Players[me].LP;
                int startTurn = duel.Turn;
                // If EndPhase already transitioned to the opponent's turn, probe THIS turn instead of skipping it!
                bool alreadyOppTurn = duel.TurnPlayer == opp;
                int oppTurn = alreadyOppTurn ? startTurn : startTurn + 1;

                // Inject standardized probe kit into opponent's hand/deck so the opponent can make real plays
                // (Normal Spell draw, Monster on-summon Special Summon from Deck, S/T interaction, Battle attacks).
                if (OcgDuelHost.Supports(ProbeLilla))
                    duel.AddCard(ProbeLilla, opp, opp, OcgLocation.Deck, 0, OcgPosition.FaceDownDefense);
                if (OcgDuelHost.Supports(ProbeUpstartGoblin))
                    duel.AddCard(ProbeUpstartGoblin, opp, opp, OcgLocation.Hand, 0, OcgPosition.FaceUpAttack);
                if (OcgDuelHost.Supports(ProbeKisikil))
                    duel.AddCard(ProbeKisikil, opp, opp, OcgLocation.Hand, 0, OcgPosition.FaceUpAttack);
                if (OcgDuelHost.Supports(ProbeMst))
                    duel.AddCard(ProbeMst, opp, opp, OcgLocation.Hand, 0, OcgPosition.FaceUpAttack);

                var sourceUses = new Dictionary<ulong, int>();
                byte[] lastPrompt = initialPrompt;
                int retries = 0;
                int oppFieldBefore = CountField(board.Players[opp]);
                OcgDisruptionEvent pendingEvent = null;

                // If the snapshot is currently waiting on a prompt, answer it first.
                if (lastPrompt != null && lastPrompt.Length > 0 && prompt.Parse(lastPrompt, 0))
                {
                    OcgReply firstReply;
                    if (duel.Turn < oppTurn)
                    {
                        firstReply = prompt.Player == me
                            ? PassOwnTurn(prompt, 0, announceCodes)
                            : (prompt.Kind == OcgPromptKind.SelectChain && !AnyForced(prompt) ? prompt.Pass() : OcgSimpleBot.Choose(prompt, 0, 0, announceCodes));
                    }
                    else
                    {
                        firstReply = prompt.Player == opp
                            ? ChooseProbeOpponentReply(prompt, 0, announceCodes)
                            : ChooseDefenderReply(prompt, 0, announceCodes, sourceUses, report, duel, board, opp, ref oppFieldBefore, out pendingEvent);
                    }
                    duel.Respond(firstReply);
                    lastPrompt = null;
                }

                // Drive the core through End Phase and the full opponent turn.
                for (int step = 0; step < maxSteps; step++)
                {
                    duel.Process();

                    byte[] b = duel.Buffer;
                    bool hasPrompt = false;
                    bool sawNegate = false;
                    int o = 0;
                    while (o < duel.Length)
                    {
                        int len = OcgMsg.Length(b, o);
                        if (len <= 0) break;
                        byte id = b[o];
                        if (id == OcgMsg.Win)
                        {
                            int winner = b[o + 1];
                            if (winner == me) report.EffectiveDisruption += 3.0;
                            else if (winner == opp) report.IncomingDamage += startLpMe;
                            Finalize(report);
                            return report;
                        }
                        if (id == OcgMsg.ChainNegated || id == OcgMsg.ChainDisabled)
                            sawNegate = true;
                        if (id == OcgMsg.Retry) { hasPrompt = true; retries++; }
                        else if (OcgMsg.IsPrompt(id))
                        {
                            lastPrompt = new byte[len];
                            Array.Copy(b, o, lastPrompt, 0, len);
                            hasPrompt = true;
                            retries = 0;
                        }
                        o += len;
                    }

                    // Check impact of the last disruption `me` activated on opp's turn
                    if (pendingEvent != null && duel.Turn == oppTurn)
                    {
                        board.Read(duel);
                        int oppFieldNow = CountField(board.Players[opp]);
                        if (sawNegate) { pendingEvent.Negated = true; report.Negates++; }
                        if (oppFieldNow < oppFieldBefore) { pendingEvent.RemovedOpponentCard = true; report.Removals++; }
                        double bonus = (pendingEvent.Negated ? 0.25 : 0.0) + (pendingEvent.RemovedOpponentCard ? 0.15 : 0.0);
                        pendingEvent.Weight += bonus;
                        report.EffectiveDisruption += bonus;
                        oppFieldBefore = oppFieldNow;
                        pendingEvent = null;
                    }

                    if (duel.Ended || duel.Turn > oppTurn) break;
                    if (!hasPrompt || lastPrompt == null) continue;
                    if (retries > 20) break;

                    prompt.Parse(lastPrompt, 0);
                    OcgReply reply;

                    if (duel.Turn < oppTurn)
                    {
                        // Pass/End our own turn cleanly to reach opponent's turn
                        if (prompt.Player == me)
                            reply = PassOwnTurn(prompt, retries, announceCodes);
                        else if (prompt.Kind == OcgPromptKind.SelectChain && !AnyForced(prompt))
                            reply = prompt.Pass();
                        else
                            reply = OcgSimpleBot.Choose(prompt, retries, 0, announceCodes);
                    }
                    else
                    {
                        // Opponent's turn!
                        if (prompt.Player == opp)
                        {
                            reply = ChooseProbeOpponentReply(prompt, retries, announceCodes);
                        }
                        else
                        {
                            // Our response window on opponent's turn: activate legal disruptions!
                            reply = ChooseDefenderReply(prompt, retries, announceCodes, sourceUses, report, duel, board, opp, ref oppFieldBefore, out pendingEvent);
                        }
                    }

                    duel.Respond(reply);
                }

                board.Read(duel);
                int endLpMe = board.Players[me].LP;
                report.IncomingDamage = Math.Max(0, startLpMe - endLpMe);
                report.DistinctSources = sourceUses.Count;
                Finalize(report);
                return report;
            }
            finally
            {
                duel.LoadState(saved);
                duel.FreeState(saved);
            }
        }

        static void Finalize(OcgDisruptionReport report)
        {
            report.ScoreBonus = report.EffectiveDisruption * DisruptionScoreScale - report.IncomingDamage * 0.025;
        }

        static OcgReply PassOwnTurn(OcgPrompt p, int retries, IList<uint> announceCodes)
        {
            if (retries > 0) return OcgSimpleBot.Choose(p, retries, OcgSimpleBot.ActionsPerTurn, announceCodes);
            switch (p.Kind)
            {
                case OcgPromptKind.IdleCommand:
                    if (p.CanEndPhase) return p.EndPhase();
                    break;
                case OcgPromptKind.BattleCommand:
                    if (p.CanEndPhase) return p.EndPhase();
                    if (p.CanMain2) return p.Main2();
                    break;
                case OcgPromptKind.SelectChain:
                    if (!AnyForced(p)) return p.Pass();
                    break;
                case OcgPromptKind.EffectYesNo:
                case OcgPromptKind.YesNo:
                    return p.No();
                case OcgPromptKind.StageAsk:
                    return p.Choose(p.BotDefault);
            }
            return OcgSimpleBot.Choose(p, retries, OcgSimpleBot.ActionsPerTurn, announceCodes);
        }

        static OcgReply ChooseProbeOpponentReply(OcgPrompt p, int retries, IList<uint> announceCodes)
        {
            if (retries > 0) return OcgSimpleBot.Choose(p, retries, 0, announceCodes);
            switch (p.Kind)
            {
                case OcgPromptKind.IdleCommand:
                    // Play probe spells (Upstart, MST) and Normal Summon Ki-sikil first, then Battle Phase!
                    for (int i = 0; i < p.Activatable.Count; i++)
                    {
                        uint c = p.Activatable[i].Card.Code;
                        if (c == ProbeUpstartGoblin || c == ProbeMst) return p.Activate(i);
                    }
                    for (int i = 0; i < p.Summonable.Count; i++)
                        if (p.Summonable[i].Code == ProbeKisikil) return p.Summon(i);
                    if (p.SpSummonable.Count > 0) return p.SpSummon(0);
                    if (p.Summonable.Count > 0) return p.Summon(0);
                    if (p.Activatable.Count > 0) return p.Activate(0);
                    if (p.CanBattlePhase) return p.BattlePhase();
                    if (p.CanEndPhase) return p.EndPhase();
                    break;
                case OcgPromptKind.BattleCommand:
                    if (p.Attackers.Count > 0) return p.Attack(0);
                    if (p.CanEndPhase) return p.EndPhase();
                    if (p.CanMain2) return p.Main2();
                    break;
                case OcgPromptKind.SelectChain:
                    // Opponent triggers its own on-summon effects (like Ki-sikil), passes unrelated chains
                    for (int i = 0; i < p.Activatable.Count; i++)
                        if (p.Activatable[i].Card.Code == ProbeKisikil || p.Activatable[i].Forced)
                            return p.Chain(i);
                    if (!AnyForced(p)) return p.Pass();
                    break;
                case OcgPromptKind.EffectYesNo:
                case OcgPromptKind.YesNo:
                    return p.Yes();
                case OcgPromptKind.StageAsk:
                    return p.Choose(p.BotDefault);
            }
            return OcgSimpleBot.Choose(p, retries, 0, announceCodes);
        }

        static OcgReply ChooseDefenderReply(OcgPrompt p, int retries, IList<uint> announceCodes,
            Dictionary<ulong, int> sourceUses, OcgDisruptionReport report, OcgDuel duel, OcgBoard board, int opp,
            ref int oppFieldBefore, out OcgDisruptionEvent recorded)
        {
            recorded = null;
            if (retries > 0) return OcgSimpleBot.Choose(p, retries, 0, announceCodes);

            if (p.Kind == OcgPromptKind.SelectChain && p.Activatable.Count > 0)
            {
                // Prefer a distinct physical disruption source that hasn't fired yet on this turn.
                int bestIdx = -1;
                int bestUses = int.MaxValue;
                bool forced = AnyForced(p);
                for (int i = 0; i < p.Activatable.Count; i++)
                {
                    var a = p.Activatable[i];
                    if (forced && !a.Forced) continue;
                    ulong key = ((ulong)a.Card.Location << 32) | a.Card.Code;
                    sourceUses.TryGetValue(key, out int uses);
                    if (uses < bestUses) { bestUses = uses; bestIdx = i; }
                }
                if (bestIdx >= 0 && bestUses < 3)
                {
                    var act = p.Activatable[bestIdx];
                    ulong key = ((ulong)act.Card.Location << 32) | act.Card.Code;
                    sourceUses[key] = bestUses + 1;
                    // Diminishing returns for repeat activations from the same physical card (P12.19 style)
                    double weight = bestUses == 0 ? 1.00 : bestUses == 1 ? 0.30 : 0.15;
                    report.EffectiveDisruption += weight;
                    board.Read(duel);
                    oppFieldBefore = CountField(board.Players[opp]);
                    recorded = new OcgDisruptionEvent
                    {
                        CardCode = act.Card.Code,
                        Location = act.Card.Location,
                        Description = act.Description,
                        Weight = weight
                    };
                    report.Events.Add(recorded);
                    return p.Chain(bestIdx);
                }
                if (!forced) return p.Pass();
            }

            if (p.Kind == OcgPromptKind.EffectYesNo)
            {
                ulong key = ((ulong)p.Card.Location << 32) | p.Card.Code;
                sourceUses.TryGetValue(key, out int uses);
                if (uses < 2)
                {
                    sourceUses[key] = uses + 1;
                    double weight = uses == 0 ? 0.85 : 0.25;
                    report.EffectiveDisruption += weight;
                    board.Read(duel);
                    oppFieldBefore = CountField(board.Players[opp]);
                    recorded = new OcgDisruptionEvent
                    {
                        CardCode = p.Card.Code,
                        Location = p.Card.Location,
                        Description = p.Description,
                        Weight = weight
                    };
                    report.Events.Add(recorded);
                    return p.Yes();
                }
                return p.No();
            }

            if (p.Kind == OcgPromptKind.StageAsk) return p.Choose(p.BotDefault);

            // When choosing a target on opponent's turn, prefer targeting opponent's cards first!
            if (p.Kind == OcgPromptKind.SelectCard && p.Min == 1 && p.Max == 1 && p.Cards.Count > 0)
            {
                for (int i = 0; i < p.Cards.Count; i++)
                    if (p.Cards[i].Card.Controller == opp) return p.Select(new[] { i });
            }

            return OcgSimpleBot.Choose(p, retries, 0, announceCodes);
        }

        static int CountField(OcgPlayerBoard p)
        {
            int c = 0;
            for (int i = 0; i < p.MZone.Length; i++) if (p.MZone[i] != null) c++;
            for (int i = 0; i < p.SZone.Length; i++) if (p.SZone[i] != null) c++;
            return c;
        }

        static bool AnyForced(OcgPrompt p)
        {
            foreach (var a in p.Activatable) if (a.Forced) return true;
            return false;
        }
    }
}
