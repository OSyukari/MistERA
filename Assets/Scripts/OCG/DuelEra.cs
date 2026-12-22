using System;
using System.Collections.Generic;
using Card = CardsDB.CardInfo;

namespace MistEra.Duels
{
    // Build fresh tags from live providers. Never edit a catalog array or retain
    // tags from an earlier relationship when the equipment has moved.
    public static class EraCardTags
    {
        public static void Add(ref List<string> result, string tag)
        {
            if (string.IsNullOrEmpty(tag)) return;
            result ??= new List<string>();
            if (!result.Contains(tag)) result.Add(tag);
        }

        public static void Add(ref List<string> result, string[] tags)
        {
            if (tags != null) foreach (var tag in tags) Add(ref result, tag);
        }

        public static string[] Resolve(Card card, int status, List<string> providers = null)
        {
            List<string> tags = null;
            Add(ref tags, card?.eraOutfitTags);
            if ((status & 32) != 0) Add(ref tags, card?.eraStoredTags);
            if (providers != null) foreach (var tag in providers) Add(ref tags, tag);
            if ((status & 2) != 0) Add(ref tags, "restrained");
            if ((status & 4) != 0) Add(ref tags, "mindcontrolled");
            if ((status & 8) != 0) Add(ref tags, "naked");
            if ((status & 16) != 0) Add(ref tags, "aroused");
            if ((status & 64) != 0) Add(ref tags, "awakened");
            if ((status & 128) != 0) Add(ref tags, "soul_swapped");
            if ((status & 256) != 0) Add(ref tags, "sensory_deprived");
            if ((status & 512) != 0) { Add(ref tags, "slave"); Add(ref tags, "shadow_slave"); }
            if ((status & 1024) != 0 && tags?.Contains("naked") != true)
            {
                Add(ref tags, "erotic");
                Add(ref tags, "no_panties");
            }
            if ((status & 2048) != 0) Add(ref tags, "punishment_cross");
            if ((status & 4096) != 0) Add(ref tags, "seedbag");
            if ((status & 8192) != 0) Add(ref tags, "forced_dance");
            if ((status & 32768) != 0) Add(ref tags, "charmed");
            if (tags == null) return null;
            if (tags.Contains("naked"))
            {
                if (card?.eraOutfitTags != null)
                    foreach (var tag in card.eraOutfitTags) if (tag != "naked") tags.Remove(tag);
                tags.Remove("glass_dress");
                tags.Remove("no_panties");
            }
            return tags.ToArray();
        }
    }

    // The rules engine can move or reset a participant before the host drains its queue.
    public readonly struct EraParticipant
    {
        public readonly int actorId, physicalId, status;
        public readonly string gender;
        public readonly Card card;
        public readonly List<string> providers;
        internal EraParticipant(int actorId, int physicalId = 0, int status = 0, string gender = null, Card card = null, List<string> providers = null)
        {
            this.actorId = actorId;
            this.physicalId = physicalId;
            this.status = status;
            this.gender = gender;
            this.card = card;
            this.providers = providers;
        }
    }

    /// <summary>
    /// Uniform duel-scoped event payload emitted by committed ERA card effects.
    /// The JSON event definition (EventTrigger.OnDuelEffect) decides how to filter,
    /// randomly pick among valid duel actors, and narrate/execute commands.
    /// </summary>
    public readonly struct EraTrigger
    {
        public readonly string[] ownerTags, opponentTags;
        public readonly int cardId;
        public readonly string trigger;
        public readonly int ownerSeat;
        public readonly EraParticipant source;
        public readonly EraParticipant[] targets, fieldFemales, fieldMales;
        public readonly int counters;

        public EraTrigger(int cardId, string trigger, int ownerSeat, EraParticipant source,
            EraParticipant[] targets, EraParticipant[] fieldFemales, EraParticipant[] fieldMales, int counters,
            string[] ownerTags = null, string[] opponentTags = null)
        {
            this.ownerTags = ownerTags;
            this.opponentTags = opponentTags;
            this.cardId = cardId;
            this.trigger = trigger;
            this.ownerSeat = ownerSeat;
            this.source = source;
            this.targets = targets;
            this.fieldFemales = fieldFemales;
            this.fieldMales = fieldMales;
            this.counters = counters;
        }
    }

