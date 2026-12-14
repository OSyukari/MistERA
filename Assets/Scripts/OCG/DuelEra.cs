using System;
using System.Collections.Generic;
using Card = CardsDB.CardInfo;

namespace MistEra.Duels
{
    /// <summary>
    /// Uniform duel-scoped event payload emitted by committed ERA card effects.
    /// The JSON event definition (EventTrigger.OnDuelEffect) decides how to filter,
    /// randomly pick among valid duel actors, and narrate/execute commands.
    /// </summary>
    public readonly struct EraTrigger
    {
        public readonly int cardId;
        public readonly string trigger;
        public readonly int ownerSeat;
        public readonly int sourceActorId;
        public readonly int[] targetActorIds;
        public readonly int[] fieldFemaleIds;
        public readonly int[] fieldMaleIds;
        public readonly int counters;

        public EraTrigger(int cardId, string trigger, int ownerSeat, int sourceActorId,
            int[] targetActorIds, int[] fieldFemaleIds, int[] fieldMaleIds, int counters)
        {
            this.cardId = cardId;
            this.trigger = trigger;
            this.ownerSeat = ownerSeat;
            this.sourceActorId = sourceActorId;
            this.targetActorIds = targetActorIds;
            this.fieldFemaleIds = fieldFemaleIds;
            this.fieldMaleIds = fieldMaleIds;
            this.counters = counters;
        }
    }

    public sealed partial class DuelState
    {
        // The gender snapshot is immutable for a duel. The callbacks are deliberately absent on forks.
        private Dictionary<int,bool> eraGenders;
        private bool hasEra;
        private string[] eraSeats;
        private Action<int,int,string> eraSink;
        private Action<EraTrigger> eraTriggerSink;
        internal void BindEra(Dictionary<int,bool> genders, Action<int,int,string> sink,
            string first = null, string second = null)
        {
            eraGenders = new Dictionary<int,bool>(genders);
            eraSeats = new[] { first, second };
            eraSink = sink;
            eraTriggerSink = null;
        }

        internal void BindEraTriggers(Action<EraTrigger> triggerSink) => eraTriggerSink = triggerSink;

        internal string EraDuelistGender(int player) => eraSeats?[player];
        internal string EraGender(int slot)
        {
            var c = cards[slot];
            if (c.dogmarraFemale || DogmarraPetFemale(slot)) return "Female";
            if (c.card.id == -1 || c.card.id == -2) return EraDuelistGender(-1-c.card.id);
            return eraGenders != null && eraGenders.TryGetValue(c.card.id, out bool female)
                ? female ? "Female" : "Male" : c.card.eraGender;
        }

        internal void EraActors(int actorId, int targetId, string commandId) =>
            eraSink?.Invoke(actorId, targetId, commandId);

        internal void EraInteract(int source, int target, string commandId) =>
            EraActors((cards[source].eraOriginal ?? cards[source].card).id,
                (cards[target].eraOriginal ?? cards[target].card).id, commandId);

        internal void EmitEraTrigger(int cardId, string trigger, int ownerSeat,
            int sourceSlot = -1, IReadOnlyList<int> targetSlots = null, int counters = 0,
            int sourceActorOverride = 0, int[] targetActorOverrides = null)
        {
            if (eraTriggerSink == null || string.IsNullOrEmpty(trigger)) return;
            int sourceActor = sourceActorOverride != 0
                ? sourceActorOverride
                : (sourceSlot >= 0 && sourceSlot < Count
                    ? (cards[sourceSlot].eraOriginal ?? cards[sourceSlot].card).id
                    : -1 - ownerSeat);
            int[] targets;
            if (targetActorOverrides != null && targetActorOverrides.Length > 0)
            {
                targets = targetActorOverrides;
            }
            else if (targetSlots != null && targetSlots.Count > 0)
            {
                var list = new List<int>(targetSlots.Count);
                for (int i = 0; i < targetSlots.Count; i++)
                {
                    int slot = targetSlots[i];
                    if (slot < 0 || slot >= Count) continue;
                    int id = (cards[slot].eraOriginal ?? cards[slot].card).id;
                    if (!list.Contains(id)) list.Add(id);
                }
                targets = list.Count > 0 ? list.ToArray() : new[] { -1 - (1 - ownerSeat) };
            }
            else
            {
                targets = new[] { -1 - (1 - ownerSeat) };
            }
            var females = new List<int>();
            var males = new List<int>();
            for (int i = 0; i < Count; i++)
            {
                if (cards[i].zone != CardZone.Monster || !cards[i].up) continue;
                string g = EraGender(i);
                int id = (cards[i].eraOriginal ?? cards[i].card).id;
                if (g == "Female" && !females.Contains(id)) females.Add(id);
                else if (g == "Male" && !males.Contains(id)) males.Add(id);
            }
            eraTriggerSink(new EraTrigger(cardId, trigger, ownerSeat, sourceActor, targets,
                females.ToArray(), males.ToArray(), counters));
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
            if (chain.Count==0) return "";
            var link=chain[chain.Count-1];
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
