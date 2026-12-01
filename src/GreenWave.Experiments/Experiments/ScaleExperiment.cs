using System.Diagnostics;
using System.Text.Json;
using GreenWave.Domain.Motion;
using GreenWave.Domain.Risk;
using GreenWave.Domain.Solvers;
using GreenWave.Experiments.Common;
using ScottPlot;

namespace GreenWave.Experiments.Experiments;

/// <summary>
/// Рост трудоёмкости методов с числом светофоров n на случайных задачах (<see cref="ProblemGenerator"/>):
/// время ДП, ГА и полного перебора, экономия ДП относительно базовой стратегии, отставание ГА от ДП.
/// </summary>
public sealed class ScaleExperiment(bool quick)
{
    private const string Name = "scale";
    private const double SpeedStepKmh = 2;
    private const double TimeStep = 0.1;
    private const double MaxBruteForceRoutes = 5e6;
    private const int GaSeed = 1;

    // ГА с увеличенным бюджетом: популяция 200, 500 поколений (по умолчанию — 60 и 100).
    private const int GaBigPopulation = 200;
    private const int GaBigGenerations = 500;

    // Зерно задачи (n, k) = GeneratorSeed + 100·n + k: любую задачу можно получить отдельно.
    private const int GeneratorSeed = 4000;

    private readonly int[] _lights = quick ? [2, 4, 6, 8] : [2, 4, 6, 8, 10, 12, 14, 16, 18, 20];
    private readonly int _problemsPerN = quick ? 3 : 10;
    private readonly int _repeats = quick ? 1 : 5;

    /// <summary>Запуск ГА на одной задаче: время (мс), энергия (Дж; null — допустимый план не найден), отставание от ДП (%).</summary>
    private sealed record GaRun(double Ms, double? Energy, double? GapPct);

    private sealed record Row(int N, int K, double DpMs, double? DpEnergy, int DpMaxStates, GaRun Ga, GaRun GaBig,
        double? BruteForceMs, double? BruteForceEnergy, double BaselineEnergy, double? SavingsPct);

