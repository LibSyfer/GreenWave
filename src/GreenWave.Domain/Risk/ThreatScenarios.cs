using GreenWave.Domain.Entities;
using GreenWave.Domain.Models;

namespace GreenWave.Domain.Risk;

/// <summary>
/// Сценарий угрозы: как реальное расписание светофоров отличается от заявленного, полученного системой.
/// Меняются только сдвиги фаз (Offset); циклы и длительности зелёного остаются прежними.
/// </summary>
public interface IThreatScenario
{
    /// <summary>
    /// Реальное расписание для одной поездки. Все случайные числа берутся только из <paramref name="random"/> —
    /// так одно зерно даёт одинаковые искажения независимо от плана и настроек планировщика.
    /// </summary>
    GreenWaveProblem Distort(GreenWaveProblem declared, Random random);
}

/// <summary>Рассинхронизация часов (сбой): φᵢ + N(0, σ) у каждого светофора независимо.</summary>
public sealed record ClockNoise(double Sigma = 1) : IThreatScenario
{
    public GreenWaveProblem Distort(GreenWaveProblem declared, Random random)
    {
        Scenarios.Require(double.IsFinite(Sigma) && Sigma >= 0, "σ должна быть неотрицательной.");
        return Scenarios.WithOffsets(declared, light => light.Offset + Sigma * Scenarios.NextGaussian(random));
    }
}

/// <summary>Подмена расписания (атака): у одного случайного светофора φ ± U[a, b], знак случайный.</summary>
public sealed record PhaseSpoofing(double MinShift = 3, double MaxShift = 10) : IThreatScenario
{
    public GreenWaveProblem Distort(GreenWaveProblem declared, Random random)
    {
        Scenarios.Require(double.IsFinite(MaxShift) && MinShift >= 0 && MinShift <= MaxShift,
            "Границы подмены должны удовлетворять 0 ≤ a ≤ b.");
        int lights = declared.Road.Segments.Count(s => s.Light is not null);
        int target = random.Next(lights);
        double sign = random.Next(2) == 0 ? -1 : 1;
        double shift = sign * (MinShift + (MaxShift - MinShift) * random.NextDouble());
        int index = 0;
        return Scenarios.WithOffsets(declared, light => index++ == target ? light.Offset + shift : light.Offset);
    }
}

/// <summary>Устаревшие данные: у каждого светофора φ ~ U[0, C), заявленный сдвиг ни о чём не говорит.</summary>
public sealed record StaleData : IThreatScenario
{
    public GreenWaveProblem Distort(GreenWaveProblem declared, Random random)
        => Scenarios.WithOffsets(declared, light => light.CycleDuration * random.NextDouble());
}

/// <summary>Сценарий веб-экрана Монте-Карло: φᵢ + U[−s, s] у каждого светофора независимо.</summary>
public sealed record UniformShift(double MaxShift = 3) : IThreatScenario
{
    public GreenWaveProblem Distort(GreenWaveProblem declared, Random random)
    {
        Scenarios.Require(double.IsFinite(MaxShift) && MaxShift >= 0, "Сдвиг должен быть неотрицательным.");
        return Scenarios.WithOffsets(declared, light => light.Offset + (2 * random.NextDouble() - 1) * MaxShift);
    }
}

internal static class Scenarios
{
    /// <summary>Копия задачи с новыми сдвигами; <paramref name="offset"/> вызывается по светофорам в порядке участков.</summary>
    public static GreenWaveProblem WithOffsets(GreenWaveProblem problem, Func<TrafficLight, double> offset)
        => problem with { Road = new Road(problem.Road.Segments.Select(s => s.Light is null ? s : s with
        {
            Light = s.Light with { Offset = offset(s.Light) },
        }).ToArray()) };

    /// <summary>Стандартное нормальное число (преобразование Бокса — Мюллера).</summary>
    public static double NextGaussian(Random random)
    {
        double u1 = 1 - random.NextDouble(); // (0, 1], чтобы не брать логарифм нуля
        double u2 = random.NextDouble();
        return Math.Sqrt(-2 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2);
    }

    public static void Require(bool condition, string message)
    {
        if (!condition) throw new ArgumentException(message);
    }
}
