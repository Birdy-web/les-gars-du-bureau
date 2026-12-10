using System.Diagnostics;
using System.Text;

namespace Ouvrier;

/// <summary>
/// Chronométrage par poste de la boucle d'animation (actif seulement avec --trace) :
/// toutes les 10 s, un résumé « qui a mangé le CPU » est écrit dans le journal.
/// </summary>
static class Prof
{
    public static bool On;
    static readonly Dictionary<string, (double Sum, double Max, int N)> d = new();
    static long winStart = Stopwatch.GetTimestamp();
    static int frames;
    static double worstFrame;
    static long gcAlloc0 = GC.GetTotalAllocatedBytes();
    static int gc0 = GC.CollectionCount(0), gc1 = GC.CollectionCount(1), gc2 = GC.CollectionCount(2);
    static TimeSpan pause0 = GC.GetTotalPauseDuration();
    static readonly List<string> samples = new();

    public static long Start() => On ? Stopwatch.GetTimestamp() : 0;

    static double Ms(long t0) => (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;

    public static void Stop(string key, long t0)
    {
        if (!On) return;
        double ms = Ms(t0);
        var v = d.GetValueOrDefault(key);
        d[key] = (v.Sum + ms, Math.Max(v.Max, ms), v.N + 1);
    }

    /// <summary>Fin d'une image : durée totale, et de temps en temps un échantillon de ce que fait l'équipe.</summary>
    public static void Frame(long t0, Func<string> what)
    {
        if (!On) return;
        double ms = Ms(t0);
        frames++;
        worstFrame = Math.Max(worstFrame, ms);
        if (ms > 12) samples.Add($"{ms:0}ms[{what()}]");
    }

    /// <summary>Résumé des 10 dernières secondes (null s'il est trop tôt).</summary>
    public static string Report()
    {
        if (!On) return null;
        double secs = (Stopwatch.GetTimestamp() - winStart) / (double)Stopwatch.Frequency;
        if (secs < 10) return null;
        var sb = new StringBuilder();
        long alloc = GC.GetTotalAllocatedBytes();
        var pause = GC.GetTotalPauseDuration();
        sb.Append($"PROF {secs:0}s: {frames / secs:0} img/s, pire image {worstFrame:0.0} ms, ");
        sb.Append($"alloc {(alloc - gcAlloc0) / secs / 1e6:0.0} Mo/s, GC {GC.CollectionCount(0) - gc0}/{GC.CollectionCount(1) - gc1}/{GC.CollectionCount(2) - gc2} (pause {(pause - pause0).TotalMilliseconds:0} ms)\n");
        foreach (var (k, v) in d.OrderByDescending(kv => kv.Value.Sum))
        {
            double pct = v.Sum / secs / 10; // ms par seconde / 10 = % d'un cœur
            if (pct < 0.05) continue;
            sb.Append($"    {k,-34} {pct,5:0.0} %   moy {v.Sum / Math.Max(1, v.N):0.00} ms  max {v.Max:0.0} ms  x{v.N}\n");
        }
        if (samples.Count > 0) sb.Append("    images > 12 ms : " + string.Join("  ", samples.Take(12)) + (samples.Count > 12 ? $"  … (+{samples.Count - 12})" : "") + "\n");
        d.Clear(); samples.Clear();
        frames = 0; worstFrame = 0;
        winStart = Stopwatch.GetTimestamp();
        gcAlloc0 = alloc; pause0 = pause;
        gc0 = GC.CollectionCount(0); gc1 = GC.CollectionCount(1); gc2 = GC.CollectionCount(2);
        return sb.ToString().TrimEnd();
    }
}
