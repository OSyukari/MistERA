using System;
using System.Collections.Generic;
using Newtonsoft.Json;

namespace MistEra.Duels
{
    public enum BrandedKind { None, Cooldown, Zero, Split, Tribute, Retribution, Partner }

    [Serializable]
    public sealed class BrandedAction : CardAction
    {
        public BrandedKind kind;

        internal override void Validate(DuelAbility ability, List<CardsDB.CardInfo> data,
            Dictionary<int, CardsDB.CardInfo> index)
        {
            base.Validate(ability, data, index);
            bool selects = kind == BrandedKind.Split || kind == BrandedKind.Retribution || kind == BrandedKind.Partner;
            if (kind == BrandedKind.None || use != (selects ? Use.Choose : Use.Source) ||
                kind == BrandedKind.Split && ability.secondTarget == null)
                throw new JsonSerializationException("Invalid Branded action " + ability.id);
        }

        internal override bool Run(DuelState state, int player, int slot, int source)
            => state.ResolveBranded(kind, player, slot, source);
    }

    public sealed partial class DuelState
    {
        private const int Iceblade = 44146295, Sanctifire = 38811586,
            BrandedLost = 18973184, BrandedOpening = 36637374;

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
            if (!AlbazResolving(out int source)) return true;
            for (int i = 0; i < slots.Count; i++) if (slots[i] == source) return true;
            return false;
        }

        private bool AlbazMaterial(int player, int source, int slot, MaterialRecipe recipe) =>
            Has(slot) && Zone(slot) == CardZone.Monster && (source == slot || Controller(slot) != player && cards[slot].up) &&
            cards[slot].card.id != Sanctifire && !Crowned(slot) && !ImmuneToActivation(slot, source) &&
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
            if (!Matches(query, link.player, link.source, slot, false)) return false;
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
            c.mirrorCooldown = c.mirrorTrigger = 0;
            if (c.card.recipe?.kind != MaterialKind.Fusion) return;
            if (to == CardZone.Monster && c.zone == CardZone.ExtraDeck && reason == MoveReason.Summon &&
                resolving && chain.Count == 1 && LostProtects(chain[0]))
                c.mirrorTrigger = -1;
            if (c.card.id == Iceblade && c.zone == CardZone.Monster && c.procedure && c.player == c.owner &&
                (battle || resolving && chain.Count > 0 && chain[chain.Count - 1].player != c.player))
                c.mirrorTrigger = Turn;
        }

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
