using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class CardArtCacheChecks
{
    const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;
    static readonly Type Cache = typeof(scr_System_Serializer).Assembly.GetType("MistEra.Duels.CardArtCache", true);
    static readonly Type Scan = Cache.GetNestedType("Scan", BindingFlags.NonPublic);

    [Test]
    public void MissingDuelPortraitRestoresCardFaceOnBothCopiesAndReopen()
    {
        const BindingFlags hidden = BindingFlags.Instance | BindingFlags.NonPublic;
        var type = Cache.Assembly.GetType("MistEra.Duels.DuelArtwork", true);
        using var art = (IDisposable)Activator.CreateInstance(type);
        var heart = type.GetField("heartFace", hidden);
        var canvas = new GameObject("Portrait fallback", typeof(RectTransform), typeof(Canvas));
        var icon = Sprite.Create(Texture2D.whiteTexture, new Rect(0, 0, 1, 1), Vector2.zero);
        try
        {
            heart.SetValue(art, icon);
            var card = new CardsDB.CardInfo { id = 59802, type = "Synchro Monster", tags = new List<string> { "E.R.A" } };
            var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<prefab_DuelCardView>(
                "Assets/Scenes/GameLoop/Duel/Card/DuelCardView.prefab");
            for (int copy = 0; copy < 2; copy++)
            {
                var root = UnityEngine.Object.Instantiate(prefab, canvas.transform, false);
                var view = root.View;
                root.gameObject.SetActive(true);
                view.gameObject.SetActive(true);
                view.SetMode(DuelCardView.DisplayMode.Small);
                typeof(DuelCardView).GetProperty("Artwork", hidden).SetValue(view, art);
                var image = (UnityEngine.UI.Image)typeof(DuelCardView).GetProperty("Art", hidden).GetValue(view);
                var box = new GameObject("Portrait", typeof(RectTransform), typeof(UnityEngine.UI.Image),
                    typeof(scr_CharPortraitBox)).GetComponent<scr_CharPortraitBox>();
                box.transform.SetParent(image.transform, false);
                box.picture = box.GetComponent<UnityEngine.UI.Image>();
                box.currentHandler = copy == 0 ? new PortraitManager.CharaPortrait_Image()
                    : new PortraitManager.CharaPortrait_ImageSprite();
                typeof(scr_CharPortraitBox).GetField("cardView", hidden).SetValue(box, view);
                void Bind()
                {
                    typeof(DuelCardView).GetMethod("Bind", hidden).Invoke(view,
                        new object[] { card, null, null, null, false, true });
                    Assert.IsFalse(view.smallNoArtName.gameObject.activeSelf);
                }
                void CheckFallback()
                {
                    Assert.IsTrue(image.enabled);
                    Assert.AreSame(icon, image.sprite);
                    Assert.IsTrue(view.smallNoArtName.gameObject.activeSelf);
                }
                Bind();
                box.picture.sprite = SpriteAsset.transparent;
                box.NotifyEndDraw();
                CheckFallback();
                root.gameObject.SetActive(false);
                root.gameObject.SetActive(true);
                Bind();
                typeof(scr_CharPortraitBox).GetMethod("RefreshCardPortrait", hidden).Invoke(box, null);
                CheckFallback();
                box.picture.sprite = icon;
                box.NotifyEndDraw();
                Assert.IsFalse(image.enabled);
                Assert.IsFalse(view.smallNoArtName.gameObject.activeSelf);
            }
        }
        finally
        {
            heart.SetValue(art, null);
            UnityEngine.Object.DestroyImmediate(canvas);
            UnityEngine.Object.DestroyImmediate(icon);
        }
    }

    [UnityTest]
    public IEnumerator DeckRefreshSurvivesUnresolvedPortraitAndMissingImage()
    {
        var type = Cache.Assembly.GetType("MistEra.Duels.DuelArtwork", true);
        using var art = (IDisposable)Activator.CreateInstance(type);
        var request = type.GetMethod("RequestFile");
        var pump = type.GetMethod("PumpAsync");
        const string key = "portraits/unresolved.png";
        string missing = Path.Combine(Application.dataPath, "missing-" + Guid.NewGuid().ToString("N") + ".jpg");
        var completed = new List<int>();
        void Load(string path, int id, bool thumb)
        {
            Action<int, Sprite> callback = (card, sprite) =>
            {
                Assert.IsNull(sprite);
                completed.Add(card);
            };
            request.Invoke(art, new object[] { path, id, callback, thumb });
        }

        Load(key, 1, true);
        type.GetMethod("CancelPending").Invoke(art, null);
        type.GetMethod("BeginPage").Invoke(art, null);
        LogAssert.Expect(LogType.Warning, "Card art " + key + "|thumb (card 39800): Unresolved local image path");
        Load(key, 39800, true);
        Load(key, 39801, true);
        double deadline = UnityEditor.EditorApplication.timeSinceStartup + 15;
        while (completed.Count < 2 && UnityEditor.EditorApplication.timeSinceStartup < deadline)
        {
            pump.Invoke(art, new object[] { 0, 1 });
            yield return null;
        }
        CollectionAssert.AreEqual(new[] { 39800, 39801 }, completed);
        Load(key, 39802, true); // A redraw reuses the completed null thumbnail.
        Assert.AreEqual(3, completed.Count);
        LogAssert.Expect(LogType.Warning, "Card art " + key + " (card 39803): Unresolved local image path");
        Load(key, 39803, false);
        pump.Invoke(art, new object[] { 0, 1 });
        LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex(
            System.Text.RegularExpressions.Regex.Escape("Card art " + missing + " (card 39804): ")));
        Load(missing, 39804, true);
        while (completed.Count < 5 && UnityEditor.EditorApplication.timeSinceStartup < deadline)
        {
            pump.Invoke(art, new object[] { 0, 1 });
            yield return null;
        }
        CollectionAssert.AreEqual(new[] { 39800, 39801, 39802, 39803, 39804 }, completed);

        string valid = Path.Combine(Directory.GetParent(Application.dataPath).FullName,
            "Data", "BGAssets", "House_4ldk", "house_layout_4ldk.jpg");
        Assert.True(File.Exists(valid), valid);
        Sprite loaded = null;
        Action<int, Sprite> receive = (card, sprite) => { completed.Add(card); loaded = sprite; };
        request.Invoke(art, new object[] { valid, 39807, receive, false });
        while (completed.Count < 6 && UnityEditor.EditorApplication.timeSinceStartup < deadline)
        {
            pump.Invoke(art, new object[] { 0, 1 });
            yield return null;
        }
        Assert.AreEqual(39807, completed[completed.Count - 1]);
        Assert.IsNotNull(loaded);
        // The runtime cache uses delayed Destroy. Release this test sprite immediately in EditMode.
        var sprites = (Dictionary<string, Sprite>)type.GetField("sprites",
            BindingFlags.Instance | BindingFlags.NonPublic).GetValue(art);
        sprites.Remove(valid);
        var texture = loaded.texture;
        UnityEngine.Object.DestroyImmediate(loaded);
        UnityEngine.Object.DestroyImmediate(texture);
    }

    [Test]
    public void ImportChecksFreshnessWithoutCleaningUnusedFiles()
    {
        string folder = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "CardCacheTest-" + Guid.NewGuid().ToString("N"));
        var fields = Array.ConvertAll(new[] { "initialized", "gameRoot", "root", "legacyRoot", "draining" },
            name => Cache.GetField(name, Static));
        var original = Array.ConvertAll(fields, field => field.GetValue(null));
        string source = Path.Combine(folder, "card.webp");
        string unused = Path.Combine(folder, "unused.texcache");
        bool NeedsBuild()
        {
            var scan = (IEnumerator)Cache.GetMethod("BuildCoroutine").Invoke(null,
                new object[] { new[] { source }, null, null });
            Assert.True(scan.MoveNext());
            var wait = (IEnumerator)scan.Current;
            while (wait.MoveNext()) System.Threading.Thread.Sleep(1);
            return scan.MoveNext(); // Only stale sources yield BuildMissing.
        }
        try
        {
            Directory.CreateDirectory(folder);
            fields[0].SetValue(null, true);
            fields[1].SetValue(null, folder);
            fields[2].SetValue(null, folder);
            fields[3].SetValue(null, null);
            fields[4].SetValue(null, null);
            File.WriteAllBytes(unused, Array.Empty<byte>());
            File.WriteAllBytes(source, new byte[1]);
            byte[] Read() => (byte[])Cache.GetMethod("Read").Invoke(null, new object[] { source, 0, 0 });
            byte[] Build(byte value) => (byte[])Cache.GetMethod("Build").Invoke(null,
                new object[] { source, new byte[] { value, 0, 0, 255 }, 1, 1, 0, 0 });
            Assert.IsNull(Read());
            Assert.True(NeedsBuild());
            CollectionAssert.AreEqual(Build(1), Read());
            Assert.False(NeedsBuild());
            Assert.True(File.Exists(unused));
            File.WriteAllBytes(source, new byte[2]);
            Assert.IsNull(Read());
            Assert.True(NeedsBuild());
            CollectionAssert.AreEqual(Build(2), Read());
            Assert.False(NeedsBuild());
            Assert.True(File.Exists(unused));
            Cache.GetMethod("Cleanup", Static).Invoke(null, new object[] { null });
            Assert.False(File.Exists(unused));
        }
        finally
        {
            for (int i = 0; i < fields.Length; i++) fields[i].SetValue(null, original[i]);
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }
    }

    [Test]
    public void ImportBuildReturnsWhileWorkerDrains()
    {
        var draining = Cache.GetField("draining", Static);
        var original = draining.GetValue(null);
        var worker = new TaskCompletionSource<bool>();
        double time = 0;
        int completed = 0;
        try
        {
            var build = (IEnumerator)Cache.GetMethod("BuildMissing", Static).Invoke(null, new object[]
            {
                new List<string> { "ready.webp", "pending.webp" },
                new Action<int, int>((done, total) => completed = done),
                new Func<double>(() => time),
                new Func<string, byte[], int, int, Task>((path, _, _, _) =>
                    path == "ready.webp" ? Task.CompletedTask : worker.Task)
            });
            Assert.True(build.MoveNext());
            time = 20;
            Assert.True(build.MoveNext());
            Assert.AreEqual(1, completed);
            time = 49;
            Assert.True(build.MoveNext());
            time = 50;
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("build stalled.*pending.webp"));
            Assert.False(build.MoveNext());
            var pending = (Task)draining.GetValue(null);
            Assert.False(pending.IsCompleted);
            worker.SetResult(true);
            Assert.True(pending.IsCompleted);
        }
        finally
        {
            worker.TrySetResult(true);
            draining.SetValue(null, original);
        }
    }

    [Test]
    public void ImportScanHandlesStallsProgressAndFailure()
    {
        var draining = Cache.GetField("draining", Static);
        var root = Cache.GetField("root", Static);
        var disk = Cache.GetProperty("DiskAvailable", Static);
        var original = draining.GetValue(null);
        var folder = root.GetValue(null);
        var scan = Activator.CreateInstance(Scan, true);
        double time = 0;
        string report = null;
        IEnumerator Wait(Task<List<string>> task) =>
            (IEnumerator)Cache.GetMethod("WaitForScan", Static).Invoke(null, new object[]
            {
                task, scan, new Func<double>(() => time),
                new Action<string, int, int>((phase, done, total) => report = $"{phase} {done}/{total}")
            });
        bool Stopped() => (bool)Scan.GetField("stopped").GetValue(scan);
        try
        {
            root.SetValue(null, "TexCache/Cards");
            var worker = new TaskCompletionSource<List<string>>();
            var wait = Wait(worker.Task);
            Assert.True(wait.MoveNext());
            StringAssert.Contains("Waiting", report);
            time = 29;
            Scan.GetMethod("Begin").Invoke(scan, new object[] { "Checking card art cache", "stuck.webp", 2603 });
            Assert.True(wait.MoveNext());
            Assert.AreEqual("Checking card art cache 0/2603", report);
            time = 55;
            Scan.GetMethod("Advance").Invoke(scan, null);
            Assert.True(wait.MoveNext());
            Assert.AreEqual("Checking card art cache 1/2603", report);
            time = 84;
            Assert.True(wait.MoveNext());
            time = 85;
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("stalled.*Checking.*stuck.webp"));
            Assert.False(wait.MoveNext());
            Assert.True(Stopped());
            Assert.AreEqual(false, disk.GetValue(null));
            worker.SetResult(new List<string>());
            Assert.True(Stopped(), "Late completion must not resume the abandoned build.");
            Assert.AreEqual(true, disk.GetValue(null));

            scan = Activator.CreateInstance(Scan, true);
            worker = new TaskCompletionSource<List<string>>();
            wait = Wait(worker.Task);
            Assert.True(wait.MoveNext());
            worker.SetResult(new List<string> { "missing.webp" });
            time += 60;
            Assert.False(wait.MoveNext());
            Assert.False(Stopped());

            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("check failed.*scan error"));
            Assert.False(Wait(Task.FromException<List<string>>(new System.IO.IOException("scan error"))).MoveNext());
            Assert.True(Stopped());
        }
        finally
        {
            draining.SetValue(null, original);
            root.SetValue(null, folder);
        }
    }
}
