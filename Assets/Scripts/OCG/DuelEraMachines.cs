using System;
using System.Collections.Generic;
using Card = CardsDB.CardInfo;
using Z = MistEra.Duels.CardZone;

namespace MistEra.Duels
{
    public enum MachineEffect
    {
        Call, Revive, Restore, Discharge, Counter, Laser, Provoke, Recruit,
        Awaken, Guard, StopAttack, Deploy, Attract, Upgrade, Tow, Cross, Bind, Release,
        Infect, Cycle, Place, Avatar, Intercept, Customize, Castle, Shield, Protect,
        Trap, Spread, Donate, Generate, Control, Penalty, Mill, Extend
    }

    [Serializable]
    public sealed class MachineAction : CardAction
    {
        public MachineEffect effect;
        internal override bool Run(DuelState state, int player, int slot, int source)
            => state.ApplyMachine(effect, player, source, slot);
    }

    public sealed partial class DuelState
    {
        private const string MachineTag = "MadMachine";
        private struct MachineState
        {
            internal int attacks, attackTurn, shieldTurn, attractionTurn, noMaterialTurn, forcedTurn;
            internal bool converted, protection, onceShield;
        }

        private int machineDamageMask, castleProtected;
        private static readonly RuleAction machineLock = new RuleAction { kind = RuleKind.Restrict,
            extraOnly = true, allow = new CardFilter { tag = MachineTag } };

        public int MachineCounters(int slot) => cards[slot].eraCounters;

        private void MachineCounter(int slot, int amount = 1)
        {
            if (!Field(Zone(slot)) || !cards[slot].up) return;
            var c = cards[slot];
            c.eraCounters = Math.Max(0, c.eraCounters + amount);
            cards[slot] = c;
        }

        private bool EraMachine(int slot) => cards[slot].card.archetype == MachineTag || cards[slot].machine.converted ||
            MachineEquipment(slot);

        private bool MachineEquipment(int slot)
        {
            foreach (var binding in equipment)
                if (binding.host == slot && cards[binding.equip].card.id == 39910 && ActiveEquipment(binding.equip))
                    return true;
            return false;
        }

        private bool MachineFusion(int slot) => cards[slot].card.archetype == MachineTag &&
            cards[slot].card.recipe?.kind == MaterialKind.Fusion;

        private bool MachineFusionMaterial(int player, int summon, int slot, MaterialRecipe recipe, out bool valid)
        {
            valid = false;
            if (chain.Count == 0 || recipe.kind != MaterialKind.Fusion) return false;
            var link = chain[chain.Count - 1];
            int id = cards[link.source].card.id;
            if (id != 79891 && id != 39910) return false;
            if (slot == summon || Crowned(slot) || ImmuneToActivation(slot, link.source)) return true;
            valid = id == 79891 ? (Zone(slot) == Z.Monster || Zone(slot) == Z.Graveyard) &&
                (Zone(slot) != Z.Monster || Controller(slot) == player || cards[slot].up) &&
                cards[slot].card.type != "Token" && CanMove(slot, Z.Banished, MoveReason.Banish) :
                Controller(slot) == player && (Zone(slot) == Z.Hand || Zone(slot) == Z.Monster ||
                    Zone(slot) == Z.BackRow && cards[slot].up && cards[slot].card.type.Contains("Monster"));
            valid &= recipe.Accepts(cards[slot].card, Level(slot), IsTuner(slot));
            return true;
        }

        private bool MachineContactMaterial(int player, int summon, int slot)
        {
            if (!Has(slot) || cards[slot].eraNoMaterial || cards[slot].machine.noMaterialTurn == Turn || Crowned(slot)) return false;
            if (cards[summon].card.id == 39913)
                return (Zone(slot) == Z.Graveyard || Zone(slot) == Z.Banished && cards[slot].up)
                    && cards[slot].card.type.Contains("Monster");
            return Controller(slot) == player && Zone(slot) == Z.Monster && cards[slot].up &&
                CanMove(slot, Z.Graveyard, MoveReason.Tribute);
        }

