using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Card = CardsDB.CardInfo;

namespace MistEra.Duels
{
    public enum MaterialKind { None, Fusion, Synchro, Xyz, Link }

    [Serializable]
    public sealed class MaterialRole
    {
        public int min = 1, max = 1;
        public bool? tuner;
        public List<CardFilter> anyOf;

        internal bool Matches(Card card, bool? currentTuner = null, string gender = null, bool checkGender = false)
        {
            if (tuner.HasValue && tuner.Value != (currentTuner ?? card.tuner)) return false;
            if (anyOf == null) return true;
            foreach (var filter in anyOf)
                if ((!checkGender || filter.eraGender == null || filter.eraGender == gender) &&
                    filter.Matches(card, false, currentTuner)) return true;
            return false;
        }
    }

    // Static definition eligibility and complete group legality are separate.
    // The duel position verifies distinct copy slots, zones and current control.
    [Serializable]
    public sealed class MaterialRecipe
    {
        public MaterialKind kind;
        public int min = 2, max = 2;
        public int tunerCount = 1;
        public bool distinctNames;
        public bool distinctLevels, contact;
        public int maxOutsideHand, minPartnerAttack;
        public string outsideHandTag, partnerTag;
        public List<MaterialRole> roles = new List<MaterialRole>();

        [NonSerialized] private Card owner;
        [NonSerialized] private HashSet<Card> candidates;
        [JsonIgnore] public IReadOnlyList<int> CandidateIds { get; private set; }
        [JsonIgnore] public CardZone MaterialDestination =>
            kind == MaterialKind.Xyz ? CardZone.Attached : CardZone.Graveyard;

        internal void Prepare(Card source, List<Card> catalog)
        {
            string context = $"Card {source.id}, material recipe: ";
            if (kind == MaterialKind.None || min < 1 || max < min || roles == null
                || (kind == MaterialKind.Link && source.linkRating < min)
                || (kind == MaterialKind.Xyz && source.level < 1)
                || (kind == MaterialKind.Synchro && (source.level < min || tunerCount < 0 || tunerCount > max)))
                throw new JsonSerializationException(context + "invalid kind, rating, level or count.");

            long required = 0, capacity = 0;
            foreach (var role in roles)
            {
                if (role == null || role.min < 0 || role.max < 1 || role.min > role.max || role.anyOf?.Count == 0)
                    throw new JsonSerializationException(context + "invalid role.");
                required += role.min;
                capacity += role.max;
                if (role.anyOf == null) continue;
                foreach (var filter in role.anyOf)
                    if (filter == null || filter.minLevel < 0 || filter.maxLevel < 0 || filter.minLevel > filter.maxLevel
                        || (filter.cardId.HasValue && !catalog.Exists(c => c.id == filter.cardId.Value)))
                        throw new JsonSerializationException(context + "invalid role filter or unknown card.");
            }
            if (roles.Count > 0 && (required > max || capacity < min))
                throw new JsonSerializationException(context + "role counts cannot satisfy recipe.");

            owner = source;
            candidates = new HashSet<Card>();
            var ids = new List<int>();
            foreach (var card in catalog)
            {
                if (!Eligible(card)) continue;
                candidates.Add(card);
                ids.Add(card.id);
            }
            CandidateIds = ids.AsReadOnly();
        }

        private bool Eligible(Card card, int? modifiedLevel = null, bool? currentTuner = null)
        {
            int level = modifiedLevel ?? card.level;
            if (kind == MaterialKind.Link && card.tags?.Contains("NoLinkMaterial") == true) return false;
            if (!card.type.Contains("Monster") && card.type != "Token" && !card.tuner) return false;
            if (distinctLevels && (level <= 0 || card.recipe?.kind == MaterialKind.Xyz || card.linkRating > 0)) return false;
            if (kind == MaterialKind.Synchro || kind == MaterialKind.Xyz)
            {
                // Xyz ranks and Link ratings are not levels.
                if (level < 1 || card.linkRating > 0 || card.recipe?.kind == MaterialKind.Xyz
                    || card.type.Contains("XYZ") || card.type.Contains("Xyz") || card.type.Contains("Link")) return false;
                if (kind == MaterialKind.Xyz && (level != owner.level || card.type == "Token")) return false;
                if (kind == MaterialKind.Synchro && (level > owner.level - (min - 1)
                    || (tunerCount == 0 && (currentTuner ?? card.tuner)) ||
                       (tunerCount == max && !(currentTuner ?? card.tuner)))) return false;
            }
            if (roles.Count == 0) return true;
            foreach (var role in roles)
                if (role.Matches(card, currentTuner)) return true;
            return false;
        }

        public bool Accepts(Card candidate) => candidates != null && candidates.Contains(candidate);

        internal bool Accepts(Card candidate, int level, bool? currentTuner = null) =>
            (currentTuner ?? candidate.tuner) == candidate.tuner &&
            (level == candidate.level || kind != MaterialKind.Synchro && kind != MaterialKind.Xyz)
                ? Accepts(candidate) : Eligible(candidate, level, currentTuner);

        public bool Matches(IReadOnlyList<Card> selection)
            => Matches(selection, null, null);

