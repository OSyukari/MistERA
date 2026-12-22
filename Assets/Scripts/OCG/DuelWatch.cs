using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Card = CardsDB.CardInfo;

namespace MistEra.Duels
{
    [Serializable]
    public sealed class WatchSpec
    {
        public int attackTax, attackGain, summonDrain;
        public CardFilter requires;

        internal void Validate()
        {
            if (attackTax < 0 || attackGain < 0 || summonDrain < 0 ||
                (attackTax == 0 && attackGain == 0 && summonDrain == 0))
                throw new JsonSerializationException("Invalid passive values.");
        }
    }

    public enum WatchWhen { None, Special, HandSummon, DeckSummon, Response }

    [Serializable]
    public sealed class WatchAction : DuelAction
    {
        public WatchWhen when;
        public bool trim;
        public List<CardFilter> filters;

        internal override void Validate(DuelAbility ability, List<Card> data, Dictionary<int, Card> index)
        {
            if (when == WatchWhen.None || (when == WatchWhen.Response) != (filters != null) ||
                (filters != null && (filters.Count == 0 || filters.Contains(null))))
                throw new JsonSerializationException("Invalid watch condition in " + ability.id);
        }

        internal override bool Run(DuelState state, int player, int slot, int source)
            => state.RegisterWatch(player, this);
    }

    [Serializable]
    public sealed class TributeTokenAction : DuelAction
    {
        public int token;

        internal override void Validate(DuelAbility ability, List<Card> data, Dictionary<int, Card> index)
        {
            if (!index.TryGetValue(token, out var definition) || definition.type != "Token" ||
                ability.from != CardZone.Hand)
                throw new JsonSerializationException("Expected token and hand source in " + ability.id);
        }

        internal override bool Run(DuelState state, int player, int slot, int source)
            => state.TributeForToken(player, source, token);
    }

    [Serializable]
    public sealed class ExchangeAction : CardAction
    {
        internal override void Validate(DuelAbility ability, List<Card> data, Dictionary<int, Card> index)
        {
            base.Validate(ability, data, index);
            if (use != Use.Choose || choice.zone != CardZone.Hand || choice.side != Side.Mine ||
                choice.filter != null || choice.also != null || choice.faceUp || choice.self || choice.excludeSelf ||
                choice.equipped || choice.attachedToSelf || choice.special || choice.revivable || optional)
                throw new JsonSerializationException("Exchange needs an unrestricted hand choice.");
        }

        internal override bool Run(DuelState state, int player, int slot, int source)
            => throw new InvalidOperationException("Resolve as ordered hand choices.");
    }

    public sealed partial class DuelState
    {
        private readonly List<(int player, WatchAction action)> watches = new List<(int, WatchAction)>();
        private readonly List<(int player, string group)> watchedUses = new List<(int, string)>();
        private readonly int[] summoned = new int[2], delayedDraws = new int[2];
        private readonly List<(int slot, int revision)> attackers = new List<(int, int)>();
        private int attacking = -1, defending = -1, attackRevision, defendRevision;
        private bool attackLive, trimmingComplete;
        private bool deckToHandBlocked;
        private List<(int slot, int revision)> banishAtEnd;
        private int batchDepth;
        [Flags] private enum Summons { None = 0, Any = 1, Hand = 2, Deck = 4, Special = 8 }
        private readonly Summons[] batches = new Summons[2];

        private void CopyWatch(DuelState other)
        {
            watches.AddRange(other.watches);
            watchedUses.AddRange(other.watchedUses);
            attackers.AddRange(other.attackers);
            if (other.attackPairs != null) attackPairs = new List<(int,int,int,int)>(other.attackPairs);
            disabledZones = other.disabledZones;
            other.summoned.CopyTo(summoned, 0);
            other.delayedDraws.CopyTo(delayedDraws, 0);
            other.batches.CopyTo(batches, 0);
            batchDepth = other.batchDepth;
            attacking = other.attacking;
            defending = other.defending;
            attackRevision = other.attackRevision;
            defendRevision = other.defendRevision;
            attackLive = other.attackLive;
            trimmingComplete = other.trimmingComplete;
            deckToHandBlocked = other.deckToHandBlocked;
            if (other.banishAtEnd != null) banishAtEnd = new List<(int, int)>(other.banishAtEnd);
        }