        private void CollectMachineContacts(int player, int summon, List<SummonOffer> result)
        {
            int size = cards[summon].card.recipe.min;
            var slots = new int[size];
            void Search(int offset, int start)
            {
                if (offset == size)
                {
                    if (MachineContact(player, summon, slots, -1, false))
                        result.Add(new SummonOffer(summon, false, (int[])slots.Clone()));
                    return;
                }
                for (int j = start; j < Count; j++)
                {
                    if (!MachineContactMaterial(player, summon, j)) continue;
                    slots[offset] = j;
                    Search(offset + 1, j + 1);
                }
            }
            Search(0, 0);
        }

        private bool MachineContact(int player, int summon, IReadOnlyList<int> slots, int position, bool commit)
        {
            int id = cards[summon].card.id;
            if (slots == null || slots.Count != cards[summon].card.recipe.min) return false;
            bool recycle = id == 39913;
            int required = id == 39907 ? 8 : id == 39911 ? 6 : 0;
            int host = -1;
            for (int i = 0; i < slots.Count; i++)
            {
                int s = slots[i];
                if (!MachineContactMaterial(player, summon, s)) return false;
                for (int j = 0; j < i; j++) if (slots[j] == s) return false;
                bool other = Controller(s) == player && EraGender(s) == "Female" &&
                    (recycle || cards[s].card.race == "Machine");
                if (EraMachine(s) && Level(s) >= required && (id != 39907 || Level(s) == 8))
                {
                    if (!other)
                    {
                        if (host == -2) return false;
                        host = -2;
                    }
                    else if (host == -1) host = s;
                }
                else if (!other) return false;
            }
            int destination = Placement(player, true, false, slots, position);
            if (host == -1 || destination < 0) return false;
            if (!commit) return true;
            events.Clear();
            moveBatch++;
            foreach (int s in slots)
                Move(s, recycle ? Z.Deck : Z.Graveyard, recycle ? MoveReason.Move : MoveReason.Tribute);
            if (recycle) { Shuffle(0); Shuffle(1); }
            else procedureUsed.Add((player, id));
            moveBatch++;
            return Move(summon, Z.Monster, MoveReason.Summon, procedure: true, position: destination,
                forcedDefense: id == 39908 ? true : (bool?)null);
        }

        private void MachinePosition(int slot, bool defense)
        {
            var c = cards[slot];
            if (c.card.linkRating != 0 || c.zone != Z.Monster) return;
            c.defending = defense;
            cards[slot] = c;
        }

        private bool MachineGroupCost(int source, DuelAbility ability) =>
            cards[source].card.id == 79894 || cards[source].card.id == 79892 && ability.id == "Extend";

        private bool MachineCosts(int player, int source, DuelAbility ability, IReadOnlyList<int> group)
        {
            bool pair = cards[source].card.id == 79892;
            if (group == null || group.Count != (pair ? 2 : 3) ||
                !CostAllowed(ability, player, source, group[0])) return false;
            int second = group[1];
            if (pair)
            {
                if (group[0] == second || !CostAllowed(ability, player, source, second)) return false;
                for (int i = 0; i < Count; i++)
                    if (i != second && i != group[0] && Matches(((MachineAction)ability.steps[0]).choice,
                        player, source, i, false) && SpecialCandidate(player, i)) return true;
                return false;
            }
            for (int i = 1; i < group.Count; i++)
            {
                int s = group[i];
                if (!Has(s) || Zone(s) != Z.Monster || Controller(s) != (i == 1 ? player : 1 - player) ||
                    cards[s].card.type == "Token" || cards[s].banishOnLeave || cards[s].card.id == Vidolium ||
                    !CanMove(s, Z.Graveyard, MoveReason.Move)) return false;
            }
            if (!EraMachine(second) || !cards[second].up) return false;
            for (int i = 0; i < Count; i++)
                if (Zone(i) == Z.ExtraDeck && Controller(i) == player && MachineFusion(i) &&
                    CanSpecial(player, cards[i].card, Z.ExtraDeck)) return true;
            return false;
        }

