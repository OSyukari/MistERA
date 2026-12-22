using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Card = CardsDB.CardInfo;
using static MistEra.Duels.CardZone;
using static MistEra.Duels.DogmarraKind;

namespace MistEra.Duels
{
    public enum DogmarraKind
    {
        None, Convert, Reclaim, Purge, Mill, Donate, FindLight, CallPet, Knight,
        Mute, Recover, Destination, Tokens, Ritual, Release, Transfer, Inspect, InspectDeck, CloseInspection
    }

    [Serializable]
    public sealed class DogmarraAction : CardAction
    {
        public DogmarraKind kind;

        internal override void Validate(DuelAbility ability, List<Card> data, Dictionary<int, Card> index)
        {
            base.Validate(ability, data, index);
            bool self = kind == Purge || kind == Knight || kind == Destination || kind == Tokens ||
                kind == InspectDeck || kind == CloseInspection;
            if (kind == DogmarraKind.None || use != (self ? Use.Source : Use.Choose))
                throw new JsonSerializationException("Invalid Dogmarra step on " + ability.id);
        }

        internal override bool Run(DuelState state, int player, int slot, int source) =>
            throw new InvalidOperationException("Dogmarra choices require a resolving link.");
    }

    public sealed partial class DuelState
    {
        private const string Dogmarra = "ドラグマーラ";
        private const string RiteType = "Ritual Monster";

        private bool DogmarraAvailable(int player, int source, DuelAbility a)
        {
            int id = cards[source].card.id;
            if (id == 39771 && a.id == "place") return HasBackRowSpace(player);
            if (id == 39775 && a.id == "summon")
            {
                for (int i = 0; i < Count; i++)
                    if (Zone(i) == Monster && cards[i].up && EraGender(i) != null) return true;
                return false;
            }
            if (id == 99770 && a.id == "negate")
                return chain.Count > 0 && EraGender(chain[chain.Count - 1].source) != "Female";
            if (a.steps[0] is DogmarraAction { kind: Tokens })
                return Placement(1 - player, false, false) >= 0 &&
                    CanSpecial(player, catalog.GetDefinition(id == 59773 ? 159773 : 179776), CardZone.None);
            if (a.steps[0] is DogmarraAction { kind: Purge })
            {
                for (int i = 0; i < Count; i++)
                    if (DogmarraPurgeTarget(i, player)) return true;
                return false;
            }
            return true;
        }

        private bool DogmarraPurgeTarget(int i, int player) =>
            Controller(i) != player && (Zone(i) == BackRow || Zone(i) == Hand &&
                (cards[i].card.type == "Spell Card" || cards[i].card.type == "Trap Card"));

        // A preview has no resolving link yet. Use the same compulsory material and
        // field-only eligibility when offering the fusion as when paying materials.
        private bool DogmarraGroup(Link link, int slot)
        {
            var card = cards[slot].card;
            var recipe = card.recipe;
            if (card.id == 59650 || recipe?.kind != MaterialKind.Fusion ||
                !CanSpecial(link.player, card, ExtraDeck)) return false;
            var group = new List<Card>(recipe.max);
            var slots = new List<int>(recipe.max);
            int prev = firstMaterialSource;
            firstMaterialSource = link.source;
            try
            {
                bool Search(int start)
                {
                    if (group.Count >= recipe.min && DogmarraRequired(link.source, slots) &&
                        recipe.Matches(group, this, slots) && Placement(link.player, true, false, slots) >= 0) return true;
                    if (group.Count == recipe.max) return false;
                    for (int i = start; i < Count; i++)
                    {
                        if (!DogmarraMaterial(i, link.source, recipe)) continue;
                        slots.Add(i);
                        group.Add(cards[i].card);
                        if (Search(i + 1)) return true;
                        slots.RemoveAt(slots.Count - 1);
                        group.RemoveAt(group.Count - 1);
                    }
                    return false;
                }
                return Search(0);
            }
            finally
            {
                firstMaterialSource = prev;
            }
        }

        private bool DogmarraMaterial(int slot, int source, MaterialRecipe recipe) =>
            Has(slot) && Zone(slot) == Monster && cards[slot].up && !Crowned(slot) &&
            !cards[slot].eraNoMaterial &&
            cards[slot].card.id != CrimsonLubellion &&
            !ImmuneToActivation(slot, source) && recipe.Accepts(cards[slot].card, Level(slot));

        private bool DogmarraFusion(out int source)
        {
            source = resolving && chain.Count > 0 ? chain[chain.Count - 1].source : -1;
            return source >= 0 && cards[source].card.archetype == Dogmarra &&
                chain[chain.Count - 1].ability.id == "fusion";
        }

