using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using MistEra.Duels;

// Only the offline loader sees physical identities in private zones. A scenario
// describes a checkpoint and a question, never a route after that checkpoint.
internal sealed partial class Scenario
{
    private sealed record Input(string Name, string Description, string Deck, int[] Hand,
        Position Position, int[] OpponentHand, Step[] Prefix, Goal[] Targets, uint Seed = 137, int Budget = 4500);
    private sealed record Position(Entry[] Cards, int Life = 8000, int OpponentLife = 8000,
        int Turn = 1, Phase Phase = Phase.Main, bool NormalUsed = false);
    internal sealed record Entry(int Id, CardZone Zone, int Player = 0, int? Position = null,
        bool Set = false, bool Proper = false, bool Special = false, string Stance = null,
        bool ProtectedBattle = false, int Attacks = 1, int BattleDraw = 0, bool StopAttack = false,
        int? Atk = null, int? Def = null, bool Fresh = false);
    private sealed record Step(string Action, int Card, int[] Materials = null, int Cost = 0,
        int[] Choices = null, int Response = 0, int Target = 0, int SecondTarget = 0, int[] FusionMaterials = null);
    private sealed record Goal(string Label, int Card = 0, CardZone Zone = CardZone.Monster,
        int EquippedWith = 0, bool Set = false, bool Returned = false, bool RetainDraw = false);

    private readonly Input input;
    public string Name => input.Name;
    public string Revision { get; private init; }
    public string Description => replannedDescription ?? input.Description;
    public string Deck => input.Deck;
    public uint Seed => input.Seed;
    public int Budget => input.Budget;
    public int[] OpeningHand => input.Hand ?? [];
    public DeckAnalysis Graph { get; }
    public DuelState State { get; }
    public int[] Unseen { get; }
    public string[] Targets { get; }
    public int[] MissingCards { get; }
    private const int Ogre = 59438930, Ash = 14558128;

    public static Scenario Load(string path, string scriptsDirectory)
        => Parse(File.ReadAllText(path), scriptsDirectory);

    internal static string ReadPreset(string scriptsDirectory, string filename)
    {
        var root = Path.Combine(scriptsDirectory, "..", "..", "Presets", "Decks");
        string path = DeckCatalog.FindPreset(root, filename)
            ?? throw new FileNotFoundException($"Deck preset '{filename}' was not found under '{root}'.", filename);
        return File.ReadAllText(path);
    }

