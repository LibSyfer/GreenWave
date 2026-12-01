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

        // Общий прогрев процесса, как в sensitivity: без него первый замер (ДП) заметно медленнее тех же настроек там.
        Timing.Median(() => new DynamicProgrammingSolver(new DpOptions(step, TimeStep)).Solve(model), _repeats);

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
        int maxBestGeneration = 0; // по зёрнам, показанным на графике сходимости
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
                maxBestGeneration = Math.Max(maxBestGeneration, bestGeneration ?? best.Length - 1);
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
        ConvergenceChart(series, maxBestGeneration, dp.Energy / 1000, Path.Combine(figures, "ga_convergence.png"));

        Console.WriteLine($"  CSV: {Paths.Relative(results)}");
        Console.WriteLine($"  графики: {Paths.Relative(figures)}");
    }

    /// <summary>Путь–время: сигналы светофоров на их координатах, траектории ДП и базовой стратегии, остановки базовой стратегии.</summary>
    private static void TimeDistanceChart(GreenWaveProblem problem, RouteResult dp, RouteResult baseline, string path)
    {
        var plot = Charts.Create("Задача 8.1: путь–время", "Время, с", "Путь, м");
        var dpTrajectory = Trajectory.Build(problem, dp.Segments);
        var baselineTrajectory = Trajectory.Build(problem, baseline.Segments);
        double tMax = Math.Ceiling(Math.Max(dp.Time, baseline.Time) / 10) * 10 + 10;

        double distance = 0;
        int lightNumber = 0;
        var stopLines = new double[problem.Road.Segments.Length];
        for (int i = 0; i < problem.Road.Segments.Length; i++)
        {
            var segment = problem.Road.Segments[i];
            distance += segment.Length;
            stopLines[i] = distance;
            if (segment.Light is not { } light) continue;

            lightNumber++;
            Charts.Signal(plot, 0, tMax, distance, green: false, lightNumber == 1 ? "Красный" : null);
            bool first = lightNumber == 1;
            foreach (var (start, end) in GreenIntervals(light, tMax))
            {
                Charts.Signal(plot, start, end, distance, green: true, first ? "Зелёный" : null);
                first = false;
            }
            Charts.LabelLeftOf(plot, tMax, distance, $"Св. {lightNumber}");
        }

        Charts.Line(plot, baselineTrajectory.Select(p => p.Time).ToArray(), baselineTrajectory.Select(p => p.Distance).ToArray(),
            Charts.Baseline, $"Базовая стратегия: {baseline.Energy / 1000:F2} кДж, {baseline.Time:F1} с");
        Charts.Line(plot, dpTrajectory.Select(p => p.Time).ToArray(), dpTrajectory.Select(p => p.Distance).ToArray(),
            Charts.Dp, $"ДП: {dp.Energy / 1000:F2} кДж, {dp.Time:F1} с");

        // Остановка — у стоп-линии в момент окончания торможения (SegmentResult.ArrivalTime).
        bool stopInLegend = false;
        for (int i = 0; i < baseline.Segments.Length; i++)
        {
            if (!baseline.Segments[i].Stopped) continue;
            Charts.StopMarker(plot, baseline.Segments[i].ArrivalTime, stopLines[i], stopInLegend ? null : "Остановка базовой стратегии");
            stopInLegend = true;
        }

        plot.Axes.SetLimits(0, tMax, 0, distance + 50);
        Charts.LegendOutside(plot);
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

    /// <summary>
    /// Лучшая энергия среди допустимых особей по поколениям и оптимум ДП. Ось X — до max(best_generation) + 10
    /// по показанным зёрнам, но не меньше 20 поколений.
    /// </summary>
    private static void ConvergenceChart(List<(int Seed, double[] Generations, double[] EnergyKj)> series,
        int maxBestGeneration, double dpEnergyKj, string path)
    {
        var plot = Charts.Create("Сходимость ГА на задаче 8.1", "Поколение", "Лучшая E допустимых особей, кДж");
        for (int i = 0; i < series.Count; i++)
            Charts.Line(plot, series[i].Generations, series[i].EnergyKj, Charts.Series(i), $"ГА, зерно {series[i].Seed}");
        Charts.ReferenceLine(plot, dpEnergyKj, $"Оптимум ДП: {dpEnergyKj:F2} кДж");
        plot.Axes.SetLimitsX(0, Math.Max(20, maxBestGeneration + 10));
        Charts.Legend(plot, Alignment.UpperRight);
        Charts.Save(plot, path);
    }
}
