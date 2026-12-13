using System;
using System.Collections.Generic;
using System.Linq;
using MistEra.Duels;
using static MistEra.Duels.DeckAnalysis;

namespace MistEra.Duels
{
    public sealed partial class DeckAnalysis
    {
        // A free single revival can enable an on-summon draw independently
        // of a destruction trigger. Only credit a resolved, retained card.
        internal bool ProbeRevivalDraw(DuelState state,int player,List<Activation> offers,out DuelState drawn)
        {
            drawn = null;
            foreach (var offer in offers)
            {
                var effect = state.ReactionAbility(offer);
                if (effect.cost != null || effect.pairedSummon ||
                    effect.steps[0] is not ZoneAction { use:Use.Choose, reason:MoveReason.Summon,
                        choice.zone:CardZone.Graveyard }) continue;
                var fork = state.Fork();
                if (!fork.TryActivate(player,offer.source,offer.abilityIndex,offer.cost,offer.target,offer.secondTarget) ||
                    fork.ResolveTop() || !fork.PendingChoice || fork.ChoosingPlayer != player) continue;
                var targets = new List<int>();
                fork.CollectChoices(player,targets);
                foreach (int slot in targets)
                {
                    if (!pieces.TryGetValue(state.VisibleId(player,slot),out var piece)) continue;
                    foreach (var ability in piece.abilities)
                    {
                        if (ability.definition is not { timing:Timing.Trigger, from:CardZone.Monster,
                            on:DuelEvent.Special or DuelEvent.Summoned, steps:[DrawAction] }) continue;
                        var next = fork.Fork();
                        if (!next.ResolveTop(slot) || next.ChainCount != 0 ||
                            !next.TryActivate(player,slot,ability.index) || !next.ResolveTop() || next.ChainCount != 0) continue;
                        for (int i = 0; i < state.Count; i++)
                            if (state.Controller(i) == player && state.Zone(i) == CardZone.Deck && next.Zone(i) == CardZone.Hand)
                            {
                                next.IgnoreBoardDraw(player,i);
                                drawn = next;
                                return true;
                            }
                    }
                }
            }
            return false;
        }

        // A first removal witness can have picked a plain body instead of a
        // draw trigger. Replay the same cost, removal source and target, and
        // keep both effects only when they resolve together on the same fork.
        internal (int draws, bool flexible) ProbeResourceRemoval(DuelState state, int player, RemovalResult proof)
        {
            var first = proof.steps[0];
            if (first.afterOpponentAction) return default;
            if (proof.steps.Count == 1)
                return (0, HasRevivalAlternative(state,player,first));
            if (proof.steps.Count != 2 || !first.ability.definition.pairedSummon) return default;

            var destroy = proof.steps[1];
            if (destroy.afterOpponentAction || destroy.ability.definition.timing != Timing.Trigger ||
                destroy.selections.Length != 0) return default;
            var pair = first.activation;
            var pop = destroy.activation;
            int attempts = 4;
            for (int slot = 0; slot < state.Count; slot++)
            {
                if (slot == pop.source || state.Controller(slot) != player || state.Zone(slot) != CardZone.Graveyard ||
                    !pieces.TryGetValue(state.VisibleId(player,slot),out var piece)) continue;
                foreach (var ability in piece.abilities)
                {
                    if (ability.definition is not { timing:Timing.Trigger, from:CardZone.Monster,
                        on:DuelEvent.Special or DuelEvent.Summoned, steps:[DrawAction] }) continue;
                    if (attempts-- <= 0) return default;
                    var branch = state.Fork();
                    if (!branch.TryActivate(player,pair.source,pair.abilityIndex,pair.cost,pair.target,pair.secondTarget) ||
                        branch.ResolveTop() || !branch.PendingChoice ||
                        branch.ResolveTop(pop.source) || !branch.PendingChoice ||
                        !branch.ResolveTop(slot) || branch.ChainCount != 0 ||
                        branch.Zone(slot) != CardZone.Monster || branch.Zone(pop.source) != CardZone.Monster) continue;
                    // Both triggers must be offered in the same summon window.
                    // Stack removal above draw so no choice relies on a new card.
                    if (!branch.TryActivate(player,slot,ability.index) ||
                        !branch.TryActivate(player,pop.source,pop.abilityIndex,pop.cost,pop.target,pop.secondTarget) ||
                        !branch.ResolveTop() || Field(branch.Zone(proof.removedSlot)) ||
                        !branch.ResolveTop() || branch.ChainCount != 0) continue;
                    int draws = 0;
                    for (int i = 0; i < state.Count; i++)
                    {
                        if (state.Controller(i) != player || state.Zone(i) != CardZone.Deck ||
                            branch.Zone(i) != CardZone.Hand) continue;
                        branch.IgnoreBoardDraw(player,i);
                        draws++;
                    }
                    if (draws == 0) continue;
                    proof.steps[0] = new RemovalStep(first.ability,pair,[pop.source,slot],false);
                    proof.steps.Insert(1,new RemovalStep(ability,new Activation(slot,ability.index,-1,-1,0),[],false));
                    proof.outcome = branch;
                    return (draws,false);
                }
            }
            return default;
        }

