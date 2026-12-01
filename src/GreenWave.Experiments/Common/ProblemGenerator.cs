using GreenWave.Domain;
using GreenWave.Domain.Entities;
using GreenWave.Domain.Models;
using GreenWave.Domain.Risk;

namespace GreenWave.Experiments.Common;

/// <summary>
/// Случайные задачи для эксперимента scale. Все величины — целые, чтобы задачи было удобно читать.
/// Tmax = ⌈1,1 · время базовой стратегии⌉: базовая стратегия укладывается в срок, поэтому допустимый план
/// гарантированно существует, а запас 10 % оставляет планировщику свободу замедлиться.
/// </summary>
public static class ProblemGenerator
{
    private const double MinSpeedKmh = 20;
    private const double MaxSpeedKmh = 60;
    private const double TimeReserve = 1.1; // запас по времени относительно базовой стратегии

    /// <param name="lights">Число светофоров n; участков n + 1, последний — без светофора.</param>
    /// <param name="seed">Зерно генератора: одно зерно — одна и та же задача.</param>
    public static GreenWaveProblem Generate(int lights, int seed)
    {
        var random = new Random(seed);
        var segments = new Segment[lights + 1];
        for (int i = 0; i < lights; i++)
        {
            int length = random.Next(200, 601);           // м, U[200, 600]
            int cycle = random.Next(60, 91);              // с, U[60, 90]
            int green = Math.Min(random.Next(25, 46), cycle - 5); // с, U[25, 45], но не больше C − 5
            int offset = random.Next(0, cycle);           // с, U[0, C)
            segments[i] = new Segment(length, new TrafficLight(cycle, offset, green));
        }
        segments[lights] = new Segment(random.Next(200, 601), null);

        var problem = new GreenWaveProblem(
            Road: new Road(segments),
            Vehicle: Samples.TestProblem1().Vehicle,
            Limits: new Limits(MinSpeedKmh / 3.6, MaxSpeedKmh / 3.6, MaxTime: double.MaxValue),
            InitialSpeed: 0,
            SafetyMargin: 0);
        // Без запаса (Tmax ≈ время базовой стратегии) ограничение неестественно жёсткое: если базовая стратегия
        // едет без остановок, любой план медленнее vmax опаздывает, и экономить нечего.
        double baselineTime = RiskSimulation.Baseline(problem).Time;
        return problem with { Limits = problem.Limits with { MaxTime = Math.Ceiling(TimeReserve * baselineTime) } };
    }
}
