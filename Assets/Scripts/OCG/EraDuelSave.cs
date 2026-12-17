using System;
using System.Collections.Generic;
using System.IO;

namespace MistEra.Duels
{
    // Keep definitions, Unity objects and event callbacks out of campaign JSON.
    // Slot IDs are stable for a given deck order, seed and command stream.
    [Serializable]
    public sealed class EraDuelSave
    {
#if !DUEL_BRIDGE
        public const int CurrentFormat = 1;
        public int format;
        public string firstModule, secondModule;
        public string firstDeck, secondDeck;
        public bool practice, reflectExperience;
        public DuelDecks.Ruleset ruleset;
        public string banlist = DuelDecks.DefaultBanlist;
        public int firstSeat;
        public int firstTiming, secondTiming;
        public List<DuelLogEntry> log = new List<DuelLogEntry>();
        public EraDuelRoster roster;
        public uint seed;
        public int[] initialCards;
        public Dictionary<int, bool> genders;
        public Dictionary<int, string> genderStrings;
        public string firstGender, secondGender;
        public bool darkDuel, darkDuelContinued;
        public List<Move> moves;
#endif

        // Append only. Bump the format if the meaning of an existing move changes.
        public enum Kind
        {
            Invalid, Review, Activate, Resolve, Accept, Decline, Damage, Normal, Summon,
            SummonDefense, Protect, Position, Set, Attack, Phase, NextTurn, ClimaxOutcome
        }

        [Serializable]
        public struct Move
        {
            public Kind kind;
            public int slot, target, secondTarget, cost, abilityIndex;
            public int[] materials, targets;
            public string ability;
            // Missing in older saves and automatic moves. Zero is a real column.
            public int? column;
            // Complete ordered destination list for commands with multiple arrivals.
            public int[] columns;
            // Parallel to columns. Null preserves legacy and automated summon behavior.
            public bool[] defenses;
            public bool choosePartners;
            // Optional UI intent on Review only. A phase change must still be
            // independently offered after both passes. Any denotes next turn.
            public Phase? requestedPhase;
            public bool setSearch;
            [NonSerialized] internal int boardRevision;
            [NonSerialized] internal int boardCardId;
            [NonSerialized] internal FusionPool fusionPool;

            // Compare the command before applying its placements. Group choices
            // preserve click order, which can differ from enumeration order.
            internal bool MatchesOffer(Move offer)
            {
                if (kind != offer.kind || slot != offer.slot || target != offer.target ||
                    secondTarget != offer.secondTarget || cost != offer.cost || abilityIndex != offer.abilityIndex ||
                    ability != offer.ability || setSearch != offer.setSearch || choosePartners != offer.choosePartners ||
                    !Same(targets, offer.targets) || column.HasValue && columns != null) return false;
                if (offer.fusionPool != null) return offer.fusionPool.Fits(materials);
                if (kind != Kind.Accept || slot >= 0 || materials == null) return Same(materials, offer.materials);
                if (offer.materials?.Length != materials.Length) return false;
                foreach (int member in offer.materials)
                    if (Array.IndexOf(materials, member) < 0) return false;
                return true;
            }

            static bool Same(int[] left, int[] right)
                => left == right || left != null && right != null && left.AsSpan().SequenceEqual(right);

            public Move(Kind kind, int slot = -1, int target = -1, int[] materials = null)
                : this()
            {
                this.kind = kind;
                this.slot = slot;
                this.target = target;
                this.materials = materials;
            }

            public Move(Kind kind, SummonOffer summon) : this(kind, summon.slot, materials: summon.materials)
            {
                fusionPool = summon.pool;
            }

            internal Move(Activation offer, string abilityId)
                : this(Kind.Activate, offer.source, offer.target, offer.costs)
            {
                ability = abilityId;
                abilityIndex = offer.abilityIndex;
                secondTarget = offer.secondTarget;
                cost = offer.cost;
                targets = offer.targets;
            }
        }

#if !DUEL_BRIDGE
        internal void CheckDecks(DuelState state)
        {
            if (initialCards == null || initialCards.Length != state.Count)
                throw new InvalidDataException("Duel deck size changed.");
            for (int i = 0; i < state.Count; i++)
                if (initialCards[i] != state.EraCard(i).id)
                    throw new InvalidDataException("Duel deck contents changed.");
        }
#endif
    }
}