    public void Run()
    {
        var total = Stopwatch.StartNew();
        double step = SpeedStepKmh / 3.6;
        string results = Paths.Results(Name);
        string problemsDir = Directory.CreateDirectory(Path.Combine(results, "problems")).FullName;
        var json = new JsonSerializerOptions(JsonSerializerDefaults.Web) { WriteIndented = true }; // как в API

        Console.WriteLine($"[{Name}] n = {string.Join(", ", _lights)}; по {_problemsPerN} задач; Δv = {SpeedStepKmh} км/ч, Δt = {TimeStep} с");

        var runs = new CsvTable("n", "problem", "seed", "tmax_s", "baseline_energy_kj", "dp_found", "dp_energy_kj", "dp_runtime_ms",
            "dp_max_layer_states", "ga_found", "ga_energy_kj", "ga_runtime_ms", "ga_gap_pct",
            "ga_big_found", "ga_big_energy_kj", "ga_big_runtime_ms", "ga_big_gap_pct",
            "bf_routes", "bf_energy_kj", "bf_runtime_ms", "savings_pct");
        var rows = new List<Row>();
        foreach (int n in _lights)
        {
            for (int k = 0; k < _problemsPerN; k++)
            {
                int seed = GeneratorSeed + 100 * n + k;
                var problem = ProblemGenerator.Generate(n, seed);
                File.WriteAllText(Path.Combine(problemsDir, $"n{n:00}_{k:00}.json"), JsonSerializer.Serialize(problem, json));
                var model = new MotionModel(problem);
                var speedCount = problem.Limits.SpeedGrid(step).Length;

                var dpSolver = new DynamicProgrammingSolver(new DpOptions(step, TimeStep));
                var (dp, dpMs) = Timing.Median(() => dpSolver.Solve(model), _repeats);
                // Число состояний в слое есть только в трассе ДП: допустимые кандидаты, ставшие лучшими в ячейке.
                int maxStates = dpSolver.SolveTraced(model).Trace.Layers
                    .Max(l => l.Candidates.Count(c => c.Status == DpCandidateStatus.Accepted));

                GaRun RunGa(GaOptions options)
                {
                    var (route, ms) = Timing.Median(() => new GeneticSolver(options).Solve(model), _repeats);
                    return new(ms, route?.Energy, dp is null || route is null ? null : (route.Energy - dp.Energy) / dp.Energy * 100);
                }
                var ga = RunGa(new GaOptions(step, Seed: GaSeed));
                var gaBig = RunGa(new GaOptions(step, GaBigPopulation, GaBigGenerations, Seed: GaSeed));

                double routes = Math.Pow(speedCount, n + 1);
                RouteResult? bruteForce = null;
                double? bruteForceMs = null;
                if (routes <= MaxBruteForceRoutes)
                    (bruteForce, bruteForceMs) = Timing.Median(() => new BruteForceSolver(step).Solve(model), _repeats);

                var baseline = RiskSimulation.Baseline(problem);
                double? savings = dp is null ? null : (baseline.Energy - dp.Energy) / baseline.Energy * 100;

                runs.Add(n, k, seed, problem.Limits.MaxTime, baseline.Energy / 1000, dp is not null, dp?.Energy / 1000, dpMs,
                    maxStates, ga.Energy is not null, ga.Energy / 1000, ga.Ms, ga.GapPct,
                    gaBig.Energy is not null, gaBig.Energy / 1000, gaBig.Ms, gaBig.GapPct,
                    routes, bruteForce?.Energy / 1000, bruteForceMs, savings);
                rows.Add(new(n, k, dpMs, dp?.Energy, maxStates, ga, gaBig, bruteForceMs, bruteForce?.Energy, baseline.Energy, savings));
            }

            var byN = rows.Where(r => r.N == n).ToArray();
            Console.WriteLine($"  n = {n,2}: медиана ДП {Stats.Median(byN.Select(r => r.DpMs)),8:F1} мс, " +
                $"ГА {Stats.Median(byN.Select(r => r.Ga.Ms)),6:F1} мс, ГА-200×500 {Stats.Median(byN.Select(r => r.GaBig.Ms)),7:F1} мс, " +
                $"перебор {(byN.Any(r => r.BruteForceMs is not null) ? $"{Stats.Median(byN.Select(r => r.BruteForceMs!.Value)):F1} мс" : "—")}, " +
                $"экономия {Stats.Median(byN.Select(r => r.SavingsPct ?? double.NaN)):F1} %   [{total.Elapsed.TotalSeconds:F0} с]");
        }

        var summary = new CsvTable("n", "problems", "dp_runtime_ms_median", "ga_runtime_ms_median", "ga_big_runtime_ms_median",
            "bf_runtime_ms_median", "dp_max_layer_states_median", "savings_pct_median", "savings_pct_min", "savings_pct_max",
            "ga_found_share", "ga_gap_pct_median", "ga_gap_pct_max", "ga_optimal_share",
            "ga_big_found_share", "ga_big_gap_pct_median", "ga_big_gap_pct_max", "ga_big_optimal_share", "bf_matches_dp_share");
        foreach (var group in rows.GroupBy(r => r.N))
        {
            var g = group.ToArray();
            var savings = g.Where(r => r.SavingsPct is not null).Select(r => r.SavingsPct!.Value).ToArray();
            var withBruteForce = g.Where(r => r.BruteForceEnergy is not null && r.DpEnergy is not null).ToArray();
            var ga = GaSummary(g.Select(r => r.Ga).ToArray());
            var gaBig = GaSummary(g.Select(r => r.GaBig).ToArray());
            summary.Add(group.Key, g.Length,
                Stats.Median(g.Select(r => r.DpMs)), Stats.Median(g.Select(r => r.Ga.Ms)), Stats.Median(g.Select(r => r.GaBig.Ms)),
                Stats.Median(g.Where(r => r.BruteForceMs is not null).Select(r => r.BruteForceMs!.Value)),
                Stats.Median(g.Select(r => (double)r.DpMaxStates)),
                Stats.Median(savings), savings.Length == 0 ? null : savings.Min(), savings.Length == 0 ? null : savings.Max(),
                ga.FoundShare, ga.GapMedian, ga.GapMax, ga.OptimalShare,
                gaBig.FoundShare, gaBig.GapMedian, gaBig.GapMax, gaBig.OptimalShare,
                withBruteForce.Length == 0 ? null
                    : (double)withBruteForce.Count(r => Math.Abs(r.BruteForceEnergy!.Value - r.DpEnergy!.Value) <= 1e-6) / withBruteForce.Length);
        }

        // Степенная оценка роста времени t ~ n^p: наклон p прямой log t от log n по медианам.
        var fit = new CsvTable("method", "exponent");
        foreach (var (method, ms) in new (string, Func<Row, double>)[] { ("dp", r => r.DpMs), ("ga", r => r.Ga.Ms), ("ga_big", r => r.GaBig.Ms) })
        {
            var medians = rows.GroupBy(r => r.N).Select(g => (N: (double)g.Key, Ms: Stats.Median(g.Select(ms))!.Value)).ToArray();
            double exponent = Slope(medians.Select(p => Math.Log(p.N)).ToArray(), medians.Select(p => Math.Log(p.Ms)).ToArray());
            fit.Add(method, exponent);
            Console.WriteLine($"  {method}: t ~ n^{exponent:F2}");
        }

        runs.Save(Path.Combine(results, "runs.csv"));
        summary.Save(Path.Combine(results, "summary.csv"));
        fit.Save(Path.Combine(results, "runtime_fit.csv"));

        string figures = Paths.Figures(Name);
        RuntimeChart(rows, Path.Combine(figures, "runtime.png"));
        ValueChart(rows, "Экономия энергии ДП относительно базовой стратегии", "Экономия, %", Path.Combine(figures, "savings.png"),
            (r => r.SavingsPct, Charts.Dp, "ДП"));
        ValueChart(rows, $"Отставание ГА (зерно {GaSeed}) от ДП по энергии", "Отставание, %", Path.Combine(figures, "ga_gap.png"),
            (r => r.Ga.GapPct, Charts.Ga, "ГА 60×100"),
            (r => r.GaBig.GapPct, Charts.GaBig, $"ГА {GaBigPopulation}×{GaBigGenerations}"));

        Console.WriteLine($"  CSV: {Paths.Relative(results)}, задачи: {Paths.Relative(problemsDir)}");
        Console.WriteLine($"  графики: {Paths.Relative(figures)}");
        Console.WriteLine($"  всего: {total.Elapsed.TotalSeconds:F0} с");
    }

