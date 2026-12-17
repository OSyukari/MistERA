using System;
using System.Collections.Generic;
using System.Globalization;
using Newtonsoft.Json;
using Card = CardsDB.CardInfo;

namespace MistEra.Duels
{
    public enum FieldMode { Related, Member, Reference, Exclusion }

    [Serializable]
    public sealed class FieldReferences
    {
        public List<string> tags, exclusions;
        public List<int> cards;
    }

    // Authored links only. Never propagate another card's references through a search.
    internal sealed class FieldLinks
    {
        internal readonly HashSet<string> members = new HashSet<string>(StringComparer.Ordinal);
        internal readonly HashSet<string> positive = new HashSet<string>(StringComparer.Ordinal);
        internal readonly HashSet<string> negative = new HashSet<string>(StringComparer.Ordinal);
        internal readonly HashSet<int> cards = new HashSet<int>();

        internal bool Has(string key) => members.Contains(key) || positive.Contains(key) || negative.Contains(key);
    }

    public sealed class FieldRegistry
    {
        private readonly Dictionary<int, FieldLinks> links = new Dictionary<int, FieldLinks>();
        private readonly Dictionary<int, List<int>> generated = new Dictionary<int, List<int>>();
        private readonly Dictionary<int, Card> definitions;
        private CardNavigation navigation;
        private readonly Dictionary<string, Card> identities = new Dictionary<string, Card>();
        private readonly HashSet<string> visible = new HashSet<string>(StringComparer.Ordinal);
        private readonly List<string> diagnostics = new List<string>();
        public IEnumerable<string> Keys => visible;
        public IEnumerable<string> Diagnostics => diagnostics;

        internal FieldRegistry(Dictionary<int, Card> index)
        {
            definitions = index;
            var hidden = new HashSet<string>(StringComparer.Ordinal);
            var members = new HashSet<string>(StringComparer.Ordinal);
            var archetypes = new HashSet<string>(StringComparer.Ordinal);
            foreach (var card in index.Values)
            {
                var entry = new FieldLinks();
                card.fieldLinks = entry;
                links.Add(card.id, entry);
                if (card.generatedCards != null && card.generatedCards.Count > 0)
                    generated[card.id] = new List<int>(card.generatedCards);
                Collect(card, entry, hidden, archetypes);
                visible.UnionWith(entry.positive);
                visible.UnionWith(entry.negative);
            }
            foreach (var card in index.Values)
            {
                var entry = links[card.id];
                if (archetypes.Contains(card.archetype)) entry.members.Add(card.archetype);
                string key = Identity(card.id);
                if (visible.Contains(key))
                {
                    identities.Add(key, card);
                    entry.members.Add(key);
                }
                members.UnionWith(entry.members);
            }
            visible.UnionWith(members);
            foreach (var key in visible)
                if (!members.Contains(key)) diagnostics.Add("Duel field has no members: " + key);
            visible.ExceptWith(hidden);
        }

        private static string Identity(int id) => "#" + id.ToString(CultureInfo.InvariantCulture);

