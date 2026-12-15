using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Json;
using MistEra.Duels;
using static MistEra.Duels.DeckAnalysis;

// The game defines this callback alongside Unity-specific code.
public interface I_SerializationCallbackReceiver
{
    void OnAfterDeserialize();
}

internal sealed partial class Program
{
    private readonly DeckAnalysis graph;
    private readonly KnowledgeStore store;
    private readonly int starter;
    private readonly int[] main, extraDeck;
    private readonly ComponentLibrary learned;
    private ComponentLibrary current;
    private DuelState origin;
    private ComboLine last;
    private int[] priorDraws;

    // Only the evaluator's isolated opponent-turn scenario uses these cards.
    private static void Setup(DuelState s)
    {
        s.Add(73810864, 1, CardZone.Monster);
        s.Add(54257392, 1, CardZone.Hand);
    }

    private static bool Extend(DuelState s) => s.TryActivate(1, s.Count - 1, 0);

    private Program(string directory, string path, string cache)
    {
        var catalog = DeckCatalog.Load(directory);
        string text = File.ReadAllText(path);
        var db = Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".ydk" => catalog.FromYdk(text),
            ".json" => catalog.FromJson(text),
            _ => throw new ArgumentException("Choose a .ydk or .json deck list.")
        };
        graph = new DeckAnalysis(db);
        int[] Copies(bool extra) => graph.Pieces.Where(p => (p.card.recipe != null) == extra)
            .SelectMany(p => Enumerable.Repeat(p.card.id, p.card.copies)).ToArray();
        main = Copies(false);
        extraDeck = Copies(true);
        if (main.Length is < 1 or > 60 || extraDeck.Length > 15)
            throw new ArgumentException("Expected 1–60 main and at most 15 extra cards.");
        // Prefer a low-level starter with an on-summon extension. Stable
        // catalog order breaks ties, independent of how MDPro3 sorted the deck.
        starter = graph.Pieces.Where(p => p.card.recipe == null)
            .OrderByDescending(p => p.card.level is > 0 and <= 4 && p.abilities.Any(a =>
                a.definition.on == DuelEvent.Summoned && (a.roles & PieceRole.Summon) != 0))
            .ThenByDescending(p => (p.roles & PieceRole.Search) != 0)
            .First().card.id;
        store = new KnowledgeStore(cache, catalog, db, graph, 73810864, 54257392, 14558128);
        var opening = new[] { starter };
        learned = store.Get(opening, true, () => graph.CompileComponents(graph.Discover(opening, Setup, Extend)));
    }

    private static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        try
        {
            if (args.Length > 0 && args[0] == "calculator-check")
            {
                CheckCalculator(args.Length > 1 ? args[1] : null);
                return 0;
            }
            if (args.Length > 0 && args[0] is "match" or "matches" or "verify-match")
                return MatchMain(args);
            if (args.Length > 0 && args[0] is "board" or "report" or "check")
                return BoardMain(args);
            if (args.Length != 3) throw new ArgumentException("Expected cards directory, deck path and knowledge directory.");
            var host = new Program(args[0], args[1], args[2]);
            Console.WriteLine(JsonSerializer.Serialize(new { ready = true, components = host.learned.Count,
                host.starter, host.main, extra = host.extraDeck, cache = host.store.Status, reused = host.store.Reused }));
            while (Console.ReadLine() is string line)
            {
                try
                {
                    using var request = JsonDocument.Parse(line);
                    Console.WriteLine(host.Plan(request.RootElement.EnumerateObject().Single()));
                }
                catch (Exception ex)
                {
                    Console.WriteLine(JsonSerializer.Serialize(new { error = ex.Message }));
                }
            }
            return 0;
        }
        catch (Exception ex)
        {
            if (args.Length > 0 && args[0] == "calculator-check") Console.Error.WriteLine(ex);
            Console.WriteLine(JsonSerializer.Serialize(new { ready = false, error = ex.Message }));
            return 1;
        }
    }

    private string Plan(JsonProperty input)
    {
        DuelState state;
        ComponentLibrary library;
        int[] unseen;
        if (input.Name == "hand")
        {
            var hand = input.Value.EnumerateArray().Select(v => v.GetInt32()).ToArray();
            state = graph.Opening(hand);
            unseen = Array.Empty<int>();
            library = learned;
            if (learned.Count == 0 || !hand.Contains(starter))
            {
                library = graph.ImportModules(Array.Empty<string>());
                library.Merge(learned);
                library.Merge(store.Get(hand, false, () => graph.CompileComponents(
                    graph.Discover(hand, Setup, Extend, depth: 23, width: 36, budget: 12000))));
            }
        }
        else
        {
            if (input.Name != "resume" && input.Name != "negate" && input.Name != "destroySource")
                throw new ArgumentException("Expected hand, resume, destroySource or negate.");
            if (last == null) throw new InvalidOperationException("Supply an opening hand first.");
            int n = input.Value.GetInt32();
            bool negate = input.Name == "negate";
            if (n < 0 || n > last.plays.Count || (input.Name != "resume" && n == last.plays.Count))
                throw new ArgumentOutOfRangeException(input.Name);
            state = origin.Fork();
            library = current;
            var hidden = new HashSet<int>(priorDraws);
            void TrackDraws(DuelState before, ComboPlay move)
            {
                for (int slot = 0; slot < before.Count; slot++)
                    if (before.Controller(slot) == 0 && before.Zone(slot) == CardZone.Deck &&
                        state.Zone(slot) == CardZone.Hand && !move.choices.Any(d => d.slot == slot))
                        hidden.Add(slot);
            }
            for (int i = 0; i < n; i++)
            {
                var before = state.Fork();
                if (!last.plays[i].Replay(state)) throw new InvalidOperationException("Prefix replay failed.");
                TrackDraws(before, last.plays[i]);
            }
            if (negate) Negate(state, last.plays[n]);
            if (input.Name == "destroySource")
            {
                var move = last.plays[n];
                var before = state.Fork();
                if (move.kind != PlayKind.Activate || !move.Start(state) || state.ChainCount != 1 ||
                    !state.Move(move.source, CardZone.Graveyard, MoveReason.Destroy))
                    throw new InvalidOperationException("Cannot apply observed source destruction.");
                if (!state.ResolveTop() && !state.PendingChoice)
                    throw new InvalidOperationException("Missing resolution.");
                foreach (var d in move.choices)
                {
                    if (!state.PendingChoice) break;
                    state.ResolveTop(d.slot, d.accept, d.group);
                }
                if (state.ChainCount != 0 || state.PendingChoice)
                    throw new InvalidOperationException("Resolution changed.");
                TrackDraws(before, move);
            }
            unseen = hidden.ToArray();
        }

        var best = library.Assemble(state, Setup, Extend, unseen: unseen).best
            ?? throw new InvalidOperationException("No evaluated position.");
        var cursor = state.Fork();
        var moves = new List<object>(best.plays.Count);
        foreach (var move in best.plays)
        {
            moves.Add(Describe(cursor, move));
            if (!move.Replay(cursor)) throw new InvalidOperationException("Projection replay failed.");
        }
        string result = JsonSerializer.Serialize(new { moves, best.attack, disruptions = best.interruptions });
        // A failed request must leave the last successful projection intact.
        origin = state;
        current = library;
        last = best;
        priorDraws = unseen;
        return result;
    }

    private static void Negate(DuelState state, ComboPlay move)
    {
        if (move.kind != PlayKind.Activate) throw new ArgumentException("Expected an activation.");
        int ash = state.Add(14558128, 1, CardZone.Hand);
        if (!move.Start(state) || !state.TryActivate(1, ash, 0, ash) || !state.ResolveTop() ||
            !state.TopEffectNegated || !state.ResolveTop() || state.ChainCount != 0)
            throw new InvalidOperationException("Ash cannot negate this move.");
    }

    private object Describe(DuelState before, ComboPlay move)
    {
        // Use the visibility at selection time. A known material may later
        // return to the deck and be drawn anonymously during the same line.
        int Id(int slot) => before.VisibleId(0, slot);
        var piece = graph[move.cardId];
        var a = move.activation;
        var effect = move.kind == PlayKind.Activate ? piece.abilities[a.abilityIndex].definition : null;
        var targets = new List<int>();
        if (effect != null && a.target >= 0) targets.Add(Id(a.target));
        if (effect != null && a.secondTarget >= 0) targets.Add(Id(a.secondTarget));
        var choices = new List<int>();
        foreach (var d in move.choices)
        {
            if (d.slot >= 0) choices.Add(d.selectedId);
            if (d.group != null) choices.AddRange(d.group.Select(Id));
        }
        return new
        {
            kind = move.kind.ToString(), id = move.cardId, piece.card.name,
            sourceZone = before.Zone(move.source).ToString(),
            ability = effect?.id ?? "", abilityIndex = effect == null ? -1 : a.abilityIndex,
            timing = effect?.timing.ToString() ?? "",
            cost = effect == null || a.cost < 0 ? 0 : a.costId,
            unknownCost = effect != null && a.cost >= 0 && a.costId == 0,
            targets, materials = move.materials?.Select(Id).ToArray() ?? Array.Empty<int>(), choices
        };
    }
}