        internal bool DogmarraSelection(IReadOnlyList<int> slots) =>
            !DogmarraFusion(out int source) || DogmarraRequired(source, slots);

        private bool DogmarraRequired(int source, IReadOnlyList<int> slots)
        {
            foreach (int i in slots)
                if (cards[source].card.id == 39773 ? cards[i].card.id == 39773 :
                    cards[i].card.tags?.Contains("Fallen of Albaz") == true) return true;
            return false;
        }

        private bool DogmarraPetFemale(int slot)
        {
            var c = cards[slot];
            if (c.card.id != 39776 || c.zone != Monster || !c.up || DogmarraSilenced(slot)) return false;
            for (int i = 0; i < Count; i++)
                if (cards[i].card.id != 39776 && Controller(i) == c.player && Zone(i) == Monster &&
                    cards[i].up && EraGender(i) == "Female" && Attack(i) > c.originalAttack) return true;
            return false;
        }

        // A continuous effect must not ask whether it silences itself.
        private bool DogmarraSilenced(int slot)
        {
            foreach (var mod in modifiers)
                if (mod.slot == slot && mod.action.change == Change.Silence) return true;
            return ColumnMuted(slot);
        }

        private int DogmarraModifier(int slot, Change change)
        {
            if (Zone(slot) != Monster || !cards[slot].up ||
                change != Change.Attack && change != Change.Defense && change != Change.Silence) return 0;
            int player = Controller(slot);
            int amount = change == Change.Attack && cards[slot].card.id == 59775 &&
                ActivePlayer != player && !DogmarraSilenced(slot) ? 5000 : 0;
            for (int i = 0; i < Count; i++)
            {
                var aura = cards[i];
                if (!aura.up) continue;
                if (aura.card.id == 39771 && aura.player == player && aura.zone == BackRow &&
                    change == Change.Attack && !DogmarraSilenced(i) && EraGender(slot) == "Female") amount += 1000;
                if (aura.card.id != 59774 || aura.zone != Monster || DogmarraSilenced(i) ||
                    EraGender(slot) != "Male") continue;
                if (change == Change.Silence)
                {
                    if (Attack(slot) <= 1500) return 1;
                }
                else if (aura.player != player)
                    for (int j = 0; j < Count; j++)
                        if (Zone(j) == Graveyard && EraGender(j) == "Female" &&
                            cards[j].card.type.Contains("Monster")) amount -= 300;
            }
            return amount;
        }

        private void DogmarraConvert(int slot, int source)
        {
            var c = cards[slot];
            c.dogmarraFemale = true;
            cards[slot] = c;
            DogmarraMute(slot, source);
        }

        private bool DogmarraMute(int slot, int source) => Modify(slot, source,
            new ModifyAction { change = Change.Silence, duration = Duration.UntilLeaves });

        private void DogmarraEnd()
        {
            for (int i = 0; i < Count; i++)
            {
                if (Zone(i) != Monster || !cards[i].up || DogmarraSilenced(i)) continue;
                switch (cards[i].card.id)
                {
                    case 59774:
                        if (eraTriggerSink != null)
                            EmitEraTrigger(59774, "endPhase", cards[i].player, i, sourceActorOverride: 1883, targetActorOverrides: new[] { -1 });
                        else if (RandomIndex(2) == 0) EraActors(1883, -1, "com_sex_oral_kiss_tongue");
                        else
                        {
                            EraActors(1883, -1, "com_sex_oral_P");
                            EraActors(1883, -1, "com_sex_breast_P");
                        }
                        break;
                    case 59775:
                        if (eraTriggerSink != null)
                            EmitEraTrigger(59775, "endPhase", cards[i].player, i, sourceActorOverride: 1880, targetActorOverrides: new[] { 1884, -1 });
                        else
                        {
                            EraActors(1880, 1884, "com_sex_finger_P");
                            EraActors(1880, -1, "com_sex_oral_P");
                        }
                        break;
                }
            }
        }

        private bool RitualMaterial(int slot, int source) => Zone(slot) == Monster && cards[slot].up &&
            EraGender(slot) == "Female" && CanMove(slot, Graveyard, MoveReason.Tribute) &&
            !ImmuneToActivation(slot, source);

        private bool CanRitual(int player, int source, int ritual)
        {
            if (!CanSpecial(player, cards[ritual].card, Zone(ritual))) return false;
            int available = 0;
            bool space = Placement(player, false, false) >= 0;
            for (int i = 0; i < Count; i++)
                if (RitualMaterial(i, source))
                {
                    available++;
                    if (Controller(i) == player && MonsterPosition(i) < 5) space = true;
                }
            return space && available >= cards[ritual].card.level / 4;
        }

