using System.Diagnostics;

namespace GreenWave.Experiments.Common;

/// <summary>Замер времени расчёта: один прогон на прогрев, затем медиана нескольких прогонов.</summary>
public static class Timing
{
    /// <returns>Результат последнего прогона и медиана времени, мс.</returns>
    public static (T Result, double Ms) Median<T>(Func<T> action, int repeats = 5)
    {
        var result = action(); // прогрев: JIT и кэши
        // Мусор от предыдущих расчётов (например, трассы ДП) не должен собираться посреди замеров.
        GC.Collect();
        GC.WaitForPendingFinalizers();
        var times = new double[repeats];
        for (int i = 0; i < repeats; i++)
        {
            var sw = Stopwatch.StartNew();
            result = action();
            times[i] = sw.Elapsed.TotalMilliseconds;
        }
        Array.Sort(times);
        double median = repeats % 2 == 1 ? times[repeats / 2] : (times[repeats / 2 - 1] + times[repeats / 2]) / 2;
        return (result, median);
    }
}