    public sealed partial class DuelState
    {
        // The gender snapshot is immutable for a duel. The callbacks are deliberately absent on forks.
        private Dictionary<int,bool> eraGenders;
        private Dictionary<int,string> eraGenderStrings;
        private bool hasEra;
        private string[] eraSeats;
        private bool[] duelistValid;
        private int[] duelistCardIds;
        private int[] duelistCounters = new int[2];
        private bool darkDuel;
        private bool darkDuelContinued;
        private bool allFutanariDuel;
        private int handMonsterLockMask;
        private int climaxCountdown0, climaxCountdown1;
        private int lastClimaxCount, lastClimaxParts, lastClimaxStrength;
        private Action<int,int,string> eraSink;
        private Action<EraTrigger> eraTriggerSink;
        private Func<int,int,int> duelistCardResolver;
        private Func<int,int> spiritSellerDrawResolver;
        internal void BindEra(Dictionary<int,bool> genders, Action<int,int,string> sink,
            string first = null, string second = null)
        {
            eraGenders = genders != null ? new Dictionary<int,bool>(genders) : new Dictionary<int,bool>();
            eraSeats = new[] { first, second };
            eraSink = sink;
            eraTriggerSink = null;
        }

        internal void BindEraExtended(Dictionary<int,string> genderStrings,
            bool firstValid, bool secondValid, bool isDarkDuel,
            int firstDuelistCard, int secondDuelistCard)
        {
            eraGenderStrings = genderStrings != null ? new Dictionary<int,string>(genderStrings) : null;
            duelistValid = new[] { firstValid, secondValid };
            duelistCardIds = new[] { firstDuelistCard, secondDuelistCard };
            darkDuel = isDarkDuel;
        }

        internal void BindEraTriggers(Action<EraTrigger> triggerSink) => eraTriggerSink = triggerSink;
        internal void BindDuelistResolvers(Func<int,int,int> cardResolver, Func<int,int> sellerDrawResolver)
        {
            duelistCardResolver = cardResolver;
            spiritSellerDrawResolver = sellerDrawResolver;
        }
        internal bool IsValidDuelist(int player) => duelistValid != null && (uint)player < 2u && duelistValid[player];
        internal int DuelistCardId(int player) => duelistCardIds != null && (uint)player < 2u ? duelistCardIds[player] : 0;
        internal void SetDuelistCardId(int player, int cardId)
        {
            if (duelistCardIds == null) duelistCardIds = new int[2];
            if ((uint)player < 2u) duelistCardIds[player] = cardId;
        }
        internal void AddDuelistCounter(int player, int delta)
        {
            if ((uint)player < 2u) duelistCounters[player] = Math.Max(0, duelistCounters[player] + delta);
        }
        internal void ClearDuelistCounters(int player)
        {
            if ((uint)player < 2u) duelistCounters[player] = 0;
        }

        internal string EraDuelistGender(int player) => eraSeats?[player];
        internal string EraGender(int slot)
        {
            var c = cards[slot];
            if (allFutanariDuel && Field(c.zone) && c.up) return "Futanari";
            if (!string.IsNullOrEmpty(c.eraGenderOverride)) return c.eraGenderOverride;
            if (c.dogmarraFemale || DogmarraPetFemale(slot)) return "Female";
            string baseGender;
            if (c.card.id == -1 || c.card.id == -2) baseGender = EraDuelistGender(-1 - c.card.id);
            else if (eraGenderStrings != null && eraGenderStrings.TryGetValue(c.card.id, out string gs)) baseGender = gs;
            else if (eraGenders != null && eraGenders.TryGetValue(c.card.id, out bool female)) baseGender = female ? "Female" : "Male";
            else baseGender = c.card.eraGender;
            // 99655 Welcome Labrynth Hole: opponent's genderless become Male, opponent's Female become Futanari
            if (c.zone == CardZone.Monster && c.up && ActiveId(1 - c.player, 99655))
            {
                if (string.IsNullOrEmpty(baseGender)) return "Male";
                if (baseGender == "Female") return "Futanari";
            }
            return baseGender;
        }
        internal bool IsEraFemale(int slot) => CardFilter.MatchesEraGender("Female", EraGender(slot));
        internal bool IsEraMale(int slot) => CardFilter.MatchesEraGender("Male", EraGender(slot));
        internal bool HasEraPenis(int slot) => CardFilter.MatchesEraGender("HasPenis", EraGender(slot));
        internal bool IsEraFutanari(int slot) => CardFilter.MatchesEraGender("Futanari", EraGender(slot));
        internal bool IsEraGenderless(int slot) => CardFilter.MatchesEraGender("Genderless", EraGender(slot));

        internal void EraActors(int actorId, int targetId, string commandId) =>
            eraSink?.Invoke(actorId, targetId, commandId);

        internal int EraActorId(int slot) =>
            cards[slot].eraActorId != 0 ? cards[slot].eraActorId : (cards[slot].eraOriginal ?? cards[slot].card).id;