        public int SummonCount(int player) => summoned[player];

        private bool WatchAvailable(int player, DuelAbility a)
        {
            if (a.on == DuelEvent.Added && a.timing == Timing.Fast && CurrentPhase == Phase.Draw) return false;
            if (deckToHandBlocked && (a.steps[0] is DrawAction { optional: false } ||
                a.steps[0] is ExchangeAction)) return false;
            if (a.activationGroup != null)
            {
                int uses = 0;
                foreach (var use in watchedUses)
                    if (use.player == player && use.group == a.activationGroup && ++uses >= 2) return false;
            }
            if (a.steps[0] is ExchangeAction)
            {
                int need = GraveRaces(player);
                if (need == 0) return false;
                foreach (int slot in deck) if (Controller(slot) == player && --need == 0) return true;
                return false;
            }
            if (a.steps[0] is TributeTokenAction tribute)
            {
                if (!CanSpecial(player, catalog.GetDefinition(tribute.token), CardZone.None)) return false;
                foreach (var c in cards) if (c.zone == CardZone.Monster && c.up) return true;
                return false;
            }
            return true;
        }

        private void WatchPaid(int player, DuelAbility a)
        {
            if (a.activationGroup != null) watchedUses.Add((player, a.activationGroup));
        }

        internal bool RegisterWatch(int player, WatchAction action)
        {
            watches.Add((player, action));
            return true;
        }

        // Simultaneous summons count once for a draw watcher but once per monster for summon thresholds.
        private void BeginSummonGroup()
        {
            if (batchDepth++ == 0) summonGroupStamp = stamp + 1;
        }
        private bool CanSummonPair(int player, int source)
        {
            if (Zone(source) != CardZone.Hand || !SpecialCandidate(player, source)) return false;
            int occupied = 0;
            foreach (var c in cards)
                if (c.zone == CardZone.Monster && c.player == player && c.position < 5 && ++occupied == 4)
                    return false;
            return true;
        }

        // Both members are checked before the first move. Watchers see one simultaneous summon.
        internal bool SummonTemporaryPair(int player, int source, int partner)
        {
            BeginSummonGroup();
            bool success = Move(partner, CardZone.Monster, MoveReason.Summon) &&
                Move(source, CardZone.Monster, MoveReason.Summon);
            EndSummonGroup();
            if (!success) return false;
            banishAtEnd ??= new List<(int, int)>();
            banishAtEnd.Add((source, cards[source].revision));
            banishAtEnd.Add((partner, cards[partner].revision));
            return true;
        }
        private void EndSummonGroup()
        {
            if (--batchDepth != 0) return;
            FlushSummons(0);
            FlushSummons(1);
        }

        private void WatchMove(int slot, CardZone from, MoveReason reason, int player)
        {
            if (reason != MoveReason.Summon && reason != MoveReason.Normal) return;
            summoned[player]++;
            batches[player] |= Summons.Any;
            if (reason == MoveReason.Summon) batches[player] |= Summons.Special;
            if (from == CardZone.Hand) batches[player] |= Summons.Hand;
            if (from == CardZone.ExtraDeck || from == CardZone.Deck) batches[player] |= Summons.Deck;
            if (batchDepth == 0) FlushSummons(player);
        }

        private void FlushSummons(int player)
        {
            var flags = batches[player];
            batches[player] = Summons.None;
            if (flags == Summons.None) return;
            int other = 1 - player;
            foreach (var w in watches)
            {
                if (w.player != other) continue;
                var when = w.action.when;
                if (when == WatchWhen.Special && (flags & Summons.Special) != 0 ||
                    when == WatchWhen.HandSummon && (flags & Summons.Hand) != 0 ||
                    when == WatchWhen.DeckSummon && (flags & Summons.Deck) != 0)
                    delayedDraws[other]++;
            }
            if (!resolving) FlushDraws(other);
            for (int i = 0; i < Count && !Finished; i++)
            {
                var c = cards[i];
                if (c.player != other || c.zone != CardZone.BackRow || !c.up ||
                    c.card.passive == null || c.card.passive.summonDrain == 0 || !ActiveEquipment(i)) continue;
                var effect = c.card.passive;
                if (effect.requires != null && !ControlsMatchingMonster(other, effect.requires)) continue;
                Adjust(other, effect.summonDrain);
                Adjust(player, -effect.summonDrain);
            }
        }

