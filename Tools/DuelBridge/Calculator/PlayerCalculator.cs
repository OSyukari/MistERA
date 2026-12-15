using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Diagnostics;
using Newtonsoft.Json;

public interface I_SerializationCallbackReceiver
{
    void OnAfterDeserialize();
}

namespace MistEra.Duels
{

internal static class DuelCatalog
{
    public static DeckCatalog Current { get; set; }
    public static string PresetRoot { get; set; }
}

public static class PlayerCalculator
{
    internal static string KnowledgeDirectory { get; private set; }
    internal static void LogWarning(string message) => Console.Error.WriteLine(message);
    static DuelDecks.Entry[] entries;

    public static object Initialize(string root, string knowledge, IReadOnlyDictionary<int,string> descriptions)
    {
        KnowledgeDirectory = knowledge;
        var catalog = DuelCatalog.Current = DeckCatalog.Load(Path.Combine(root, "Data", "Cards"));
        DuelCatalog.PresetRoot = Path.Combine(root, "Presets", "Decks");
        entries = DuelDecks.List().Where(d => d.main > 0).ToArray();
        var decks = entries.Select(entry =>
        {
            var draft = catalog.Preview(entry.json);
            int[] Pool(bool extra) => catalog.AllCards.Where(c => (c.recipe != null) == extra)
                .OrderBy(c => c.id).SelectMany(c => Enumerable.Repeat(c.id, draft.Count(c.id))).ToArray();
            return new { name = entry.name, main = Pool(false), extra = Pool(true), handSize = draft.HandSize,
                goals = draft.Goals.Select(g => g.Name).ToArray() };
        }).ToArray();
        var cards = catalog.AllCards.ToDictionary(c => c.id, c => new { c.name, c.type, attack = c.atk,
            defense = c.linkRating > 0 ? (int?)null : c.def, link = c.linkRating, art = $"/art/{c.id}.jpg",
            text = descriptions.GetValueOrDefault(c.id, c.desc ?? "") });
        return new { decks, cards, anyCard = true };
    }

    public static async Task<object> Calculate(int deck, int[] hand, int goal, CancellationToken token, Action<int> report,
        string preset = "standard", int? turn = null, bool phased = false)
    {
        if (preset is not ("standard" or "disruption" or "damage" or "efficiency"))
            throw new ArgumentException("Unknown search preset.");
        if (phased && preset is not ("damage" or "disruption"))
            throw new ArgumentException("Phased search requires damage or disruption.");
        turn ??= preset is "damage" or "efficiency" ? 2 : 1;
        if (turn is not (1 or 2)) throw new ArgumentException("Choose turn 1 or 2.");
        if ((uint)deck >= entries.Length || hand == null || hand.Length > entries[deck].main)
            throw new ArgumentException("Invalid deck or hand size.");
        var draft = DuelCatalog.Current.Preview(entries[deck].json);
        if (goal < -1 || goal >= draft.Goals.Count) throw new ArgumentException("Unknown goal.");
        var timer = Stopwatch.StartNew();
        OpeningProgress exploration = null;
        var hints = await EraDuelHost.CalculateTrackedOpeningAsync(DuelCatalog.Current, draft, hand,
            goal < 0 ? null : draft.Goals[goal], token, report, entries[deck].key, value => exploration = value,
            preset: preset, turn: turn.Value, phased: phased);
        BoardRanking.Assign(hints);
        return new { elapsedMs = timer.ElapsedMilliseconds, preset, turn, phased, exploration, routes = hints.Select(Payload) };
    }

    static object Payload(EraDuelHost.ComboHint h) => new {
            contributions = h.lab.profile?.contributions,
            h.lab.opponentTurn,
            h.lab.opponentLife,
            cardAdvantage = h.lab.opponentTurn?.cardAdvantage,
            h.lab.disruptionPeak,
            variations = h.lab.variations?.Select(Payload),
            h.lab.currentRank, h.lab.newRank, h.lab.currentReason, h.lab.newReason,
            h.lab.zones, score = h.lab.Score(), newScore = h.lab.Score(true),
            h.hand, h.damage, h.power, h.monsters, h.grave, h.actions, h.summons, h.disruptions, h.layout,
            field = h.field.Select(c => c?.id),
            steps = h.steps.Select(s => new { s.action, card = s.card?.id, s.effect,
                payment = s.payment.Select(c => c?.id), targets = s.targets.Select(c => c?.id),
                arrivals = s.arrivals.Select(a => new { card = a.card?.id, a.column, a.opponent, a.backRow, a.free }) })
        };

