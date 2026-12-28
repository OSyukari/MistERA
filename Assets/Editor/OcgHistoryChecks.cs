using System;
using System.IO;
using System.Reflection;
using MistEra.Duels.Ocg;
using NUnit.Framework;

public static class OcgHistoryChecks
{
    const uint MaxxC = 23434538;

    static OcgDuelHost Open()
    {
        string data = Path.Combine(Directory.GetParent(UnityEngine.Application.dataPath).FullName, "Data");
        OcgLibrary.InitializeDefault(data);
        uint[] main = { MaxxC, MaxxC, MaxxC, MaxxC, MaxxC, MaxxC, MaxxC };
        return new OcgDuelHost(73, new[] { main, main }, new[] { Array.Empty<uint>(), Array.Empty<uint>() },
            1, false, false, startHand: 1);
    }

    [Test]
    public static void VerifyHistory()
    {
        OcgPlaybackStateChecks.Run();
        DuelCardAnimationChecks.Run();
        using (var host = Open())
        {
            host.Step();
            for (int i = 0; i < 16 && !host.Finished && !host.Log.Exists(e => e.Kind == OcgMsg.ChainEnd); i++)
            {
                var prompt = host.Prompt;
                int index = prompt.Activatable.FindIndex(a => a.Card.Code == MaxxC);
                if (prompt.Kind == OcgPromptKind.SelectChain)
                    host.Reply(index < 0 ? prompt.Pass() : prompt.Chain(index));
                else if (prompt.Kind == OcgPromptKind.IdleCommand && index >= 0)
                    host.Reply(prompt.Activate(index));
                else Assert.Fail("Unexpected Maxx C prompt " + prompt.Kind);
            }
            var log = host.Log;
            Assert.IsNull(host.Error);
            Assert.IsTrue(log.Exists(e => e.Kind == OcgMsg.NewTurn && e.Seat == 1 && e.Turn == 1));
            Assert.IsTrue(log.Exists(e => e.Kind == OcgMsg.NewPhase && e.Value == 1));
            Assert.IsTrue(log.Exists(e => e.Kind == OcgMsg.Draw && e.Seat == 1 && e.Value == 1 && e.Cards == null));
            Assert.IsTrue(log.Exists(e => e.Kind == OcgMsg.Draw && e.Seat == 0 && e.Cards?[0] == MaxxC));
            var links = log.FindAll(e => e.Kind == OcgMsg.Chaining);
            Assert.AreEqual(2, links.Count, "both players activate Maxx C");
            Assert.AreNotEqual(links[0].Seat, links[1].Seat);
            Assert.IsFalse(links[0].Child);
            Assert.IsTrue(links[1].Child);
            Assert.Greater(links[0].Group, 0);
            foreach (var link in links)
            {
                Assert.AreEqual(links[0].Group, link.Group);
                Assert.AreEqual(OcgLocation.Hand, link.From.Location);
                Assert.AreEqual(MaxxC, link.Code);
                Assert.AreEqual(link.Seat, link.From.Controller);
                Assert.IsTrue(log.Exists(e => e.Kind == OcgMsg.Move && e.Seat == link.Seat && e.Code == MaxxC &&
                    e.Child && e.Group == link.Group && e.Link == link.Link && e.From.Location == OcgLocation.Hand &&
                    e.To.Location == OcgLocation.Grave && (e.Reason & 0x4080) == 0x80), "send as cost, not discard");
            }
            var resolution = log.FindAll(e => e.Kind == OcgMsg.ChainSolving);
            Assert.AreEqual(2, resolution.Count);
            Assert.AreEqual(2, resolution[0].Link);
            Assert.AreEqual(1, resolution[1].Link);
            Assert.IsTrue(log.Exists(e => e.Kind == OcgMsg.ChainEnd && e.Child && e.Group == links[0].Group));
            using (var restored = OcgDuelHost.Restore(host.CreateSave()))
            {
                Assert.IsFalse(restored.RestoreFailed, restored.Error);
                Assert.AreEqual(Newtonsoft.Json.JsonConvert.SerializeObject(log),
                    Newtonsoft.Json.JsonConvert.SerializeObject(restored.Log), "history must be reconstructed from replies");
            }
        }
        CheckWireHistory();
        CheckEitherDeckSearch();
    }