        private bool ControlsMatchingMonster(int player, CardFilter filter)
        {
            foreach (var c in cards)
                if (c.player == player && c.zone == CardZone.Monster && c.up && filter.Matches(c.card)) return true;
            return false;
        }

        private void FlushDraws(int player)
        {
            int draws = delayedDraws[player];
            delayedDraws[player] = 0;
            for (int i = 0; i < draws && !Finished; i++) if (!Draw(player, 1)) break;
        }

        private void WatchSolved(int chainIndex)
        {
            if (chainIndex > 0)
            {
                var reply = chain[chainIndex];
                var prior = chain[chainIndex - 1];
                var source = cards[prior.source].card;
                if (reply.player != prior.player && !reply.activationNegated && !reply.effectNegated &&
                    source.type.Contains("Monster"))
                    foreach (var w in watches)
                    {
                        if (w.player != prior.player || w.action.when != WatchWhen.Response) continue;
                        foreach (var filter in w.action.filters)
                            if (filter.Matches(source)) { delayedDraws[w.player]++; break; }
                    }
            }
            FlushDraws(0);
            FlushDraws(1);
        }

        private void WatchPhase(bool nextTurn)
        {
            attackLive = false;
            if ((nextTurn || CurrentPhase == Phase.End) && banishAtEnd != null)
            {
                foreach (var entry in banishAtEnd)
                    if (StillHere(entry.slot, entry.revision) && cards[entry.slot].up)
                        Move(entry.slot, CardZone.Banished, MoveReason.Banish);
                banishAtEnd.Clear();
            }
            if (nextTurn)
            {
                deckToHandBlocked = false;
                watches.Clear();
                watchedUses.Clear();
                attackers.Clear();
                attackPairs?.Clear();
                disabledZones = 0;
                summoned[0] = summoned[1] = 0;
                trimmingComplete = false;
            }
            if (CurrentPhase != Phase.End || trimmingComplete) return;
            trimmingComplete = true;
            foreach (var w in watches)
                if (w.action.trim) TrimHand(w.player);
        }

        private void TrimHand(int player)
        {
            int hand = 0, limit = 6;
            foreach (var c in cards)
            {
                if (c.player == player && c.zone == CardZone.Hand) hand++;
                if (c.player != player && Field(c.zone)) limit++;
            }
            if (hand <= limit) return;
            while (hand > limit)
            {
                int chosen = RandomIndex(hand--);
                for (int i = 0; i < Count; i++)
                    if (Controller(i) == player && Zone(i) == CardZone.Hand && chosen-- == 0)
                    {
                        Move(i, CardZone.Deck, MoveReason.Move);
                        break;
                    }
            }
            Shuffle(player);
        }

        private int GraveRaces(int player)
        {
            int races = 0;
            for (int i = 0; i < Count; i++)
            {
                var c = cards[i];
                if (c.player != player || c.zone != CardZone.Graveyard || !c.card.type.Contains("Monster")) continue;
                bool seen = false;
                for (int j = 0; j < i; j++)
                {
                    var earlier = cards[j];
                    if (earlier.player == player && earlier.zone == CardZone.Graveyard &&
                        earlier.card.race == c.card.race && earlier.card.type.Contains("Monster"))
                    { seen = true; break; }
                }
                if (!seen) races++;
            }
            return races;
        }

        // Recalculate at resolution. Drawing happens exactly once across retries and forks.
        private bool ExchangeStep(ref Link link, ExchangeAction action, ref int choice)
        {
            if (link.exchangeRemaining == 0)
            {
                int draw = GraveRaces(link.player);
                link.previous = draw > 0 && Draw(link.player, draw);
                if (!link.previous) return true;
                link.exchangeRemaining = draw;
            }
            if (!Matches(action.choice, link.player, link.source, choice, false) ||
                !Move(choice, CardZone.Deck, MoveReason.Move)) return false;
            choice = -1;
            return --link.exchangeRemaining == 0;
        }