        internal void EraInteract(int source, int target, string commandId) =>
            EraActors(EraActorId(source), EraActorId(target), commandId);

        internal EraParticipant SnapshotParticipant(int slot)
        {
            var copy = cards[slot];
            int status = copy.eraTimeStopped ? 1 : 0;
            if (copy.eraNaked) status |= 8;
            string gender = EraGender(slot);
            if (copy.zone == CardZone.Monster && copy.up && (gender == "Female" || gender == "Futanari"))
            {
                if (ActiveId(0, 79630, CardZone.BackRow) || ActiveId(1, 79630, CardZone.BackRow)) status |= 1024;
                if (ActiveId(0, 79631, CardZone.BackRow) || ActiveId(1, 79631, CardZone.BackRow)) status |= 8192;
            }
            var printed = copy.eraOriginal ?? copy.card;
            if (IsAroused(slot)) status |= 16;
            if (EraActorId(slot) != printed.id) status |= 32;
            if (copy.seedSack) status |= 4096;
            if (copy.sensoryOwner != 0) status |= 256 | 2;
            List<string> providers = null;
            foreach (var binding in equipment)
            {
                if (binding.host != slot && binding.equip != slot || !ActiveEquipment(binding.equip)) continue;
                if (binding.host == slot)
                    EraCardTags.Add(ref providers, cards[binding.equip].card.eraEquipTargetTags);
                else if (printed.type?.Contains("Monster") == true || printed.type == "Token")
                    EraCardTags.Add(ref providers, cards[binding.host].card.eraEquippedCardTags);
            }
            return new EraParticipant(EraActorId(slot), slot + 1, status, gender, printed, providers);
        }

        internal void EmitEraTrigger(int cardId, string trigger, int ownerSeat,
            int sourceSlot = -1, IReadOnlyList<int> targetSlots = null, int counters = 0,
            int sourceActorOverride = 0, int[] targetActorOverrides = null)
        {
            if (eraTriggerSink == null || string.IsNullOrEmpty(trigger)) return;
            int sourceActor = sourceActorOverride != 0
                ? sourceActorOverride
                : (sourceSlot >= 0 && sourceSlot < Count
                    ? EraActorId(sourceSlot)
                    : -1 - ownerSeat);
            var source = sourceSlot >= 0 && sourceSlot < Count && sourceActor == EraActorId(sourceSlot)
                ? SnapshotParticipant(sourceSlot) : new EraParticipant(sourceActor);
            EraParticipant[] targets;
            if (targetActorOverrides != null)
            {
                targets = Array.ConvertAll(targetActorOverrides, id => new EraParticipant(id));
            }
            else if (targetSlots != null && targetSlots.Count > 0)
            {
                var list = new List<EraParticipant>(targetSlots.Count);
                for (int i = 0; i < targetSlots.Count; i++)
                {
                    int slot = targetSlots[i];
                    if (slot < 0 || slot >= Count) continue;
                    list.Add(SnapshotParticipant(slot));
                }
                targets = list.Count > 0 ? list.ToArray() : new[] { new EraParticipant(-1 - (1 - ownerSeat)) };
            }
            else
            {
                targets = new[] { new EraParticipant(-1 - (1 - ownerSeat)) };
            }
            List<string> ownerTags = null, opponentTags = null;
            var females = new List<EraParticipant>();
            var males = new List<EraParticipant>();
            for (int i = 0; i < Count; i++)
            {
                if (cards[i].zone == CardZone.BackRow && cards[i].up && cards[i].card.eraOpponentTags != null &&
                    !HasChange(i, Change.Silence))
                {
                    if (cards[i].player == ownerSeat) EraCardTags.Add(ref opponentTags, cards[i].card.eraOpponentTags);
                    else EraCardTags.Add(ref ownerTags, cards[i].card.eraOpponentTags);
                }
                if (cards[i].zone != CardZone.Monster || !cards[i].up) continue;
                var participant = SnapshotParticipant(i);
                string g = participant.gender;
                if (g == "Female" || g == "Futanari") females.Add(participant);
                if (g == "Male" || g == "Futanari") males.Add(participant);
            }
            eraTriggerSink(new EraTrigger(cardId, trigger, ownerSeat, source, targets,
                females.ToArray(), males.ToArray(), counters, ownerTags?.ToArray(), opponentTags?.ToArray()));
        }

        private bool EraEventResolved(Link link, bool negated)
        {
            switch (cards[link.source].card.id)
            {
                case 59791: return link.previous && Has(link.firstPick) && IsEraMale(link.firstPick);
                case 59794: return !negated && link.previous && StillHere(link.source, link.sourceVersion);
                case 79693:
                case 99693: return Has(link.firstPick);
                default: return true;
            }
        }

