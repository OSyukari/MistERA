using System;
using System.IO;
using System.Reflection;
using MistEra.Duels;
using MistEra.Duels.Ocg;
using NUnit.Framework;
using UnityEngine;

public static class OcgPlaybackStateChecks
{
    // Invoked from OcgHistoryChecks.VerifyHistory so the isolated history run also checks presentation.
    public static void Run()
    {
        const uint blue = 89631139, maxx = 23434538;
        OcgLibrary.InitializeDefault(Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Data"));
        uint[] deck = { blue, blue, maxx, maxx };
        using var host = new OcgDuelHost(37, new[] { deck, deck }, new[] { Array.Empty<uint>(), Array.Empty<uint>() },
            1, false, false, startHand: 1);
        var instance = UnityEngine.Object.Instantiate(UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>(
            "Assets/Scenes/GameLoop/Duel/Canvas_Duel.prefab"));
        try
        {
            var board = instance.GetComponent<scr_Menu_DuelBoard>();
            var type = typeof(scr_Menu_DuelCanvas);
            const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
            object Call(string name, params object[] args) => type.GetMethod(name, flags).Invoke(board, args);
            var snapshot = type.GetField("boardSnapshot", flags);
            var a = new OcgCardRef { Location = OcgLocation.MZone, Sequence = 1, Position = OcgPosition.FaceUpAttack, Code = blue };
            var b = new OcgCardRef { Controller = 1, Location = OcgLocation.MZone, Sequence = 2, Position = OcgPosition.FaceUpDefense, Code = maxx };
            var hand = new OcgCardRef { Location = OcgLocation.Hand };
            uint Code(OcgCardRef c) => (uint)Call("PlaybackVisibleCode", c);
            int Slot(int i) => (int)Call("PlaybackHandSlot", 0, i);
            void Apply(OcgLogEntry e) => Call("ApplyPlaybackEvent", e);
            void Move(OcgCardRef from, OcgCardRef to) => Apply(new OcgLogEntry { Kind = OcgMsg.Move, From = from, To = to });
            void Draw(byte seat, uint code) => Apply(new OcgLogEntry { Kind = OcgMsg.Draw, Seat = seat, Code = code,
                From = new OcgCardRef { Controller = seat, Location = OcgLocation.Deck },
                To = new OcgCardRef { Controller = seat, Location = OcgLocation.Hand } });

            Call("BeginOpeningPlaybackState", host);
            Assert.AreEqual(8, ((Array)snapshot.GetValue(board)).Length);
            Draw(0, blue);
            Draw(0, blue);
            Draw(0, maxx);
            Draw(1, maxx);
            Assert.AreEqual(0u, Code(new OcgCardRef { Controller = 1, Location = OcgLocation.Hand }),
                "An explicitly public draw does not turn an opponent hand permanently face up.");
            int second = Slot(1);
            Assert.AreNotEqual(Slot(0), second);
            Move(hand, a);
            Assert.AreEqual(second, Slot(0), "Only the selected copy left the hand.");
            Assert.AreEqual(blue, Code(a));
            Apply(new OcgLogEntry { Kind = OcgMsg.ShuffleHand, Seat = 0, Cards = new[] { maxx, blue } });
            Assert.AreEqual(maxx, Code(hand));
            Assert.AreEqual(second, Slot(1));
            Apply(new OcgLogEntry { Kind = OcgMsg.ShuffleHand, Seat = 1, Cards = new[] { blue } });
            Assert.AreEqual(0u, Code(new OcgCardRef { Controller = 1, Location = OcgLocation.Hand }),
                "Opponent shuffle keeps the hand concealed");
            Move(hand, b);
            Assert.AreEqual(1, Call("PlaybackHandCount", 0));
            var material = a;
            material.Location |= OcgLocation.Overlay;
            material.Position = 0;
            Move(hand, material);
            Assert.AreEqual(blue, Code(material));
            Apply(new OcgLogEntry { Kind = OcgMsg.Swap, From = a, To = b });
            Assert.AreEqual(maxx, Code(a));
            Assert.AreEqual(blue, Code(b));
            Assert.AreEqual(0u, Code(material));
            material.Sequence = b.Sequence;
            material.Controller = b.Controller;
            Assert.AreEqual(blue, Code(material), "Material follows its host across a control change.");
            var grave = new OcgCardRef { Location = OcgLocation.Grave, Code = blue };
            Move(material, grave);
            Assert.AreEqual(blue, Code(grave));
            Assert.AreEqual(0u, Code(material));
            var set = b;
            set.Position = OcgPosition.FaceDownDefense;
            Apply(new OcgLogEntry { Kind = OcgMsg.PosChange, From = b, To = set });
            Assert.AreEqual(0u, Code(set));
            var pending = (System.Collections.Generic.HashSet<int>)type.GetField("pendingPileArrivals", flags).GetValue(board);
            var mask = type.GetMethod("MaskDestination", BindingFlags.NonPublic | BindingFlags.Static);
            Assert.AreEqual(true, mask.Invoke(null, new object[] { DuelCardAnimator.Kind.Shuffle, OcgLocation.Hand, true }),
                "The new hand order stays hidden behind the moving cards");
            Assert.AreEqual(false, mask.Invoke(null, new object[] { DuelCardAnimator.Kind.Shuffle, OcgLocation.Deck, true }),
                "The deck remains underneath the spreading backs");
            Assert.AreEqual(false, Call("HasIndividualTile", new OcgCardRef { Location = OcgLocation.Extra }));
            Assert.AreEqual(false, Call("HasIndividualTile", material));
            Assert.AreEqual(true, Call("HasIndividualTile", a));
            foreach (byte location in new[] { OcgLocation.Grave, OcgLocation.Removed })
            {
                var existing = grave;
                existing.Location = location;
                existing.Position = OcgPosition.FaceUpAttack;
                if (location == OcgLocation.Removed) Move(grave, existing);
                var arriving = existing;
                arriving.Sequence = 1;
                arriving.Code = maxx;
                Call("ApplyFlightEvent", new OcgLogEntry { Kind = OcgMsg.Move, From = a, To = arriving });
                Assert.IsFalse(pending.Contains((int)Call("PlaybackSlot", existing)), "Original top stays visible");
                Assert.IsTrue(pending.Contains((int)Call("PlaybackSlot", arriving)), "Incoming card waits for landing");
                Call("ReleaseFlights");
                Assert.IsEmpty(pending);
                Assert.AreEqual(false, Call("HasIndividualTile", existing));
                Assert.AreEqual(true, Call("HasIndividualTile", arriving));
                foreach (var action in new[] { DuelCardAnimator.Kind.Send, DuelCardAnimator.Kind.Destroy,
                    DuelCardAnimator.Kind.Discard, DuelCardAnimator.Kind.Banish })
                    Assert.AreEqual(false, mask.Invoke(null, new object[] { action, location, false }),
                        action + " must never hide the existing pile artwork");
                Assert.AreEqual(maxx, Code(arriving));
                Move(arriving, a);
            }
            var anchor = type.GetMethod("PlaybackAnchor", BindingFlags.NonPublic | BindingFlags.Static);
            var animation = type.GetMethod("AnimationFor", BindingFlags.NonPublic | BindingFlags.Static);
            var together = type.GetMethod("Together", BindingFlags.NonPublic | BindingFlags.Static);
            var journal = new System.Collections.Generic.List<OcgLogEntry>
            {
                new() { Kind = OcgMsg.Draw, Value = 5, Cards = new[] { blue, maxx, blue, blue, maxx },
                    From = new OcgCardRef { Location = OcgLocation.Deck }, To = hand },
                new() { Kind = OcgMsg.Move, From = hand, To = a },
                new() { Kind = OcgMsg.SpSummoning, To = a },
                new() { Kind = OcgMsg.Move, From = hand, To = a }
            };
            for (int i = 0; i < 5; i++)
            {
                object[] args = { journal, 0, journal.Count, journal[0], i };
                Assert.AreEqual(i == 4 ? 1 : 0, Call("ReadMovement", args));
                var draw = (OcgLogEntry)args[3];
                Assert.AreEqual(journal[0].Cards[i], draw.To.Code);
                Assert.AreEqual(i == 4 ? 0 : i + 1, args[4]);
                Assert.AreEqual(i < 4, together.Invoke(null, new object[] { draw, journal[i == 4 ? 1 : 0] }));
            }
            Assert.AreEqual(3, Call("ReadMovement", journal, 1, journal.Count, journal[1], 0));
            journal[2] = new OcgLogEntry { Kind = OcgMsg.Set, To = b };
            Assert.AreEqual(2, Call("ReadMovement", journal, 1, journal.Count, journal[1], 0));
            object Kind(OcgLogEntry e) => animation.Invoke(null, new object[] { e });
            var loss = new OcgLogEntry { Kind = OcgMsg.Move, Reason = 1, From = a,
                To = new OcgCardRef { Location = OcgLocation.Grave } };
            var otherLoss = loss;
            otherLoss.From = b;
            Assert.AreEqual(DuelCardAnimator.Kind.Destroy, Kind(loss));
            Assert.AreEqual(false, together.Invoke(null, new object[] { loss, otherLoss }), "Separate players");
            otherLoss.From.Controller = a.Controller;
            otherLoss.From.Location = OcgLocation.SZone;
            Assert.AreEqual(true, together.Invoke(null, new object[] { loss, otherLoss }));
            otherLoss.Link = 2;
            Assert.AreEqual(false, together.Invoke(null, new object[] { loss, otherLoss }));
            foreach (var route in new[] { (OcgLocation.Deck, OcgLocation.Hand),
                         (OcgLocation.MZone, OcgLocation.Grave), (OcgLocation.Deck, OcgLocation.Grave),
                         (OcgLocation.Grave, OcgLocation.Deck), (OcgLocation.Hand, OcgLocation.Removed) })
            {
                var first = new OcgLogEntry { Kind = OcgMsg.Move, From = new OcgCardRef { Location = route.Item1 },
                    To = new OcgCardRef { Location = route.Item2 } };
                var next = first;
                next.From.Sequence = 3;
                next.To.Sequence = 4;
                bool Groups() => (bool)together.Invoke(null, new object[] { first, next });
                Assert.IsTrue(Groups(), route.ToString());
                next.Group = 1;
                Assert.IsFalse(Groups());
                next.Group = 0;
                next.To.Controller = 1;
                Assert.IsFalse(Groups());
                next.To.Controller = 0;
                next.To.Location = OcgLocation.Extra;
                Assert.IsFalse(Groups());
                if (route.Item2 != OcgLocation.Hand) continue;
                next = first;
                first.Kind = OcgMsg.Draw;
                first.Value = 5;
                Assert.IsTrue(Groups(), "Draw followed by search");
                next = first;
                Assert.IsTrue(Groups(), "Consecutive draws");
                next.Kind = OcgMsg.ShuffleDeck;
                Assert.IsFalse(Groups());
            }
            loss.Reason = 0x4000;
            Assert.AreEqual(DuelCardAnimator.Kind.Discard, Kind(loss));
            loss.Reason = 0;
            Assert.AreEqual(DuelCardAnimator.Kind.Send, Kind(loss));
            loss.From.Location = OcgLocation.Deck;
            loss.To = hand;
            Assert.AreEqual(DuelCardAnimator.Kind.Search, Kind(loss));
            Assert.IsNull(Kind(new OcgLogEntry { Kind = OcgMsg.Summoning }), "Do not animate placement twice");
            Assert.IsNull(Kind(new OcgLogEntry { Kind = OcgMsg.ConfirmCards }), "Private reveal must stay private");
            Assert.AreEqual(DuelCardAnimator.Kind.Reveal, Kind(new OcgLogEntry { Kind = OcgMsg.ConfirmCards, Code = maxx }));
            Assert.AreEqual(DuelCardAnimator.Kind.Target, Kind(new OcgLogEntry { Kind = OcgMsg.BecomeTarget }));
            Assert.AreEqual(DuelCardAnimator.Kind.Activate, Kind(new OcgLogEntry { Kind = OcgMsg.Chaining }));
            Assert.AreEqual(DuelCardAnimator.Kind.Resolve, Kind(new OcgLogEntry { Kind = OcgMsg.ChainSolving }));
            b.Sequence = 5;
            Assert.AreEqual((-1, CardZone.Monster, 6), anchor.Invoke(null, new object[] { b }));
            b.Location = OcgLocation.SZone;
            Assert.AreEqual((1, CardZone.BackRow, -1), anchor.Invoke(null, new object[] { b }));
            Call("EndPlaybackState");
            Assert.IsNull(snapshot.GetValue(board), "Reopen must redraw from the authoritative host.");
            Assert.AreEqual(0, Call("PlaybackHandCount", 1));
            Assert.AreEqual(0, host.Replies.Count, "Presentation never advances the duel.");
        }
        finally { UnityEngine.Object.DestroyImmediate(instance); }
    }
}
