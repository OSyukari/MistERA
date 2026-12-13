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

        internal bool Matches(Card card)
        {
            if (tuner.HasValue && tuner.Value != card.tuner) return false;
            if (anyOf == null) return true;
            foreach (var filter in anyOf)
                if (filter.Matches(card)) return true;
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

        private bool Eligible(Card card)
        {
            if (!card.type.Contains("Monster") && card.type != "Token") return false;
            if (kind == MaterialKind.Synchro || kind == MaterialKind.Xyz)
            {
                // Xyz ranks and Link ratings are not levels.
                if (card.level < 1 || card.linkRating > 0 || card.recipe?.kind == MaterialKind.Xyz
                    || card.type.Contains("XYZ") || card.type.Contains("Xyz") || card.type.Contains("Link")) return false;
                if (kind == MaterialKind.Xyz && (card.level != owner.level || card.type == "Token")) return false;
                if (kind == MaterialKind.Synchro && (card.level > owner.level - (min - 1)
                    || (tunerCount == 0 && card.tuner) || (tunerCount == max && !card.tuner))) return false;
            }
            if (roles.Count == 0) return true;
            foreach (var role in roles)
                if (role.Matches(card)) return true;
            return false;
        }

        public bool Accepts(Card candidate) => candidates != null && candidates.Contains(candidate);

        public bool Matches(IReadOnlyList<Card> selection)
        {
            if (selection == null || selection.Count < min || selection.Count > max) return false;
            long levels = 0;
            int tuners = 0;
            for (int i = 0; i < selection.Count; i++)
            {
                var card = selection[i];
                if (!Accepts(card)) return false;
                if (distinctNames)
                    for (int j = 0; j < i; j++)
                        if (selection[j].name == card.name) return false;
                levels += card.level;
                if (card.tuner) tuners++;
            }
            if (kind == MaterialKind.Synchro && (levels != owner.level || tuners != tunerCount)) return false;
            if (kind == MaterialKind.Link && !LinkTotal(selection, owner.linkRating - selection.Count)) return false;
            return roles.Count == 0 || MatchRoles(selection);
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
        private bool MatchRoles(IReadOnlyList<Card> cards)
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
                        if (!Assign(r, cards, assigned, visited))
                        {
                            if (pass == 0) return false;
                            break;
                        }
                        filled++;
                    }
                }
            return filled == count;
        }

        private bool Assign(int role, IReadOnlyList<Card> cards, Span<int> assigned, Span<bool> visited)
        {
            for (int i = 0; i < cards.Count; i++)
            {
                if (visited[i] || !roles[role].Matches(cards[i])) continue;
                visited[i] = true;
                if (assigned[i] != -1 && !Assign(assigned[i], cards, assigned, visited)) continue;
                assigned[i] = role;
                return true;
            }
            return false;
        }
    }
}
