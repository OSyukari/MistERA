using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Card = CardsDB.CardInfo;
using static MistEra.Duels.CardZone;
using static MistEra.Duels.EraBrandedKind;

namespace MistEra.Duels
{
    public enum EraBrandedKind
    {
        None,
        EraseAlbaz,
        SummonAluber,
        DramaReturn,
        DramaSilence,
        DramaSendHand,
        DramaSendDeck,
        DramaSendExtra,
        GenerateAlbaz,
        PlaceSeedSack,
        BirthBystial,
        SeedKitt,
        SeedFerrijit,
        BroodSearch,
        BroodMill,
        FeedSeedSacks
    }

    [Serializable]
    public sealed class EraBrandedAction : CardAction
    {
        public EraBrandedKind kind;

        internal override void Validate(DuelAbility ability, List<Card> data, Dictionary<int, Card> index)
        {
            base.Validate(ability, data, index);
            bool self = kind == GenerateAlbaz || kind == PlaceSeedSack || kind == FeedSeedSacks;
            if (kind == EraBrandedKind.None || use != (self ? Use.Source : Use.Choose))
                throw new JsonSerializationException("Invalid EraBranded step on " + ability.id);
        }

        internal override bool Run(DuelState state, int player, int slot, int source) =>
            throw new InvalidOperationException("EraBranded choices require a resolving link.");
    }

    public sealed partial class DuelState
    {
        private const int EraEcclesia = 39630, EraFerrijit = 39633, EraKitt = 39634,
            CrimsonLubellion = 59740, CrimsonBrand = 79778, BrandedBroodway = 79779,
            DespiaAluber = 62962630, BystialAluber = 45005708, FallenOfAlbazId = 68468459;

        private int firstMaterialSource = -1;

        internal bool HasFirstMaterialRequirement()
        {
            if (firstMaterialSource >= 0) return true;
            if (DogmarraFusion(out _)) return true;
            return EraBrandedFusion(out _);
        }

        internal bool IsRequiredFirstMaterial(int slot)
        {
            int src = firstMaterialSource;
            if (src < 0)
            {
                if (!DogmarraFusion(out src) && !EraBrandedFusion(out src)) return false;
            }
            int id = cards[src].card.id;
            if (id == 39773) return cards[slot].card.id == 39773;
            if (id == 39776) return cards[slot].card.tags?.Contains("Fallen of Albaz") == true;
            if (id == EraEcclesia) return slot == EquippedTo(src);
            return false;
        }

        private bool EraBrandedFusion(out int source)
        {
            source = resolving && chain.Count > 0 ? chain[chain.Count - 1].source : -1;
            return source >= 0 && cards[source].card.id == EraEcclesia &&
                chain[chain.Count - 1].ability.id == "equipFusion";
        }

        internal bool EraBrandedSelection(IReadOnlyList<int> slots)
        {
            if (!EraBrandedFusion(out int source)) return true;
            int host = EquippedTo(source);
            if (host < 0) return false;
            for (int i = 0; i < slots.Count; i++)
                if (slots[i] == host) return true;
            return false;
        }

        private bool EraBrandedFusionMaterial(int player, int slot, int source, MaterialRecipe recipe)
        {
            if (!Has(slot) || Controller(slot) != player) return false;
            var z = Zone(slot);
            if (z != Monster && z != BackRow && z != Deck && z != ExtraDeck) return false;
            if (z == Monster && !cards[slot].up) return false;
            if (z == BackRow && (!cards[slot].up || !cards[slot].card.type.Contains("Monster"))) return false;
            if (Crowned(slot) || cards[slot].eraNoMaterial ||
                cards[slot].card.id == CrimsonLubellion || ImmuneToActivation(slot, source)) return false;
            return recipe.Accepts(cards[slot].card, Level(slot));
        }

