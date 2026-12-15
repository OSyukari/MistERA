using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using MistEra.Duels;
using NUnit.Framework;

public static class LearningStorageChecks
{
    public static void Run()
    {
        const BindingFlags members = BindingFlags.Instance | BindingFlags.NonPublic;
        var type = typeof(EraDuelHost).Assembly.GetType("MistEra.Duels.OpeningMemory", true);
        var load = type.GetMethod("Load", BindingFlags.Static | BindingFlags.NonPublic);
        var save = type.GetMethod("Save", members);
        var deck = CardsDB.LoadJson(@"{""data"":[{""id"":1,""name"":""A"",""type"":""Normal Monster"",
            ""level"":4,""atk"":1200,""copies"":1}]}");
        string directory = Path.Combine(UnityEngine.Application.dataPath, "..", "Temp",
            "LearningStorage-" + Guid.NewGuid().ToString("N"));
        object Load() => load.Invoke(null, new object[] { directory, deck, CancellationToken.None, "storage-check" });
        object Field(object memory, string name) => type.GetField(name, members).GetValue(memory);
        T Read<T>(object memory, string name) => (T)Field(memory, name);
        void Save(object memory) => Assert.IsTrue((bool)save.Invoke(memory, new object[] { CancellationToken.None }));
        var blank = Load();
        string current = (string)type.GetField("path", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(blank);
        StringAssert.StartsWith("Opening.v3.", Path.GetFileName(current));
        string legacy = Path.Combine(directory, Path.GetFileName(current).Replace("Opening.v3.", "Opening.v2."));
        Directory.CreateDirectory(directory);
        try
        {
            var original = FullLegacyCache(Path.GetFileName(legacy), Read<string>(blank, "fingerprint"));
            File.WriteAllBytes(legacy, original);
            var previous = Load();
            var nodes = Read<IList>(previous, "nodes");
            Assert.AreEqual(65536, nodes.Count);
            var done = nodes[0].GetType().GetField("done", members);
            Assert.IsTrue((bool)done.GetValue(nodes[5571]));
            Assert.IsFalse((bool)done.GetValue(nodes[5572]));
            Assert.AreEqual(1, Read<IList>(previous, "winners").Count);
            Assert.IsFalse(File.Exists(current), "A read must never publish a migration.");
            Save(previous);
            var compact = Load();
            Assert.AreEqual(65536, Read<IList>(compact, "nodes").Count);
            var step = typeof(DeckAnalysis).GetMethod("CheckDepthFirst", BindingFlags.Static | BindingFlags.NonPublic);
            for (int i = 0; i < 2; ++i)
            {
                long before = Read<long>(compact, "retired");
                step.Invoke(null, new object[] { deck, compact });
                Save(compact);
                compact = Load();
                Assert.Greater(Read<long>(compact, "retired"), before);
                Assert.AreEqual(65536, Read<long>(compact, "retired") + Read<IList>(compact, "nodes").Count);
                Assert.AreEqual(1, Read<IList>(compact, "winners").Count);
            }
            Read<IList>(compact, "nodes").Clear();
            long retired = (long)int.MaxValue + 5572;
            type.GetField("retired", members).SetValue(compact, retired);
            Read<HashSet<string>>(compact, "completedHands").Add("1");
            Save(compact);
            var reloaded = Load();
            Assert.AreEqual(0, Read<IList>(reloaded, "nodes").Count);
            Assert.AreEqual(retired, Read<long>(reloaded, "retired"));
            CollectionAssert.AreEquivalent(new[] { "1" }, Read<HashSet<string>>(reloaded, "completedHands"));
            var winner = Read<IList>(reloaded, "winners")[0];
            var plays = (DeckAnalysis.ComboPlay[])winner.GetType().GetField("plays", members).GetValue(winner);
            Assert.AreEqual(1, plays.Length);
            Assert.AreEqual(1, plays[0].cardId);
            Assert.AreEqual(DeckAnalysis.PlayKind.Normal, plays[0].kind);
            using var hash = SHA256.Create();
            CollectionAssert.AreEqual(hash.ComputeHash(original), hash.ComputeHash(File.ReadAllBytes(legacy)));
            var bytes = File.ReadAllBytes(current);
            bytes[bytes.Length - 1] ^= 1;
            File.WriteAllBytes(current, bytes);
            Assert.AreEqual(65536, Read<IList>(Load(), "nodes").Count, "A broken checksum must reject v3.");
        }
        finally
        {
            File.Delete(current);
            File.Delete(legacy);
            Directory.Delete(directory);
        }
    }

    // Independent v2 layout. The wide synthetic tree exercises the old node
    // ceiling and the reported explored count, without reading player data.
    static byte[] FullLegacyCache(string name, string fingerprint)
    {
        using var buffer = new MemoryStream();
        using var output = new BinaryWriter(buffer, Encoding.UTF8, true);
        void Text(string value)
        {
            var bytes = Encoding.UTF8.GetBytes(value);
            output.Write(bytes.Length);
            output.Write(bytes);
        }
        void Normal()
        {
            output.Write((byte)DeckAnalysis.PlayKind.Normal);
            output.Write(0);
            output.Write(1);
            for (int i = 0; i < 6; i++) output.Write(0);
            for (int i = 0; i < 3; i++) output.Write(-1);
            output.Write(0);
        }
        Text("storage-check");
        Text(fingerprint);
        Text(name);
        output.Write(true);
        output.Write(1);
        output.Write(1);
        output.Write(65536);
        for (int i = 0; i < 65536; i++)
        {
            output.Write(i == 0 ? -1 : 0);
            output.Write(i < 5572);
            if (i == 0) Text("1");
            else Normal();
        }
        output.Write(1);
        Text("1");
        Text("remembered");
        output.Write(1);
        Normal();
        using var hash = SHA256.Create();
        output.Write(hash.ComputeHash(buffer.GetBuffer(), 0, (int)buffer.Length));
        return buffer.ToArray();
    }
}