    // Match CardDefinitionTests.ComboRoutes, including physical move order and placements.
    public static async Task Check(string root, string log)
    {
        var directory = Directory.CreateTempSubdirectory("DuelLabParity-");
        try
        {
            KnowledgeDirectory = directory.FullName;
            string json = File.ReadAllText(DeckCatalog.FindPreset(Path.Combine(root, "Presets", "Decks"), "EvilTwin.json"));
            var catalog = DeckCatalog.Load(Path.Combine(root, "Data", "Cards"));
            BoardRanking.Check(catalog.FromJson(json));
            OpeningProgress first = null;
            foreach (var phase in new[] { "cold", "warm", "empty", "reloaded" })
            {
                bool adaptive = phase is "empty" or "reloaded";
                if (adaptive) catalog = DeckCatalog.Load(Path.Combine(root, "Data", "Cards"));
                var hints = await EraDuelHost.CalculateOpeningWithProgressAsync(catalog, catalog.Preview(json),
                    new[] { 36326160 }, null, CancellationToken.None, adaptive ? _ => {} : null);
                Compare(phase, hints);
                if (!adaptive) continue;
                var stats = hints[0].exploration;
                if (stats == null || !stats.saved || stats.resumed != (first != null) ||
                    stats.newExplored <= 0 || stats.pending <= 0 || stats.boards <= 0 ||
                    stats.explored != (first?.explored ?? 0) + stats.newExplored ||
                    stats.previousPercent != (first?.percent ?? 0) ||
                    stats.percent != 100.0 * stats.explored / (stats.explored + stats.pending))
                    throw new InvalidDataException("Opening progress did not survive a fresh catalog.");
                first = stats;
            }
            var edited = catalog.Preview(json);
            var identity = edited.Name;
            var original = OpeningMemory.Load(KnowledgeDirectory, catalog.FromDraftJson(edited.Json()), default, identity);
            if (original.winners.Count == 0) throw new InvalidDataException("Missing verified opening memory.");
            var again = await EraDuelHost.CalculateTrackedOpeningAsync(catalog, edited,
                new[] { 36326160, 0 }, null, default, _ => {}, identity, null);
            var repeat = await EraDuelHost.CalculateTrackedOpeningAsync(catalog, edited,
                new[] { 0, 36326160 }, null, default, _ => {}, identity, null);
            if (again.Count == 0 || repeat.Count == 0 || again[0].exploration.resumed ||
                !repeat[0].exploration.resumed || repeat[0].exploration.newExplored <= 0 ||
                again[0].exploration.explored <= first.explored ||
                repeat[0].exploration.previousPercent != again[0].exploration.percent)
                throw new InvalidDataException("A hand with an extra anonymous card did not resume independently.");
            BoardRanking.CheckOpening(again);
            BoardRanking.CheckOpening(repeat);
            original = OpeningMemory.Load(KnowledgeDirectory, catalog.FromDraftJson(edited.Json()), default, identity);
            if (!original.winners.Any(w => w.hand == "36326160") || !original.winners.Any(w => w.hand == "0,36326160"))
                throw new InvalidDataException("A larger hand displaced the original opening.");
            if (!edited.Add(catalog.Definition(70368879))) throw new InvalidDataException("Edit fixture failed.");
            var changed = catalog.FromDraftJson(edited.Json());
            // Give this test a stable deck key even for an unnamed preset.
            if (string.IsNullOrEmpty(identity))
            {
                identity = "edit-check";
                var named = OpeningMemory.Load(KnowledgeDirectory, catalog.FromJson(json), default, identity);
                named.winners.AddRange(original.winners);
                named.nodes.AddRange(original.nodes);
                if (!named.Save(default)) throw new InvalidDataException("Cannot seed named deck.");
            }
            var pending = OpeningMemory.Load(KnowledgeDirectory, changed, default, identity);
            if (pending.nodes.Count != 0 || pending.prior?.winners.Count != original.winners.Count)
                throw new InvalidDataException("Deck edit lost compatible inputs or inherited completed states.");
            await EraDuelHost.CalculateTrackedOpeningAsync(catalog, edited, new[] { 0 }, null, default,
                _ => {}, identity, null, unsaved: true);
            var untouched = OpeningMemory.Load(KnowledgeDirectory, catalog.FromDraftJson(catalog.Preview(json).Json()), default, identity);
            if (untouched.nodes.Count != original.nodes.Count || untouched.winners.Count != original.winners.Count)
                throw new InvalidDataException("A draft calculation replaced saved learning.");
            await EraDuelHost.CommitOpeningEditAsync(catalog, edited, identity);
            var migrated = OpeningMemory.Load(KnowledgeDirectory, changed, default, identity);
            if (migrated.prior != null || migrated.winners.Count == 0 || migrated.nodes.Count != 1 ||
                migrated.nodes[0].hand != "0" || !migrated.nodes[0].done)
                throw new InvalidDataException("No verified routes survived an unrelated deck addition.");
            while (edited.Remove(36326160)) { }
            await EraDuelHost.CommitOpeningEditAsync(catalog, edited, identity);
            var removed = OpeningMemory.Load(KnowledgeDirectory, catalog.FromDraftJson(edited.Json()), default, identity);
            if (removed.prior != null || removed.winners.Count != 0)
                throw new InvalidDataException("A removed starter retained an invalid route.");
            Console.WriteLine("Opening memory resumed and selectively retained verified routes on edit.");
            void Compare(string phase, List<EraDuelHost.ComboHint> hints)
            {
                if (hints.Count == 0) throw new InvalidDataException("Expected opening routes.");
                BoardRanking.CheckOpening(hints);
                var routes = hints.Select(h => JsonConvert.SerializeObject(new {
                    h.moves, field = h.field.Select(c => c.id), h.hand, h.summons, h.disruptions,
                    h.actions, h.damage, h.power, h.grave, h.monsters, h.layout }));
                var bytes = System.Text.Encoding.UTF8.GetBytes(string.Join("\n", routes));
                string line = $"Opening parity {phase} " + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(bytes));
                Console.WriteLine(line);
                if (log != null && !File.ReadLines(log).Any(l => l.Contains(line)))
                    throw new InvalidDataException("Unity parity missing or different for " + phase);
            }
            KnowledgeDirectory = Path.Combine(directory.FullName, "AnyCard");
            var branded = catalog.Preview(File.ReadAllText(DeckCatalog.FindPreset(Path.Combine(root, "Presets", "Decks"), "Branded.json")));
            branded.Add(catalog.Definition(70368879)); // Upstart Goblin
            foreach (int extra in new[] { 0, 70368879 })
            {
                var routes = await EraDuelHost.CalculateOpeningWithProgressAsync(catalog, branded,
                    new[] { 44362883, extra }, null, CancellationToken.None, _ => {});
                int spent = routes.Count(h => h.steps.Any(s => s.card?.id == 70534340 && s.payment.Any(c => c?.id == 0)));
                Console.WriteLine($"Branded Fusion + {extra}: {spent} routes with anonymous discard of {routes.Count}");
                if (spent == 0 || routes.Any(h => h.steps.SelectMany(s => s.payment).Count(c => c?.id == 0) > 1))
                    throw new InvalidDataException("Expected a single anonymous payment for Lubellion.");
                Compare(extra == 0 ? "placeholder" : "draw", routes);
            }
            var tract = await EraDuelHost.CalculateOpeningWithProgressAsync(catalog, catalog.Preview(json),
                new[] { 98567237, 0 }, null, CancellationToken.None, _ => {});
            if (!tract.Any(h => h.steps.Any(s => s.action == "Calc discardAny")))
                throw new InvalidDataException("Fiendsmith's Tract could not discard Any card.");
            Compare("tract", tract);
            var phasedDraft = catalog.Preview(json);
            foreach (var preset in new[] { "disruption", "damage" })
            {
                int turn = preset == "damage" ? 2 : 1;
                var routes = await EraDuelHost.CalculatePhasedOpeningAsync(catalog, phasedDraft,
                    new[] { 36326160, 0 }, null, default, null, phasedDraft.Name, null, false, preset, turn);
                Compare($"phased-{preset}-T{turn}", routes);
            }
            await CheckPresets(catalog, json);
        }
        finally { directory.Delete(true); }
    }

