using GreenWave.Domain;
using GreenWave.Domain.Models;

namespace GreenWave.Experiments.Common;

/// <summary>Задачи, общие для нескольких экспериментов.</summary>
public static class Problems
{
    /// <summary>Задача 8.1 из формализации: <see cref="Samples.TestProblem1"/> с Tmax = 125 с.</summary>
    public static GreenWaveProblem Problem81(double safetyMargin = 0) => Samples.TestProblem1() with
    {
        Limits = Samples.TestProblem1().Limits with { MaxTime = 125 },
        SafetyMargin = safetyMargin,
    };

    public static double Kmh(double metersPerSecond) => metersPerSecond * 3.6;
}
