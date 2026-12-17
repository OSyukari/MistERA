using System.Collections.Generic;

namespace MistEra.Duels
{
    public sealed partial class DuelState
    {
        private const int GenniId = 64756282, BystreetId = 83289866, ScrollId = 19673561,
            PittoreId = 95245544;

        // Confirmation shows names during resolution without exposing locations
        // in the shuffled hand. Planner forks never inherit a live observer.
        public event System.Action<int, int> HandCardConfirmed;

        // A prepared catalog can be serialized with the generated copy choices.
        internal static bool IsGenniCopy(int owner, DuelAbility ability) => ability?.copiedFrom > 0;

        // The spell determines the target when a copy resolves. Use its actual
        // operation without activating the Spell or spending its limit.
        internal static void PrepareGenni(Dictionary<int, CardsDB.CardInfo> index)
        {
            foreach (var source in index.Values)
            {
                var spec = source.copySpells;
                if (spec?.spells == null || source.abilities == null) continue;
                foreach (var spell in index.Values)
                {
                    if (spell == source || spell.type != "Spell Card" || spell.abilities == null ||
                        spec.exceptRaces?.Contains(spell.race) == true ||
                        !spec.spells.Matches(spell, false, spell.tuner, spell.supportRules?.fixedName)) continue;
                    DuelAbility operation = null;
                    foreach (var candidate in spell.abilities)
                        if (candidate != null && candidate.play) { operation = candidate; break; }
                    if (operation == null) continue;
                    string id = "copy-" + spell.id;
                    if (source.abilities.Exists(existing => existing?.id == id)) continue;
                    var steps = operation.steps;
                    if (spec.extraSteps != null)
                    {
                        steps = new List<DuelAction>(operation.steps);
                        steps.AddRange(spec.extraSteps);
                    }
                    source.abilities.Add(new DuelAbility {
                        id = id, copiedFrom = spell.id, sharedLimit = spec.sharedLimit, limit = spec.limit,
                        from = spec.from, selfBanish = spec.selfBanish, payLife = spec.payLife,
                        cost = spec.cost == null ? null : new CardQuery { zone = spec.cost.zone, side = spec.cost.side,
                            excludeSelf = spec.cost.excludeSelf, also = spec.cost.also,
                            filter = new CardFilter { cardId = spell.id, tag = spec.cost.filter?.tag, type = spec.cost.filter?.type } },
                        payTo = spec.payTo, payAs = spec.payAs,
                        requires = operation.requires, target = operation.target,
                        secondTarget = operation.secondTarget, steps = steps });
                }
            }
        }

        private bool WitchAvailable(DuelAbility a, int player, int source)
        {
            if (a.steps[0] is RuleAction rule)
            {
                if (rule.kind == RuleKind.Verre) return VerreReady(player);
                if (rule.kind == RuleKind.Patronus) return cards[source].sentTurn != Turn;
            }
            switch (cards[source].card.id)
            {
                case PittoreId:
                    return a.id != "draw" || CanBanishForDraw(player, 0, 1) && !deckToHandBlocked;
                case ScrollId:
                    if (a.id == "battleDraw")
                    {
                        int winner = player == ActivePlayer ? attacking : defending;
                        return CurrentDamageStep == DamageStep.End && BattleParticipant(winner) &&
                            Controller(winner) == player && cards[winner].card.race == "Spellcaster" &&
                            !deckToHandBlocked && CanBanishForDraw(player, 0, 1);
                    }
                    return a.id != "place" || HasBackRowSpace(player);
                case BystreetId:
                    return a.id != "place" || HasBackRowSpace(player);
                default: return true;
            }
        }

        private bool WitchSubstitute(DuelAbility a, int player, int source, int cost)
        {
            if (a.payAs != MoveReason.Discard || !Has(cost) || Zone(cost) != CardZone.BackRow ||
                Controller(cost) != player || !cards[cost].up || cards[cost].banishOnLeave ||
                cards[source].card.tags?.Contains("Witchcrafter") != true) return false;
            int id = cards[cost].card.id;
            if (id != ScrollId && id != BystreetId || used.Contains((player, id, "place", Limit.NameTurn)) ||
                HasChange(cost, Change.Silence) || ColumnMuted(cost)) return false;
            foreach (var pending in chain)
                if (pending.source == cost && pending.ability.play && StillHere(cost, pending.sourceVersion))
                    return false;
            return CanMove(cost, CardZone.Graveyard, MoveReason.Move);
        }

        // Using a face-up continuous Spell spends its End Phase placement limit.
        // A substitute is sent as a cost and never emits a discard event.
        private bool PayWitchSubstitute(DuelAbility a, int player, int source, int cost)
        {
            if (!WitchSubstitute(a, player, source, cost)) return false;
            used.Add((player, cards[cost].card.id, "place", Limit.NameTurn));
            return Move(cost, CardZone.Graveyard, MoveReason.Move);
        }