    static async Task CheckPresets(DeckCatalog catalog, string json)
    {
        const string key = "preset-check";
        var deck = catalog.Preview(json);
        var hand = new[] { 36326160, 0 };
        Task<List<EraDuelHost.ComboHint>> Search(bool max) =>
            EraDuelHost.CalculateTrackedOpeningAsync(catalog, deck, hand, null, default, _ => {}, key, null,
                preset: max ? "disruption" : "standard");
        var standard = await Search(false);
        var prior = standard.First().exploration;
        var first = await Search(true);
        var repeat = await Search(true);
        var back = await Search(false);
        if (prior.resumed || first.First().exploration.resumed || !repeat.First().exploration.resumed ||
            !back.First().exploration.resumed || back.First().exploration.previousPercent != prior.percent ||
            repeat.First().exploration.previousPercent != first.First().exploration.percent ||
            standard.Concat(back).Any(h => h.lab.profile != null || h.lab.variations != null))
            throw new InvalidDataException("Preset progress or groups leaked across searches.");
        int variations = 0;
        foreach (var groups in new[] { first, repeat })
        {
            BoardRanking.CheckOpening(groups);
            if (groups.Count > ComboTraining.DisplayLimit) throw new InvalidDataException("Exceeded group limit.");
            var keys = new HashSet<(int, double, string)>();
            double priorValue = double.PositiveInfinity;
            foreach (var group in groups)
            {
                var p = group.lab.profile;
                double score = group.boardValue.EffectiveDisruption;
                if (score > priorValue || !p.incomplete && !keys.Add((group.layout, score, p.key)))
                    throw new InvalidDataException("Duplicate or unordered disruption groups.");
                priorValue = score;
                foreach (var item in group.lab.variations.Prepend(group))
                {
                    var q = item.lab.profile;
                    var sum = q.contributions.Sum(c => (double)Newtonsoft.Json.Linq.JObject.FromObject(c)["value"]);
                    if (Math.Abs(sum - score) > 1e-9 || q.key != p.key || item.layout != group.layout ||
                        item != group && (p.incomplete || q.incomplete || item.actions < group.actions))
                        throw new InvalidDataException("Incorrect variation, leader or contribution total.");
                }
                variations += group.lab.variations.Count;
            }
        }
        if (variations == 0) throw new InvalidDataException("No equivalent routes were grouped.");
        var target = DuelDecks.ReadGoals("""
            {"goals":[{"name":"Starter","requirements":[{"cardId":36326160,"zone":"Monster","column":1}]}]}
            """).Single();
        var targeted = await EraDuelHost.CalculateTrackedOpeningAsync(catalog, deck, hand, target, default,
            _ => {}, key, null, preset: "disruption");
        if (targeted.Count == 0 || targeted.SelectMany(h => h.lab.variations.Prepend(h))
            .Any(h => !h.HasTarget || !h.lab.zones.monsters.Contains(36326160)))
            throw new InvalidDataException("A goal was ignored during disruption search.");
        Console.WriteLine($"Preset progress independent. Verified {variations} grouped variations.");
        await CheckTurnPresets(catalog, deck, hand, key);
    }