    /// <summary>Агрегаты серии ГА по задачам одного n: доля найденных планов, отставание (медиана, максимум), доля оптимумов.</summary>
    private static (double FoundShare, double? GapMedian, double? GapMax, double? OptimalShare) GaSummary(GaRun[] runs)
    {
        var gaps = runs.Where(r => r.GapPct is not null).Select(r => r.GapPct!.Value).ToArray();
        return ((double)runs.Count(r => r.Energy is not null) / runs.Length,
            Stats.Median(gaps), gaps.Length == 0 ? null : gaps.Max(),
            gaps.Length == 0 ? null : (double)gaps.Count(x => Math.Abs(x) < 1e-9) / gaps.Length);
    }

    /// <summary>Наклон прямой наименьших квадратов y = a + b·x.</summary>
    private static double Slope(double[] x, double[] y)
    {
        double mx = x.Average(), my = y.Average();
        return x.Zip(y, (a, b) => (a - mx) * (b - my)).Sum() / x.Sum(a => (a - mx) * (a - mx));
    }

    /// <summary>Медиана времени по n (лог. шкала); пунктир — рост перебора K^(n+1) от последней посчитанной точки.</summary>
    private void RuntimeChart(List<Row> rows, string path)
    {
        var plot = Charts.Create("Время расчёта от числа светофоров", "Число светофоров n", "Время расчёта, мс (лог. шкала)");
        void Median(Func<Row, double?> value, SeriesStyle style, string legend)
        {
            var points = rows.GroupBy(r => r.N)
                .Select(g => (N: g.Key, Ms: Stats.Median(g.Where(r => value(r) is not null).Select(r => value(r)!.Value))))
                .Where(p => p.Ms is not null).ToArray();
            if (points.Length == 0) return;
            Charts.Line(plot, points.Select(p => (double)p.N).ToArray(), points.Select(p => Math.Log10(p.Ms!.Value)).ToArray(),
                style, legend, markers: true);
        }

        Median(r => r.DpMs, Charts.Dp, "ДП");
        Median(r => r.Ga.Ms, Charts.Ga, "ГА 60×100");
        Median(r => r.GaBig.Ms, Charts.GaBig, $"ГА {GaBigPopulation}×{GaBigGenerations}");
        Median(r => r.BruteForceMs, Charts.BruteForce, "Полный перебор");

        var lastBruteForce = rows.Where(r => r.BruteForceMs is not null).GroupBy(r => r.N).MaxBy(g => g.Key);
        if (lastBruteForce is not null)
        {
            int n0 = lastBruteForce.Key;
            double ms0 = Stats.Median(lastBruteForce.Select(r => r.BruteForceMs!.Value))!.Value;
            int k = SpeedCount();
            var ns = _lights.Where(n => n >= n0).Select(n => (double)n).ToArray();
            Charts.Line(plot, ns, ns.Select(n => Math.Log10(ms0) + (n - n0) * Math.Log10(k)).ToArray(),
                Charts.BruteForceTheory, $"Перебор, оценка ~{k}^(n+1)");
        }

        Charts.LogScaleY(plot);
        Charts.TicksX(plot, _lights.Select(n => (double)n));
        Charts.Legend(plot, Alignment.UpperLeft);
        Charts.Save(plot, path);
    }