        // The alternative spends the very same payment and shared use. Its
        // outcome must never be combined with the destruction branch.
        private bool HasRevivalAlternative(DuelState state, int player, RemovalStep step)
        {
            var effect = step.ability.definition;
            if (effect.limit == Limit.None) return false;
            var a = step.activation;
            foreach (var other in pieces[step.ability.source.id].abilities)
            {
                var alt = other.definition;
                if (other == step.ability || alt.limit != effect.limit ||
                    (alt.sharedLimit ?? alt.id) != (effect.sharedLimit ?? effect.id) ||
                    !alt.steps.Any(action => action is ZoneAction {reason:MoveReason.Summon, use:Use.Choose})) continue;
                var fork = state.Fork();
                if (!fork.TryActivate(player,a.source,other.index,a.cost) || fork.ResolveTop() ||
                    !fork.PendingChoice || fork.ChoosingPlayer != player ||
                    fork.PendingAction is not ZoneAction {reason:MoveReason.Summon}) continue;
                var choices = new List<int>();
                fork.CollectChoices(player,choices);
                foreach (int target in choices)
                {
                    if (fork.Zone(target) != CardZone.Graveyard || fork.Controller(target) != player) continue;
                    if (fork.ResolveTop(target) && fork.ChainCount == 0 && fork.Zone(target) == CardZone.Monster)
                        return true;
                    break;
                }
            }
            return false;
        }
    }

    public sealed partial class DuelState
    {
        internal DuelAbility ReactionAbility(Activation a) => cards[a.source].card.abilities[a.abilityIndex];
        internal int SilenceCapacity => EquippedRating(BoardChainSource);
    }
}

internal sealed partial class Program
{
    internal sealed record Reaction(string label, DuelState state, int priority);