        internal bool CheckOutsideHand(DuelState state, IReadOnlyList<int> slots)
        {
            if (maxOutsideHand <= 0 || state == null) return true;
            int outside = 0;
            for (int i = 0; i < slots.Count; i++)
            {
                int slot = slots[i];
                if (state.Zone(slot) == CardZone.Hand) continue;
                if (++outside > maxOutsideHand) return false;
                if (outsideHandTag != null && state.EraCard(slot).tags?.Contains(outsideHandTag) != true) return false;
            }
            return true;
        }

        private bool CheckPartnerAttack(DuelState state, IReadOnlyList<int> slots)
        {
            if (minPartnerAttack <= 0 || state == null) return true;
            for (int i = 0; i < slots.Count; i++)
            {
                if (partnerTag != null && state.EraCard(slots[i]).tags?.Contains(partnerTag) != true) continue;
                for (int j = 0; j < slots.Count; j++)
                    if (j != i && state.Attack(slots[j]) >= minPartnerAttack) return true;
            }
            return false;
        }

        internal bool Matches(IReadOnlyList<Card> selection, DuelState state, IReadOnlyList<int> slots)
        {
            if (selection == null || selection.Count < min || selection.Count > max) return false;
            if (state != null && (!state.AlbazSelection(slots) || !state.DogmarraSelection(slots) ||
                !CheckPartnerAttack(state, slots) || !CheckOutsideHand(state, slots))) return false;
            long levels = 0;
            int tuners = 0;
            for (int i = 0; i < selection.Count; i++)
            {
                var card = selection[i];
                int level = state == null ? card.level : state.Level(slots[i]);
                if (!Accepts(card, level, state?.IsTuner(slots[i]))) return false;
                if (distinctLevels)
                    for (int j = 0; j < i; j++)
                        if ((state == null ? selection[j].level : state.Level(slots[j])) == level) return false;
                if (distinctNames)
                    for (int j = 0; j < i; j++)
                        if (selection[j].name == card.name) return false;
                levels += level;
                if (state == null ? card.tuner : state.IsTuner(slots[i])) tuners++;
            }
            if (kind == MaterialKind.Synchro && (levels != owner.level || tuners != tunerCount)) return false;
            if (kind == MaterialKind.Link && !LinkTotal(selection, owner.linkRating - selection.Count)) return false;
            return roles.Count == 0 || MatchRoles(selection, state, slots);
        }

        // Each Link material contributes either one or its full rating, never an intermediate value.
        private static bool LinkTotal(IReadOnlyList<Card> selection, int remaining)
        {
            if (remaining <= 0) return remaining == 0;
            if (remaining >= 64) return LargeLinkTotal(selection, remaining);
            ulong possible = 1;
            for (int i = 0; i < selection.Count; i++)
            {
                int rating = selection[i].linkRating;
                if (rating > 1 && rating - 1 <= remaining) possible |= possible << (rating - 1);
            }
            return (possible & (1UL << remaining)) != 0;
        }

        private static bool LargeLinkTotal(IReadOnlyList<Card> selection, int remaining)
        {
            var totals = new List<int> { 0 };
            var seen = new HashSet<int> { 0 };
            for (int i = 0; i < selection.Count; i++)
            {
                int rating = selection[i].linkRating;
                if (rating <= 1 || rating - 1 > remaining) continue;
                for (int j = totals.Count - 1; j >= 0; j--)
                {
                    if (totals[j] > remaining - (rating - 1)) continue;
                    int sum = totals[j] + (rating - 1);
                    if (sum == remaining) return true;
                    if (seen.Add(sum)) totals.Add(sum);
                }
            }
            return false;
        }

        // Fill mandatory slots first. Reassign earlier picks along an augmenting path
        // when a specific role needs a card that already satisfied a broader filter.
        private bool MatchRoles(IReadOnlyList<Card> cards, DuelState state, IReadOnlyList<int> materials)
        {
            int count = cards.Count;
            Span<int> assigned = count <= 64 ? stackalloc int[count] : new int[count];
            Span<bool> visited = count <= 64 ? stackalloc bool[count] : new bool[count];
            assigned.Fill(-1);
            int filled = 0;
            for (int pass = 0; pass < 2; pass++)
                for (int r = 0; r < roles.Count; r++)
                {
                    int slots = pass == 0 ? roles[r].min : roles[r].max - roles[r].min;
                    for (int i = 0; i < slots; i++)
                    {
                        visited.Clear();
                        if (!Assign(r, cards, assigned, visited, state, materials))
                        {
                            if (pass == 0) return false;
                            break;
                        }
                        filled++;
                    }
                }
            return filled == count;
        }

        private bool Assign(int role, IReadOnlyList<Card> cards, Span<int> assigned, Span<bool> visited,
            DuelState state, IReadOnlyList<int> materials)
        {
            for (int i = 0; i < cards.Count; i++)
            {
                if (visited[i] || !roles[role].Matches(cards[i], state?.IsTuner(materials[i]),
                    state == null ? cards[i].eraGender : state.EraGender(materials[i]), true)) continue;
                visited[i] = true;
                if (assigned[i] != -1 && !Assign(assigned[i], cards, assigned, visited, state, materials)) continue;
                assigned[i] = role;
                return true;
            }
            return false;
        }
    }
}
