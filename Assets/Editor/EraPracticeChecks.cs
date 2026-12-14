using System.Linq;
using System.Reflection;
using System.Collections.Generic;
using MistEra.Duels;
using Newtonsoft.Json;
using NUnit.Framework;
using Kind = MistEra.Duels.EraDuelSave.Kind;
using Move = MistEra.Duels.EraDuelSave.Move;

public static class EraPracticeChecks
{
    // Test the same redacted snapshot the canvas receives, including the
    // bot's private turn. Keep engine slots and command metadata internal.
    static void CheckCanvas(EraDuelHost host, bool opening = false)
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var args = new object[] { null };
        var rows = (System.Collections.IList)typeof(EraDuelHost).GetMethod("BoardOptions", flags).Invoke(host, args);
        var moves = (IReadOnlyList<EraDuelSave.Move>)args[0];
        Assert.AreEqual(rows.Count, moves.Count);
        var options = host.Options();
        Assert.AreEqual(options.Count, moves.Count);
        for (int i = 0; i < moves.Count; i++)
        {
            if (options[i].label == "Pass") Assert.AreEqual(Kind.Review, moves[i].kind);
            if (options[i].label == "Proceed · End")
            {
                Assert.AreEqual(Kind.Phase, moves[i].kind);
                Assert.AreEqual((int)Phase.End, moves[i].target);
            }
        }
        if (!opening) return;
        var board = (System.Array)typeof(EraDuelHost).GetMethod("ReadBoard", flags).Invoke(host, args);
        int mine = 0, hidden = 0;
        foreach (object card in board)
        {
            object Field(string name) => card.GetType().GetField(name, flags).GetValue(card);
            var zone = (CardZone)Field("zone");
            int seat = (int)Field("seat");
            if (zone == CardZone.Hand && seat == 0)
            {
                mine++;
                Assert.IsNotNull(Field("card"));
            }
            if (zone == CardZone.Hand && seat == 1) hidden++;
            if (zone == CardZone.Deck || seat == 1 && (zone == CardZone.Hand || zone == CardZone.ExtraDeck))
            {
                Assert.IsNull(Field("card"));
                Assert.IsNull(Field("name"));
                Assert.AreEqual(0, Field("actorId"));
            }
        }
        Assert.AreEqual(5, mine);
        Assert.AreEqual(5, hidden);
    }

    static EraDuelHost Reload(EraDuelHost host)
    {
        var saved = JsonConvert.DeserializeObject<EraDuelSave>(JsonConvert.SerializeObject(host.Save));
        var copy = EraDuelHost.Restore(saved);
        Assert.AreEqual(host.Status,copy.Status);
        CollectionAssert.AreEqual(host.Options().Select(x => x.label),copy.Options().Select(x => x.label));
        CollectionAssert.AreEqual(host.Board(),copy.Board());
        Assert.AreEqual(host.Save.moves.Count,copy.Save.moves.Count);
        return copy;
    }

    static void CheckPlacement()
    {
        // Seed 2 leaves one Machine in the deck to pay Customize's cost.
        var deck = DuelCatalog.Current.FromYdk("#main\n39905\n39905\n39905\n79892\n79892\n79892");
        var save = new EraDuelHost(deck,deck,new EraDuelRoster(),"Fixture","Fixture").Save;
        save.seed = 2;
        var host = EraDuelHost.Restore(save);
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        object Call(string name, params object[] args) =>
            typeof(EraDuelHost).GetMethod(name, flags).Invoke(host, args);
        DuelState State() => (DuelState)typeof(EraDuelHost).GetField("state", flags).GetValue(host);
        IReadOnlyList<Move> Offers()
        {
            var args = new object[] { null };
            Call("BoardOptions", args);
            return (IReadOnlyList<Move>)args[0];
        }

        var normal = Offers().First(x => x.kind == Kind.Normal);
        CollectionAssert.AreEqual(new[] { 0,1,2,3,4 }, (int[])Call("BoardPlacements", normal));
        Assert.AreEqual(false, Call("BoardBackRow", normal));
        Assert.AreEqual(0, Call("BoardSeat", normal));
        Call("PlaceOnBoard", normal, 5);
        Assert.AreEqual(CardZone.Hand, State().Zone(normal.slot));
        Assert.AreEqual(0, host.Save.moves.Count);
        Call("PlaceOnBoard", normal, 4);
        Call("PlaceOnBoard", normal, 3);
        Assert.AreEqual(1, host.Save.moves.Count);
        Assert.AreEqual(4, State().MonsterPosition(normal.slot));

        var set = Offers().First(x => x.kind == Kind.Set);
        Assert.AreEqual(true, Call("BoardBackRow", set));
        Call("PlaceOnBoard", set, 3);
        var offers = Offers();
        var activate = offers.First(x => x.kind == Kind.Activate && x.ability == "Customize" &&
            State().Zone(x.slot) == CardZone.Hand);
        Assert.AreEqual(CardZone.Deck, State().Zone(activate.cost));
        var board = (System.Array)Call("ReadBoard", offers);
        foreach (int slot in Enumerable.Range(0,board.Length).Where(i => State().Zone(i) == CardZone.Deck))
        {
            var card = board.GetValue(slot);
            Assert.AreEqual(slot == activate.cost, card.GetType().GetField("card", flags).GetValue(card) != null);
        }
        CollectionAssert.AreEqual(new[] { 0,1,2,4 }, (int[])Call("BoardPlacements", activate));
        Assert.AreEqual(CardZone.Deck, State().Zone(activate.cost));
        Call("PlaceOnBoard", activate, 2);
        Assert.AreEqual(3, host.Save.moves.Count);
        host = Reload(host);
        Assert.AreEqual(4, State().MonsterPosition(normal.slot));
        Assert.AreEqual(3, State().Column(set.slot));
        Assert.AreEqual(2, State().Column(activate.slot));
        Assert.AreEqual(CardZone.Graveyard, State().Zone(activate.cost));

        var aces = DuelCatalog.Current.FromYdk("#main\n26077387\n26077387\n26077387\n37351133\n37351133\n#extra\n25072579");
        host = new EraDuelHost(aces,aces,new EraDuelRoster(),"Fixture","Fixture");
        var ace = Offers().First(x => x.kind == Kind.Normal);
        Call("PlaceOnBoard", ace, 0);
        var link = Offers().First(x => x.kind == Kind.Summon);
        CollectionAssert.AreEqual(new[] { 5,6 }, (int[])Call("BoardPlacements", link));
        Call("PlaceOnBoard", link, 6);
        host = Reload(host);
        Assert.AreEqual(6, State().MonsterPosition(link.slot));
        Assert.AreEqual(CardZone.Graveyard, State().Zone(ace.slot));
    }

    // Resolve Gamma in response to Ki-sikil. Driver and Gamma are summoned
    // simultaneously, with consecutive zone prompts for the responding seat.
    static void CheckMultiplePlacements()
    {
        const int ki = 36326160, gamma = 38814750, driver = 49036338;
        var twins = DuelCatalog.Current.FromYdk("#main\n36326160\n36326160\n36326160\n73810864\n73810864");
        var frames = DuelCatalog.Current.FromYdk("#main\n38814750\n38814750\n38814750\n49036338\n49036338");
        var host = new EraDuelHost(twins, frames, new EraDuelRoster(), "Fixture", "Fixture");
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        object Call(string name, params object[] args) =>
            typeof(EraDuelHost).GetMethod(name, flags).Invoke(host, args);
        DuelState State() => (DuelState)typeof(EraDuelHost).GetField("state", flags).GetValue(host);
        Move Offer(Kind kind, int cardId = 0)
        {
            var args = new object[] { null };
            Call("BoardOptions", args);
            var moves = (IReadOnlyList<Move>)args[0];
            int index = Enumerable.Range(0, moves.Count).First(i => moves[i].kind == kind &&
                (cardId == 0 || host.Save.initialCards[moves[i].slot] == cardId));
            var move = moves[index];
            if (kind != Kind.Accept) host.Options()[index].run();
            return move;
        }
        Offer(Kind.Normal, ki);
        Offer(Kind.Activate, ki);
        Offer(Kind.Review);
        var response = Offer(Kind.Activate, gamma);
        Offer(Kind.Resolve);
        Assert.IsTrue(State().PendingChoice);
        var pair = Offer(Kind.Accept, driver);
        int before = host.Save.moves.Count;
        Assert.AreEqual(1, Call("BoardSeat", pair));
        Assert.AreEqual(false, Call("BoardBackRow", pair));
        CollectionAssert.AreEqual(new[] { 0, 1, 2, 3, 4 }, (int[])Call("BoardPlacements", pair));
        pair.columns = new[] { 4 };
        CollectionAssert.AreEqual(new[] { 0, 1, 2, 3 }, (int[])Call("BoardPlacements", pair));
        Assert.AreEqual(1, Call("BoardSeat", pair));
        Assert.AreEqual(false, Call("CommitPlacements", pair), "Missing second placement");
        pair.columns = new[] { 4, 4 };
        Assert.AreEqual(false, Call("CommitPlacements", pair), "Duplicate column");
        pair.columns = new[] { 4, 0, 2 };
        Assert.AreEqual(false, Call("CommitPlacements", pair), "Excess placement");
        Assert.AreEqual(before, host.Save.moves.Count);
        Assert.IsTrue(State().PendingChoice);
        Assert.AreEqual(CardZone.Hand, State().Zone(pair.slot));
        Assert.AreEqual(CardZone.Hand, State().Zone(response.slot));

        pair.columns = new[] { 4, 0 };
        Assert.AreEqual(true, Call("CommitPlacements", pair));
        Assert.AreEqual(false, Call("CommitPlacements", pair), "Stale offer");
        Assert.AreEqual(before + 1, host.Save.moves.Count);
        CollectionAssert.AreEqual(pair.columns, host.Save.moves.Last().columns);
        pair.columns[1] = 4;
        Assert.AreEqual(0, host.Save.moves.Last().columns[1], "The journal must own its column list.");
        Assert.AreEqual(4, State().MonsterPosition(pair.slot));
        Assert.AreEqual(0, State().MonsterPosition(response.slot));
        host = Reload(host);
        Assert.AreEqual(4, State().MonsterPosition(pair.slot));
        Assert.AreEqual(0, State().MonsterPosition(response.slot));
        Assert.IsTrue(State().TopActivationNegated);

        var saved = JsonConvert.DeserializeObject<EraDuelSave>(JsonConvert.SerializeObject(host.Save));
        var last = saved.moves.Last();
        last.columns = new[] { 4 };
        saved.moves[before] = last;
        Assert.Throws<System.IO.InvalidDataException>(() => EraDuelHost.Restore(saved));
        // A single saved column is incomplete for a two-placement command.
        last.columns = null;
        last.column = 4;
        saved.moves[before] = last;
        Assert.Throws<System.IO.InvalidDataException>(() => EraDuelHost.Restore(saved));
    }

    static void CheckCalculator()
    {
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var ready = typeof(EraDuelHost).GetProperty("CanCalculateCombo", flags);
        var search = typeof(EraDuelHost).GetMethod("CalculateComboAsync", flags);
        var deck = DuelCatalog.Current.FromYdk("#main\n36326160\n36326160\n36326160\n73810864\n73810864");
        var hidden = DuelCatalog.Current.FromYdk("#main\n38814750\n38814750\n38814750\n49036338\n49036338");
        for (int seat = 0; seat < 2; seat++)
        {
            var host = new EraDuelHost(seat == 0 ? deck : hidden, seat == 0 ? hidden : deck,
                new EraDuelRoster(), "Fixture", "Fixture", false, false, seat);
            string original = JsonConvert.SerializeObject(host.Save);
            var board = host.Board().ToArray();
            Assert.AreEqual(true, ready.GetValue(host));
            var pending = (System.Threading.Tasks.Task)search.Invoke(host,
                new object[] { System.Threading.CancellationToken.None });
            pending.GetAwaiter().GetResult();
            var lines = (System.Collections.IList)pending.GetType().GetProperty("Result").GetValue(pending);
            Assert.That(lines.Count, Is.InRange(1, 3));
            foreach (object line in lines)
            {
                var steps = (System.Collections.IList)line.GetType().GetField("steps", flags).GetValue(line);
                Assert.IsNotEmpty(steps);
                var first = steps[0];
                Assert.AreEqual("Normal summon", first.GetType().GetField("action", flags).GetValue(first));
                var card = (CardsDB.CardInfo)first.GetType().GetField("card", flags).GetValue(first);
                CollectionAssert.Contains(new[] { 36326160, 73810864 }, card.id);
            }
            Assert.AreEqual(original, JsonConvert.SerializeObject(host.Save));
            CollectionAssert.AreEqual(board, host.Board());
            host.Options().First(x => x.label.Contains("Review responses")).run();
            Assert.AreEqual(false, ready.GetValue(host));
        }
        var bot = new EraDuelHost(deck, hidden, new EraDuelRoster(), "Fixture", "Fixture", true, false, 1);
        Assert.AreEqual(false, ready.GetValue(bot));
    }

    public static void Run()
    {
        CheckCalculator();
        CheckPlacement();
        CheckMultiplePlacements();
        var first = EraDuelHost.LoadDeck("EraGoblin");
        var second = EraDuelHost.LoadDeck("EraMachines");
        var manual = new EraDuelHost(first,first,new EraDuelRoster(),"EraGoblin","EraGoblin");
        Assert.IsFalse(manual.StepBot());
        Assert.AreEqual(0,manual.Save.moves.Count);

        // Private custom deck identifiers deliberately have no corresponding
        // files. Restore must use the two snapshots, including the opponent's.
        var save = new EraDuelHost(first,second,new EraDuelRoster(),
            "Custom/Goblins","Custom/Machines",true,false).Save;
        save.seed = 1;
        var host = EraDuelHost.Restore(save);
        Assert.IsTrue(host.Save.practice);
        Assert.IsFalse(host.Save.reflectExperience);
        CheckCanvas(host, true);
        Assert.IsFalse(host.Board().Any(x => x.label.StartsWith("P2 · Hand · #") ||
            x.label.StartsWith("P2 · ExtraDeck · #")));
        Assert.IsFalse(host.StepBot());
        host.Options().Single(x => x.label == "Proceed · End").run();
        host.Options().Single(x => x.label == "Next turn").run();
        Assert.IsTrue(host.Status.StartsWith("Turn 2 · P2"));
        Assert.AreEqual(0,host.Options().Count);
        CheckCanvas(host);
        host = Reload(host);

        // The seeded bot summons a Machine while the player holds Ambush.
        // Pass responses, including one that crosses a save boundary.
        bool response = false;
        for (int i = 0; i < 120 && !host.Finished && !host.Status.StartsWith("Turn 3 · P1"); i++)
        {
            int before = host.Save.moves.Count;
            if (!host.StepBot())
            {
                var rows = host.Options();
                CheckCanvas(host);
                Assert.IsFalse(rows.Any(x => x.label.StartsWith("P2 · ")), host.Status);
                var pass = rows.FirstOrDefault(x => x.label == "Pass");
                Assert.IsNotNull(pass.run,host.Status);
                Assert.IsTrue(rows.Any(x => x.run != null && x.label != "Pass"));
                if (!response)
                {
                    host = Reload(host);
                    pass = host.Options().Single(x => x.label == "Pass");
                    response = true;
                }
                pass.run();
                Assert.IsTrue(host.Save.log.Last().debug);
            }
            Assert.AreEqual(before + 1,host.Save.moves.Count);
        }
        Assert.IsTrue(response, "Expected the human's response window during the bot turn.");
        Assert.IsTrue(host.Save.moves.Any(m => m.kind == Kind.Normal && m.slot >= 55));
        Assert.IsTrue(host.Save.moves.Any(m => m.kind == Kind.Activate && m.slot >= 55));
        Assert.IsTrue(host.Save.moves.Any(m => m.kind == Kind.Attack && m.slot >= 55));
        Assert.IsTrue(host.Status.StartsWith("Turn 3 · P1"),host.Status);
        Assert.IsFalse(host.History(false).Any(line => line.EndsWith(" · Pass")));
        Reload(host);
    }
}