        internal bool TributeForToken(int player, int source, int token)
        {
            int atk = 0, def = 0, tributes = 0;
            int end = Count;
            for (int i = 0; i < end; i++)
            {
                var c = cards[i];
                if (c.zone != CardZone.Monster || !c.up ||
                    !Move(i, CardZone.Graveyard, MoveReason.Tribute)) continue;
                atk += Math.Max(0, c.card.atk);
                def += Math.Max(0, c.card.def);
                tributes++;
            }
            if (tributes == 0 || Zone(source) != CardZone.Hand ||
                !Move(source, CardZone.Monster, MoveReason.Summon)) return false;
            var definition = catalog.GetDefinition(token);
            if (!CanSpecial(player, definition, CardZone.None)) return false;
            int slot = Count;
            cards.Add(new Copy { owner = player, player = player, parent = -1, card = definition,
                originalAttack = atk, originalDefense = def });
            EquipmentAdded(slot);
            return Move(slot, CardZone.Monster, MoveReason.Summon, 1 - player);
        }

        // Attack payments share the journal's ordered material slots. Older
        // attacks have no materials and retain the original free declaration.
        internal List<int> AttackPayments(int attacker)
        {
            if (!RequiresAttackCost(attacker)) return null;
            var payments = new List<int>();
            CollectAttackCosts(attacker, payments);
            return payments;
        }

        // Declaration opens the ordinary attack response window before the Damage Step.
        public bool DeclareAttack(int attacker, int defender = -1, int extraCost = -1)
        {
            if (CurrentPhase != Phase.Battle || Finished || chain.Count != 0 || attackLive ||
                !Has(attacker) || Zone(attacker) != CardZone.Monster || !cards[attacker].up ||
                cards[attacker].centralAttackTurn == Turn && (!Has(defender) || cards[defender].defending) ||
                Crowned(attacker) || cards[attacker].defending && !MachineDefends(attacker) ||
                cards[attacker].tbLock == Turn || !MachineTargetAllowed(defender) ||
                UndergroundBlocks(1 - ActivePlayer, defender) ||
                Controller(attacker) != ActivePlayer ||
                cards[attacker].preventAttackTurn == Turn || defender == -1 && cards[attacker].preventDirectTurn == Turn ||
                attackers.Contains((attacker, cards[attacker].revision)) && !ExtraMonsterAttack(attacker, defender) &&
                    (cards[attacker].extraBattleAttackTurn != Turn && !MachineExtraAttack(attacker) || defender == -1) ||
                cards[attacker].attackBlockedRevision == cards[attacker].revision + 1) return false;
            int other = 1 - ActivePlayer;
            if (!GoblinRedirect(defender) || Has(defender) && (GoblinGuarded(defender) || !LabrynthAttackTargetAllowed(other, defender))) return false;
            if (!BlueArchiveAttackAllowed(attacker, defender)) return false;
            if ((patronAttackOnly & (1 << ActivePlayer)) != 0 && !PowerPatron(attacker)) return false;
            if (!ToonAttackAllowed(attacker, defender, out bool toonDirect, out int cost)) return false;
            if (defender == -1)
            {
                if (!CanAttackDirectly(ActivePlayer) || CenterMonster(other) >= 0 && CenterEffect(other, Rhapsodia)) return false;
                if (!toonDirect && !(Goblin(attacker) && ActiveId(ActivePlayer,79651,CardZone.BackRow)) &&
                    (cards[attacker].card.id != 8491308 || HasChange(attacker, Change.Silence)))
                    foreach (var c in cards) if (c.player == other && c.zone == CardZone.Monster) return false;
            }
            else if (!Has(defender) || Controller(defender) != other || Zone(defender) != CardZone.Monster ||
                MonsterPosition(defender) != 2 && CenterMonster(other) >= 0 && CenterEffect(other, Rhapsodia)) return false;
            int gain = 0;
            for (int i = 0; i < Count; i++)
            {
                var c = cards[i];
                if (c.player != other || c.zone != CardZone.Monster || !c.up ||
                    c.card.passive == null || HasChange(i, Change.Silence)) continue;
                cost += c.card.passive.attackTax;
                gain += c.card.passive.attackGain;
            }
            if (cost > Life(ActivePlayer)) return false;
            if (RequiresAttackCost(attacker) ? !LegalAttackCost(attacker, extraCost) : extraCost != -1) return false;
            events.Clear();
            if (extraCost >= 0 && !Move(extraCost, CardZone.Graveyard, MoveReason.Move)) return false;
            if (cards[attacker].extraBattleAttackTurn == Turn &&
                (cards[attacker].machine.forcedTurn != Turn || attackers.Contains((attacker, cards[attacker].revision))))
            {
                var spent = cards[attacker];
                spent.extraBattleAttackTurn = 0;
                cards[attacker] = spent;
            }
            Adjust(ActivePlayer, -cost);
            if (!Finished) Adjust(other, gain);
            attacking = attacker;
            battleResult = default;
            defending = defender;
            attackRevision = cards[attacker].revision;
            defendRevision = defender < 0 ? -1 : cards[defender].revision;
            attackers.Add((attacker, attackRevision));
            if (cards[attacker].card.supportRules?.attackAll == true)
                (attackPairs ??= new List<(int,int,int,int)>()).Add((attacker, attackRevision, defender, defendRevision));
            MachineAttacked(attacker);
            attackLive = true;
            if (Goblin(attacker) && (ActiveId(ActivePlayer,59650) || ActiveId(other,59650)))
            {
                Adjust(other,-Attack(attacker));
                if (eraTriggerSink != null && Has(defender) && EraGender(defender) == "Female")
                    EmitEraTrigger(59650, "attack", ActivePlayer, attacker, new[] { defender });
            }
            events.Add(new Occurrence { slot = attacker, player = ActivePlayer, kind = DuelEvent.Attack,
                stamp = ++stamp, revision = attackRevision });
            return true;
        }