        private bool VerreSpell(int player, int slot) => Has(slot) && Controller(slot) == player &&
            Zone(slot) == CardZone.Hand && cards[slot].card.type == "Spell Card" && VisibleId(1 - player, slot) == 0;

        private bool VerreReady(int player)
        {
            if (CurrentDamageStep != DamageStep.Calculation || !BattleParticipant(defending) ||
                !BattleParticipant(attacking)) return false;
            int slot = ActivePlayer == player ? attacking : defending;
            if (Controller(slot) != player || cards[slot].card.race != "Spellcaster") return false;
            for (int i = 0; i < Count; i++) if (VerreSpell(player, i)) return true;
            return false;
        }

        private bool NewSpellName(IReadOnlyList<int> picks, int end, int slot)
        {
            for (int i = 0; i < end; i++)
                if (cards[picks[i]].card.name == cards[slot].card.name) return false;
            return true;
        }

        private bool LegalVerre(int player, IReadOnlyList<int> spells)
        {
            if (spells == null || spells.Count == 0 || spells.Count > Count) return false;
            for (int i = 0; i < spells.Count; i++)
                if (!VerreSpell(player, spells[i]) || !NewSpellName(spells, i, spells[i])) return false;
            return true;
        }

        // Enumerate physical choices independently even for equal-name copies.
        private IEnumerable<int[]> DifferentSpellNames(List<int> options, int minimum)
        {
            var group = new List<int>();
            return Search(0);

            IEnumerable<int[]> Search(int first)
            {
                for (int i = first; i < options.Count; i++)
                {
                    if (!NewSpellName(group, group.Count, options[i])) continue;
                    group.Add(options[i]);
                    if (group.Count >= minimum) yield return group.ToArray();
                    foreach (var selection in Search(i + 1)) yield return selection;
                    group.RemoveAt(group.Count - 1);
                }
            }
        }

        internal IEnumerable<int[]> VerreGroups(int player, List<int> picks)
        {
            if (ChoosingPlayer != player || !(PendingAction is RuleAction { kind: RuleKind.Verre })) yield break;
            foreach (var group in DifferentSpellNames(picks, 1)) yield return group;
        }

        private void CollectPatronus(DuelAbility a, int player, int source, int index, List<Activation> result)
        {
            var picks = new List<int>();
            for (int i = 0; i < Count; i++)
                if (Matches(a.target, player, source, i, true)) picks.Add(i);
            // Single targets also use the normal offer path.
            if (picks.Count < 2) return;
            foreach (var group in DifferentSpellNames(picks, 2))
                result.Add(new Activation(source, index, -1, -1, 0, targets: group));
        }

        private bool PatronusTargets(DuelAbility a, int player, int source, ref int target,
            ref IReadOnlyList<int> targets, out int[] selected, out int[] versions)
        {
            selected = versions = null;
            if (targets == null) return true;
            if (target >= 0 || targets.Count == 0 || targets.Count > Count) return false;
            selected = new int[targets.Count];
            versions = new int[targets.Count];
            for (int i = 0; i < targets.Count; i++)
            {
                int slot = targets[i];
                if (!Matches(a.target, player, source, slot, true) || !NewSpellName(targets, i, slot)) return false;
                selected[i] = slot;
                versions[i] = cards[slot].revision;
            }
            target = selected[0];
            targets = null;
            return true;
        }

        private bool WitchRule(RuleKind kind, int player, int source)
        {
            switch (kind)
            {
                case RuleKind.Scroll: return true;
                case RuleKind.Pittore:
                    for (int i = 0; i < Count; i++)
                        if (Zone(i) == CardZone.Hand && Controller(i) == player &&
                            cards[i].card.tags?.Contains("Witchcrafter") == true &&
                            CanMove(i, CardZone.Graveyard, MoveReason.Move)) return true;
                    for (int i = 0; i < Count; i++)
                        if (Zone(i) == CardZone.Hand && Controller(i) == player &&
                            !Move(i, CardZone.Banished, MoveReason.Banish)) Reveal(i);
                    return false;
                case RuleKind.Patronus:
                    var link = chain[chain.Count - 1];
                    if (link.targets == null)
                        return StillHere(link.target, link.targetVersion) &&
                            Move(link.target, CardZone.Hand, MoveReason.Move);
                    bool recovered = false;
                    for (int i = 0; i < link.targets.Length; i++)
                        if (StillHere(link.targets[i], link.versions[i]) &&
                            Move(link.targets[i], CardZone.Hand, MoveReason.Move)) recovered = true;
                    return recovered;
                case RuleKind.Verre:
                    int monster = ActivePlayer == player ? attacking : defending;
                    for (int i = 0; i < groupChoice.Count; i++)
                        HandCardConfirmed?.Invoke(1 - player, cards[groupChoice[i]].card.id);
                    int amount = groupChoice.Count * 1000;
                    return Modify(monster, source, new ModifyAction { change = Change.Attack, amount = amount }) &&
                        Modify(monster, source, new ModifyAction { change = Change.Defense, amount = amount });
                default: return false;
            }
        }
    }
}
