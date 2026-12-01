using GreenWave.Domain.Models;
using GreenWave.Domain.Motion;
using GreenWave.Domain.Solvers;

namespace GreenWave.Domain.Risk;

/// <param name="Scenario">Сценарий искажения расписания; null — равномерный сдвиг ±PhaseShift (<see cref="UniformShift"/>).</param>
public sealed record MonteCarloOptions(int Experiments = 1000, double PhaseShift = 3, int Seed = 1, IThreatScenario? Scenario = null);

/// <param name="Risk">Энергетические показатели и доля неожиданных красных по тем же поездкам.</param>
public sealed record MonteCarloStatistics(
    int Experiments, double PhaseShift, int Seed, int ValidExperiments, int InvalidExperiments,
    int WithStops, int OverTime, double? StopProbability, double? OverTimeProbability,
    double? MeanStops, double? MeanTime, double? Percentile95, RiskStatistics Risk);

/// <summary>
/// Проверка фиксированного маршрута при искажённом расписании (по умолчанию — независимый сдвиг фаз,
/// равномерный в [-PhaseShift, PhaseShift]). Обёртка над <see cref="RiskSimulation"/> для веб-экрана Монте-Карло.
/// </summary>
public static class MonteCarloSimulation
{
    /// <summary>Восстанавливает выбранный прогон из той же последовательности сдвигов, что и статистика.</summary>
    public static MonteCarloExperiment Replay(GreenWaveProblem problem, IReadOnlyList<double> speeds,
        MonteCarloOptions options, int experimentIndex, CancellationToken cancellationToken = default)
    {
        Validate(problem, speeds, options);
        if (experimentIndex < 0 || experimentIndex >= options.Experiments)
            throw new ArgumentException("Номер эксперимента вне диапазона.");
        var trip = RiskSimulation.Replay(problem, Plan(problem, speeds), Scenario(options),
            new RiskOptions(options.Experiments, options.Seed), experimentIndex, cancellationToken: cancellationToken);
        return new(trip.Actual, trip.Infeasible ? null : trip.Fact, trip.InfeasibleSegment);
    }

    private static void Validate(GreenWaveProblem problem, IReadOnlyList<double> speeds, MonteCarloOptions options)
    {
        problem.Validate();
        if (options.Experiments < 1 || options.Experiments > 100000)
            throw new ArgumentException("Количество экспериментов должно быть целым числом от 1 до 100000.");
        if (!double.IsFinite(options.PhaseShift) || options.PhaseShift < 0 || options.PhaseShift > 60)
            throw new ArgumentException("Сдвиг фаз должен быть от 0 до 60 секунд.");
        if (speeds.Count != problem.Road.Segments.Length || speeds.Any(v =>
            !double.IsFinite(v) || v < problem.Limits.MinSpeed || v > problem.Limits.MaxSpeed))
            throw new ArgumentException("Некорректные скорости исходного маршрута.");
    }

    private static IThreatScenario Scenario(MonteCarloOptions options) => options.Scenario ?? new UniformShift(options.PhaseShift);

    /// <summary>Исходный маршрут как план: проезд заявленного расписания с заданными скоростями.</summary>
    private static RouteResult Plan(GreenWaveProblem problem, IReadOnlyList<double> speeds)
        => new MotionModel(problem).DriveRoute(speeds);

    public static MonteCarloStatistics Run(GreenWaveProblem problem, IReadOnlyList<double> speeds,
        MonteCarloOptions options, CancellationToken cancellationToken = default, List<MonteCarloSummary>? summaries = null)
    {
        Validate(problem, speeds, options);
        var trips = RiskSimulation.Run(problem, Plan(problem, speeds), Scenario(options),
            new RiskOptions(options.Experiments, options.Seed), cancellationToken: cancellationToken);

        // Поездки с нехваткой длины в статистику времени и остановок не входят.
        summaries?.AddRange(trips.Select(t => t.Infeasible
            ? new MonteCarloSummary(t.Number, null, null, false, false, t.InfeasibleSegment)
            : new MonteCarloSummary(t.Number, t.Fact.Stops, t.TimeFact, t.NewStop, t.Late, null)));
        var valid = trips.Where(t => !t.Infeasible).ToArray();
        var times = valid.Select(t => t.TimeFact).Order().ToArray();
        int count = valid.Length, withStops = valid.Count(t => t.Fact.Stops > 0), overTime = valid.Count(t => t.Late);
        return new(options.Experiments, options.PhaseShift, options.Seed, count, trips.Count - count, withStops, overTime,
            count == 0 ? null : (double)withStops / count,
            count == 0 ? null : (double)overTime / count,
            count == 0 ? null : (double)valid.Sum(t => t.Fact.Stops) / count,
            count == 0 ? null : times.Average(),
            RiskStatistics.Percentile(times, 0.95),
            RiskStatistics.From(trips));
    }
}

public sealed record MonteCarloExperiment(GreenWaveProblem Problem, RouteResult? Route, int? InvalidSegment);

public sealed record MonteCarloSummary(int Number, int? Stops, double? Time, bool NewStops, bool OverTime, int? InvalidSegment);