        private bool DogmarraChoice(Link link, DogmarraAction step, int slot)
        {
            if (!Has(slot) || cards[slot].card == AnonymousCard) return false;
            int player = link.player;
            var card = cards[slot].card;
            // Only these effects are allowed to search a private opposing pile.
            if (step.kind == Mill)
                return (step.optional ? link.bounces > 0 : true) && Zone(slot) == ExtraDeck &&
                    Controller(slot) != player && EraGender(slot) == "Female";
            if (step.kind == Donate)
                return (Zone(slot) == Deck || Zone(slot) == Graveyard) && Controller(slot) != player &&
                    card.type.Contains("Monster") && EraGender(slot) == "Female" &&
                    Placement(1 - player, false, false) >= 0 && CanSpecial(player, card, Zone(slot)) &&
                    (cards[link.source].card.id == 39772 || card.recipe == null || cards[slot].proper);
            if (!Matches(step.choice, player, link.source, slot, false) || ImmuneToActivation(slot, link.source))
                return false;
            switch (step.kind)
            {
                case Ritual: return CanRitual(player, link.source, slot);
                case Release:
                    if (link.firstPick < 0 || !RitualMaterial(slot, link.source)) return false;
                    if (link.bounces > 0 && link.target == slot || link.bounces > 1 && link.secondTarget == slot) return false;
                    if (link.bounces + 1 < cards[link.firstPick].card.level / 4) return true;
                    return Placement(player, false, false, new[] { link.target, link.secondTarget, slot }) >= 0;
                case FindLight:
                    return (card.level == 4 || card.level == 8) && (cards[link.source].card.id == 59773 ?
                        SpecialCandidate(player, slot) : !deckToHandBlocked);
                case Transfer: return cards[slot].up && Placement(player, false, false) >= 0;
                case Reclaim:
                case DogmarraKind.Convert:
                case CallPet: return SpecialCandidate(player, slot);
                case Mute: return (link.bounces & 1) != 0 && cards[slot].up && CanTarget(player, slot);
                case Recover: return (link.bounces & 2) != 0;
                case Inspect: return true;
                default: return false;
            }
        }