        private bool EraBrandedFusionGroup(Link link, int summonSlot)
        {
            int host = EquippedTo(link.source);
            if (host < 0 || !Has(host) || Zone(host) != Monster || !cards[host].up) return false;
            var card = cards[summonSlot].card;
            var recipe = card.recipe;
            if (recipe?.kind != MaterialKind.Fusion || card.level < 8 ||
                !CanSpecial(link.player, card, ExtraDeck)) return false;
            if (!EraBrandedFusionMaterial(link.player, host, link.source, recipe)) return false;
            var group = new List<Card>(recipe.max) { cards[host].card };
            var slots = new List<int>(recipe.max) { host };
            int prev = firstMaterialSource;
            firstMaterialSource = link.source;
            try
            {
                bool Search(int start)
                {
                    if (group.Count >= recipe.min && recipe.Matches(group, this, slots) &&
                        Placement(link.player, true, false, slots) >= 0) return true;
                    if (group.Count == recipe.max) return false;
                    for (int i = start; i < Count; i++)
                    {
                        if (i == host || i == summonSlot ||
                            !EraBrandedFusionMaterial(link.player, i, link.source, recipe)) continue;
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

        private bool EraBrandedReplacesDestruction(int slot)
        {
            if (!Has(slot) || Zone(slot) != Monster) return false;
            for (int i = equipment.Count - 1; i >= 0; i--)
            {
                var binding = equipment[i];
                if (binding.host != slot) continue;
                int eq = binding.equip;
                if (cards[eq].card.id != EraEcclesia || !ActiveEquipment(eq)) continue;
                Move(eq, Graveyard, MoveReason.Destroy);
                return true;
            }
            return false;
        }

        private bool IsLightSpellcasterFemale(int slot)
        {
            var c = cards[slot].card;
            return c.type.Contains("Monster") && c.attribute == CardAttribute.LIGHT &&
                c.race == "Spellcaster" && CardFilter.MatchesEraGender("Female", EraGender(slot));
        }

        private bool ControlsAluber(int player)
        {
            for (int i = 0; i < Count; i++)
                if (Controller(i) == player && Zone(i) == Monster && cards[i].up &&
                    (cards[i].card.id == DespiaAluber || cards[i].card.id == BystialAluber))
                    return true;
            return false;
        }

        private int CountFieldMales()
        {
            int total = 0;
            for (int i = 0; i < Count; i++)
                if (Zone(i) == Monster && cards[i].up && EraGender(i) == "Male") total++;
            return total;
        }

        private bool ControlsCardId(int player, int cardId)
        {
            for (int i = 0; i < Count; i++)
                if (Controller(i) == player && Zone(i) == Monster && cards[i].up && cards[i].card.id == cardId)
                    return true;
            return false;
        }

        private bool EraBrandedAvailable(int player, int source, DuelAbility a)
        {
            int id = cards[source].card.id;
            if (id == EraEcclesia)
            {
                if (a.id == "eraseAlbaz") return SpecialCandidate(player, source);
                if (a.id == "summonAluber") return HasBackRowSpace(player);
                if (a.id == "equipFusion") return EquippedTo(source) >= 0;
            }
            if (id == CrimsonLubellion)
            {
                if (a.id == "dramaNegate") return ActivePlayer != player;
                if (a.id == "dramaRevive")
                    return CanSpecial(player, cards[source].card, Graveyard) && Placement(player, false, false) >= 0;
            }
            if (id == EraFerrijit)
            {
                if (a.id == "placeSeed") return HasBackRowSpace(player);
                if (a.id == "birthBystial") return cards[source].seedSack;
            }
            if (id == EraKitt)
            {
                if (a.id == "birthBystial") return cards[source].seedSack;
                if (a.id == "seedFromGrave") return HasBackRowSpace(player);
            }
            if (id == BrandedBroodway && a.id == "feedSeedSacks")
            {
                for (int i = 0; i < Count; i++)
                    if (Zone(i) == BackRow && cards[i].up && cards[i].seedSack) return true;
                return false;
            }
            return true;
        }

        private int EraBrandedModifier(int slot, Change change)
        {
            if (change != Change.Attack || Zone(slot) != Monster || !cards[slot].up) return 0;
            if (cards[slot].card.race != "Dragon") return 0;
            int player = Controller(slot);
            if (!ActiveId(player, BrandedBroodway)) return 0;
            int totalCounters = 0;
            for (int i = 0; i < Count; i++)
                if (Controller(i) == player && Zone(i) == BackRow && cards[i].up && cards[i].seedSack)
                    totalCounters += cards[i].eraCounters;
            return totalCounters * 200;
        }

        private void EraBrandedEnd()
        {
            // Banish opponent monsters marked by 59740 Crimson Lubellion
            for (int i = 0; i < Count; i++)
                if (Zone(i) == Monster && cards[i].up && cards[i].endBanishTurn == Turn)
                    Move(i, Banished, MoveReason.Banish);

            // Mandatory End Phase trigger for 39633 Ferrijit as Seed Sack
            int males = CountFieldMales();
            for (int i = 0; i < Count; i++)
            {
                if (Zone(i) != BackRow || !cards[i].up || !cards[i].seedSack ||
                    cards[i].card.id != EraFerrijit || DogmarraSilenced(i)) continue;
                int owner = Controller(i);
                if (males > 0)
                {
                    var c = cards[i];
                    c.eraCounters += males;
                    cards[i] = c;
                }
                if (cards[i].eraCounters >= 2)
                {
                    for (int j = 0; j < Count; j++)
                    {
                        if (Controller(j) == owner && Zone(j) == Deck &&
                            cards[j].card.tags?.Contains("Tri-Brigade Kitt") == true)
                        {
                            Move(j, Graveyard, MoveReason.Move);
                            Shuffle(owner);
                            break;
                        }
                    }
                }
                EmitEraTrigger(EraFerrijit, "endPhase", owner, i, sourceActorOverride: 1890,
                    counters: cards[i].eraCounters);
            }
        }

        private bool EraBrandedChoice(Link link, EraBrandedAction step, int slot)
        {
            if (!Has(slot) || cards[slot].card == AnonymousCard) return false;
            int player = link.player;
            var card = cards[slot].card;
            if (!Matches(step.choice, player, link.source, slot, false) || ImmuneToActivation(slot, link.source))
                return false;
            switch (step.kind)
            {
                case EraseAlbaz:
                    return card.tags?.Contains("Fallen of Albaz") == true &&
                        (Zone(slot) == Graveyard || (Zone(slot) == Deck && Controller(slot) == player)) &&
                        CanMove(slot, Banished, MoveReason.Banish);
                case SummonAluber:
                    return (card.id == DespiaAluber || card.id == BystialAluber) && SpecialCandidate(player, slot);
                case DramaReturn:
                    return Controller(slot) == player && (Zone(slot) == Graveyard || Zone(slot) == Banished && cards[slot].up) &&
                        IsLightSpellcasterFemale(slot);
                case DramaSilence:
                    return Controller(slot) != player && Zone(slot) == Monster && cards[slot].up && CanSilence(slot);
                case DramaSendHand:
                    return Controller(slot) == player && Zone(slot) == Hand && IsLightSpellcasterFemale(slot);
                case DramaSendDeck:
                    return Controller(slot) == player && Zone(slot) == Deck && IsLightSpellcasterFemale(slot);
                case DramaSendExtra:
                    return Controller(slot) == player && Zone(slot) == ExtraDeck && IsLightSpellcasterFemale(slot);
                case BirthBystial:
                    return SpecialCandidate(player, slot);
                case SeedKitt:
                    return Controller(slot) == player && Zone(slot) == Graveyard &&
                        card.tags?.Contains("Tri-Brigade Kitt") == true && HasBackRowSpace(player);
                case SeedFerrijit:
                    return Controller(slot) == player && Zone(slot) == Graveyard &&
                        card.tags?.Contains("Tri-Brigade Ferrijit") == true && HasBackRowSpace(player);
                case BroodSearch:
                    return Controller(slot) == player && Zone(slot) == Deck &&
                        card.tags?.Contains("Bystial") == true &&
                        CardFilter.MatchesEraGender("Female", EraGender(slot)) && !deckToHandBlocked;
                case BroodMill:
                    return ControlsAluber(player) && Controller(slot) == player && Zone(slot) == Deck &&
                        card.tags?.Contains("Bystial") == true &&
                        CardFilter.MatchesEraGender("Female", EraGender(slot)) &&
                        (link.firstPick < 0 || cards[slot].card.name != cards[link.firstPick].card.name);
                default:
                    return false;
            }
        }

        private bool ResolveEraBranded(ref Link link, EraBrandedAction step, int slot, bool? accept)
        {
            int player = link.player, source = link.source;
            int id = cards[source].card.id;
            if (step.use == Use.Choose)
            {
                if (step.optional && accept == false) { link.previous = false; return true; }
                if (!EraBrandedChoice(link, step, slot))
                {
                    for (int i = 0; i < Count; i++)
                        if (EraBrandedChoice(link, step, i)) return false;
                    link.previous = false;
                    return true;
                }
            }

            switch (step.kind)
            {
                case EraseAlbaz:
                {
                    bool fromDeck = Zone(slot) == Deck;
                    if (!Move(slot, Banished, MoveReason.Banish)) { link.previous = false; break; }
                    var banished = cards[slot];
                    banished.up = false;
                    cards[slot] = banished;
                    if (fromDeck) Shuffle(player);
                    link.previous = Move(source, Monster, MoveReason.Summon, player);
                    if (link.previous)
                        EmitEraTrigger(EraEcclesia, "summon", player, source, new[] { slot },
                            sourceActorOverride: 1880, targetActorOverrides: new[] { 1884 });
                    break;
                }
                case SummonAluber:
                {
                    if (!Move(slot, Monster, MoveReason.Summon, player)) { link.previous = false; break; }
                    Shuffle(player);
                    if (StillHere(source, link.sourceVersion) && HasBackRowSpace(player) &&
                        Move(source, BackRow, MoveReason.Move, player))
                    {
                        equipment.Add((source, slot));
                    }
                    restrictions.Add((player, source, cards[source].revision, Turn, new RuleAction
                    {
                        kind = RuleKind.Restrict,
                        extraOnly = true,
                        allow = new CardFilter { type = "Fusion Monster" }
                    }));
                    link.previous = true;
                    EmitEraTrigger(EraEcclesia, "equip", player, source, new[] { slot },
                        sourceActorOverride: 1880, targetActorOverrides: new[] { 1885 });
                    break;
                }
                case DramaReturn:
                {
                    var dest = cards[slot].card.recipe != null ? ExtraDeck : Deck;
                    link.previous = Move(slot, dest, MoveReason.Move);
                    if (link.previous && dest == Deck) Shuffle(player);
                    break;
                }
                case DramaSilence:
                {
                    link.previous = DogmarraMute(slot, source);
                    if (link.previous)
                    {
                        var c = cards[slot];
                        c.endBanishTurn = Turn;
                        cards[slot] = c;
                        EmitEraTrigger(CrimsonLubellion, "negate", player, source, new[] { slot },
                            sourceActorOverride: 1885);
                    }
                    break;
                }
                case DramaSendHand:
                    link.previous = Move(slot, Graveyard, MoveReason.Move);
                    break;
                case DramaSendDeck:
                    link.previous = Move(slot, Graveyard, MoveReason.Move);
                    if (link.previous) Shuffle(player);
                    break;
                case DramaSendExtra:
                    if (!Move(slot, Graveyard, MoveReason.Move)) { link.previous = false; break; }
                    link.previous = Move(source, Monster, MoveReason.Summon, player, procedure: true);
                    if (link.previous)
                        EmitEraTrigger(CrimsonLubellion, "revive", player, source,
                            sourceActorOverride: 1885, targetActorOverrides: new[] { 1880, 1881, 1882, 1883, 1888 });
                    break;
                case GenerateAlbaz:
                {
                    var albazDef = catalog.GetDefinition(FallenOfAlbazId);
                    if (albazDef == null) { link.previous = false; break; }
                    int copy = EraGenerate(albazDef, 1 - player);
                    link.previous = Move(copy, Graveyard, MoveReason.Move, 1 - player);
                    if (link.previous)
                        EmitEraTrigger(CrimsonBrand, "activate", player, source, targetActorOverrides: new[] { 1884 });
                    break;
                }
                case PlaceSeedSack:
                {
                    if (!HasBackRowSpace(player) || !Move(source, BackRow, MoveReason.Move, player))
                    {
                        link.previous = false;
                        break;
                    }
                    var c = cards[source];
                    c.up = true;
                    c.continuousSpell = true;
                    c.seedSack = true;
                    c.eraCounters += CountFieldMales();
                    cards[source] = c;
                    link.previous = true;
                    EmitEraTrigger(id, "place", player, source, sourceActorOverride: 1890, counters: c.eraCounters);
                    break;
                }
                case BirthBystial:
                {
                    bool fromDeck = Zone(slot) == Deck;
                    if (!Move(slot, Monster, MoveReason.Summon, player)) { link.previous = false; break; }
                    if (fromDeck) Shuffle(player);
                    if (StillHere(source, link.sourceVersion))
                    {
                        if (cards[source].eraCounters > 0)
                        {
                            var c = cards[source];
                            c.eraCounters--;
                            cards[source] = c;
                        }
                        else
                        {
                            Move(source, Graveyard, MoveReason.Destroy);
                        }
                    }
                    link.previous = true;
                    EmitEraTrigger(id, "birth", player, source, new[] { slot },
                        sourceActorOverride: id == EraFerrijit ? 1890 : 1891);
                    break;
                }
                case SeedKitt:
                case SeedFerrijit:
                {
                    if (!HasBackRowSpace(player) || !Move(slot, BackRow, MoveReason.Move, player))
                    {
                        link.previous = false;
                        break;
                    }
                    var c = cards[slot];
                    c.up = true;
                    c.continuousSpell = true;
                    c.seedSack = true;
                    c.eraCounters += CountFieldMales();
                    cards[slot] = c;
                    link.previous = true;
                    EmitEraTrigger(EraKitt, step.kind == SeedKitt ? "seed" : "seedSister", player, source,
                        new[] { slot }, sourceActorOverride: step.kind == SeedKitt ? 1891 : 1890, counters: c.eraCounters);
                    break;
                }
                case BroodSearch:
                {
                    link.firstPick = slot;
                    link.previous = Move(slot, Hand, MoveReason.Move) && Reveal(slot);
                    Shuffle(player);
                    break;
                }
                case BroodMill:
                {
                    link.previous = Move(slot, Graveyard, MoveReason.Move);
                    if (link.previous) Shuffle(player);
                    break;
                }
                case FeedSeedSacks:
                {
                    bool any = false;
                    for (int i = 0; i < Count; i++)
                    {
                        if (Zone(i) != BackRow || !cards[i].up || !cards[i].seedSack) continue;
                        var c = cards[i];
                        c.eraCounters++;
                        cards[i] = c;
                        any = true;
                    }
                    link.previous = any;
                    if (any) EmitEraTrigger(BrandedBroodway, "feed", player, source);
                    break;
                }
            }
            return true;
        }
    }
}
