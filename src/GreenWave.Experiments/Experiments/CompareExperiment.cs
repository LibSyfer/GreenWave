using GreenWave.Domain.Entities;
using GreenWave.Domain.Models;
using GreenWave.Domain.Motion;
using GreenWave.Domain.Risk;
using GreenWave.Domain.Solvers;
using GreenWave.Experiments.Common;
using ScottPlot;

namespace GreenWave.Experiments.Experiments;

/// <summary>
/// Сравнение методов на задаче 8.1: ДП, полный перебор, базовая стратегия и 20 запусков ГА;
/// графики «путь–время» и сходимость ГА.
/// </summary>
public sealed class CompareExperiment(bool quick)
{
    private const string Name = "compare";
    private const double SpeedStepKmh = 2;
    private const double TimeStep = 0.1;
    private const double EnergyTolerance = 1e-6; // Дж: «ГА нашёл оптимум ДП»

    // Зёрна ГА: 1…20 (в быстром режиме 1…5); на графике сходимости — первые 5.
    private readonly int[] _gaSeeds = Enumerable.Range(1, quick ? 5 : 20).ToArray();
    private const int ConvergenceSeeds = 5;
    private readonly int _repeats = quick ? 1 : 5;

    public void Run()
    {
        var problem = Problems.Problem81();
        var model = new MotionModel(problem);
        double step = SpeedStepKmh / 3.6;

        Console.WriteLine($"[{Name}] задача 8.1, Tmax = {problem.Limits.MaxTime} с, δ = {problem.SafetyMargin}, Δv = {SpeedStepKmh} км/ч, Δt = {TimeStep} с");

        var (dp, dpMs) = Timing.Median(() => new DynamicProgrammingSolver(new DpOptions(step, TimeStep)).Solve(model), _repeats);
        var (bruteForce, bruteForceMs) = Timing.Median(() => new BruteForceSolver(step).Solve(model), _repeats);
        var (baseline, baselineMs) = Timing.Median(() => RiskSimulation.Baseline(problem), _repeats);
        if (dp is null)
            throw new InvalidOperationException("ДП не нашёл план на задаче 8.1.");

        var methods = new CsvTable("method", "found", "energy_kj", "time_s", "stops", "speeds_kmh", "runtime_ms");
        foreach (var (method, route, ms) in new[] { ("dp", dp, dpMs), ("bruteforce", bruteForce, bruteForceMs), ("baseline", baseline, baselineMs) })
        {
            methods.Add(method, route is not null, route?.Energy / 1000, route?.Time, route?.Stops,
                route is null ? null : string.Join(" ", route.Speeds.Select(v => Problems.Kmh(v).ToString("0.##", System.Globalization.CultureInfo.InvariantCulture))),
                ms);
            Console.WriteLine($"  {method,-10} E = {route?.Energy / 1000,8:F2} кДж  T = {route?.Time,7:F2} с  остановок {route?.Stops}  расчёт {ms,9:F3} мс");
        }

        var runs = new CsvTable("seed", "found", "energy_kj", "time_s", "matches_dp", "best_generation", "runtime_ms");
        var convergence = new CsvTable("seed", "generation", "best_energy_kj");
        var series = new List<(int Seed, double[] Generations, double[] EnergyKj)>();
        var found = new List<double>();
        int matches = 0;
        foreach (int seed in _gaSeeds)
        {
            var options = new GaOptions(step, Seed: seed);
            var (route, ms) = Timing.Median(() => new GeneticSolver(options).Solve(model), _repeats);
            var trace = new GeneticSolver(options).SolveTraced(model).Trace;

            // Лучшая энергия среди допустимых особей каждого поколения; null — допустимых нет.
            var best = trace.Generations
                .Select(g => g.Population.Where(x => x.Feasible).Select(x => (double?)x.Energy).Min())
                .ToArray();
            bool match = route is not null && Math.Abs(route.Energy - dp.Energy) <= EnergyTolerance;
            int? bestGeneration = route is null ? null
                : Array.FindIndex(best, e => e is not null && Math.Abs(e.Value - route.Energy) <= EnergyTolerance);
            runs.Add(seed, route is not null, route?.Energy / 1000, route?.Time, match, bestGeneration, ms);
            if (route is not null) found.Add(route.Energy);
            if (match) matches++;

            if (seed <= ConvergenceSeeds)
            {
                var points = best.Select((e, g) => (Generation: g, Energy: e)).Where(p => p.Energy is not null).ToArray();
                foreach (var p in points) convergence.Add(seed, p.Generation, p.Energy!.Value / 1000);
                series.Add((seed, points.Select(p => (double)p.Generation).ToArray(), points.Select(p => p.Energy!.Value / 1000).ToArray()));
            }
        }

        var summary = new CsvTable("runs", "found_runs", "success_rate", "best_energy_kj", "mean_energy_kj", "worst_energy_kj", "dp_energy_kj");
        summary.Add(_gaSeeds.Length, found.Count, (double)matches / _gaSeeds.Length,
            found.Count == 0 ? null : found.Min() / 1000, found.Count == 0 ? null : found.Average() / 1000,
            found.Count == 0 ? null : found.Max() / 1000, dp.Energy / 1000);
        Console.WriteLine($"  ГА: {_gaSeeds.Length} запусков, оптимум ДП найден в {matches} ({100.0 * matches / _gaSeeds.Length:F0} %), " +
            $"E лучшая/средняя/худшая = {found.Min() / 1000:F2} / {found.Average() / 1000:F2} / {found.Max() / 1000:F2} кДж");

        string results = Paths.Results(Name);
        methods.Save(Path.Combine(results, "methods.csv"));
        runs.Save(Path.Combine(results, "ga_runs.csv"));
        summary.Save(Path.Combine(results, "ga_summary.csv"));
        convergence.Save(Path.Combine(results, "ga_convergence.csv"));

        string figures = Paths.Figures(Name);
        TimeDistanceChart(problem, dp, baseline, Path.Combine(figures, "time_distance.png"));
        ConvergenceChart(series, dp.Energy / 1000, Path.Combine(figures, "ga_convergence.png"));

        Console.WriteLine($"  CSV: {Paths.Relative(results)}");
        Console.WriteLine($"  графики: {Paths.Relative(figures)}");
    }