        private void CollectMachineCosts(int player, int source, int index, DuelAbility a, List<Activation> offers)
        {
            bool pair = cards[source].card.id == 79892;
            for (int i = 0; i < Count; i++)
            {
                if (!CostAllowed(a, player, source, i)) continue;
                for (int j = pair ? i + 1 : 0; j < Count; j++)
                {
                    if (pair ? !CostAllowed(a, player, source, j) : Zone(j) != Z.Monster || Controller(j) != player) continue;
                    for (int k = pair ? -1 : 0; k < (pair ? 0 : Count); k++)
                    {
                        if (!pair && (Zone(k) != Z.Monster || Controller(k) == player)) continue;
                        int[] group = pair ? new[] { i, j } : new[] { i, j, k };
                        if (MachineCosts(player, source, a, group))
                            offers.Add(new Activation(source, index, i, -1, cards[i].card.id, costs: group));
                    }
                }
            }
        }

        private bool MachineEvent(int source, DuelAbility a, Occurrence e)
        {
            if (a.id == "Spread on summon") return Has(e.slot) && EraGender(e.slot) == "Female";
            if (a.id == "Restrict") return Has(e.slot) && EraGender(e.slot) != null;
            if (a.id == "Charge on attack") return Has(defending) && EraGender(defending) == "Female";
            if (a.id == "Revive defeated monster" || a.id == "Restore")
                return BattleParticipant(source) && e.slot == (source == attacking ? defending : attacking) &&
                    (a.id != "Revive defeated monster" || e.to == Z.Graveyard);
            return true;
        }

        private bool MachineAvailable(int player, int source, DuelAbility ability)
        {
            var c = cards[source];
            if (attackLive && player != ActivePlayer && BattleParticipant(attacking) &&
                EraMachine(attacking) && cards[attacking].card.recipe == null && ActiveId(ActivePlayer, 39907)) return false;
            if (attackLive)
            {
                int own = player == ActivePlayer ? defending : attacking;
                if (BattleParticipant(own) && EraMachine(own))
                    for (int i = 0; i < Count; i++)
                        if (cards[i].card.id == 79893 && Zone(i) == Z.BackRow && Controller(i) != player &&
                            cards[i].eraCounters >= 8 && ActiveEquipment(i)) return false;
            }
            if (c.card.archetype != MachineTag && c.card.archetype != "MC") return true;
            if (c.zone == Z.BackRow && c.card.type == "Trap Card" && !c.up && c.setTurn == Turn) return false;
            switch (ability.id)
            {
                case "Golem":
                case "Deploy pawn":
                case "Return":
                case "Infect": return SpecialCandidate(player, source);
                case "Negate spell or trap": return chain.Count > 0 && chain[chain.Count - 1].ability.play;
                case "Summon opposing duelist": return Life(1-player) <= 1000 && EraDuelistGender(1-player) != null &&
                    Placement(1-player, false, false) >= 0;
                case "Protect": return BattleParticipant(defending) && EraMachine(defending);
                case "Discharge":
                    int count = c.eraCounters;
                    if (count == 0) return false;
                    foreach (var target in cards)
                        if (target.player != player && Field(target.zone) && --count == 0) return true;
                    return false;
                case "Generate MC": return EraDuelistGender(1-player) == "Female";
                case "MC penalty": return player == 0;
                default: return true;
            }
        }