        private static void Collect(Card card, FieldLinks entry, HashSet<string> hidden, HashSet<string> archetypes)
        {
            void Tag(string value, HashSet<string> destination)
            {
                if (string.IsNullOrWhiteSpace(value) || value[0] == '#')
                    throw new JsonSerializationException($"Invalid field name '{value}' on card {card.id}.");
                destination.Add(value);
            }
            void Tags(List<string> values, HashSet<string> destination)
            {
                if (values != null) foreach (var value in values) Tag(value, destination);
            }
            void Use(string value)
            {
                if (value != null) Tag(value, entry.positive);
            }
            void Named(int id, bool except = false)
            {
                if (id <= 0) throw new JsonSerializationException($"Invalid card reference {id} on card {card.id}.");
                if (!except) entry.cards.Add(id);
                (except ? entry.negative : entry.positive).Add(Identity(id));
            }
            void Filter(CardFilter f, bool absent = false)
            {
                if (f == null) return;
                var destination = absent ? entry.negative : entry.positive;
                if (f.tag != null) Tag(f.tag, destination);
                if (f.archetype != null)
                {
                    Tag(f.archetype, destination);
                    archetypes.Add(f.archetype);
                }
                Tags(f.anyTag, destination);
                if (f.referencesTag != null) Tag(f.referencesTag, destination);
                if (f.relatedTag != null) Tag(f.relatedTag, destination);
                if (f.withoutTag != null) Tag(f.withoutTag, entry.negative);
                if (f.cardId.HasValue) Named(f.cardId.Value, absent);
                if (f.referencesCard.HasValue) Named(f.referencesCard.Value, absent);
                // "Except this card" does not introduce a searchable name.
                if (f.exceptId.HasValue && f.exceptId.Value != card.id) Named(f.exceptId.Value, true);
            }
            void Query(CardQuery query, bool exclude = false)
            {
                Filter(query?.filter, exclude);
                Filter(query?.alternativeFilter, exclude);
            }
            void Filters(List<CardFilter> filters)
            {
                if (filters != null) foreach (var filter in filters) Filter(filter);
            }

            Tags(card.tags, entry.members);
            Tags(card.hiddenTags, hidden);
            Tags(card.references?.tags, entry.positive);
            Tags(card.references?.exclusions, entry.negative);
            if (card.generatedCards != null)
                foreach (int genId in card.generatedCards) Named(genId);
            if (card.references?.cards != null) foreach (int id in card.references.cards) Named(id);
            Filter(card.passive?.requires);
            Filter(card.copySpells?.spells);
            Use(card.recipe?.partnerTag);
            Use(card.recipe?.outsideHandTag);
            if (card.recipe?.roles != null)
                foreach (var role in card.recipe.roles) Filters(role?.anyOf);
            if (card.auras != null)
                foreach (var aura in card.auras)
                {
                    Filter(aura?.targetFilter);
                    Filters(aura?.targetAnyOf);
                    Filter(aura?.banishedFilter);
                    Filter(aura?.graveFilter);
                }
            if (card.effects != null)
                foreach (var effect in card.effects)
                    if (effect is MoveCards move) Filter(move.filter);
            if (card.abilities == null) return;
            foreach (var ability in card.abilities)
            {
                if (ability == null || DuelState.IsGenniCopy(card.id, ability)) continue;
                Use(ability.priorTag);
                if (ability.destroyedBy != 0) Named(ability.destroyedBy);
                Filter(ability.eventFilter);
                Query(ability.absent, true);
                Query(ability.requires);
                Query(ability.requiresAlso);
                Query(ability.fastRequires);
                Query(ability.cost);
                Query(ability.target);
                Query(ability.secondTarget);
                if (ability.steps == null) continue;
                foreach (var step in ability.steps)
                {
                    if (step is CardAction action) Query(action.choice);
                    Query(step.requiresField);
                    if (step is RuleAction rule) Filter(rule.allow);
                    if (step is ModifyAction { name: > 0 } identity) Named(identity.name);
                    if (step is WatchAction watch) Filters(watch.filters);
                    if (step is TributeTokenAction tribute) Named(tribute.token);
                    if (step is TokenAction token) Named(token.token);
                    if (step is ScheduleAction schedule)
                        foreach (var pending in schedule.steps)
                        {
                            if (pending is CardAction scheduled) Query(scheduled.choice);
                            Query(pending.requiresField);
                        }
                }
            }
        }

        public string Label(string key)
        {
#if UNITY_5_3_OR_NEWER
            if (identities.TryGetValue(key, out var card)) return DuelNames.Card(card);
            string name = "deck_value_" + key;
            if (LocalizeDictionary.Instance != null && LocalizeDictionary.HasKey(name))
                return LocalizeDictionary.QueryThenParse(name);
#else
            if (identities.TryGetValue(key, out var card)) return card.name;
#endif
            return key;
        }

        private IEnumerable<string> Visible(int id, FieldMode mode)
        {
            if (!links.TryGetValue(id, out var entry)) yield break;
            var values = mode == FieldMode.Member ? entry.members :
                mode == FieldMode.Reference ? entry.positive : entry.negative;
            foreach (var key in values) if (visible.Contains(key)) yield return key;
        }

        public IEnumerable<string> Members(int id) => Visible(id, FieldMode.Member);
        public IEnumerable<string> References(int id) => Visible(id, FieldMode.Reference);
        public IEnumerable<string> Exclusions(int id) => Visible(id, FieldMode.Exclusion);
        public IReadOnlyList<int> GeneratedCards(int id) => generated.TryGetValue(id, out var list) ? list : Array.Empty<int>();