    /// <summary>Путь–время: полосы зелёного на координатах светофоров, траектории ДП и базовой стратегии.</summary>
    private static void TimeDistanceChart(GreenWaveProblem problem, RouteResult dp, RouteResult baseline, string path)
    {
        var plot = Charts.Create("Задача 8.1: путь–время", "Время, с", "Путь, м");
        var dpTrajectory = Trajectory.Build(problem, dp.Segments);
        var baselineTrajectory = Trajectory.Build(problem, baseline.Segments);
        double tMax = Math.Ceiling(Math.Max(dp.Time, baseline.Time) / 10) * 10 + 10;

        double distance = 0;
        bool greenInLegend = false;
        foreach (var segment in problem.Road.Segments)
        {
            distance += segment.Length;
            if (segment.Light is not { } light) continue;

            var red = plot.Add.Line(0, distance, tMax, distance);
            red.LineWidth = 2;
            red.Color = Colors.Red.WithAlpha(0.6);
            foreach (var (start, end) in GreenIntervals(light, tMax))
            {
                var green = plot.Add.Line(start, distance, end, distance);
                green.LineWidth = 7;
                green.Color = Colors.Green;
                if (!greenInLegend) { green.LegendText = "Зелёный"; greenInLegend = true; }
            }
        }

        var baselineLine = plot.Add.ScatterLine(baselineTrajectory.Select(p => p.Time).ToArray(), baselineTrajectory.Select(p => p.Distance).ToArray());
        baselineLine.LegendText = $"Базовая стратегия: {baseline.Energy / 1000:F2} кДж, {baseline.Time:F1} с";
        baselineLine.LineWidth = 2;
        baselineLine.LinePattern = LinePattern.Dashed;
        baselineLine.Color = Colors.DimGray;

        var dpLine = plot.Add.ScatterLine(dpTrajectory.Select(p => p.Time).ToArray(), dpTrajectory.Select(p => p.Distance).ToArray());
        dpLine.LegendText = $"ДП: {dp.Energy / 1000:F2} кДж, {dp.Time:F1} с";
        dpLine.LineWidth = 2.5f;
        dpLine.Color = Colors.Blue;

        plot.Axes.SetLimits(0, tMax, 0, distance + 50);
        plot.ShowLegend(Alignment.LowerRight);
        Charts.Save(plot, path);
    }

    /// <summary>Интервалы зелёного [φ + kC, φ + kC + g], обрезанные по [0, tMax].</summary>
    private static IEnumerable<(double Start, double End)> GreenIntervals(TrafficLight light, double tMax)
    {
        for (double start = light.Offset - Math.Ceiling(light.Offset / light.CycleDuration) * light.CycleDuration;
             start < tMax; start += light.CycleDuration)
        {
            double from = Math.Max(0, start), to = Math.Min(tMax, start + light.GreenDuration);
            if (to > from) yield return (from, to);
        }
    }

    /// <summary>Лучшая энергия среди допустимых особей по поколениям и оптимум ДП.</summary>
    private static void ConvergenceChart(List<(int Seed, double[] Generations, double[] EnergyKj)> series, double dpEnergyKj, string path)
    {
        var plot = Charts.Create("Сходимость ГА на задаче 8.1", "Поколение", "Лучшая E допустимых особей, кДж");
        foreach (var (seed, generations, energy) in series)
        {
            var line = plot.Add.ScatterLine(generations, energy);
            line.LegendText = $"ГА, зерно {seed}";
            line.LineWidth = 2;
        }
        var optimum = plot.Add.HorizontalLine(dpEnergyKj);
        optimum.LegendText = $"Оптимум ДП: {dpEnergyKj:F2} кДж";
        optimum.LinePattern = LinePattern.Dashed;
        optimum.LineWidth = 2;
        optimum.Color = Colors.Black;
        plot.Axes.SetLimitsX(0, series.Max(x => x.Generations[^1]));
        plot.ShowLegend(Alignment.UpperRight);
        Charts.Save(plot, path);
    }
}
