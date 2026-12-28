using System;
using System.Collections.Generic;
using System.IO;
using MistEra.Duels.Ocg;
using NUnit.Framework;

public static class OcgTouchSnapshotChecks
{
    [Test]
    public static void DuplicateBodiesStayDistinctAcrossInspectionAndReplay()
    {
        string root = Directory.GetParent(UnityEngine.Application.dataPath).FullName;
        OcgLibrary.InitializeDefault(Path.Combine(root, "Data"));
        OcgLibrary.AddCatalogCards(OcgEraCards.ReadCatalogJson(Path.Combine(root, "Mods", "OcgScriptsEra",
            "Cards", "ERAOCG_nsfw", "EraIndecenturion.json")));
        uint[] deck = { 60303688, 60303688, 60303688, 60303688 };
        using var host = new OcgDuelHost(59792, new[] { deck, deck },
            new[] { new uint[] { 59792, 59792 }, Array.Empty<uint>() }, 1, false, false, startHand: 1,
            characterBaseIds: new Dictionary<int, string> { [60303688] = "restart_probe" },
            opponentGenders: new Dictionary<int, int> { [60303688] = 2 });
        const byte zone = OcgLocation.MZone;
        Assert.IsNull(host.TouchSnapshot(0, zone, 0));
        host.Step();
        for (int i = 0; i < 2; i++)
            Assert.IsTrue(host.DebugMoveCard(0, OcgLocation.Extra, 0, 0, zone, i, OcgPosition.FaceUpAttack));
        host.Reply(host.Prompt.EndPhase());
        Assert.IsTrue(host.AwaitingHuman, host.Error);
        var before = host.CreateSave();
        var prompt = (byte[])host.PromptBytes.Clone();
        var session = new DuelSession { ocgHost = host };
        Assert.IsFalse(session.HasTouchStatus(1, zone, 0));
        Assert.IsFalse(session.HasTouchStatus(0, OcgLocation.Hand, 0));
        Assert.IsFalse(session.HasTouchStatus(0, zone, -1));
        Assert.IsTrue(session.HasTouchStatus(0, zone, 0));
        Assert.IsFalse(session.CanTouch(0, zone, 0), "No active campaign");
        Assert.IsFalse(session.TryBeginTouch(0, zone, 0, () => Assert.Fail()));
        var first = host.TouchSnapshot(0, zone, 0, out int firstOwner);
        Assert.AreEqual(59792, first[1]);
        Assert.AreEqual(0, firstOwner, "Seat zero owns this body even when the opponent went first.");
        Assert.AreEqual(0, first[3] >> 24, "Owner metadata cannot leak into the public status.");
        Assert.AreEqual(-1, host.RecordOwner(0), "Legacy records carry no owner.");
        Assert.Greater(first[2], 0);
        var second = host.TouchSnapshot(0, zone, 1);
        Assert.AreNotEqual(first[2], second[2]);
        CollectionAssert.AreEqual(first, host.TouchSnapshot(0, zone, 0, true));
        CollectionAssert.AreEqual(prompt, host.PromptBytes);
        var after = host.CreateSave();
        Assert.AreEqual(before.fingerprint, after.fingerprint);
        Assert.AreEqual(before.replies.Count, after.replies.Count);
        CollectionAssert.AreEqual(before.eraLog, after.eraLog);
        using var replay = OcgDuelHost.Restore(after);
        Assert.IsFalse(replay.RestoreFailed, replay.Error);
        CollectionAssert.AreEqual(second, replay.TouchSnapshot(0, zone, 1));
        CollectionAssert.AreEqual(first, replay.TouchSnapshot(0, zone, 0, out int replayOwner));
        Assert.AreEqual(0, replayOwner);
        using var restarted = OcgDuelHost.Restart(after, 12345);
        Assert.AreEqual("restart_probe", restarted.CharacterBaseIds[60303688]);
        Assert.AreEqual(2, restarted.OpponentGenders[60303688]);
        Assert.IsTrue(host.DebugMoveCard(0, zone, 0, 0, OcgLocation.Grave, 0, OcgPosition.FaceUp));
        Assert.IsNull(host.TouchSnapshot(0, zone, 0));
        session.ocgHost = null;
    }
}