    static void CheckEitherDeckSearch()
    {
        const int spell = 79669, own = 39490, other = 60303688, filler = 46986414;
        string root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(root, "Mods", "OcgScriptsEra",
            "Cards", "ERAOCG_nsfw", "EraGeneric.json")));
        uint[][] decks = {
            new uint[] { spell, filler, own, filler },
            new uint[] { filler, other, filler, filler }
        };
        using var host = new OcgDuelHost(spell, decks, new[] { Array.Empty<uint>(), Array.Empty<uint>() },
            0, false, false, startHand: 1, topCards: decks,
            genders: new System.Collections.Generic.Dictionary<int, int> {
                [own] = OcgEraCards.GenderFemale, [other] = OcgEraCards.GenderFemale
            });
        var p = host.Prompt;
        void Advance()
        {
            for (int i = 0; i < 12 && host.AwaitingHuman; ++i)
            {
                if (p.Kind == OcgPromptKind.SelectChain) host.Reply(p.Pass());
                else if (p.Kind == OcgPromptKind.SelectPlace) host.Reply(host.SuggestReply());
                else break;
            }
            Assert.IsNull(host.Error);
            Assert.IsTrue(host.AwaitingHuman);
        }
        host.Step();
        Advance();
        Assert.AreEqual(OcgPromptKind.IdleCommand, p.Kind);
        int index = p.Activatable.FindIndex(a => a.Card.Code == spell);
        Assert.GreaterOrEqual(index, 0);
        host.Reply(p.Activate(index));
        Advance();
        Assert.AreEqual(OcgPromptKind.SelectCard, p.Kind);
        Assert.AreEqual(0, host.PromptSeat);
        Assert.AreEqual(2, p.Cards.Count);
        Assert.IsTrue(p.Cards.Exists(c => c.Card.Code == own && c.Card.Controller == 0 && c.Card.Location == OcgLocation.Deck));
        int pick = p.Cards.FindIndex(c => c.Card.Code == other && c.Card.Controller == 1 && c.Card.Location == OcgLocation.Deck);
        Assert.GreaterOrEqual(pick, 0, "Opponent's eligible monster must be visible directly in the prompt");
        Assert.IsFalse(host.Log.Exists(e => e.Kind == OcgMsg.ConfirmCards), "No inspection before choosing");
        // A genuine inspection may share this picker only if every visible copy is present.
        var match = typeof(scr_Menu_DuelCanvas).GetMethod("InspectionIsChoice", BindingFlags.NonPublic | BindingFlags.Static);
        int first = host.Log.Count;
        bool Combined() => (bool)match.Invoke(null, new object[] { host, first, host.Log.Count });
        var deck = new OcgCardRef { Location = OcgLocation.Deck };
        host.Log.Add(new OcgLogEntry { Kind = OcgMsg.ConfirmCards, Value = 2, Code = other, Seat = 1, From = deck });
        host.Log.Add(new OcgLogEntry { Kind = OcgMsg.ConfirmCards, Code = own, Seat = 0, From = deck });
        Assert.IsTrue(Combined());
        host.Log[first + 1] = host.Log[first];
        Assert.IsFalse(Combined(), "A second copy cannot use the same option");
        host.Log.RemoveRange(first, 2);
        host.Reply(p.Pick(pick));
        Advance();
        Assert.AreEqual(OcgPromptKind.IdleCommand, p.Kind);
        Assert.IsTrue(host.Board.Players[0].Hand.Exists(c => c.Code == other));
        Assert.AreEqual(6500, host.Board.Players[0].LP);
        var reveals = host.Log.FindAll(e => e.Kind == OcgMsg.ConfirmCards);
        Assert.AreEqual(1, reveals.Count);
        Assert.AreEqual(other, reveals[0].Code);
        Assert.AreEqual(OcgLocation.Hand, reveals[0].From.Location);
    }

    // Exercise rare combinations without changing the native protocol or inserting fixture hooks in the game.
    static void CheckWireHistory()
    {
        using var host = Open();
        var decode = typeof(OcgDuelHost).GetMethod("LogMessage", BindingFlags.NonPublic | BindingFlags.Instance);
        OcgLogEntry Emit(params byte[] message)
        {
            Assert.AreEqual(message.Length, OcgMsg.Length(message, 0));
            int before = host.Log.Count;
            decode.Invoke(host, new object[] { message, 0, message[0] });
            Assert.AreEqual(before + 1, host.Log.Count);
            return host.Log[before];
        }
        // Core player zero is the opponent at this table.
        void CheckGroup(byte viewer, byte location, int expected, byte from = OcgLocation.Hand, byte sequence = 0)
        {
            byte[] message = { OcgMsg.ConfirmCards, viewer, 0, 2,
                42, 0, 0, 0, 0, from, sequence, 43, 0, 0, 0, 0, location, 1 };
            int start = host.Log.Count;
            decode.Invoke(host, new object[] { message, 0, message[0] });
            Assert.AreEqual(start + 2, host.Log.Count);
            Assert.AreEqual(expected, host.Log[start].Value);
            Assert.AreEqual(0, host.Log[start + 1].Value);
            Assert.AreEqual(viewer == 1 ? 43u : 0u, host.Log[start + 1].Code);
        }
        CheckGroup(1, OcgLocation.Deck, 2);
        CheckGroup(1, OcgLocation.Extra, 2);
        CheckGroup(0, OcgLocation.Deck, 0);
        CheckGroup(1, OcgLocation.Hand, 0);
        CheckGroup(1, OcgLocation.Deck, 2, OcgLocation.Deck);
        CheckGroup(1, OcgLocation.Deck, 0, OcgLocation.Deck, 2);
        var set = Emit(OcgMsg.Set, 23, 0, 0, 0, 0, OcgLocation.MZone, 2, OcgPosition.FaceDownDefense);
        Assert.AreEqual(0u, set.Code);
        Assert.AreEqual(0u, set.To.Code);
        var hidden = Emit(OcgMsg.BecomeTarget, 1, 0, OcgLocation.MZone, 2, OcgPosition.FaceDownDefense);
        Assert.AreEqual(0u, hidden.Code);
        Emit(OcgMsg.PosChange, 23, 0, 0, 0, 0, OcgLocation.MZone, 2, OcgPosition.FaceDownDefense, OcgPosition.FaceUpAttack);
        var shown = Emit(OcgMsg.BecomeTarget, 1, 0, OcgLocation.MZone, 2, OcgPosition.FaceUpAttack);
        Assert.AreEqual(23u, shown.Code);
        Assert.AreEqual(2, shown.From.Sequence);
        Assert.AreEqual(1, shown.From.Controller);
        Assert.AreEqual(0u, host.Log[0].To.Code, "older rows stay concealed");
        var zone = Emit(OcgMsg.Hint, 11, 0, 0, 0, 0, 4);
        Assert.AreEqual(1, zone.Seat);
        Assert.AreEqual(0, zone.To.Controller);
        Assert.AreEqual(OcgLocation.SZone, zone.To.Location);
        Assert.AreEqual(2, zone.To.Sequence);
        var moved = Emit(OcgMsg.Move, 23, 0, 0, 0, 0, OcgLocation.MZone, 2, 1, 1, OcgLocation.MZone, 6, 1, 64, 0, 0, 0);
        Assert.AreEqual(0, moved.To.Controller);
        Assert.AreEqual(6, moved.To.Sequence);
        Assert.AreEqual(23u, Emit(OcgMsg.Attack, 1, OcgLocation.MZone, 6, 1, 0, 0, 0, 0).Code);
        Emit(OcgMsg.Move, 23, 0, 0, 0, 1, OcgLocation.MZone, 6, 1, 1, OcgLocation.Grave, 0, 1, 64, 0, 0, 0);
        Emit(OcgMsg.Move, 24, 0, 0, 0, 1, OcgLocation.Hand, 0, 2, 1, OcgLocation.Grave, 1, 1, 64, 0, 0, 0);
        Emit(OcgMsg.Move, 23, 0, 0, 0, 1, OcgLocation.Grave, 0, 1, 1, OcgLocation.Removed, 0, 1, 64, 0, 0, 0);
        Assert.AreEqual(24u, Emit(OcgMsg.BecomeTarget, 1, 1, OcgLocation.Grave, 0, 1).Code);
        Assert.AreEqual(23u, Emit(OcgMsg.BecomeTarget, 1, 1, OcgLocation.Removed, 0, 1).Code);
        var secret = Emit(OcgMsg.Move, 77, 0, 0, 0, 0, OcgLocation.Deck, 2, 2, 0, OcgLocation.Removed, 0, 2, 128, 0, 0, 0);
        Assert.AreEqual(0u, secret.Code);
        Assert.AreEqual(0u, Emit(OcgMsg.BecomeTarget, 1, 0, OcgLocation.Removed, 0, 2).Code);
        Assert.AreEqual(0u, Emit(OcgMsg.ConfirmCards, 0, 0, 1, 42, 0, 0, 0, 0, OcgLocation.Hand, 2).Code);
        Assert.AreEqual(42u, Emit(OcgMsg.ConfirmCards, 1, 0, 1, 42, 0, 0, 0, 0, OcgLocation.Hand, 2).Code);
        for (byte i = 1; i <= 3; ++i)
        {
            var link = Emit(OcgMsg.Chaining, i, 0, 0, 0, 1, OcgLocation.Grave, 0, 1,
                1, OcgLocation.Hand, 3, i, 0, 0, 0, i);
            Assert.AreEqual(OcgLocation.Hand, link.From.Location);
            Assert.AreEqual(i > 1, link.Child);
        }
        Emit(OcgMsg.ChainSolving, 3);
        Assert.AreEqual(1u, Emit(OcgMsg.ChainNegated, 1).Code);
        Assert.AreEqual(2u, Emit(OcgMsg.ChainDisabled, 2).Code);
        Assert.AreEqual(3, Emit(OcgMsg.Damage, 0, 1, 0, 0, 0).Link);
        Emit(OcgMsg.ChainEnd);
        Assert.AreEqual(0, Emit(OcgMsg.NewPhase, 4, 0).Group);
    }
}