    internal static Scenario Parse(string json, string scriptsDirectory)
    {
        var options = new JsonSerializerOptions {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
            AllowDuplicateProperties = false,
            Converters = { new JsonStringEnumConverter(allowIntegerValues: false) }
        };
        var spec = JsonSerializer.Deserialize<Input>(json, options);
        if (spec == null || string.IsNullOrWhiteSpace(spec.Name) || string.IsNullOrWhiteSpace(spec.Description) ||
            string.IsNullOrWhiteSpace(spec.Deck) || spec.Deck != Path.GetFileName(spec.Deck) ||
            (spec.Hand == null) == (spec.Position == null) || spec.Seed == 0 ||
            spec.Targets is not { Length: > 0 } || spec.Budget is < 1 or > 55000)
            throw new InvalidDataException("Expected a named preset, deck filename, hand or position, targets and valid limits.");
        var catalog = DeckCatalog.Load(Path.Combine(scriptsDirectory, "..", "..", "Data", "Cards"));
        var db = Path.GetExtension(spec.Deck).ToLowerInvariant() switch
        {
            ".json" => catalog.FromJson(ReadPreset(scriptsDirectory, spec.Deck)),
            ".ydk" => catalog.FromYdk(File.ReadAllText(Path.Combine(scriptsDirectory, "..", "..",
                "Tools", "DuelBridge", "Fixtures", spec.Deck))),
            _ => throw new InvalidDataException("Expected a JSON or YDK deck.")
        };
        if (db.data.Where(c => c.recipe == null).Sum(c => c.copies) is < 1 or > 60 ||
            db.data.Where(c => c.recipe != null).Sum(c => c.copies) > 15)
            throw new InvalidDataException("Expected 1–60 main and at most 15 extra cards.");
        string revision = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes(json + db.ToJson())));
        return new Scenario(spec, db) { Revision = revision };
    }

    private Scenario(Input spec, CardsDB db)
    {
        input = spec;
        if (spec.OpponentHand?.Contains(Ogre) == true)
        {
            if (spec.OpponentHand.Count(id => id == Ogre) != 1)
                throw new InvalidDataException("Only one scripted Ghost Ogre is supported.");
            if (!db.data.Any(card => card.id == Ogre))
            {
                db.data.Add(DuelState.ScenarioOgre(Ogre));
                db.OnAfterDeserialize();
            }
        }
        Graph = new DeckAnalysis(db);
        foreach (var goal in spec.Targets)
        {
            if (goal == null || string.IsNullOrWhiteSpace(goal.Label) ||
                goal.Zone is CardZone.None or CardZone.Deck || !Enum.IsDefined(goal.Zone) ||
                goal.EquippedWith < 0 || goal.EquippedWith != 0 && goal.Zone != CardZone.Monster ||
                goal.Set && goal.Zone != CardZone.BackRow || goal.Returned && goal.Zone != CardZone.Monster ||
                (goal.RetainDraw ? goal != new Goal(goal.Label, RetainDraw: true) : goal.Card <= 0))
                throw new InvalidDataException("Invalid target predicate.");
        }
        Targets = spec.Targets.Select(t => t.Label).ToArray();
        if (Targets.Distinct().Count() != Targets.Length) throw new InvalidDataException("Duplicate target label.");
        MissingCards = spec.Targets.SelectMany(t => new[] { t.Card, t.EquippedWith }).Where(id => id > 0)
            .Distinct().Where(id => db.GetDefinition(id).copies == 0).ToArray();
        if (spec.Position is { } p)
        {
            if (p.Phase != Phase.Main || p.Turn <= 0 || p.Cards == null || spec.OpponentHand != null)
                throw new InvalidDataException("Expected an open Main Phase with both sides in position.cards.");
            State = new DuelState(db, p.Life, p.OpponentLife);
            State.LoadScenario(p.Cards, p.Turn, p.NormalUsed, Seed);
        }
        else
        {
            State = Graph.Opening(spec.Hand, Seed);
            foreach (int id in spec.OpponentHand ?? [])
            {
                var card = db.GetDefinition(id);
                if (card.recipe != null || card.type == "Token" || spec.OpponentHand.Count(i => i == id) > 3)
                    throw new InvalidDataException("Invalid opposing hand.");
                State.Add(id, 1, CardZone.Hand);
            }
        }
        var hidden = new HashSet<int>();
        int number = 0;
        foreach (var step in spec.Prefix ?? [])
        {
            number++;
            var before = State.Fork();
            if (step == null || !Play(step, before, hidden, out var chosen) || State.ChainCount != 0 ||
                State.PendingChoice || State.Finished)
                throw new InvalidDataException($"Illegal or incomplete prefix step {number}: {step?.Action} {step?.Card}.");
            for (int i = 0; i < before.Count; i++)
                if (before.Controller(i) == 0 && before.Zone(i) == CardZone.Deck &&
                    State.Zone(i) == CardZone.Hand && !chosen.Contains(i)) hidden.Add(i);
        }
        if (spec.OpponentHand?.Contains(Ogre) == true && !Enumerable.Range(0, State.Count)
            .Any(i => State.Zone(i) == CardZone.Graveyard && State.VisibleId(0, i) == Ogre))
            throw new InvalidDataException("Ghost Ogre is supported only as a resolved prefix interruption.");
        Unseen = hidden.Order().ToArray();
    }

    // Duplicate copies use the first eligible physical slot in stable catalog order.
    private bool Play(Step step, DuelState before, HashSet<int> hidden, out HashSet<int> chosen)
    {
        var s = State;
        var selections = chosen = new HashSet<int>();
        bool Unknown(int i) => hidden.Contains(i) || i < before.Count && before.Zone(i) == CardZone.Deck &&
            s.Zone(i) == CardZone.Hand && !selections.Contains(i);
        bool Matches(int slot, int id) => slot < 0 ? id == 0 : id > 0 && !Unknown(slot) && s.VisibleId(0, slot) == id;
        int Find(int id, int player, CardZone zone) => Enumerable.Range(0, s.Count).FirstOrDefault(i =>
            s.Controller(i) == player && s.Zone(i) == zone && !hidden.Contains(i) && s.ScenarioCard(i).id == id, -1);
        if (step.Action is "normal" or "set" || step.Action == "summon" && step.Materials != null)
        {
            if (step.Choices != null || step.Cost != 0 || step.Response != 0 ||
                step.Target != 0 || step.SecondTarget != 0 || step.FusionMaterials != null) return false;
            int source = Find(step.Card, 0, step.Action == "summon" ? CardZone.ExtraDeck : CardZone.Hand);
            if (source < 0) return false;
            var materials = new List<int>();
            foreach (int id in step.Materials ?? [])
            {
                int slot = Enumerable.Range(0, s.Count).FirstOrDefault(i => s.Controller(i) == 0 &&
                    s.Zone(i) == CardZone.Monster && s.VisibleId(0, i) == id && !materials.Contains(i), -1);
                if (slot < 0) return false;
                materials.Add(slot);
            }
            return step.Action switch
            {
                "normal" => s.TryNormalSummon(0, source, materials),
                "summon" => s.TrySummon(0, source, materials),
                _ => materials.Count == 0 && s.TrySet(0, source)
            };
        }
        if (step.Materials != null) return false;
        var offers = new List<Activation>();
        s.CollectActivations(0, offers);
        foreach (var a in offers)
        {
            if (!Matches(a.target, step.Target) || !Matches(a.secondTarget, step.SecondTarget) ||
                hidden.Contains(a.source) || hidden.Contains(a.cost) ||
                s.VisibleId(0, a.source) != step.Card || s.ScenarioCard(a.source).abilities[a.abilityIndex].id != step.Action ||
                (a.cost < 0 ? 0 : a.costId) != step.Cost) continue;
            if (!s.TryActivate(0, a)) return false;
            if (step.Response != 0)
            {
                int answer = Find(step.Response, 1, CardZone.Hand);
                if (answer < 0 || step.Response is not (Ash or Ogre) || s.ChainCount != 1 ||
                    step.Response == Ogre && !s.ScenarioMonsterEffect() ||
                    !s.TryActivate(1, answer, 0, answer) || s.Zone(answer) != CardZone.Graveyard ||
                    !s.ResolveTop() || (step.Response == Ash ? !s.TopEffectNegated :
                        s.Zone(a.source) != CardZone.Graveyard || s.TopEffectNegated)) return false;
            }
            if (s.ChainCount != 0 && !s.ResolveTop() && !s.PendingChoice) return false;
            var fusion = step.FusionMaterials;
            foreach (int id in step.Choices ?? [])
            {
                if (!s.PendingChoice || id <= 0) return false;
                int slot;
                int[] group = null;
                if (s.PendingAction is FusionAction)
                {
                    if (fusion == null) return false;
                    var summons = new List<SummonOffer>();
                    s.CollectSummons(0, summons);
                    var selected = summons.FirstOrDefault(o => s.VisibleId(0, o.slot) == id &&
                        !o.materials.Any(Unknown) && o.materials.Select(i => s.VisibleId(0, i)).Order().SequenceEqual(fusion.Order()));
                    if (selected.materials == null) return false;
                    slot = selected.slot;
                    group = selected.materials;
                    fusion = null;
                }
                else slot = Enumerable.Range(0, s.Count).FirstOrDefault(i =>
                    !Unknown(i) && s.ChoiceId(0, i) == id, -1);
                if (slot < 0 || !s.ResolveTop(slot, true, group) && !s.PendingChoice) return false;
                chosen.Add(slot);
            }
            return fusion == null;
        }
        return false;
    }

    public bool[] Check(DuelState main, DuelState end, int[] unseen)
    {
        bool Matches(Goal goal)
        {
            if (goal.RetainDraw) return RevealedDraws.Concat(unseen).Any(i => main.Controller(i) == 0 && main.Zone(i) == CardZone.Hand);
            var s = goal.Returned ? end : main;
            if (s == null) return false;
            for (int i = 0; i < s.Count; i++)
            {
                if (s.Controller(i) != 0 || s.Zone(i) != goal.Zone || unseen.Contains(i) ||
                    s.VisibleId(0, i) != goal.Card || goal.Set && s.ScenarioFaceUp(i) ||
                    goal.Returned && main.Zone(i) != CardZone.Banished) continue;
                if (goal.EquippedWith == 0) return true;
                for (int j = 0; j < s.Count; j++)
                    if (s.EquippedTo(j) == i && s.VisibleId(0, j) == goal.EquippedWith) return true;
            }
            return false;
        }
        return input.Targets.Select(Matches).ToArray();
    }
}

