using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace MistEra.Duels
{
    public enum BrandedKind
    {
        None, Cooldown, Zero, Split, Tribute, Retribution, Partner,
        SplitOrDefend, ReturnPairAndSchedule, SummonFromExtraByTurnOrder, SilenceExceptChoice, DestroyZeroBattleOpponent,
        ChooseFirstSummon, SummonToBothFields, TokensPerCost, DestroyAtLeastTargetAttack,
        SelectFromDeck, SummonDefenseOrAdd, SummonOrAdd
    }

    [Serializable]
    public sealed class BrandedAction : CardAction
    {
        public BrandedKind kind;
        public int token;
        public string bothIfTributeTag;

        internal override void Validate(DuelAbility ability, List<CardsDB.CardInfo> data,
            Dictionary<int, CardsDB.CardInfo> index)
        {
            base.Validate(ability, data, index);
            bool selects = kind is BrandedKind.Split or BrandedKind.Retribution or BrandedKind.Partner or
                BrandedKind.SplitOrDefend or BrandedKind.SummonFromExtraByTurnOrder or BrandedKind.SilenceExceptChoice or
                BrandedKind.ChooseFirstSummon or BrandedKind.SummonToBothFields or BrandedKind.SelectFromDeck;
            if (kind == BrandedKind.SplitOrDefend && (ability.cost == null || string.IsNullOrEmpty(bothIfTributeTag)) ||
                kind == BrandedKind.ChooseFirstSummon && !(ability.steps[ability.steps.Count - 1] is BrandedAction { kind: BrandedKind.SummonToBothFields }) ||
                kind == BrandedKind.TokensPerCost && (!index.TryGetValue(token, out var t) || t.type != "Token") ||
                kind == BrandedKind.None || use != (selects ? Use.Choose : Use.Source) ||
                (kind is BrandedKind.Split or BrandedKind.SplitOrDefend or BrandedKind.ReturnPairAndSchedule) && ability.secondTarget == null)
                throw new JsonSerializationException("Invalid Branded action " + ability.id);
        }

        internal override bool Run(DuelState state, int player, int slot, int source)
            => state.ResolveBranded(kind, player, slot, source);
    }

    public sealed partial class DuelState
    {
        private const int Iceblade = 44146295, Sanctifire = 38811586,
            BrandedLost = 18973184, BrandedOpening = 36637374;


        private bool BrandedFace(int slot, int player, string tag) => Has(slot) && Controller(slot) == player &&
            Field(Zone(slot)) && cards[slot].up && cards[slot].card.tags?.Contains(tag) == true;

        private bool BrandedResponds(int player, string tag, bool soleOrPrior)
        {
            if (chain.Count == 0) return false;
            var top = chain[chain.Count - 1];
            if (top.player == player || top.activationNegated || top.effectNegated || CrypterProtected(top)) return false;
            if (soleOrPrior)
            {
                if (chain.Count > 1)
                {
                    var prior = chain[chain.Count - 2];
                    if (prior.player == player && prior.ability.from != CardZone.BackRow &&
                        cards[prior.source].card.tags?.Contains(tag) == true) return true;
                }
                int only = top.targets == null ? top.target : top.targets.Length == 1 ? top.targets[0] : -1;
                return top.secondTarget < 0 && BrandedFace(only, player, tag) && Zone(only) == CardZone.Monster;
            }
            if (top.targets != null)
                foreach (int t in top.targets) if (BrandedFace(t, player, tag)) return true;
            return BrandedFace(top.target, player, tag) || BrandedFace(top.secondTarget, player, tag);
        }

        private bool materialRedirectionPresent, negateZeroStatPresent;
        private bool activationCostPresent;

        private int ActivationLifeCost(int player, DuelAbility ability)
        {
            int total = ability.payHalf ? life[player] / 2 : ability.payLife;
            if (!activationCostPresent || ability.inherent || ability.delayedSearch) return total;
            for (int i = 0; i < Count; i++)
            {
                ref readonly var source = ref cards.Read(i);
                if (!source.up || source.card.auras == null) continue;
                foreach (var aura in source.card.auras)
                    if (aura.kind == AuraKind.ActivationLifeCost && aura.sourceZone == source.zone &&
                        SideMatches(aura.targetSide, source.player, player) && (!aura.requireProcedure || source.procedure) &&
                        !HasChange(i, Change.Silence) && !ColumnMuted(i) && !Doomed(i))
                        total += aura.amount;
            }
            return total;
        }

        internal int BattleOpponentStat() => chain[chain.Count - 1].eventAmount;

        private bool ControlledAura(int player, AuraKind kind)
        {
            for (int i = 0; i < Count; i++)
            {
                ref readonly var c = ref cards.Read(i);
                if (c.player != player || !c.up || c.card.auras == null) continue;
                foreach (var aura in c.card.auras)
                {
                    if (aura.kind != kind || c.zone != aura.sourceZone) continue;
                    bool pending = false;
                    foreach (var activation in chain)
                        if (activation.source == i && activation.sourceVersion == c.revision && activation.ability.play)
                        { pending = true; break; }
                    if (pending) continue;
                    for (int j = 0; j < Count; j++) if (AuraApplies(i, j, aura)) return true;
                }
            }
            return false;
        }

        private bool EtudeRedirect(int player, int slot) => materialRedirectionPresent &&
            cards[slot].owner == player && !HasChange(slot, Change.PreventBanish) &&
            ControlledAura(1 - player, AuraKind.BanishOpponentMaterials);

        private int BrandedSpaces(int player)
        {
            int free = 5;
            for (int i = 0; i < Count; i++)
                if (Controller(i) == player && Zone(i) == CardZone.Monster && MonsterPosition(i) < 5) free--;
            return free;
        }

        private const int TriKitt = 56196385, TriFerrijit = 26847978;
        private int triLinkLock;

        private bool TriMaterialAllowed(int player, int slot) =>
            (triLinkLock & (1 << player)) == 0 ||
            cards[slot].card.race is "Beast" or "Beast-Warrior" or "Winged Beast";

        // Only offer cost sizes that can summon a matching Link. A Link has at most eight arrows.
        private int KittRatings(int player, int source, DuelAbility ability)
        {
            int ratings = 0;
            var action = (CardAction)ability.steps[0];
            var link = new Link { player = player, source = source, ability = ability };
            for (int i = 0; i < Count; i++)
                if (Zone(i) == CardZone.ExtraDeck && cards[i].card.linkRating is >= 1 and <= 8 &&
                    ChoiceAllowed(link, action, i))
                    ratings |= 1 << cards[i].card.linkRating;
            return ratings;
        }

        private bool ValidBanishGroup(int player, int source, DuelAbility ability, IReadOnlyList<int> costs)
        {
            if (costs.Count < 1 || costs.Count > (cards[source].card.id == TriKitt ? 8 : BrandedSpaces(player))) return false;
            for (int i = 0; i < costs.Count; i++)
            {
                if (!CostAllowed(ability, player, source, costs[i])) return false;
                for (int j = 0; j < i; j++) if (costs[j] == costs[i]) return false;
            }
            return true;
        }

        private void CollectBanishGroups(int player, int source, int index, DuelAbility ability, List<Activation> result)
        {
            int sizes = cards[source].card.id == TriKitt ? KittRatings(player, source, ability) :
                (1 << (BrandedSpaces(player) + 1)) - 2;
            if (sizes == 0) return;
            int max = 8;
            while ((sizes & (1 << max)) == 0) max--;
            var group = new List<int>(max);
            void Search(int start)
            {
                if (group.Count == max) return;
                for (int i = start; i < Count; i++)
                {
                    if (!CostAllowed(ability, player, source, i)) continue;
                    group.Add(i);
                    if ((sizes & (1 << group.Count)) != 0)
                        result.Add(new Activation(source, index, group[0], -1, cards[group[0]].card.id,
                            costs: group.Count == 1 ? null : group.ToArray()));
                    Search(i + 1);
                    group.RemoveAt(group.Count - 1);
                }
            }
            Search(0);
        }

        private void BrandedPaid(int source, int cost)
        {
            if (Zone(cost) != CardZone.Graveyard) return;
            var paid = cards[cost];
            paid.paidForName = CurrentNameId(source);
            cards[cost] = paid;
        }

        private bool JudgmentHits(int player, int attack, bool destroy)
        {
            bool hit = false;
            for (int i = 0; i < Count; i++)
                if (Controller(i) != player && Zone(i) == CardZone.Monster && cards[i].up && Attack(i) >= attack)
                {
                    if (!destroy) return true;
                    hit |= Move(i, CardZone.Graveyard, MoveReason.Destroy);
                }
            return hit;
        }

        private bool ExpulsionBoth(DuelAbility a, int player, int cost, int first, int second) =>
            cards[cost].card.tags?.Contains(((BrandedAction)a.steps[0]).bothIfTributeTag) == true &&
            BrandedSpaces(player) >= 2 && cards[first].card.linkRating == 0 && cards[second].card.linkRating == 0;

        private bool ExpulsionPair(DuelAbility a, int player, int cost, int first, int second) =>
            !(a.steps[0] is BrandedAction { kind: BrandedKind.SplitOrDefend }) ||
            (!cards[first].card.onceSpecial || cards[first].card.id != cards[second].card.id) &&
            (Placement(1 - player, false, false) >= 0 || ExpulsionBoth(a, player, cost, first, second));

        private FusionAction ResolvingFusion => resolving && chain.Count > 0 &&
            chain[chain.Count - 1].step < chain[chain.Count - 1].ability.steps.Count ?
            chain[chain.Count - 1].ability.steps[chain[chain.Count - 1].step] as FusionAction : null;

        private bool MaterialRequirements(FusionAction effect, IReadOnlyList<int> slots)
        {
            if (effect != null && effect.maxMaterials > 0 && slots.Count > effect.maxMaterials) return false;
            if (effect == null || effect.requiredMaterialRace == null && effect.banishGraveWithName == 0) return true;
            bool race = effect.requiredMaterialRace == null, grave = false, named = false;
            for (int i = 0; i < slots.Count; i++)
            {
                race |= cards[slots[i]].card.race == effect.requiredMaterialRace;
                grave |= Zone(slots[i]) == CardZone.Graveyard;
                named |= CurrentNameId(slots[i]) == effect.banishGraveWithName;
            }
            return race && (!grave || effect.banishGraveWithName == 0 || named);
        }

        private bool AlbazResolving(out int source)
        {
            source = -1;
            if (!resolving || chain.Count == 0) return false;
            var link = chain[chain.Count - 1];
            if (link.step >= link.ability.steps.Count || !(link.ability.steps[link.step] is FusionAction { includeSource: true }))
                return false;
            source = link.source;
            return true;
        }

        internal bool AlbazSelection(IReadOnlyList<int> slots)
        {
            if (!MaterialRequirements(ResolvingFusion, slots)) return false;
            if (!AlbazResolving(out int source)) return true;
            for (int i = 0; i < slots.Count; i++) if (slots[i] == source) return true;
            return false;
        }

        private bool AlbazMaterial(int player, int source, int slot, MaterialRecipe recipe) =>
            Has(slot) && Zone(slot) == CardZone.Monster && (source == slot || Controller(slot) != player && cards[slot].up) &&
            !Crowned(slot) && !ImmuneToActivation(slot, source) &&
            recipe.Accepts(cards[slot].card, Level(slot));

        // The source is compulsory. Verify this before taking the discard and again
        // after responses, when either the source or the opposing material may be gone.
        private bool AlbazGroup(Link link, int summon)
        {
            var fusion = cards[summon].card;
            var recipe = fusion.recipe;
            if (recipe?.kind != MaterialKind.Fusion || !StillHere(link.source, link.sourceVersion) ||
                !AlbazMaterial(link.player, link.source, link.source, recipe) ||
                !CanSpecial(link.player, fusion, CardZone.ExtraDeck)) return false;
            var slots = new List<int>(recipe.min) { link.source };
            var definitions = new List<CardsDB.CardInfo>(recipe.min) { cards[link.source].card };
            bool Search(int start)
            {
                if (slots.Count >= recipe.min && recipe.Matches(definitions, this, slots) &&
                    Placement(link.player, true, false, slots) >= 0) return true;
                if (slots.Count == recipe.max) return false;
                for (int i = start; i < Count; i++)
                {
                    if (i == link.source || !AlbazMaterial(link.player, link.source, i, recipe)) continue;
                    slots.Add(i);
                    definitions.Add(cards[i].card);
                    if (Search(i + 1)) return true;
                    slots.RemoveAt(slots.Count - 1);
                    definitions.RemoveAt(definitions.Count - 1);
                }
                return false;
            }
            return Search(0);
        }

        private bool OpeningProtects(int slot, int opening) =>
            Has(slot) && Zone(slot) == CardZone.Monster && cards[slot].up &&
            cards[slot].card.recipe?.kind == MaterialKind.Fusion &&
            Has(opening) && Zone(opening) == CardZone.Graveyard && Controller(opening) == Controller(slot) &&
            cards[opening].card.id == BrandedOpening && CanMove(opening, CardZone.Banished, MoveReason.Banish) &&
            !used.Contains((Controller(slot), BrandedOpening, "protect", Limit.NameTurn));

        private bool HasLost(int player)
        {
            for (int i = 0; i < Count; i++)
                if (cards[i].card.id == BrandedLost && Controller(i) == player && Zone(i) == CardZone.BackRow &&
                    cards[i].up && !HasChange(i, Change.Silence) && !ColumnMuted(i))
                {
                    bool pending = false;
                    foreach (var link in chain)
                        if (link.source == i && link.ability.play) pending = true;
                    if (!pending) return true;
                }
            return false;
        }

        private bool LostProtects(Link link)
        {
            foreach (var action in link.ability.steps)
                if (action is FusionAction { synchro: false }) return HasLost(link.player);
            return false;
        }

        private bool FusionArrival(Occurrence e) => e.kind == DuelEvent.Special && e.from == CardZone.ExtraDeck &&
            StillHere(e.slot, e.revision) && cards[e.slot].procedure && cards[e.slot].card.recipe?.kind == MaterialKind.Fusion;

        private bool LostSummon(Occurrence e) => FusionArrival(e) && cards[e.slot].mirrorTrigger == -1;

        private bool BrandedAvailable(int player, int source, DuelAbility ability)
        {
            var c = cards[source];
            if (c.zone != ability.from && c.zone != ability.alternateFrom && !ability.delayedSearch) return true;
            if (ability.paidForName != 0 && (c.sentTurn != Turn || c.paidForName != ability.paidForName ||
                !HasBackRowSpace(player))) return false;
            if (ability.fusionSentThisTurn && !FusionSent(player)) return false;
            if (ability.respondsToTargetTag != null &&
                !BrandedResponds(player, ability.respondsToTargetTag, ability.soleTargetOrPriorEffect)) return false;
            if (ability.continuous && !ability.play && ability.requireFaceUp)
                foreach (var pending in chain)
                    if (pending.source == source && pending.sourceVersion == c.revision && pending.ability.play) return false;
            if (ability.steps[0] is BrandedAction { kind: BrandedKind.TokensPerCost } sword &&
                (BrandedSpaces(player) <= 0 || !CanSpecial(player, catalog.GetDefinition(sword.token), CardZone.None))) return false;
            if (ability.steps[0] is BrandedAction { kind: BrandedKind.DestroyZeroBattleOpponent } &&
                (!BattleParticipant(attacking) || !BattleParticipant(defending) ||
                Attack(attacking) != 0 || Attack(defending) != 0)) return false;
            var window = chain.Count == 0 ? events : triggerWindow;
            foreach (var e in window)
                if (e.player != player && LostSummon(e)) return false;
            if (ability.timing == Timing.Response && chain.Count > 0)
                foreach (var step in ability.steps)
                    if (step is NegateAction { activation: true } && LostProtects(chain[chain.Count - 1])) return false;
            if (c.card.id == BrandedLost && !ability.play)
            {
                foreach (var e in window) if (e.player == player && FusionArrival(e)) return true;
                return false;
            }
            if (c.card.id == Iceblade && !ability.delayedSearch)
                return ability.timing == Timing.Trigger ? c.mirrorTrigger == Turn : c.mirrorCooldown != Turn;
            if (ability.steps[0] is BrandedAction action)
                switch (action.kind)
                {
                    case BrandedKind.Split: return Placement(1 - player, false, false) >= 0;
                    case BrandedKind.Tribute: return c.proper && CanSpecial(player, c.card, c.zone) && FourTributes(source, false);
                    case BrandedKind.Zero:
                        for (int i = 0; i < Count; i++) if (CanZero(i) && Attack(i) > 0) return true;
                        return false;
                }
            return true;
        }

        private bool CanZero(int slot) => Zone(slot) == CardZone.Monster && cards[slot].up &&
            !(cards[slot].card.recipe?.kind == MaterialKind.Fusion && Level(slot) >= 8);

        private bool FourTributes(int source, bool pay)
        {
            Span<int> tribute = stackalloc int[4];
            int count = 0;
            for (int i = 0; i < Count; i++)
            {
                int position = MonsterPosition(i);
                if (position != 2 && position < 5) continue;
                if (count == 4 || !CanMove(i, CardZone.Graveyard, MoveReason.Tribute) ||
                    pay && ImmuneToActivation(i, source)) return false;
                tribute[count++] = i;
            }
            if (count != 4) return false;
            if (pay)
                for (int i = 0; i < count; i++)
                    if (!Move(tribute[i], CardZone.Graveyard, MoveReason.Tribute)) return false;
            return true;
        }

        private bool BrandedChoice(Link link, BrandedKind kind, int slot)
        {
            var query = ((CardAction)link.ability.steps[link.step]).choice;
            if (kind == BrandedKind.SummonFromExtraByTurnOrder)
            {
                int chooser = link.step == 0 ? ActivePlayer : 1 - ActivePlayer;
                return Matches(query, chooser, link.source, slot, false) &&
                    CanSpecial(chooser, cards[slot].card, CardZone.ExtraDeck) && Placement(chooser, true, false) >= 0;
            }
            if (!Matches(query, link.player, link.source, slot, false)) return false;
            switch (kind)
            {
                case BrandedKind.SelectFromDeck: return !deckToHandBlocked || SpecialCandidate(link.player, slot);
                case BrandedKind.SplitOrDefend:
                    if (!resolving) return true;
                    return (slot == link.target || slot == link.secondTarget) && ExpulsionValid(link) &&
                        Placement(1 - link.player, false, false) >= 0;
                case BrandedKind.SilenceExceptChoice:
                    for (int i = 0; i < Count; i++)
                        if (i != slot && i != link.source && CanSilence(i)) return true;
                    return false;
                case BrandedKind.ChooseFirstSummon:
                    if (!SpecialCandidate(link.player, slot)) return false;
                    for (int i = 0; i < Count; i++) if (LightPartner(link, slot, i)) return true;
                    return false;
                case BrandedKind.SummonToBothFields: return LightPartner(link, link.firstPick, slot);
            }
            if (kind == BrandedKind.Split)
            {
                // TargetAllowed previews the first target before choosing the second.
                if (!resolving) return true;
                return (slot == link.target || slot == link.secondTarget) &&
                    StillHere(link.target, link.targetVersion) && StillHere(link.secondTarget, link.secondVersion) &&
                    (!cards[link.target].card.onceSpecial || cards[link.target].card.id != cards[link.secondTarget].card.id) &&
                    SpecialCandidate(link.player, link.target) && SpecialCandidate(link.player, link.secondTarget) &&
                    Placement(1 - link.player, false, false) >= 0;
            }
            if (kind == BrandedKind.Partner)
                return Has(link.firstPick) && Zone(link.firstPick) == CardZone.Graveyard && slot != link.firstPick;
            if (kind != BrandedKind.Retribution) return false;
            if (Zone(slot) == CardZone.Monster) return true;
            var partner = ((CardAction)link.ability.steps[1]).choice;
            for (int i = 0; i < Count; i++)
                if (i != slot && Matches(partner, link.player, link.source, i, false)) return true;
            return false;
        }

        private void BrandedLeaving(ref Copy c, int slot, CardZone to, MoveReason reason, bool battle)
        {
            c.paidForName = 0;
            c.mirrorCooldown = c.mirrorTrigger = 0;
            if (c.card.recipe?.kind != MaterialKind.Fusion) return;
            if (to == CardZone.Graveyard) used.Add((c.owner, 0, "fusionSent", Limit.NameTurn));
            if (to == CardZone.Monster && c.zone == CardZone.ExtraDeck && reason == MoveReason.Summon &&
                resolving && chain.Count == 1 && LostProtects(chain[0]))
                c.mirrorTrigger = -1;
            if (c.card.id == Iceblade && c.zone == CardZone.Monster && c.procedure && c.player == c.owner &&
                (battle || resolving && chain.Count > 0 && chain[chain.Count - 1].player != c.player))
                c.mirrorTrigger = Turn;
        }

        private bool FusionSent(int player) => used.Contains((player, 0, "fusionSent", Limit.NameTurn));

        private bool LightPartner(Link link, int first, int other)
        {
            var step = (CardAction)link.ability.steps[link.ability.steps.Count - 1];
            return Has(first) && other != first && Matches(step.choice, link.player, link.source, other, false) &&
                SpecialCandidate(link.player, other) && Placement(1 - link.player, false, false) >= 0 &&
                (!cards[first].card.onceSpecial || cards[first].card.id != cards[other].card.id);
        }

        private bool ExpulsionValid(Link link) =>
            StillHere(link.target, link.targetVersion) && StillHere(link.secondTarget, link.secondVersion) &&
            SpecialCandidate(link.player, link.target) && SpecialCandidate(link.player, link.secondTarget) &&
            ExpulsionPair(link.ability, link.player, link.paidSlot, link.target, link.secondTarget);

        private bool ExpulsionDefense(Link link)
        {
            BeginSummonGroup();
            bool both = Move(link.target, CardZone.Monster, MoveReason.Summon, link.player) &&
                Move(link.secondTarget, CardZone.Monster, MoveReason.Summon, link.player);
            EndSummonGroup();
            if (both)
            {
                var first = cards[link.target];
                var second = cards[link.secondTarget];
                first.defending = second.defending = true;
                cards[link.target] = first;
                cards[link.secondTarget] = second;
            }
            return both;
        }

        private bool DiscipleApplies(Link link)
        {
            int player = 1 - link.player;
            if (!negateZeroStatPresent || link.step != 0 || link.discipleChecked || link.activationNegated || link.effectNegated ||
                link.ability.from == CardZone.BackRow || !cards[link.source].card.type.Contains("Monster") ||
                used.Contains((player, 0, "zeroStatNegate", Limit.NameTurn)) || CrypterProtected(link)) return false;
            var source = cards[link.source];
            bool live = source.zone == CardZone.Monster && source.up && source.revision == link.sourceVersion;
            if ((live ? Attack(link.source) : source.card.atk) != 0 &&
                (source.card.linkRating != 0 || (live ? Defense(link.source) : source.card.def) != 0)) return false;
            return ControlledAura(player, AuraKind.NegateZeroStatEffect);
        }

        private bool PendingDisciple => PendingChoice && chain.Count > 0 && chain[chain.Count - 1].disciplePrompt;
        private bool PendingExpulsion => PendingChoice && chain.Count > 0 && chain[chain.Count - 1].expulsionPrompt;

        private int BrandedChooser(Link link) => link.disciplePrompt ? 1 - link.player :
            link.ability.steps[link.step] is BrandedAction { kind: BrandedKind.SummonFromExtraByTurnOrder } ?
                (link.step == 0 ? ActivePlayer : 1 - ActivePlayer) : DogmaChooser(link);

        internal bool ResolveBranded(BrandedKind kind, int player, int slot, int source)
        {
            var c = cards[source];
            switch (kind)
            {
                case BrandedKind.Cooldown:
                    c.mirrorCooldown = Turn + 1;
                    cards[source] = c;
                    return true;
                case BrandedKind.Zero:
                    for (int i = 0; i < Count; i++)
                    {
                        if (!CanZero(i) || ImmuneToActivation(i, source)) continue;
                        var monster = cards[i];
                        monster.reducedAttack = 0;
                        monster.reducedTurn = Turn;
                        cards[i] = monster;
                    }
                    return true;
                case BrandedKind.ReturnPairAndSchedule:
                    var loss = chain[chain.Count - 1];
                    bool returned = StillHere(loss.target, loss.targetVersion) &&
                        Move(loss.target, CardZone.Deck, MoveReason.Move);
                    returned |= StillHere(loss.secondTarget, loss.secondVersion) &&
                        Move(loss.secondTarget, CardZone.Deck, MoveReason.Move);
                    if (returned)
                    {
                        c.searchTurn = Turn;
                        c.searchPlayer = ActivePlayer;
                        cards[source] = c;
                    }
                    return returned;
                case BrandedKind.SummonFromExtraByTurnOrder:
                    return Move(slot, CardZone.Monster, MoveReason.Summon, Controller(slot), byEffectFromExtra: true);
                case BrandedKind.DestroyZeroBattleOpponent:
                    int foe = ActivePlayer == player ? defending : attacking;
                    return BattleParticipant(foe) && Move(foe, CardZone.Graveyard, MoveReason.Destroy);
                case BrandedKind.SilenceExceptChoice:
                    for (int i = 0; i < Count; i++)
                        if (i != slot && i != source && CanSilence(i) && !ImmuneToActivation(i, source))
                            Modify(i, source, turnSilence);
                    return true;
                case BrandedKind.DestroyAtLeastTargetAttack:
                    var judgment = chain[chain.Count - 1];
                    return StillHere(judgment.target, judgment.targetVersion) && cards[judgment.target].up &&
                        JudgmentHits(player, Attack(judgment.target), true);
                case BrandedKind.TokensPerCost:
                    int copies = chain[chain.Count - 1].paidCount;
                    var token = catalog.GetDefinition(((BrandedAction)chain[chain.Count - 1].ability.steps[0]).token);
                    if (BrandedSpaces(player) < copies || !CanSpecial(player, token, CardZone.None)) return false;
                    BeginSummonGroup();
                    for (int i = 0; i < copies; i++)
                        Move(EraGenerate(token, player), CardZone.Monster, MoveReason.Summon, player);
                    EndSummonGroup();
                    return true;
                case BrandedKind.SelectFromDeck:
                case BrandedKind.ChooseFirstSummon: return true;
                case BrandedKind.SummonToBothFields:
                    int mine = chain[chain.Count - 1].firstPick;
                    BeginSummonGroup();
                    bool pair = Move(mine, CardZone.Monster, MoveReason.Summon, player) &&
                        Move(slot, CardZone.Monster, MoveReason.Summon, 1 - player, summonedBy: player);
                    EndSummonGroup();
                    return pair;
                case BrandedKind.SplitOrDefend:
                case BrandedKind.Split:
                    var link = chain[chain.Count - 1];
                    int opposing = slot == link.target ? link.secondTarget : link.target;
                    BeginSummonGroup();
                    bool revived = Move(slot, CardZone.Monster, MoveReason.Summon, player) &&
                        Move(opposing, CardZone.Monster, MoveReason.Summon, 1 - player, summonedBy: player);
                    EndSummonGroup();
                    return revived;
                case BrandedKind.Tribute:
                    return FourTributes(source, true) && Move(source, CardZone.Monster, MoveReason.Summon, player);
                case BrandedKind.Retribution:
                    // The field branch needs one card. The graveyard branch waits for both
                    // choices before returning either Fusion.
                    if (Zone(slot) == CardZone.Graveyard) return true;
                    if (Move(slot, CardZone.ExtraDeck, MoveReason.Move) && Zone(slot) == CardZone.ExtraDeck)
                        Negate(true, true);
                    return false;
                case BrandedKind.Partner:
                    int first = chain[chain.Count - 1].firstPick;
                    return Move(first, CardZone.ExtraDeck, MoveReason.Move) &&
                        Move(slot, CardZone.ExtraDeck, MoveReason.Move) &&
                        Zone(first) == CardZone.ExtraDeck && Zone(slot) == CardZone.ExtraDeck;
                default: return false;
            }
        }
    }
}