    // Referee only. Keep these forks (and the responding player's private options)
    // out of discovery. Passing is the original, uninterrupted replay.
    internal static List<Reaction> Reactions(DuelState before, ComboPlay move, List<string> gaps = null,
        bool skipBotTriggers = false)
    {
        var results = new List<Reaction>();
        if (before.ActivePlayer != 0 || before.Finished || before.ChainCount != 0) return results;
        var action = move?.turnAction?.Summon ?? move;
        if (DuelState.OptionalAttackStops && move?.turnAction is { Kind: TurnKind.Attack } attack)
        {
            var declared = before.Fork();
            if (declared.StartAttack(attack.Slot, attack.Target, out _) && !declared.Finished)
                Window(declared, "Attack declaration", declaration: true);
        }
        if (action?.turnAction == null && action?.kind == PlayKind.Activate)
        {
            var started = before.Fork();
            if (action.Start(started) && started.ChainCount == 1) Window(started, "Chain");
        }
        var after = before.Fork();
        if (move == null) Window(after, "Open");
        else if (move.Replay(after) && !after.Finished)
        {
            // A fresh Fast effect would clear the pending summon trigger. Let
            // the turn player build that chain before asking for responses.
            var own = new List<Activation>();
            if (!skipBotTriggers) after.CollectActivations(0, own);
            if (!own.Any(a => after.ReactionAbility(a).timing == Timing.Trigger)) Window(after, "After");
        }
        return results.OrderByDescending(r => r.priority).ToList();

        void Gap(string problem)
        {
            if (gaps != null && !gaps.Contains(problem)) gaps.Add(problem);
        }

        void Window(DuelState window, string timing, bool declaration = false)
        {
            var offers = new List<Activation>();
            window.CollectActivations(1, offers);
            var seen = new HashSet<string>();
            foreach (var a in offers)
            {
                var effect = window.ReactionAbility(a);
                if (declaration ? !window.CanStopAttack(a) : effect.on == DuelEvent.Attack) continue;
                string Describe(int slot)
                {
                    var zone = window.Zone(slot);
                    string name = window.BoardName(window.VisibleId(1, slot));
                    string side = window.Controller(slot) == 0 ? "Bot" : "Opponent";
                    return zone switch {
                        CardZone.BackRow => $"{name} ({side} S{window.Column(slot) + 1})",
                        CardZone.Monster => $"{name} ({side} M{window.MonsterPosition(slot) + 1})",
                        _ => name
                    };
                }
                string label = $"{timing} · {Describe(a.source)} ({effect.id})";
                if (a.cost >= 0 && a.cost != a.source) label += " · Pay " + Describe(a.cost);
                if (a.target >= 0) label += " → " + Describe(a.target);
                if (a.secondTarget >= 0) label += " + " + Describe(a.secondTarget);
                if (!seen.Add(label)) continue;
                var s = window.Fork();
                if (!s.TryActivate(1, a.source, a.abilityIndex, a.cost, a.target, a.secondTarget))
                {
                    Gap("Cannot replay response " + label);
                    continue;
                }
                if (s.ChainCount > window.ChainCount) s.ResolveTop();
                Complete(s, label);

                void Complete(DuelState fork, string option)
                {
                    if (fork.PendingChoice)
                    {
                        if (fork.ChoosingPlayer != 1 || fork.PendingAction is ExchangeAction or FusionAction)
                        {
                            Gap("Unsupported response prompt for " + label);
                            return;
                        }
                        var picks = new List<int>();
                        fork.CollectChoices(1, picks);
                        if (fork.PendingAction is SilenceGroupAction)
                        {
                            var chosen = new List<int>();
                            Groups(0);
                            void Groups(int start)
                            {
                                for (int i = start; i < picks.Count; i++)
                                {
                                    chosen.Add(picks[i]);
                                    Choose(new Decision(-1, group: chosen.ToArray()), string.Join(" + ", chosen.Select(Describe)));
                                    if (chosen.Count < fork.SilenceCapacity) Groups(i + 1);
                                    chosen.RemoveAt(chosen.Count - 1);
                                }
                            }
                            return;
                        }
                        var copies = new HashSet<(int, CardZone)>();
                        foreach (int pick in picks)
                        {
                            var zone = fork.Zone(pick);
                            int id = fork.ChoiceId(1, pick);
                            if (zone is CardZone.Deck or CardZone.Hand or CardZone.ExtraDeck && !copies.Add((id, zone))) continue;
                            Choose(new Decision(pick), zone is CardZone.Monster or CardZone.BackRow
                                ? Describe(pick) : $"{fork.BoardName(id)} ({zone})");
                        }
                        if (fork.MaySkip)
                        {
                            if (picks.Count == 0) Choose(new Decision(-1), "Accept");
                            Choose(new Decision(-1, false), "Skip");
                        }
                        else if (picks.Count == 0) Gap("No supported response choice for " + label);
                        void Choose(Decision d, string text)
                        {
                            var next = fork.Fork();
                            if (next.ResolveTop(d.slot, d.accept, d.group) || next.PendingChoice)
                                Complete(next, option + " → " + text);
                            else Gap("Cannot resolve response " + label);
                        }
                        return;
                    }
                    if (fork.ChainCount != window.ChainCount)
                    {
                        Gap("Incomplete response " + label);
                        return;
                    }
                    int priority = ReactionPriority(window, fork, effect);
                    if (fork.ChainCount > 0)
                    {
                        // The responding effect may erase prompts entirely. Never
                        // replay a paid action or force a now-illegal selection.
                        fork.ResolveTop();
                        foreach (var d in action.choices)
                        {
                            if (!fork.PendingChoice) break;
                            fork.ResolveTop(d.slot, d.accept, d.group);
                        }
                        if (fork.ChainCount != 0 || fork.PendingChoice)
                        {
                            Gap("A new turn-player choice is needed after " + option);
                            return;
                        }
                        if (move.turnAction is { Kind: TurnKind.Deploy } deploy)
                            foreach (int slot in deploy.Attackers) fork.ChooseAttack(slot, before.Revision(slot));
                    }
                    results.Add(new Reaction(option, fork, priority));
                }
            }
        }
    }

    // A local opponent preference, based only on public changes at the
    // response link. It never looks ahead to a future bot action or draw.
    private static int ReactionPriority(DuelState window, DuelState resolved, DuelAbility ability)
    {
        if (resolved.TopActivationNegated || resolved.TopEffectNegated) return 100;
        int score = 0;
        for (int i = 0; i < window.Count; i++)
        {
            if (window.Zone(i) is not (CardZone.Monster or CardZone.BackRow))
            {
                if (resolved.Zone(i) == CardZone.Monster && resolved.Controller(i) == 1) score += 12;
                continue;
            }
            bool opposing = window.Controller(i) == 0;
            if (resolved.Revision(i) != window.Revision(i)) score += opposing ? 35 : -15;
            else if (resolved.MutedForBoard(i) && !window.MutedForBoard(i))
            {
                if (window.ChainCount > 0 && window.BoardChainSource == i) return 95;
                score += opposing ? 5 : -5;
            }
        }
        if (ability.steps[0] is WatchAction) score += 20;
        if (ability.timing == Timing.Trigger) score += 10;
        return score;
    }
}
