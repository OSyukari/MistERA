using System;
using System.Collections;
using System.Collections.Generic;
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
    public void StartupBuildReleasesLoadingWhileWorkerDrains()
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
    public void StartupScanHandlesStallsProgressAndFailure()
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
            Scan.GetMethod("Begin").Invoke(scan, new object[] { "Cleaning card art cache", "stuck.texcache", 2603 });
            Assert.True(wait.MoveNext());
            Assert.AreEqual("Cleaning card art cache 0/2603", report);
            time = 55;
            Scan.GetMethod("Advance").Invoke(scan, null);
            Assert.True(wait.MoveNext());
            Assert.AreEqual("Cleaning card art cache 1/2603", report);
            time = 84;
            Assert.True(wait.MoveNext());
            time = 85;
            LogAssert.Expect(LogType.Warning, new System.Text.RegularExpressions.Regex("stalled.*Cleaning.*stuck.texcache"));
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