        private int DistinctSealedToys(int player)
        {
            int seen = 0, count = 0;
            for (int i = 0; i < Count; i++)
            {
                var c = cards[i];
                if (!c.up || c.player != player || (c.zone != CardZone.BackRow && c.zone != CardZone.Monster)) continue;
                int id = c.card.id;
                if (id is < 79640 or > 79644) continue;
                int bit = 1 << (id - 79640);
                if ((seen & bit) != 0) continue;
                seen |= bit;
                count++;
            }
            return count;
        }

        private void EraPhaseReactions(Phase phase)
        {
            if (eraTriggerSink == null) return;
            for (int i = 0; i < Count; i++)
            {
                var c = cards[i];
                if (!c.up || HasChange(i, Change.Silence)) continue;
                int id = c.card.id;
                int p = c.player;
                if (id == CrimsonLubellion && c.zone == CardZone.Monster)
                {
                    // The host resolves the saints from the controller's starting deck.
                    EmitEraTrigger(id, "reaction", p, i, targetActorOverrides: Array.Empty<int>());
                    continue;
                }
                if (phase != Phase.End) continue;
                if (c.zone == CardZone.Monster)
                {
                    switch (id)
                    {
                        case 39600:
                            foreach (var eq in equipment)
                                if (eq.host == i && ActiveEquipment(eq.equip) && EraGender(eq.equip) == "Female")
                                    EmitEraTrigger(39600, "capture", p, i, new[] { eq.equip });
                            break;
                        case 39609:
                            EmitEraTrigger(39609, "animate_toy", p, i);
                            break;
                        case 39614:
                            EmitEraTrigger(39614, "parasite", p, i);
                            break;
                        case 39669:
                            for (int j = 0; j < Count; j++)
                                if (j != i && Zone(j) == CardZone.Monster && cards[j].up && EraGender(j) == "Female")
                                    EmitEraTrigger(39669, "hijack", p, i, new[] { j });
                            break;
                        case 39705:
                            for (int j = 0; j < Count; j++)
                                if (Zone(j) == CardZone.Monster && Controller(j) != p && cards[j].up && EraGender(j) == "Female")
                                    EmitEraTrigger(39705, "hypno_oral", p, i, new[] { j });
                            break;
                        case 39716:
                            foreach (var eq in equipment)
                                if (eq.host == i && ActiveEquipment(eq.equip) && EraGender(eq.equip) == "Female")
                                    EmitEraTrigger(39716, "living_parts", p, i, new[] { eq.equip });
                            break;
                        case 59760:
                        case 59761:
                        case 59762:
                            for (int j = 0; j < Count; j++)
                                if (Zone(j) == CardZone.Banished && Controller(j) != p && EraGender(j) == "Female")
                                    EmitEraTrigger(id, "living_part", p, -1, new[] { j });
                            break;
                    }
                }
                else if (c.zone == CardZone.BackRow)
                {
                    switch (id)
                    {
                        case 39614:
                            EmitEraTrigger(39614, "parasite", p, i);
                            break;
                        case 39630:
                            if (ActiveEquipment(i))
                            {
                                int host = EquippedTo(i);
                                if (Has(host)) EmitEraTrigger(39630, "equip", p, i, new[] { host });
                            }
                            break;
                        case 39634:
                            if (c.seedSack) EmitEraTrigger(39634, "seed", p, i);
                            break;
                        case 79530:
                            for (int j = 0; j < Count; j++)
                                if (Zone(j) == CardZone.Monster && cards[j].up && EraGender(j) == "Female")
                                    EmitEraTrigger(79530, "pulsate", p, -1, new[] { j });
                            break;
                        case 79630: EmitEraTrigger(79630, "no_panties", p, -1); break;
                        case 79631: EmitEraTrigger(79631, "forced_dance", p, -1); break;
                        case 79640: EmitEraTrigger(id, "gag_pulse", p, counters: DistinctSealedToys(p)); break;
                        case 79641: EmitEraTrigger(id, "milker_pulse", p, counters: DistinctSealedToys(p)); break;
                        case 79642: EmitEraTrigger(id, "clit_sucker_pulse", p, counters: DistinctSealedToys(p)); break;
                        case 79643: EmitEraTrigger(id, "vibrator_pulse", p, counters: DistinctSealedToys(p)); break;
                        case 79644: EmitEraTrigger(id, "anal_plug_pulse", p, counters: DistinctSealedToys(p)); break;
                        case 79655: EmitEraTrigger(79655, "brainwash_alt", p, -1); break;
                        case 79673: EmitEraTrigger(79673, "futa_stone", p, -1); break;
                        case 79695: EmitEraTrigger(79695, "channel", p, -1); break;
                        case 99586:
                            if (ActiveEquipment(i))
                            {
                                int host = EquippedTo(i);
                                if (Has(host) && EraGender(host) == "Female")
                                    EmitEraTrigger(99586, "violate", p, -1, new[] { host });
                            }
                            break;
                        case 99813:
                            if (ActiveEquipment(i))
                            {
                                int host = EquippedTo(i);
                                if (Has(host) && EraGender(host) == "Female")
                                    EmitEraTrigger(99813, "shibari", p, -1, new[] { host });
                            }
                            break;
                    }
                }
            }
        }