        internal bool NegateAttack()
        {
            if (!attackLive || CurrentDamageStep != DamageStep.None) return false;
            attackLive = false;
            return true;
        }

        private bool BattleInvolves(CardFilter filter, Occurrence e)
            => filter.Matches(cards[e.slot].card) && MatchesArousal(filter, e.slot) ||
                Has(defending) && filter.Matches(cards[defending].card) && MatchesArousal(filter, defending);

        public bool ApplyBattleDamage(int recipient, int amount)
        {
            // Retain the existing externally calculated fixture API, but never bypass a live window.
            if (!attackLive || CurrentDamageStep != DamageStep.None || chain.Count != 0 ||
                Finished || (uint)recipient > 1 || amount < 0) return false;
            attackLive = false;
            events.Clear();
            if (!StillHere(attacking, attackRevision) ||
                (defending >= 0 && !StillHere(defending, defendRevision))) return false;
            RecordDamage(recipient, amount);
            return true;
        }

        private void RecordDamage(int recipient, int amount)
        {
            if (MachinePreventsDamage(recipient)) amount = 0;
            xyzBattled |= IsXyz(attacking) || IsXyz(defending);
            events.Add(new Occurrence { slot = attacking, revision = attackRevision, player = ActivePlayer,
                stamp = ++stamp, kind = DuelEvent.Battled });
            if (amount == 0) return;
            Adjust(recipient, -amount);
            if (eraTriggerSink != null && recipient != ActivePlayer)
            {
                if (defending == -1 && Goblin(attacking) && ActiveId(ActivePlayer, 79651, CardZone.BackRow))
                    EmitEraTrigger(79651, "den", ActivePlayer, attacking, targetActorOverrides: new[] { -1 - recipient });
                int atkId = cards[attacking].card.id;
                if (atkId == 59530) EmitEraTrigger(59530, "doll", ActivePlayer, attacking, counters: amount, targetActorOverrides: new[] { -1 - recipient });
                else if (atkId == 59535) EmitEraTrigger(59535, "flame", ActivePlayer, attacking, counters: amount, targetActorOverrides: new[] { -1 - recipient });
            }
            events.Add(new Occurrence { slot = attacking, revision = attackRevision, player = recipient,
                stamp = ++stamp, kind = DuelEvent.BattleDamage, amount = amount });
        }
    }
}