        // Only the card viewer needs these direct links. Keep them out of field searches
        // and avoid building a second index when loading a deck for a duel.
        private CardNavigation Navigation => navigation ??= new CardNavigation(this);
        public IReadOnlyList<int> ChildCards(int id) =>
            Navigation.children.TryGetValue(id, out var list) ? list : Array.Empty<int>();
        public IReadOnlyList<int> ParentCards(int id) =>
            Navigation.parents.TryGetValue(id, out var list) ? list : Array.Empty<int>();

        private sealed class CardNavigation
        {
            internal readonly Dictionary<int, List<int>> children = new Dictionary<int, List<int>>();
            internal readonly Dictionary<int, List<int>> parents = new Dictionary<int, List<int>>();

            internal CardNavigation(FieldRegistry fields)
            {
                void Link(int parent, int child)
                {
                    if (parent == child || !fields.definitions.ContainsKey(parent) ||
                        !fields.definitions.ContainsKey(child)) return;
                    if (!children.TryGetValue(parent, out var targets)) children[parent] = targets = new List<int>();
                    if (targets.Contains(child)) return;
                    targets.Add(child);
                    if (!parents.TryGetValue(child, out var sources)) parents[child] = sources = new List<int>();
                    sources.Add(parent);
                }

                foreach (var card in fields.definitions.Values)
                {
                    if (fields.generated.TryGetValue(card.id, out var ids))
                        foreach (int id in ids) Link(card.id, id);
                    if (card.abilities == null) continue;
                    foreach (var ability in card.abilities)
                    {
                        if (ability?.steps == null || DuelState.IsGenniCopy(card.id, ability)) continue;
                        foreach (var step in ability.steps)
                            switch (step)
                            {
                                case TributeTokenAction tribute:
                                    Link(card.id, tribute.token);
                                    break;
                                case TokenAction token:
                                    Link(card.id, token.token);
                                    break;
                                case DogmarraAction { kind: DogmarraKind.Tokens }:
                                    Link(card.id, card.id == 59773 ? 159773 : 179776);
                                    break;
                                case MachineAction { effect: MachineEffect.Guard }:
                                    Link(card.id, 139907);
                                    break;
                                case MachineAction { effect: MachineEffect.Cross }:
                                    Link(card.id, 139911); // Transformed identity, not a separate summon.
                                    break;
                                case MachineAction { effect: MachineEffect.Generate }:
                                    for (int id = 79840; id <= 79848; id++) Link(card.id, id);
                                    break;
                            }
                    }
                }

                // ERAOCG_nsfw/ADAPTATIONS.md records these catalog origins. Their
                // adapted effects resolve directly without spawning the original tokens.
                Link(59647, 159647);
                Link(78901, 666);
                Link(59793, 159793);
                Link(79530, 179530);
            }
        }

        public IEnumerable<int> LinkedCardIds(int id)
        {
            if (generated.TryGetValue(id, out var gen))
                for (int i = 0; i < gen.Count; i++) yield return gen[i];
            if (links.TryGetValue(id, out var entry))
                foreach (int cid in entry.cards)
                    if (gen == null || !gen.Contains(cid)) yield return cid;
        }

        public bool Matches(int id, string key, FieldMode mode)
        {
            if (!visible.Contains(key) || !links.TryGetValue(id, out var entry)) return false;
            switch (mode)
            {
                case FieldMode.Member: return entry.members.Contains(key);
                case FieldMode.Reference: return entry.positive.Contains(key);
                case FieldMode.Exclusion: return entry.negative.Contains(key);
                default: return entry.Has(key);
            }
        }

        public bool Related(int id, int otherId)
        {
            if (id == otherId || !links.TryGetValue(id, out var a) || !links.TryGetValue(otherId, out var b))
                return false;
            bool Shared(HashSet<string> values)
            {
                // Preserve Related Cards' broad-category exception. Direct E.R.A / Game Original / MistERA Original filtering still works.
                foreach (var key in values) if (key != "E.R.A" && key != "ゲームオリジナル" && key != "MistEraOriginal" && visible.Contains(key) && b.Has(key)) return true;
                return false;
            }
            return Shared(a.members) || Shared(a.positive) || Shared(a.negative);
        }
    }
}