        internal int EraGenerate(Card definition, int player)
        {
            int slot = Count;
            cards.Add(new Copy { card = definition, player = player, owner = player, parent = -1,
                zone = CardZone.None, position = -1, originalAttack = definition.atk, originalDefense = definition.def });
            EquipmentAdded(slot);
            return slot;
        }

        internal Card EraCard(int slot) => cards[slot].card;
        internal int EraDisplayId(int slot) => cards[slot].copiedName > 0 ? cards[slot].copiedName : cards[slot].card.id;
        internal int EraChainSource => chain.Count == 0 ? -1 : chain[chain.Count-1].source;
        internal DuelEvent EraMoveEvent(int slot)
        {
            for (int i = events.Count-1; i >= 0; i--)
                if (events[i].slot == slot && events[i].revision == cards[slot].revision)
                    return events[i].kind;
            return DuelEvent.None;
        }
        internal int EraChainAbility => chain.Count == 0 ? -1 :
            cards[EraChainSource].card.abilities.IndexOf(chain[chain.Count-1].ability);
        internal string EraName(int slot) => cards[slot].copiedName > 0 ?
            catalog.GetDefinition(cards[slot].copiedName).name : cards[slot].card.name;
        internal bool EraDefending(int slot) => cards[slot].defending;
        internal bool EraCanChangePosition(int slot)
        {
            var c=cards[slot];
            if (CurrentPhase!=Phase.Main || c.zone!=CardZone.Monster || !c.up || c.player!=ActivePlayer ||
                c.card.linkRating!=0 || c.entered==Turn || c.changed==Turn || attackLive || chain.Count!=0 ||
                attackers.Contains((slot,c.revision))) return false;
            if (EraGender(slot)=="Female" && (ActiveId(0,59650) || ActiveId(1,59650))) return false;
            foreach (var pair in equipment)
                if (pair.host==slot && cards[pair.equip].card.id==39652 && ActiveEquipment(pair.equip)) return false;
            return true;
        }
        internal void EraChangePosition(int slot)
        {
            if (!EraCanChangePosition(slot)) return;
            var c=cards[slot];
            c.changed=Turn;
            c.defending=!c.defending;
            cards[slot]=c;
            events.Clear();
        }
        internal string EraPrompt()
        {
            if (PendingOpening) return "Choose a substitute";
            if (PendingDisciple) return "Negate the monster effect";
            if (PendingExpulsion) return "Summon both in Defense Position";
            if (PendingAction is ZoneAction { banishInstead: true }) return "Special Summon? Decline to banish.";
            if (PendingAction is BrandedAction { kind: BrandedKind.SummonDefenseOrAdd }) return "Special Summon? Decline to add to hand.";
            if (chain.Count==0) return "";
            var link=chain[chain.Count-1];
            if (PendingChoice && link.ability.steps[link.step] is BrandedAction
                { kind: BrandedKind.SummonOrAdd or BrandedKind.SummonDefenseOrAdd })
                return "Special Summon? Decline to add to hand.";
            if (PendingChoice && link.ability.steps[link.step] is DogmarraAction step)
            {
                if (step.kind==DogmarraKind.Destination) return "Special Summon? Decline to add to hand.";
                if (step.kind==DogmarraKind.InspectDeck) return "Inspect deck?";
                if (step.kind==DogmarraKind.CloseInspection) return "Finish inspecting";
            }
            return EraName(link.source) + " · " + link.ability.id;
        }
        internal bool EraBattle => attackLive;
        internal bool EraFusionChoice => PendingFusionAction != null;
        internal bool EraSecondMain => secondMain;
        internal void EraNextTurn()
        {
            BeginPhase(Phase.Draw, true);
            if (!Draw(ActivePlayer, 1) && !deckToHandBlocked) life[ActivePlayer] = 0;
        }
    }
}