    static async Task CheckTurnPresets(DeckCatalog catalog, DuelDecks.Draft deck, int[] hand, string key)
    {
        async Task<List<EraDuelHost.ComboHint>> Run(string mode, int turn, bool resumed = false, bool phased = false)
        {
            var hints = await EraDuelHost.CalculateTrackedOpeningAsync(catalog, deck, hand, null, default,
                _ => {}, key, null, preset: mode, turn: turn, phased: phased);
            if (hints.Count == 0 || hints.First().exploration.resumed != resumed)
                throw new InvalidDataException($"Unexpected coverage for {mode} T{turn}.");
            BoardRanking.CheckOpening(hints);
            foreach (var route in hints.SelectMany(h => h.lab.variations.Prepend(h)))
            {
                var plan = route.lab.opponentTurn;
                if (plan.phased != phased || phased && (!plan.completed || !plan.replayed ||
                    plan.survived && !plan.lethal &&
                    !plan.steps.Any(x => x.effect == "Opponent End Phase")))
                    throw new InvalidDataException("Missing verified phased opponent replay.");
                if (route.beforeMoves.First().Turn != turn || route.damage != route.lab.damage ||
                    route.damage > 8000 || (plan.cardAdvantage != null) != (mode == "efficiency") ||
                    turn == 1 && route.moves.Any(m => m.kind == EraDuelSave.Kind.Attack))
                    throw new InvalidDataException($"Incorrect {mode} T{turn} projection.");
                if (plan.cardAdvantage is { } gain && (gain.opening != hand.Length ||
                    route.lab.disruptionPeak == null || route.lab.disruptionPeak < plan.disruption ||
                    gain.draws != plan.steps.Sum(step => step.results.Count(x => x == "Draw Any card"))))
                    throw new InvalidDataException("Card advantage disagrees with the opening or replay.");
            }
            foreach (var route in hints)
                foreach (var other in hints)
                    if (route.lab.CompareObjective(other.lab).order < 0 && route.lab.newRank >= other.lab.newRank)
                        throw new InvalidDataException("New AI ignored the selected policy.");
            return hints;
        }
        var damage = await Run("damage", 2);
        if (damage.First().damage != 8000 || !damage.First().moves.Any(m => m.kind == EraDuelSave.Kind.Attack) ||
            !damage.SelectMany(h => h.lab.variations.Prepend(h)).Any(h => h.steps.Any(s => s.action == "Main 2")))
            throw new InvalidDataException("Missing a verified lethal attack or post-battle continuation.");
        var memory = OpeningMemory.Load(DisruptionSearch.DirectoryFor(KnowledgeDirectory, "damage", 2),
            catalog.FromDraftJson(deck.Json()), default, key);
        if (memory.winners.Count == 0 || (await Run("damage", 2, true)).First().damage != 8000)
            throw new InvalidDataException("Damage preset lost its enabling Main Phase opening.");
        await Run("damage", 1);
        var advantage = await Run("efficiency", 2);
        if (advantage.Any(h => h.damage == 8000) && advantage.First().damage != 8000)
            throw new InvalidDataException("Conditional lethal outranked winning this turn.");
        var firstTurn = await Run("efficiency", 1);
        if (firstTurn.Any(h => h.lab.newRank != firstTurn.IndexOf(h) + 1))
            throw new InvalidDataException("Card advantage ranking drifted from result order.");
        Console.WriteLine("Turn selection, legal battle damage, Main 2, card advantage and replay memory passed.");
        static string Hash(string file) => Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(file)));
        var baseline = Directory.GetFiles(KnowledgeDirectory, "*", SearchOption.AllDirectories).ToDictionary(f => f, Hash);
        await Run("disruption", 1, phased: true);
        await Run("disruption", 1, resumed: true, phased: true);
        await Run("damage", 2, phased: true);
        if (baseline.Any(pair => Hash(pair.Key) != pair.Value))
            throw new InvalidDataException("Phased search altered baseline learning.");
        Console.WriteLine("Phased ranking, complete replays, independent learning and resume passed.");
        const string draftIdentity = "phased-draft";
        foreach (var mode in new[] { "damage", "disruption" })
        {
            var draftHints = await EraDuelHost.CalculatePhasedOpeningAsync(catalog, deck, hand, null,
                default, _ => {}, draftIdentity, null, true, mode, mode == "damage" ? 2 : 1);
            if (draftHints.Count == 0 || draftHints[0].exploration.resumed || draftHints[0].exploration.saved)
                throw new InvalidDataException("An unsaved deck inherited another preset's progress.");
        }
        await EraDuelHost.CommitOpeningEditAsync(catalog, deck, draftIdentity);
        var savedDeck = catalog.FromDraftJson(deck.Json());
        foreach (var mode in new[] { "damage", "disruption" })
        {
            var path = DisruptionSearch.DirectoryFor(Path.Combine(KnowledgeDirectory, "Phased"), mode,
                mode == "damage" ? 2 : 1);
            if (OpeningMemory.Load(path, savedDeck, default, draftIdentity).nodes.Count == 0)
                throw new InvalidDataException("Lost phased draft progress on save.");
        }
        if (OpeningMemory.Load(KnowledgeDirectory, savedDeck, default, draftIdentity).nodes.Count != 0)
            throw new InvalidDataException("Draft exploration leaked into Standard.");
        Console.WriteLine("Phased draft progress stays separate across edit and save.");
    }
}
}