namespace MistEra.Duels
{
    public sealed partial class DuelState
    {
        internal CardsDB.CardInfo ScenarioCard(int slot) => cards[slot].card;
        internal bool ScenarioFaceUp(int slot) => cards[slot].up;

        // Clean positions have no event window, spent effects, equipment, attached
        // cards, lingering restrictions or scheduled returns. Reconstruct those
        // through a legal prefix instead of inferring their history from zones.
        internal void LoadScenario(Scenario.Entry[] entries, int turn, bool spent, uint seed)
        {
            Turn = turn;
            normalUsed = spent;
            var remaining = catalog.data.ToDictionary(c => c.id, c => c.copies);
            var opposing = new Dictionary<int, int>();
            foreach (var e in entries)
            {
                if (e == null || (uint)e.Player > 1 || !Enum.IsDefined(e.Zone) ||
                    e.Zone is CardZone.None or CardZone.Attached) throw new InvalidDataException("Invalid position entry.");
                var card = catalog.GetDefinition(e.Id);
                bool monster = e.Zone == CardZone.Monster, back = e.Zone == CardZone.BackRow;
                bool extra = card.recipe != null;
                // Position is a physical column. Stance is the battle position of
                // a face-up monster at this checkpoint, independent of its column.
                bool attackOnly = card.linkRating > 0 || e.Fresh && !e.Special;
                if (e.Stance is not (null or "Attack" or "Defense") ||
                    !monster && (e.Stance != null || e.ProtectedBattle || e.Attacks != 1 ||
                        e.BattleDraw != 0 || e.Atk != null || e.Def != null || e.Fresh) ||
                    e.Stance == "Defense" && attackOnly || card.linkRating > 0 && e.Def != null ||
                    e.Atk is < 0 or > 100000 || e.Def is < 0 or > 100000 ||
                    e.Attacks is < 1 or > 5 || e.BattleDraw is < 0 or > 1 ||
                    e.StopAttack && (!back || e.Player != 1 || e.Set))
                    throw new InvalidDataException($"Invalid battle position or capability for {e.Id}.");
                if (e.Player == 0 ? --remaining[e.Id] < 0 :
                    (opposing[e.Id] = opposing.GetValueOrDefault(e.Id) + 1) > 3)
                    throw new InvalidDataException($"Unavailable physical copy {e.Id}.");
                if (card.type == "Token" || monster && !card.type.Contains("Monster") ||
                    back && (card.type.Contains("Monster") || !e.Set && card.race != "Continuous") ||
                    e.Set && !back || e.Position.HasValue && !monster && !back ||
                    extra && e.Zone is CardZone.Hand or CardZone.Deck || !extra && e.Zone == CardZone.ExtraDeck ||
                    e.Proper && (!extra || e.Zone == CardZone.ExtraDeck) ||
                    monster && extra && !(e.Proper && e.Special) || e.Special && !monster ||
                    back && !HasBackRowSpace(e.Player))
                    throw new InvalidDataException($"Unsupported placement or history for {e.Id}. Supply a legal prefix.");
                int slot = Add(e.Id, e.Player, e.Zone, !e.Set);
                var copy = cards[slot];
                copy.proper = e.Proper;
                copy.special = e.Special;
                if (e.Position is int column)
                {
                    if (column < 0 || (back ? !PlaceColumn(slot, column) :
                        column >= 5 || Placement(e.Player, false, false, new[] { slot }, column) < 0))
                        throw new InvalidDataException($"Unavailable column {column}.");
                    if (monster) copy.position = column;
                }
                cards[slot] = copy;
                if (monster || e.StopAttack)
                    AddPosition(slot, monster && !attackOnly && e.Stance != "Attack", e.ProtectedBattle,
                        e.Attacks, e.BattleDraw, e.StopAttack, e.Atk, e.Def, e.Fresh);
            }
            foreach (var card in catalog.data)
                for (int n = remaining[card.id]; n > 0; n--)
                    Add(card.id, 0, card.recipe == null ? CardZone.Deck : CardZone.ExtraDeck);
            ShuffleOpening(seed);
        }