        private bool MachineChoice(Link link, MachineAction action, int slot)
        {
            if (!Has(slot) || cards[slot].card == AnonymousCard) return false;
            var c = cards[slot];
            bool privateZone = c.zone == Z.Deck || c.zone == Z.Hand || c.zone == Z.ExtraDeck;
            if (privateZone && c.player != link.player)
            {
                var q = action.choice;
                if (action.effect == MachineEffect.Infect && c.zone == Z.Hand ||
                    !q.Includes(c.zone) || q.side == Side.Mine || q.filter == null ||
                    !q.filter.Matches(c.card) || q.filter.eraGender != null && EraGender(slot) != q.filter.eraGender)
                    return false;
            }
            else if (!Matches(action.choice, link.player, link.source, slot, false)) return false;
            switch (action.effect)
            {
                case MachineEffect.Infect:
                case MachineEffect.Mill: return CanMove(slot, Z.Graveyard, MoveReason.Move);
                case MachineEffect.Deploy:
                case MachineEffect.Donate: return Placement(1-link.player, c.zone == Z.ExtraDeck, c.card.linkRating != 0) >= 0 &&
                    CanSpecial(link.player, c.card, c.zone);
                case MachineEffect.Tow: return HasBackRowSpace(link.player) &&
                    (c.zone == Z.Monster ? c.player == link.player : SpecialCandidate(link.player, slot));
                case MachineEffect.Castle:
                case MachineEffect.Call: return (c.zone != Z.Monster || c.player == link.player)
                    && CanMove(slot, Z.Banished, MoveReason.Banish);
                case MachineEffect.Place: return HasBackRowSpace(link.player);
                case MachineEffect.Upgrade:
                    return Has(link.paidSlot) && Level(slot) == Level(link.paidSlot) + 2 && SpecialCandidate(link.player, slot);
                case MachineEffect.Release:
                case MachineEffect.Awaken:
                case MachineEffect.Extend: return SpecialCandidate(link.player, slot);
                case MachineEffect.Attract:
                    if (!c.up) return false;
                    for (int i = 0; i < Count; i++)
                        if (Controller(i) == c.player && Zone(i) == Z.Monster && cards[i].up && Attack(i) > Attack(slot)) return false;
                    return true;
                default: return true;
            }
        }

        private int MachineAttack(int slot)
        {
            var c = cards[slot];
            if (c.zone != Z.Monster || !c.up || !EraMachine(slot)) return 0;
            // The choir's silence depends on ATK. Only inspect direct suppression while computing ATK.
            int bonus = c.card.id == 39902 && !DogmarraSilenced(slot) ? 500 * c.eraCounters : 0;
            if (c.card.recipe != null || !ActiveId(c.player, 39907)) return bonus;
            int amount = 0;
            for (int i = 0; i < Count; i++)
                if (Controller(i) == c.player && Zone(i) == Z.Graveyard && EraGender(i) == "Female" &&
                    cards[i].card.type.Contains("Monster")) amount += 300;
            for (int i = 0; i < Count; i++)
                if (Controller(i) == c.player && Zone(i) == Z.Monster && cards[i].card.id == 39907 &&
                    ActiveEquipment(i)) bonus += amount;
            return bonus;
        }

        private bool CastleProtects(int slot, int castle)
            => Has(slot) && Zone(slot) == Z.Monster && cards[slot].up && EraMachine(slot) &&
                Has(castle) && cards[castle].card.id == 79893 && Zone(castle) == Z.BackRow &&
                Controller(slot) == Controller(castle) && cards[castle].eraCounters > 0 && ActiveEquipment(castle);

        private bool MayDetachToProtect(int slot) =>
            Zone(slot) == Z.Monster && cards[slot].up &&
            cards[slot].card.supportRules?.detachSelfToPreventDestruction == true &&
            !HasChange(slot, Change.Silence);

        private bool DetachProtects(int slot, int candidate) =>
            Has(candidate) && Zone(candidate) == Z.Attached && AttachedTo(candidate) == slot &&
            MayDetachToProtect(slot) && CanMove(candidate, Z.Graveyard, MoveReason.Move);

        private bool DestructionChoice(int slot, int candidate) =>
            DetachProtects(slot, candidate) ||
            ToonReplacement(slot, candidate) || SubstituteSource(slot, candidate) >= 0 ||
            CastleProtects(slot, candidate) || EraReplacement(Controller(slot), slot, candidate) ||
            chain.Count != 0 && OpeningProtects(slot, candidate);

