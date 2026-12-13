using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using MistEra.Duels;

internal sealed partial class Scenario
{
    internal sealed record MirrorInput(string Name, uint Seed, int Turn, string Phase, int Active, MirrorSide[] Players);
    internal sealed record MirrorSide(int Life, MirrorCard[] Cards, bool NormalUsed = false, int Summons = 0,
        bool FiendOnly = false);
    internal sealed record MirrorCard(int Id, CardZone Zone, int? Position = null, string Stance = null,
        bool Set = false, bool Fresh = false, bool Special = false, bool Proper = false, int? Atk = null,
        int? Def = null, string[] Used = null, int? Top = null, int? Host = null, bool Returning = false,
        bool Attacked = false);

    internal static Scenario Mirror(string json, string scriptsDirectory, bool fixedSeats = false)
    {
        var spec = JsonSerializer.Deserialize<MirrorInput>(json, new JsonSerializerOptions {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase, RespectRequiredConstructorParameters = true,
            UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow, AllowDuplicateProperties = false,
            Converters = { new JsonStringEnumConverter<CardZone>(allowIntegerValues: false) }
        });
        if (spec == null || string.IsNullOrWhiteSpace(spec.Name) || spec.Seed == 0 ||
            spec.Turn is < 1 or > 100000 || spec.Phase is not ("MP1" or "BP" or "MP2") ||
            spec.Turn == 1 && spec.Phase != "MP1" || (uint)spec.Active > 1 || spec.Players is not { Length: 2 })
            throw new InvalidDataException("Expected two players, a name, positive seed and legal turn and phase.");

        // Analysis and legacy saves rotate the active player to seat zero.
        // Fresh live openings keep physical seats and normalize only inside the planner.
        int seatZero = fixedSeats ? 0 : spec.Active;
        var catalog = DeckCatalog.Load(Path.Combine(scriptsDirectory, "Cards"));
        var db = catalog.FromJson(File.ReadAllText(Path.Combine(scriptsDirectory, "Decks", "EvilTwin.json")));
        var pool = db.data.Where(c => c.copies > 0).ToDictionary(c => c.id);
        foreach (var card in pool.Values) card.copies = 0;
        for (int player = 0; player < 2; player++)
        {
            var side = spec.Players[player];
            if (side == null || side.Life is < 1 or > 100000 || side.Summons is < 0 or > 100000 ||
                side.NormalUsed && (player != spec.Active || side.Summons < 1) ||
                side.Cards is not { Length: >= 1 and <= 75 })
                throw new InvalidDataException($"Invalid life, summon count, normal summon or deck for player {player + 1}.");
            int main = 0;
            var counts = new Dictionary<int, int>();
            foreach (var entry in side.Cards)
            {
                if (entry == null || !pool.TryGetValue(entry.Id, out var card))
                    throw new InvalidDataException($"Unknown Evil Twin deck card {entry?.Id}.");
                int copies = counts[entry.Id] = counts.GetValueOrDefault(entry.Id) + 1;
                if (copies > 3) throw new InvalidDataException($"More than three copies of {card.name}.");
                if (card.recipe == null) main++;
                // The base graph describes seat zero. LiveBot builds the other graph separately.
                if (player == seatZero) card.copies = copies;
            }
            int freshNormals = side.Cards.Count(c => c.Zone == CardZone.Monster && c.Fresh && !c.Special);
            int freshSpecials = side.Cards.Count(c => c.Zone == CardZone.Monster && c.Fresh && c.Special);
            if (freshNormals > (side.NormalUsed ? 1 : 0) || side.Summons < freshSpecials + (side.NormalUsed ? 1 : 0))
                throw new InvalidDataException($"Summons and Normal summon used must cover monsters summoned this turn for player {player + 1}.");
            if (main is < 1 or > 60 || side.Cards.Length - main > 15)
                throw new InvalidDataException("Expected 1–60 main and at most 15 extra cards per player.");
        }
        return new Scenario(spec, db, seatZero) {
            Revision = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(
                System.Text.Encoding.UTF8.GetBytes(json + db.ToJson())))
        };
    }

    private Scenario(MirrorInput spec, CardsDB db, int seatZero)
    {
        var me = spec.Players[seatZero];
        var hand = me.Cards.Where(c => c.Zone == CardZone.Hand).Select(c => c.Id).ToArray();
        input = new Input(spec.Name, "Custom Evil Twin mirror", "EvilTwin.json", hand, null, null, [], [], spec.Seed);
        Graph = new DeckAnalysis(db);
        Targets = [];
        MissingCards = [];
        Unseen = [];
        State = new DuelState(db, me.Life, spec.Players[1 - seatZero].Life);
        State.LoadMirror(spec,seatZero);
    }
}