        // Fixture-only hand response. No target is selected. Re-check the same
        // physical source and revision on resolution, without negating its effect.
        internal bool ScenarioMonsterEffect()
        {
            var link = chain[^1];
            return link.ability.from == CardZone.Monster && StillHere(link.source, link.sourceVersion) &&
                Zone(link.source) == CardZone.Monster && cards[link.source].up;
        }

        private sealed class DestroyRespondedMonster : DuelAction
        {
            internal override void Validate(DuelAbility ability, List<CardsDB.CardInfo> data,
                Dictionary<int, CardsDB.CardInfo> index)
            {
                if (ability.timing != Timing.Response) throw new InvalidDataException("Expected a response.");
            }
            internal override bool Run(DuelState state, int player, int slot, int source)
            {
                var prior = state.chain[^2];
                return state.StillHere(prior.source, prior.sourceVersion) &&
                    state.Move(prior.source, CardZone.Graveyard, MoveReason.Destroy);
            }
        }

        internal static CardsDB.CardInfo ScenarioOgre(int id) => new()
        {
            id = id, name = "Ghost Ogre & Snow Rabbit", type = "Effect Monster", race = "Psychic",
            level = 3, attribute = CardAttribute.LIGHT, tuner = true, def = 1800,
            abilities = [new DuelAbility
            {
                id = "destroySource", from = CardZone.Hand, timing = Timing.Response,
                opponentResponse = true, limit = Limit.NameTurn,
                cost = new CardQuery { zone = CardZone.Hand, self = true }, payTo = CardZone.Graveyard,
                steps = [new DestroyRespondedMonster()]
            }]
        };
    }
}