        private bool PauseForCastleBattle(int slot)
        {
            if (!BattleParticipant(slot) || (openingDecided & 1 << Controller(slot)) != 0) return false;
            bool canUseCastle = EraMachine(slot) && !cards[slot].machine.onceShield &&
                (!MachineDefends(slot) || cards[slot].machine.shieldTurn == Turn);
            for (int i = 0; i < Count; i++)
                if (DetachProtects(slot, i) || canUseCastle && CastleProtects(slot, i) || SubstituteSource(slot, i) >= 0 ||
                    ToonReplacement(slot, i) || EraReplacement(Controller(slot), slot, i))
                {
                    openingVictim = slot;
                    PendingChoice = true;
                    return true;
                }
            return false;
        }

        private bool MachineProtected(int slot, bool battle)
        {
            var c = cards[slot];
            if (!battle && c.machine.protection) return true;
            if (c.machine.onceShield)
            {
                c.machine.onceShield = false;
                cards[slot] = c;
                return true;
            }
            if (MachineDefends(slot) && c.machine.shieldTurn != Turn)
            {
                c.machine.shieldTurn = Turn;
                cards[slot] = c;
                return true;
            }
            if (c.zone == Z.BackRow && c.up && EraMachine(slot) && ActiveId(c.player, 39913))
                for (int i = 0; i < Count; i++)
                    if (Zone(i) == Z.Monster && Controller(i) == c.player && cards[i].up &&
                        EraMachine(i) && Attack(i) >= 5000) return true;
            return false;
        }

        private bool MachinePreventsDamage(int player)
        {
            if ((machineDamageMask & (1 << player)) != 0) return true;
            int own = player == ActivePlayer ? attacking : defending;
            return BattleParticipant(own) && cards[own].card.id == 39905 && ActiveEquipment(own);
        }

        private bool MachineDefends(int s) => cards[s].card.id == 39908 && cards[s].defending &&
            Zone(s) == Z.Monster && ActiveEquipment(s);

        private bool MachineTargetAllowed(int defender)
        {
            bool restrict = false;
            for (int i = 0; i < Count; i++)
            {
                var c = cards[i];
                if (c.player == ActivePlayer || c.zone != Z.Monster || !c.up) continue;
                if (c.machine.attractionTurn != Turn && !MachineDefends(i) &&
                    !(c.card.id == 39905 && ActiveEquipment(i))) continue;
                if (i == defender) return true;
                restrict = true;
            }
            return !restrict;
        }

        private bool MachineExtraAttack(int attacker)
        {
            var c = cards[attacker];
            return (c.card.id == 39901 || c.card.id == 39902) && !HasChange(attacker, Change.Silence) &&
                c.machine.attacks <= c.eraCounters;
        }

        private void MachineAttacked(int attacker)
        {
            var c = cards[attacker];
            if (c.card.id != 39901 && c.card.id != 39902 && c.machine.forcedTurn != Turn) return;
            if (c.machine.attackTurn != Turn) c.machine.attacks = 0;
            c.machine.attackTurn = Turn;
            c.machine.attacks++;
            cards[attacker] = c;
        }

        internal bool MachineMustAttack()
        {
            if (CurrentPhase != Phase.Battle || Finished || chain.Count != 0 || attackLive) return false;
            for (int i = 0; i < Count; i++)
            {
                var c = cards[i];
                if (c.player != ActivePlayer || c.zone != Z.Monster || c.machine.forcedTurn != Turn) continue;
                var payments = AttackPayments(i);
                if (payments?.Count == 0) continue;
                int payment = payments?[0] ?? -1;
                if (Fork().DeclareAttack(i, -1, payment)) return true;
                for (int j = 0; j < Count; j++)
                    if (Controller(j) != ActivePlayer && Zone(j) == Z.Monster && Fork().DeclareAttack(i, j, payment)) return true;
            }
            return false;
        }