namespace MistEra.Duels
{
    public sealed partial class DuelState
    {
        // Import a settled position. Moving cards through gameplay here would synthesize
        // summon triggers, costs and other events that never happened at this checkpoint.
        internal void LoadMirror(Scenario.MirrorInput spec, int seatZero)
        {
            ActivePlayer = spec.Active ^ seatZero;
            Turn = spec.Turn;
            CurrentPhase = spec.Phase == "BP" ? Phase.Battle : Phase.Main;
            InSecondMain = spec.Phase == "MP2";
            normalUsed = spec.Players[spec.Active].NormalUsed;
            randomState = spec.Seed;
            for (int player = 0; player < 2; player++)
            {
                var side = spec.Players[seatZero ^ player];
                summoned[player] = side.Summons;
                int start = Count;
                if (side.FiendOnly)
                    restrictions.Add((player, start, 0, new RuleAction { kind = RuleKind.Restrict,
                        extraOnly = true, allow = new CardFilter { race = "Fiend" } }));

                // Reserve the original local indices even for forward host references.
                foreach (var entry in side.Cards) Add(entry.Id, player, CardZone.Hand);
                var pinned = new SortedDictionary<int, int>();
                // Reserve supplied columns before assigning omitted columns.
                foreach (int index in Enumerable.Range(0, side.Cards.Length)
                    .OrderBy(i => side.Cards[i].Position == null)
                    .ThenBy(i => side.Cards[i].Zone == CardZone.Monster && cards[start + i].card.recipe != null))
                {
                    int slot = start + index;
                    var e = side.Cards[index];
                    var c = cards[slot];
                    var card = c.card;
                    bool extra = card.recipe != null, isMonster = card.type.Contains("Monster");
                    bool monster = e.Zone == CardZone.Monster, back = e.Zone == CardZone.BackRow;
                    bool equip = back && isMonster, attached = e.Zone == CardZone.Attached;
                    InvalidDataException Error(string message) => new($"{card.name} (copy index {index}): {message}.");
                    if (e.Zone == CardZone.None || !Enum.IsDefined(e.Zone) ||
                        extra && e.Zone is CardZone.Deck or CardZone.Hand || !extra && e.Zone == CardZone.ExtraDeck ||
                        monster && !isMonster || e.Set && !back ||
                        back && (isMonster ? e.Set || card.equipment == null :
                            !e.Set && card.race is not ("Continuous" or "Field")) ||
                        e.Position != null && !monster && !back || e.Position is < 0 or > 6 ||
                        e.Position >= 5 && !extra)
                        throw Error("invalid zone, column or set status");
                    if (e.Returning && (!isMonster || e.Zone != CardZone.Banished) ||
                        e.Proper && (!extra || e.Zone == CardZone.ExtraDeck || attached) ||
                        e.Special && !monster && !e.Returning ||
                        extra && (monster || e.Returning) && !(e.Proper && e.Special) ||
                        e.Fresh && !monster && !e.Set ||
                        e.Attacked && (!monster || player != ActivePlayer || spec.Phase == "MP1" || e.Stance == "Defense"))
                        throw Error("invalid summon, attack, set or return history");
                    bool attackOnly = card.linkRating > 0 || e.Fresh && !e.Special;
                    if (e.Stance is not (null or "Attack" or "Defense") ||
                        e.Stance != null && !monster && !e.Returning || attackOnly && e.Stance == "Defense" ||
                        !monster && (e.Atk != null || e.Def != null) || card.linkRating > 0 && e.Def != null ||
                        e.Atk is < 0 or > 100000 || e.Def is < 0 or > 100000)
                        throw Error("invalid battle position or stats");
                    if (e.Top is int rank && (e.Zone != CardZone.Deck || rank < 1 || !pinned.TryAdd(rank, slot)))
                        throw Error("expected a unique positive draw order on a main deck card");
                    if (e.Host.HasValue != (equip || attached)) throw Error("missing or unexpected host");
                    if (e.Host is int host)
                    {
                        if ((uint)host >= side.Cards.Length || side.Cards[host].Zone != CardZone.Monster)
                            throw Error("invalid equipment or Xyz material host");
                        if (equip) equipment.Add((slot, start + host));
                        else
                        {
                            var recipe = cards[start + host].card.recipe;
                            if (recipe?.kind != MaterialKind.Xyz || !recipe.Accepts(card) ||
                                side.Cards.Count(m => m.Zone == CardZone.Attached && m.Host == host) > recipe.max)
                                throw Error("invalid Xyz material or count");
                            c.parent = start + host;
                        }
                    }
                    // The planner always acts as player zero. Rotate physical columns
                    // with the board so directional Link arrows still point correctly.
                    int column = e.Position ?? -1;
                    if (seatZero == 1 && column >= 0) column = column >= 5 ? 11 - column : 4 - column;
                    if (monster)
                    {
                        c.position = Placement(player, extra, false, null, column);
                        if (c.position < 0) throw Error("monster zone unavailable");
                    }
                    if (e.Zone == CardZone.Deck && !e.Top.HasValue) deck.Add(slot);
                    c.zone = e.Zone;
                    c.up = Public(e.Zone) && !e.Set;
                    c.setTurn = e.Set && e.Fresh ? Turn : 0;
                    c.proper = e.Proper;
                    c.special = e.Special && monster;
                    cards[slot] = c;
                    if (back && !PlaceColumn(slot, column < 0 ? FreeColumn(player) : column))
                        throw Error("back row unavailable");
                    if (monster || e.Returning)
                        AddPosition(slot, e.Stance == "Defense" || e.Stance == null && !attackOnly && !e.Attacked && monster,
                            atk: e.Atk, def: e.Def, fresh: e.Fresh);
                    if (e.Returning) returning.Add((slot, c.revision, player, e.Special));
                    if (e.Attacked) attackers.Add((slot, c.revision));
                    if (e.Fresh && e.Special && card.onceSpecial) specialUsed.Add((player, card.id));
                    if (e.Fresh && card.onceProcedure && c.position >= 5) procedureUsed.Add((player, card.id));
                    foreach (var id in e.Used ?? [])
                    {
                        if (id == "procedure" && card.onceProcedure) procedureUsed.Add((player, card.id));
                        else if (id == "special" && card.onceSpecial) specialUsed.Add((player, card.id));
                        else
                        {
                            var ability = card.abilities.Find(a => a.id == id);
                            if (ability == null || ability.limit is not (Limit.CopyTurn or Limit.NameTurn))
                                throw Error($"unknown or non-turn-limited effect {id}");
                            used.Add(Key(slot, player, ability));
                        }
                    }
                }
                if (pinned.Count > 0 && pinned.Keys.Last() != pinned.Count)
                    throw new InvalidDataException("Top draws must be numbered consecutively from 1.");
                Shuffle(player);
                deck.InsertRange(0, pinned.Values);
            }
        }
    }
}
