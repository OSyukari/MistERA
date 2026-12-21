using System.Diagnostics;
using UnityEngine;
using Debug = UnityEngine.Debug;

public abstract partial class scr_Menu_DuelCanvas
{
    // Define DECK_PERF in Unity's scripting defines to collect and log deck builder timings.
    // Steps faster than this are not logged. Zero logs every measured step.
    private static double builderPerfMinMs = 0;

#if DECK_PERF
    private static long BuilderClock() => Stopwatch.GetTimestamp();
#else
    private static long BuilderClock() => 0;
#endif

    // Nested steps log before the step that contains them. The frame number groups one action.
    [Conditional("DECK_PERF")]
    private static void BuilderLog(string step, long start, string detail = null, int count = -1)
    {
        double ms = (Stopwatch.GetTimestamp() - start) * 1000.0 / Stopwatch.Frequency;
        if (ms < builderPerfMinMs) return;
        string line = "[DeckPerf f" + Time.frameCount + "] " + step;
        if (!string.IsNullOrEmpty(detail)) line += " " + detail;
        line += ": " + ms.ToString("0.00") + " ms";
        if (count >= 0) line += " n=" + count;
        // No stack trace, so logging does not inflate the outer steps' timings.
        Debug.LogFormat(LogType.Log, LogOption.NoStacktrace, null, "{0}", line);
    }

    // Per-step totals inside Tile(), summed over one batch of tiles.
    // PortraitResolve, PortraitFace and PortraitHas are parts of Portrait, timed inside ShouldShowPortrait.
    private enum TileStep { Take, Actor, Art, Portrait, PortraitResolve, PortraitFace, PortraitHas, Same, View, Bind, Motion,
        Labels, TilePortrait, Async, Hover }
    private static readonly string[] TileStepNames = System.Enum.GetNames(typeof(TileStep));
    private static readonly long[] tileTicks = new long[TileStepNames.Length];
    private static readonly int[] tileHits = new int[TileStepNames.Length];
    private static int tileCalls, tileReused;

    // Adds the time since mark to the step and restarts mark.
    [Conditional("DECK_PERF")]
    private static void TileMark(ref long mark, TileStep step)
    {
        long now = Stopwatch.GetTimestamp();
        tileTicks[(int)step] += now - mark;
        tileHits[(int)step]++;
        mark = now;
    }

    [Conditional("DECK_PERF")]
    private static void ResetTileSteps()
    {
        System.Array.Clear(tileTicks, 0, tileTicks.Length);
        System.Array.Clear(tileHits, 0, tileHits.Length);
        tileCalls = tileReused = 0;
    }

    [Conditional("DECK_PERF")]
    private static void LogTileSteps(string batch)
    {
        if (tileCalls > 0)
        {
            var line = new System.Text.StringBuilder("[DeckPerf f").Append(Time.frameCount).Append("] Tile steps ")
                .Append(batch).Append(" calls=").Append(tileCalls).Append(" reused=").Append(tileReused).Append(':');
            for (int i = 0; i < tileTicks.Length; i++)
            {
                if (tileHits[i] == 0) continue;
                double ms = tileTicks[i] * 1000.0 / Stopwatch.Frequency;
                line.Append(' ').Append(TileStepNames[i]).Append('=').Append(ms.ToString("0.0")).Append("ms");
                if (tileHits[i] != tileCalls) line.Append('/').Append(tileHits[i]);
            }
            Debug.LogFormat(LogType.Log, LogOption.NoStacktrace, null, "{0}", line.ToString());
        }
        ResetTileSteps();
    }
}
