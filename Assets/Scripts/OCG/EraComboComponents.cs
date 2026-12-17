using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Text;
using System.Threading;
using static MistEra.Duels.DeckAnalysis;

namespace MistEra.Duels
{
    // Rebind a saved opening without changing it. The caller still has to replay
    // every offer because a changed deck or a different draw can invalidate it.
    internal static class OpeningRemap
    {
        static Dictionary<int, int> Hand(string csv, int[] slots)
        {
            if (csv == null || slots == null) return null;
            var counts = new Dictionary<int, int>();
            if (csv.Length == 0) return counts;
            foreach (var part in csv.Split(','))
            {
                if (!int.TryParse(part, System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out int id)) return null;
                counts.TryGetValue(id, out int count);
                counts[id] = count + 1;
            }
            foreach (var pair in counts)
            {
                if (pair.Key == 0) continue;
                int needed = pair.Value;
                foreach (int id in slots)
                    if (id == pair.Key && --needed == 0) break;
                if (needed != 0) return null;
            }
            return counts;
        }

        internal static ComboPlay[] Map(ComboPlay[] plays, int[] oldSlots, int[] newSlots,
            string oldHand, string newHand)
        {
            var before = Hand(oldHand, oldSlots);
            var after = Hand(newHand, newSlots);
            if (plays == null || before == null || after == null) return null;
            foreach (var pair in before)
                if (!after.TryGetValue(pair.Key, out int held) || held < pair.Value) return null;

            before.TryGetValue(0, out int oldAny);
            after.TryGetValue(0, out int newAny);
            var bindings = new int[oldSlots.Length]; // destination + 1, zero means unbound
            var used = new bool[newSlots.Length];
            bool missing = false;
            int Slot(int slot)
            {
                if (slot < 0) return slot;
                if (slot >= oldSlots.Length)
                {
                    // Any cards follow the printed copies. Generated cards follow
                    // those placeholders in the order they were created by play.
                    int offset = slot - oldSlots.Length;
                    long shifted = (long)newSlots.Length + offset + (offset < oldAny ? 0 : newAny - oldAny);
                    if (shifted <= int.MaxValue) return (int)shifted;
                    missing = true;
                    return -1;
                }
                if (bindings[slot] != 0) return bindings[slot] - 1;
                int id = oldSlots[slot], ordinal = 0;
                for (int i = 0; i < slot; i++) if (oldSlots[i] == id) ordinal++;
                before.TryGetValue(id, out int oldHeld);
                after.TryGetValue(id, out int newHeld);
                // Opening puts the first N copies into the hand. Keep the copy's
                // ordinal within its starting zone even when N increases.
                bool inHand = ordinal < oldHeld;
                int wanted = inHand ? ordinal : ordinal + newHeld - oldHeld;
                int destination = -1, copy = 0;
                for (int i = 0; i < newSlots.Length; i++)
                {
                    if (newSlots[i] != id) continue;
                    int index = copy++;
                    if (used[i] || (index < newHeld) != inHand) continue;
                    // If copies were removed, another unused equivalent works.
                    if (destination < 0) destination = i;
                    if (index == wanted) { destination = i; break; }
                }
                if (destination < 0) { missing = true; return -1; }
                bindings[slot] = destination + 1;
                used[destination] = true;
                return destination;
            }
            int[] Group(int[] slots)
            {
                if (slots == null || slots.Length == 0) return slots;
                var mapped = new int[slots.Length];
                for (int i = 0; i < mapped.Length; i++) mapped[i] = Slot(slots[i]);
                return mapped;
            }

            var result = new ComboPlay[plays.Length];
            for (int i = 0; i < plays.Length; i++)
            {
                var p = plays[i];
                if (p == null || p.source < 0 || p.choices == null) return null;
                var mapped = new ComboPlay { kind = p.kind, source = Slot(p.source),
                    cardId = p.cardId, materials = Group(p.materials) };
                if (p.kind == PlayKind.Activate)
                {
                    var a = p.activation;
                    if (a.source != p.source) return null;
                    mapped.activation = new Activation(mapped.source, a.abilityIndex, Slot(a.cost),
                        Slot(a.target), a.costId, Slot(a.secondTarget), Group(a.costs), Group(a.targets));
                }
                if (p.choices.Length > 0) mapped.choices = new Decision[p.choices.Length];
                for (int j = 0; j < p.choices.Length; j++)
                {
                    var d = p.choices[j];
                    mapped.choices[j] = new Decision(Slot(d.slot), d.accept, Group(d.group), d.selectedId);
                }
                if (missing) return null;
                result[i] = mapped;
            }
            return result;
        }
    }