        // Selections live in the chain link, so a fork made mid-ritual owns its
        // own pending picks. No tribute is spent until a complete group is legal.
        private bool ResolveDogmarra(ref Link link, DogmarraAction step, int slot, bool? accept)
        {
            int player = link.player, source = link.source;
            int id = cards[source].card.id;
            if (step.use == Use.Choose)
            {
                if (step.optional && accept == false) { link.previous = false; return true; }
                if (!DogmarraChoice(link, step, slot))
                {
                    for (int i = 0; i < Count; i++)
                        if (DogmarraChoice(link, step, i)) return false;
                    link.previous = false;
                    return true;
                }
            }

            switch (step.kind)
            {
                case Ritual:
                    link.firstPick = slot;
                    link.target = link.secondTarget = -1;
                    break;
                case Release:
                    if (++link.bounces < cards[link.firstPick].card.level / 4)
                    {
                        if (link.bounces == 1) link.target = slot;
                        else link.secondTarget = slot;
                        return false;
                    }
                    if (link.bounces > 1 && !Move(link.target, Graveyard, MoveReason.Tribute) ||
                        link.bounces > 2 && !Move(link.secondTarget, Graveyard, MoveReason.Tribute) ||
                        !Move(slot, Graveyard, MoveReason.Tribute)) break;
                    link.previous = Move(link.firstPick, Monster, MoveReason.Summon, player, procedure: true);
                    if (link.previous)
                    {
                        int ritualDoer = Has(link.firstPick) && !string.IsNullOrEmpty(EraGender(link.firstPick)) ? link.firstPick : -1;
                        EmitEraTrigger(id, "ritual", player, ritualDoer, new[] { slot });
                    }
                    break;
                case Tokens:
                    var token = catalog.GetDefinition(id == 59773 ? 159773 : 179776);
                    for (int i = 0; i < (id == 59773 ? 3 : 1) && Placement(1 - player, false, false) >= 0 &&
                        CanSpecial(player, token, CardZone.None); i++)
                    {
                        int copy = EraGenerate(token, player);
                        if (!Move(copy, Monster, MoveReason.Summon, 1 - player, forcedDefense: false)) break;
                        link.previous = true;
                    }
                    break;
                case FindLight:
                    link.previous = id == 59773 ? Move(slot, Monster, MoveReason.Summon) :
                        Move(slot, Hand, MoveReason.Move) && Reveal(slot);
                    Shuffle(player);
                    break;
                case CallPet:
                    link.previous = Move(slot, Monster, MoveReason.Summon);
                    Shuffle(player);
                    if (link.previous)
                    {
                        if (eraTriggerSink != null)
                            EmitEraTrigger(id, "callPet", player, source, new[] { slot }, sourceActorOverride: 1880, targetActorOverrides: new[] { -1 });
                        else if (RandomIndex(2) == 1) EraActors(1880, -1, "com_sex_breast_P");
                    }
                    break;
                case Reclaim:
                case DogmarraKind.Convert:
                case Donate:
                    int recipient = step.kind == Donate ? 1 - player : player;
                    bool search = Zone(slot) == Deck;
                    link.previous = Move(slot, Monster, MoveReason.Summon, recipient, byEffectFromExtra: id == 39772,
                        summonedBy: player);
                    if (link.previous)
                    {
                        DogmarraMute(slot, source);
                        if (step.kind == Reclaim)
                        {
                            var c = cards[slot];
                            c.owner = player;
                            cards[slot] = c;
                        }
                        if (search) Shuffle(recipient);
                        string trig = step.kind == DogmarraKind.Convert ? "reclaim" : step.kind.ToString().ToLowerInvariant();
                        int doerSlot = Has(source) && !string.IsNullOrEmpty(EraGender(source)) ? source : -1;
                        EmitEraTrigger(id, trig, player, doerSlot, new[] { slot });
                    }
                    break;
                case Purge:
                    for (int i = 0; i < Count; i++)
                        if (DogmarraPurgeTarget(i, player) && Move(i, Deck, MoveReason.Move)) link.bounces++;
                    if (link.bounces > 0)
                    {
                        Shuffle(1 - player);
                        EmitEraTrigger(id, "purge", player, source);
                    }
                    break;
                case Mill:
                    if (Move(slot, Graveyard, MoveReason.Move))
                    {
                        EmitEraTrigger(id, "mill", player, source, new[] { slot });
                        if (step.optional && --link.bounces > 0)
                        {
                            for (int i = 0; i < Count; i++)
                                if (DogmarraChoice(link, step, i)) return false;
                        }
                    }
                    break;
                case Knight:
                    if (!link.previous) { link.step = link.ability.steps.Count; break; }
                    if (eraTriggerSink != null)
                        EmitEraTrigger(id, "knight", player, source, sourceActorOverride: 1881, targetActorOverrides: new[] { -1 });
                    else
                        EraActors(1881, -1, RandomIndex(2) == 0 ? "com_sex_oral_P" : "com_sex_P_cowgirl");
                    for (int i = 0; i < Count; i++)
                        if (Controller(i) != player && Zone(i) == Monster && cards[i].up)
                            link.bounces |= EraGender(i) == "Female" ? 2 : 1;
                    break;
                case Mute:
                    DogmarraMute(slot, source);
                    break;
                case Recover:
                    link.firstPick = slot;
                    break;
                case Destination:
                    if (link.firstPick < 0) break;
                    bool summon = SpecialCandidate(player, link.firstPick);
                    if (summon && !accept.HasValue) return false;
                    if (summon && accept == true) Move(link.firstPick, Monster, MoveReason.Summon);
                    else Move(link.firstPick, Hand, MoveReason.Move);
                    break;
                case Transfer:
                    var acquired = cards[slot];
                    acquired.owner = acquired.player = player;
                    acquired.position = Placement(player, false, false);
                    cards[slot] = acquired;
                    EmitEraTrigger(id, "transfer", player, -1, new[] { slot });
                    break;
                case Inspect:
                    var stolen = cards[slot];
                    stolen.owner = stolen.player = player;
                    cards[slot] = stolen;
                    for (int i = 0; i < Count; i++)
                        if (Controller(i) == player && (Field(Zone(i)) || Zone(i) == Graveyard) &&
                            cards[i].card.name == stolen.card.name) link.bounces++;
                    EmitEraTrigger(id, "inspect", player, -1, new[] { slot }, counters: link.bounces);
                    break;
                case InspectDeck:
                    if (!accept.HasValue) return false;
                    if (link.bounces < 2 || accept != true) link.step++;
                    break;
                case CloseInspection:
                    if (!accept.HasValue) return false;
                    break;
            }
            return true;
        }

        private bool DogmarraInspection(int viewer, Copy c)
        {
            if (!PendingChoice || chain.Count == 0 || viewer == c.player) return false;
            var link = chain[chain.Count - 1];
            if (viewer != link.player || !(link.ability.steps[link.step] is DogmarraAction step)) return false;
            return step.kind == InspectDeck && c.zone == Hand || step.kind == CloseInspection && c.zone == Deck;
        }
    }
}