        private bool MachineModify(int slot, int source, Change change, int amount = 0)
            => Modify(slot, source, new ModifyAction { change = change, amount = amount, duration = Duration.UntilLeaves });

        private bool MachineSummon(int player, int slot)
        {
            int owner = Controller(slot);
            bool shuffle = Zone(slot) == Z.Deck;
            if (!Move(slot, Z.Monster, MoveReason.Summon, player)) return false;
            if (shuffle) Shuffle(owner);
            return true;
        }

        internal bool ApplyMachine(MachineEffect effect, int player, int source, int slot)
        {
            List<int> affected = null;
            // Call hands the summoned machine the banished victim's actor; the trigger's doer is still the machine itself.
            int callerActor = effect == MachineEffect.Call ? EraActorId(source) : 0;
            bool ok = ApplyMachineCore(effect, player, source, slot, ref affected);
            if (ok && eraTriggerSink != null && effect != MachineEffect.Penalty && effect != MachineEffect.Generate)
            {
                int id = cards[source].card.id;
                int counters = slot >= 0 && slot < Count ? MachineCounters(slot) : MachineCounters(source);
                IReadOnlyList<int> targets = affected != null && affected.Count > 0
                    ? (IReadOnlyList<int>)affected
                    : (slot >= 0 && slot < Count && slot != source ? new[] { slot } : null);
                int doerSlot = Has(source) && !string.IsNullOrEmpty(EraGender(source)) ? source : -1;
                if (effect == MachineEffect.Provoke && affected != null)
                {
                    foreach (int recipient in affected)
                        EmitEraTrigger(id, "provoke", player, doerSlot, new[] { recipient }, counters);
                    return true;
                }
                if (effect == MachineEffect.Restore)
                {
                    int defeated = source == attacking ? defending : source == defending ? attacking : -1;
                    if (!Has(defeated)) return true;
                    targets = new[] { defeated };
                }
                EmitEraTrigger(id, effect.ToString().ToLowerInvariant(), player, doerSlot, targets, counters,
                    sourceActorOverride: doerSlot >= 0 ? callerActor : 0);
            }
            return ok;
        }