    internal sealed class EraComboComponents
    {
        // Scope training to an immutable playable deck. Drop the library with
        // that deck and retain only a few additional hand-specific discoveries.
        static readonly ConditionalWeakTable<CardsDB, Training> trained = new ConditionalWeakTable<CardsDB, Training>();
        static readonly ConditionalWeakTable<DeckCatalog, OfflineDecks> offline =
            new ConditionalWeakTable<DeckCatalog, OfflineDecks>();

        // A new opening preview clones the catalog. Reuse only if both the
        // originating catalog and every printed copy count still agree.
        sealed class OfflineDecks
        {
            readonly Queue<(string key, Training training)> decks = new Queue<(string key, Training training)>();

            internal Training Get(CardsDB deck)
            {
                var signature = new StringBuilder();
                foreach (var card in deck.data)
                    if (card.copies > 0) signature.Append(card.id).Append(':').Append(card.copies).Append(',');
                string key = signature.ToString();
                lock (decks)
                {
                    foreach (var pair in decks) if (pair.key == key) return pair.training;
                    var result = new Training(deck);
                    if (decks.Count == 3) decks.Dequeue();
                    decks.Enqueue((key, result));
                    return result;
                }
            }
        }

        sealed class Training
        {
            internal readonly DeckAnalysis graph;
            internal readonly Dictionary<int, Piece> pieces = new Dictionary<int, Piece>();
            readonly ComboTraining learner;
            readonly Queue<(string key, ComponentLibrary library)> recent =
                new Queue<(string key, ComponentLibrary library)>();
            readonly SemaphoreSlim gate = new SemaphoreSlim(1, 1);

            internal Training(CardsDB deck)
            {
                graph = new DeckAnalysis(deck);
                foreach (var piece in graph.Pieces) pieces.Add(piece.card.id, piece);
                learner = new ComboTraining(graph);
            }

            internal ComponentLibrary Library(DuelState state, CancellationToken token)
            {
                gate.Wait(token);
                try
                {
                    var hand = new List<int>();
                    int p = state.ActivePlayer;
                    for (int i = 0; i < state.Count; i++)
                    {
                        if (state.Controller(i) != p || state.Zone(i) != CardZone.Hand) continue;
                        int id = state.VisibleId(p, i);
                        if (!pieces.TryGetValue(id, out var piece) || piece.card.recipe != null) continue;
                        int copies = 0;
                        foreach (int held in hand) if (held == id) copies++;
                        if (copies < piece.card.copies) hand.Add(id);
                    }
                    hand.Sort();
                    string key = string.Join(",", hand);
                    foreach (var pair in recent) if (pair.key == key) return pair.library;
                    var combined = learner.Train(hand, token);
                    if (recent.Count == 4) recent.Dequeue();
                    recent.Enqueue((key, combined));
                    return combined;
                }
                finally { gate.Release(); }
            }
        }

        internal readonly DeckAnalysis Graph;
        internal readonly ComponentLibrary Library;

        EraComboComponents(Training training, ComponentLibrary library)
        {
            Graph = training.graph;
            Library = library;
        }

        // A live decision can reuse the deck graph immediately, even when a
        // separate calculator owns the training gate for this deck.
        internal static EraComboComponents Unfiltered(CardsDB deck) =>
            new EraComboComponents(trained.GetValue(deck, db => new Training(db)), null);

        internal static EraComboComponents Train(CardsDB deck, DuelState maskedRoot, CancellationToken token,
            DeckCatalog catalog = null, string knowledgeDirectory = null)
        {
            token.ThrowIfCancellationRequested();
            var cache = catalog == null ? trained.GetValue(deck, db => new Training(db)) :
                offline.GetValue(catalog, _ => new OfflineDecks()).Get(deck);
            // Player requests use only discoveries from actual calculations. Keep
            // synthetic openings and their separate in-memory cache for the NPC.
            return new EraComboComponents(cache, knowledgeDirectory == null
                ? cache.Library(maskedRoot, token)
                : ComboKnowledge.Load(knowledgeDirectory, cache.graph, token));
        }
    }
}