    /// <summary>Число скоростей в сетке при vmin = 20, vmax = 60 км/ч и шаге Δv — основание роста перебора.</summary>
    private static int SpeedCount() => ProblemGenerator.Generate(1, GeneratorSeed).Limits.SpeedGrid(SpeedStepKmh / 3.6).Length;

    /// <summary>Для каждой серии: значение по каждой задаче (точки) и медиана по n (линия).</summary>
    private static void ValueChart(List<Row> rows, string title, string yLabel, string path,
        params (Func<Row, double?> Value, SeriesStyle Style, string Method)[] series)
    {
        var plot = Charts.Create(title, "Число светофоров n", yLabel);
        foreach (var (value, style, method) in series)
        {
            var all = rows.Where(r => value(r) is not null).ToArray();
            Charts.Points(plot, all.Select(r => (double)r.N).ToArray(), all.Select(r => value(r)!.Value).ToArray(), style,
                $"{method}: отдельные задачи");
            var medians = all.GroupBy(r => r.N).Select(g => (N: g.Key, Value: Stats.Median(g.Select(r => value(r)!.Value))!.Value)).ToArray();
            Charts.Line(plot, medians.Select(p => (double)p.N).ToArray(), medians.Select(p => p.Value).ToArray(), style,
                $"{method}: медиана", markers: true);
        }
        Charts.TicksX(plot, rows.Select(r => (double)r.N));
        Charts.Legend(plot, Alignment.UpperLeft);
        Charts.Save(plot, path);
    }
}