        private bool ApplyMachineCore(MachineEffect effect, int player, int source, int slot, ref List<int> affected)
        {
            var link = chain[chain.Count - 1];
            var c = cards[slot];
            int other = 1 - player;
            int id = cards[source].card.id;
            switch (effect)
            {
                case MachineEffect.Call:
                    int callActor = EraActorId(slot);
                    if (!Move(slot, Z.Banished, MoveReason.Banish)) return false;
                    ApplyRule(machineLock, player, source);
                    if (!StillHere(source, link.sourceVersion) || !MachineSummon(player, source)) return false;
                    if (callActor != 0) { var called = cards[source]; called.eraActorId = callActor; cards[source] = called; }
                    return true;
                case MachineEffect.Revive:
                    if (Zone(slot) != Z.Graveyard || !MachineSummon(other, slot)) return false;
                    MachineCounter(slot);
                    if (id == 39901)
                    {
                        MachineModify(slot, source, Change.Attack, -Attack(slot));
                        MachineModify(slot, source, Change.Defense, -Defense(slot));
                    }
                    else MachineModify(slot, source, Change.Silence);
                    return true;
                case MachineEffect.Restore:
                    return MachineSummon(player, slot);
                case MachineEffect.Upgrade:
                {
                    int upgActor = Has(link.paidSlot) ? EraActorId(link.paidSlot) : 0;
                    if (!MachineSummon(player, slot)) return false;
                    if (upgActor != 0) { var upg = cards[slot]; upg.eraActorId = upgActor; cards[slot] = upg; }
                    return true;
                }
                case MachineEffect.Extend: return MachineSummon(player, slot);
                case MachineEffect.Discharge: return Move(slot, Z.Graveyard, MoveReason.Destroy);
                case MachineEffect.Counter:
                    MachineCounter(slot);
                    return true;
                case MachineEffect.Laser:
                    int power = StillHere(source, link.sourceVersion) ? Attack(source) : link.triggeringAttack;
                    MachineModify(slot, source, Change.Attack, -power);
                    MachineModify(slot, source, Change.Defense, -power);
                    return true;
                case MachineEffect.Recruit:
                    if (!MachineSummon(player, slot)) return false;
                    c = cards[slot];
                    c.eraNoMaterial = true;
                    cards[slot] = c;
                    return true;
                case MachineEffect.Provoke:
                    for (int i = 0; i < Count; i++)
                    {
                        if (Controller(i) != other || Zone(i) != Z.Monster || !cards[i].up ||
                            EraGender(i) != "Female" || ImmuneToActivation(i, source)) continue;
                        MachinePosition(i, false);
                        var victim = cards[i];
                        victim.extraBattleAttackTurn = Turn;
                        victim.machine.forcedTurn = Turn;
                        cards[i] = victim;
                        if (eraTriggerSink != null) (affected ??= new List<int>()).Add(i);
                    }
                    return true;
                case MachineEffect.Awaken:
                    if (!MachineSummon(player, slot)) return false;
                    MachineCounter(slot);
                    return true;
                case MachineEffect.Guard:
                    var prior = chain[chain.Count - 2];
                    if (!StillHere(prior.source, prior.sourceVersion) ||
                        !Move(prior.source, Z.Banished, MoveReason.Banish) || Placement(player, false, false) < 0) return false;
                    var token = catalog.GetDefinition(139907);
                    if (!CanSpecial(player, token, Z.None)) return false;
                    if (eraTriggerSink != null) (affected ??= new List<int>()).Add(prior.source);
                    return MachineSummon(player, EraGenerate(token, player));
                case MachineEffect.StopAttack:
                    if (!NegateAttack()) return false;
                    MachinePosition(slot, true);
                    return true;
                case MachineEffect.Deploy:
                case MachineEffect.Donate:
                    if (!Move(slot, Z.Monster, MoveReason.Summon, other, byEffectFromExtra: true, summonedBy: player)) return false;
                    if (c.zone == Z.Deck) Shuffle(c.player);
                    if (effect == MachineEffect.Donate)
                    {
                        MachineModify(slot, source, Change.Silence);
                        machineDamageMask |= 1 << other;
                    }
                    return true;
                case MachineEffect.Attract:
                    c.machine.attractionTurn = Turn;
                    cards[slot] = c;
                    return true;
                case MachineEffect.Tow:
                    if (c.zone != Z.Monster && !MachineSummon(player, slot)) return false;
                    MachineModify(slot, source, Change.Silence);
                    if (!StillHere(source, link.sourceVersion) || !Move(source, Z.BackRow, MoveReason.Move, player)) return false;
                    equipment.Add((source, slot));
                    return true;
                case MachineEffect.Cross:
                    MachineCounter(slot);
                    if (cards[slot].eraCounters < 3) return true;
                    int seat = HasBackRowSpace(c.player) ? c.player : 1 - c.player;
                    if (!HasBackRowSpace(seat) || !Move(slot, Z.BackRow, MoveReason.Move, seat)) return false;
                    c = cards[slot];
                    c.copiedName = 139911;
                    cards[slot] = c;
                    return true;
                case MachineEffect.Bind:
                    MachineModify(slot, source, Change.Silence);
                    c.machine.noMaterialTurn = Turn;
                    cards[slot] = c;
                    MachineCounter(slot);
                    return true;
                case MachineEffect.Release:
                    int crossActor = EraActorId(link.paidSlot);
                    if (!MachineSummon(player, slot)) return false;
                    c = cards[slot];
                    c.copiedName = cards[link.paidSlot].card.id;
                    c.eraActorId = crossActor;
                    cards[slot] = c;
                    return true;
                case MachineEffect.Mill:
                case MachineEffect.Infect:
                    if (!Move(slot, Z.Graveyard, MoveReason.Move)) return false;
                    if (c.zone == Z.Deck) Shuffle(c.player);
                    if (effect == MachineEffect.Mill) return ApplyRule(machineLock, player, source);
                    if (!StillHere(source, link.sourceVersion) || !MachineSummon(player, source)) return false;
                    goto case MachineEffect.Spread;
                case MachineEffect.Spread:
                    for (int i = 0; i < Count; i++)
                    {
                        if (Zone(i) == Z.Monster && cards[i].up && EraGender(i) != null &&
                            !ImmuneToActivation(i, source))
                        {
                            MachineCounter(i);
                            if (eraTriggerSink != null) (affected ??= new List<int>()).Add(i);
                        }
                    }
                    if (id == 79893) MachineCounter(source);
                    return true;
                case MachineEffect.Cycle:
                    MachineCounter(source);
                    if (cards[source].eraCounters < 3) return true;
                    MachineCounter(source, -cards[source].eraCounters);
                    return Draw(player, 1);
                case MachineEffect.Place:
                    if (!Move(slot, Z.BackRow, MoveReason.Move, player)) return false;
                    Shuffle(player);
                    return true;
                case MachineEffect.Avatar:
                    string gender = EraDuelistGender(other);
                    if (gender == null || Placement(other, false, false) < 0) return false;
                    var avatar = new Card { id = -1-other, name = "Duelist " + (other + 1), type = "Token", eraGender = gender };
                    if (!CanSpecial(player, avatar, Z.None)) return false;
                    int copy = EraGenerate(avatar, other);
                    if (!Move(copy, Z.Monster, MoveReason.Summon, other, summonedBy: player)) return false;
                    var summoned = cards[copy];
                    summoned.eraNoMaterial = true;
                    summoned.eraNaked = true;
                    cards[copy] = summoned;
                    return MachineModify(copy, source, Change.Silence);
                case MachineEffect.Intercept:
                    MachineCounter(slot);
                    return cards[slot].eraCounters < 3 || NegateAttack();
                case MachineEffect.Customize:
                    c.machine.converted = true;
                    cards[slot] = c;
                    return MachineModify(slot, source, Change.Attack, 1000);
                case MachineEffect.Castle:
                    int level = Level(slot);
                    if (!Move(slot, Z.Banished, MoveReason.Banish)) return false;
                    MachineCounter(source, level);
                    return true;
                case MachineEffect.Shield:
                    c.machine.protection = true;
                    cards[slot] = c;
                    MachineCounter(slot, 2);
                    return true;
                case MachineEffect.Protect:
                    if (!BattleParticipant(defending)) return false;
                    var defender = cards[defending];
                    defender.machine.onceShield = true;
                    cards[defending] = defender;
                    MachineCounter(defending);
                    return true;
                case MachineEffect.Trap:
                    MachineCounter(slot);
                    if (cards[slot].eraCounters >= 3)
                    {
                        MachineModify(slot, source, Change.Silence);
                        for (int i = 0; i < Count; i++)
                            if (Zone(i) == Z.Monster && EraMachine(i) && !ImmuneToActivation(i, source)) MachineCounter(i);
                    }
                    return true;
                case MachineEffect.Generate:
                    if (EraDuelistGender(other) != "Female") return false;
                    var mc = catalog.GetDefinition(79840 + RandomIndex(9));
                    return Move(EraGenerate(mc, other), Z.Hand, MoveReason.Move);
                case MachineEffect.Control:
                    if (player == 0)
                    {
                        Draw(other, 1);
                        Adjust(player, -500);
                    }
                    return true;
                case MachineEffect.Penalty:
                    int count = 0;
                    foreach (var entry in cards)
                        if (entry.zone == Z.Hand && entry.player == player && entry.card.archetype == "MC") count++;
                    return Adjust(player, -100 * count);
                default: throw new ArgumentOutOfRangeException(nameof(effect));
            }
        }
    }
}
