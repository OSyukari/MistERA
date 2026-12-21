using System;
using System.Collections.Generic;
using Newtonsoft.Json;
using Card = CardsDB.CardInfo;

namespace MistEra.Duels
{
    public enum MaterialKind { None, Fusion, Synchro, Xyz, Link, Hyperdimension }

    [Serializable]
    public sealed class MaterialRole
    {
        public int min = 1, max = 1;
        public bool? tuner;
        public bool specialThisTurn, distinctNames;
        public bool equippedMonster;
        public CardZone requiredZone;
        public List<CardFilter> anyOf;

        internal bool Matches(Card card, bool? currentTuner = null, string gender = null, bool checkGender = false,
            string currentRace = null, int? currentBaseAttack = null)
        {
            if (tuner.HasValue && tuner.Value != (currentTuner ?? card.tuner)) return false;
            if (anyOf == null) return true;
            foreach (var filter in anyOf)
                if ((!checkGender || filter.eraGender == null || CardFilter.MatchesEraGender(filter.eraGender, gender)) &&
                    filter.Matches(card, false, currentTuner, currentRace: currentRace, currentBaseAttack: currentBaseAttack))
                    return true;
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
        public bool distinctLevels, contact, contactOnly;
        public bool contactBothFields;
        public bool contactHand;
        // One fixed material plus one or more interchangeable partners. A legal
        // pair is sufficient to prove availability; resolution rechecks every slot.
        public bool repeatPartners;
        internal int Maximum(int available) => repeatPartners ? available : max;
        public int maxOutsideHand, minPartnerAttack;
        public string outsideHandTag, partnerTag;
        public List<MaterialRole> roles = new List<MaterialRole>();

        [NonSerialized] private Card owner;
        [NonSerialized] private HashSet<Card> candidates;
        [NonSerialized] private bool zoneRestricted, distinctRoles;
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

            if (contactOnly && (!contact || kind != MaterialKind.Fusion))
                throw new JsonSerializationException(context + "contactOnly requires a contact Fusion recipe.");
            if (contactHand && !contact)
                throw new JsonSerializationException(context + "contactHand requires a contact recipe.");
            long required = 0, capacity = 0;
            if (repeatPartners && (kind != MaterialKind.Fusion || min != 2 || max != 2 ||
                roles.Count != 2 || distinctNames || distinctLevels || minPartnerAttack != 0 || maxOutsideHand != 0))
                throw new JsonSerializationException(context + "repeatable partners need a two-role Fusion recipe.");
            zoneRestricted = distinctRoles = false;
            foreach (var role in roles)
            {
                if (role == null || role.min < 0 || role.max < 1 || role.min > role.max || role.anyOf?.Count == 0)
                    throw new JsonSerializationException(context + "invalid role.");
                required += role.min;
                if (repeatPartners && (role.min != 1 || role.max != 1 || role.distinctNames))
                    throw new JsonSerializationException(context + "expected one material per base role.");
                zoneRestricted |= role.requiredZone != CardZone.None;
                distinctRoles |= role.distinctNames;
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

        private bool Eligible(Card card, int? modifiedLevel = null, bool? currentTuner = null, string currentRace = null,
            int? currentBaseAttack = null)
        {
            int level = modifiedLevel ?? card.level;
            if (kind == MaterialKind.Fusion && card.supportRules?.noFusionMaterial == true) return false;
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
                if (role.Matches(card, currentTuner, currentRace: currentRace, currentBaseAttack: currentBaseAttack)) return true;
            return false;
        }

        public bool Accepts(Card candidate) => candidates != null && candidates.Contains(candidate);

        // currentRace / currentBaseAttack: what a face-up monster on the field is treated as
        // (e.g. a Clockwork Night race change, a swapped base ATK), or null when unchanged.
        internal bool Accepts(Card candidate, int level, bool? currentTuner = null, string currentRace = null,
            int? currentBaseAttack = null) =>
            (currentTuner ?? candidate.tuner) == candidate.tuner &&
            (level == candidate.level || kind != MaterialKind.Synchro && kind != MaterialKind.Xyz) &&
            currentRace == null && currentBaseAttack == null
                ? Accepts(candidate) : Eligible(candidate, level, currentTuner, currentRace, currentBaseAttack);

        public bool Matches(IReadOnlyList<Card> selection)
            => Matches(selection, null, null);

        internal bool CheckOutsideHand(DuelState state, IReadOnlyList<int> slots)
        {
            // Prune partial groups before enumerating combinations from a full Deck.
            if (zoneRestricted && state != null)
                foreach (var role in roles)
                {
                    if (role.requiredZone == CardZone.None) continue;
                    int outsideBudget = max - role.min;
                    for (int i = 0; i < slots.Count; i++)
                        if (state.Zone(slots[i]) != role.requiredZone && --outsideBudget < 0) return false;
                }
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
            if (selection == null || selection.Count < min || !repeatPartners && selection.Count > max) return false;
            if (state != null && (!state.AlbazSelection(slots) || !state.DogmarraSelection(slots) ||
                !state.EraBrandedSelection(slots) ||
                !CheckPartnerAttack(state, slots) || !CheckOutsideHand(state, slots))) return false;
            long levels = 0;
            int tuners = 0;
            for (int i = 0; i < selection.Count; i++)
            {
                var card = selection[i];
                int level = state == null ? card.level : state.Level(slots[i]);
                if (!Accepts(card, level, state?.IsTuner(slots[i]), state?.MaterialRace(slots[i]),
                    state?.MaterialBaseAttack(slots[i]))) return false;
                if (distinctLevels)
                    for (int j = 0; j < i; j++)
                        if ((state == null ? selection[j].level : state.Level(slots[j])) == level) return false;
                if (distinctNames)
                    for (int j = 0; j < i; j++)
                        if (selection[j].name == card.name || state != null &&
                            state.CurrentNameId(slots[j]) == state.CurrentNameId(slots[i])) return false;
                levels += level;
                if (state == null ? card.tuner : state.IsTuner(slots[i])) tuners++;
            }
            if (kind == MaterialKind.Synchro && (levels != owner.level || tuners != tunerCount)) return false;
            if (kind == MaterialKind.Link && !LinkTotal(selection, owner.linkRating - selection.Count)) return false;
            if (roles.Count == 0) return true;
            if (state != null && state.HasFirstMaterialRequirement())
                return MatchRolesWithFirst(selection, state, slots);
            return MatchRoles(selection, state, slots, -1);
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

        private bool MatchRolesWithFirst(IReadOnlyList<Card> cards, DuelState state, IReadOnlyList<int> materials)
        {
            for (int i = 0; i < cards.Count; i++)
            {
                if (!state.IsRequiredFirstMaterial(materials[i])) continue;
                if (!state.RoleAllowed(roles[0], materials[i])) continue;
                if (!roles[0].Matches(cards[i], state.IsTuner(materials[i]), state.EraGender(materials[i]), true,
                        state.MaterialRace(materials[i]), state.MaterialBaseAttack(materials[i])))
                    continue;
                if (MatchRoles(cards, state, materials, i)) return true;
            }
            return false;
        }

        // Fill mandatory slots first. Reassign earlier picks along an augmenting path
        // when a specific role needs a card that already satisfied a broader filter.
        private bool MatchRoles(IReadOnlyList<Card> cards, DuelState state, IReadOnlyList<int> materials, int lockedFirst)
        {
            int count = cards.Count;
            if (repeatPartners)
            {
                bool hasFirst = false;
                int requiredFirst = -1;
                for (int i = 0; i < count; i++)
                {
                    bool first = (lockedFirst < 0 || i == lockedFirst) && Fits(roles[0], i);
                    hasFirst |= first;
                    if (Fits(roles[1], i)) continue;
                    if (!first || requiredFirst >= 0) return false;
                    requiredFirst = i;
                }
                return hasFirst;

                bool Fits(MaterialRole role, int i) =>
                    (state == null || state.RoleAllowed(role, materials[i])) &&
                    role.Matches(cards[i], state?.IsTuner(materials[i]),
                        state == null ? cards[i].eraGender : state.EraGender(materials[i]), true,
                        state?.MaterialRace(materials[i]), state?.MaterialBaseAttack(materials[i]));
            }
            Span<int> assigned = count <= 64 ? stackalloc int[count] : new int[count];
            if (distinctRoles)
            {
                Span<int> counts = roles.Count <= 64 ? stackalloc int[roles.Count] : new int[roles.Count];
                counts.Clear();
                return AssignWithNames(cards, state, materials, lockedFirst, assigned, counts, 0);
            }
            Span<bool> visited = count <= 64 ? stackalloc bool[count] : new bool[count];
            assigned.Fill(-1);
            int filled = 0;
            if (lockedFirst >= 0)
            {
                assigned[lockedFirst] = 0;
                filled = 1;
            }
            for (int pass = 0; pass < 2; pass++)
                for (int r = 0; r < roles.Count; r++)
                {
                    int minNeeded = r == 0 && lockedFirst >= 0 ? Math.Max(0, roles[r].min - 1) : roles[r].min;
                    int maxCap = r == 0 && lockedFirst >= 0 ? Math.Max(0, roles[r].max - 1) : roles[r].max;
                    int slots = pass == 0 ? minNeeded : maxCap - minNeeded;
                    for (int i = 0; i < slots; i++)
                    {
                        visited.Clear();
                        if (!Assign(r, cards, assigned, visited, state, materials, lockedFirst))
                        {
                            if (pass == 0) return false;
                            break;
                        }
                        filled++;
                    }
                }
            return filled == count;
        }

        private static int PrintedName(Card card) =>
            card.supportRules?.fixedName > 0 ? card.supportRules.fixedName : card.id;

        // Distinctness is local to a role. A duplicate may legally occupy a different
        // role, so try another assignment when an earlier match consumes its slot.
        private bool AssignWithNames(IReadOnlyList<Card> cards, DuelState state, IReadOnlyList<int> materials,
            int lockedFirst, Span<int> assigned, Span<int> counts, int index)
        {
            int required = 0;
            for (int r = 0; r < roles.Count; r++) required += Math.Max(0, roles[r].min - counts[r]);
            if (required > cards.Count - index) return false;
            if (index == cards.Count) return true;
            var card = cards[index];
            for (int r = 0; r < roles.Count; r++)
            {
                var role = roles[r];
                if (index == lockedFirst && r != 0 || counts[r] >= role.max ||
                    state != null && !state.RoleAllowed(role, materials[index]) ||
                    !role.Matches(card, state?.IsTuner(materials[index]),
                        state == null ? card.eraGender : state.EraGender(materials[index]), true,
                        state?.MaterialRace(materials[index]), state?.MaterialBaseAttack(materials[index]))) continue;
                if (role.distinctNames)
                {
                    bool duplicate = false;
                    for (int j = 0; j < index; j++)
                        if (assigned[j] == r && (state == null
                            ? cards[j].name == card.name || PrintedName(cards[j]) == PrintedName(card)
                            : state.CurrentNameId(materials[j]) == state.CurrentNameId(materials[index])))
                        { duplicate = true; break; }
                    if (duplicate) continue;
                }
                assigned[index] = r;
                counts[r]++;
                if (AssignWithNames(cards, state, materials, lockedFirst, assigned, counts, index + 1)) return true;
                counts[r]--;
            }
            return false;
        }

        private bool Assign(int role, IReadOnlyList<Card> cards, Span<int> assigned, Span<bool> visited,
            DuelState state, IReadOnlyList<int> materials, int lockedFirst)
        {
            for (int i = 0; i < cards.Count; i++)
            {
                if (i == lockedFirst) continue;
                if (state != null && !state.RoleAllowed(roles[role], materials[i])) continue;
                if (visited[i] || !roles[role].Matches(cards[i], state?.IsTuner(materials[i]),
                    state == null ? cards[i].eraGender : state.EraGender(materials[i]), true,
                    state?.MaterialRace(materials[i]), state?.MaterialBaseAttack(materials[i]))) continue;
                visited[i] = true;
                if (assigned[i] != -1 && !Assign(assigned[i], cards, assigned, visited, state, materials, lockedFirst)) continue;
                assigned[i] = role;
                return true;
            }
            return false;
        }
    }
}
