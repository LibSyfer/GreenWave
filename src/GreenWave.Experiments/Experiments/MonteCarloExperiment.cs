using GreenWave.Domain.Models;
using GreenWave.Domain.Motion;
using GreenWave.Domain.Risk;
using GreenWave.Domain.Solvers;
using GreenWave.Experiments.Common;
using ScottPlot;

namespace GreenWave.Experiments.Experiments;

/// <summary>
/// Оценка рисков методом Монте-Карло на задаче 8.1: три сценария угроз × запас δ планировщика × мера «сверка двух
/// источников», вариант «без системы» и перебор порога меры θ.
/// </summary>
public sealed class MonteCarloExperiment(bool quick)
{
    private const string Name = "montecarlo";
    private const double SpeedStepKmh = 2;
    private const int Seed = 1;
    private const double ClockSigma = 1; // σ нормального шума синхронизации часов, с

    // Порог меры θ по правилу 3σ: он должен превышать нормальный шум часов (ложные срабатывания редки),
    // а не подбираться под модель атаки. Перебор θ (threshold.png) — подтверждение выбора.
    private const double Threshold = 3 * ClockSigma;
    private const double HistogramMargin = 2; // δ, при котором строятся гистограмма и «до и после меры»
    private const double HistogramBinKj = 25; // ширина столбца гистограммы ΔE, кДж

    private static readonly double[] Margins = [0, 2, 4];
    private static readonly double[] Thresholds = [0.5, 1, 2, 3, 4, 5];

    // Short — подпись группы на узких панелях.
    private static readonly (string Id, string Title, string Short, IThreatScenario Scenario, SeriesStyle Style)[] Scenarios =
    [
        ("clock_noise", $"Шум часов (σ = {ClockSigma} с)", "Шум часов", new ClockNoise(ClockSigma), Charts.ClockNoise),
        ("phase_spoofing", "Подмена (±3…10 с)", "Подмена", new PhaseSpoofing(), Charts.PhaseSpoofing),
        ("stale_data", "Устаревшие данные", "Устаревшие", new StaleData(), Charts.StaleData),
    ];

    private readonly int _trips = quick ? 1000 : 10000;

    /// <summary>Вариант прогона: без системы (plan = null) либо система с запасом δ, с мерой или без.</summary>
    private sealed record Variant(string Id, double? Margin, bool Measure, double ThresholdS);

    private sealed record Result(string Scenario, Variant Variant, IReadOnlyList<RiskTrip> Trips, RiskStatistics Statistics);

    public void Run()
    {
        Console.WriteLine($"[{Name}] задача 8.1, Tmax = 125 с, Δv = {SpeedStepKmh} км/ч, N = {_trips}, seed = {Seed}, θ = {Threshold} с");

        // План ДП строится один раз на каждое δ — по заявленному расписанию.
        var plans = Margins.ToDictionary(d => d, d =>
            new DynamicProgrammingSolver(new DpOptions(SpeedStepKmh / 3.6)).Solve(new MotionModel(Problems.Problem81(d))));

        var variants = new List<Variant> { new("no_system", null, false, Threshold) };
        foreach (double margin in Margins)
        {
            variants.Add(new("system", margin, false, Threshold));
            variants.Add(new("system_measure", margin, true, Threshold));
        }

        var results = new List<Result>();
        foreach (var (id, _, _, scenario, _) in Scenarios)
            foreach (var variant in variants)
                results.Add(Simulate(id, scenario, variant, plans));

        // Перебор порога меры при δ = HistogramMargin.
        var sweep = new List<Result>();
        foreach (var (id, _, _, scenario, _) in Scenarios)
            foreach (double threshold in Thresholds)
                sweep.Add(Simulate(id, scenario, new("system_measure", HistogramMargin, true, threshold), plans));

        string resultsDir = Paths.Results(Name);
        SaveAggregates(results, Path.Combine(resultsDir, "aggregates.csv"));
        SaveAggregates(sweep, Path.Combine(resultsDir, "threshold.csv"));
        SaveTrips(results.Where(r => r.Variant.Margin is null or HistogramMargin), Path.Combine(resultsDir, "trips_margin2.csv"));
        PrintTable(results);

        string figures = Paths.Figures(Name);
        NewRedChart(results, Path.Combine(figures, "p_new_red.png"));
        HistogramChart(results, Path.Combine(figures, "delta_energy_hist.png"));
        MeasureEffectChart(results, Path.Combine(figures, "measure_effect.png"));
        ThresholdChart(sweep, Path.Combine(figures, "threshold.png"));

        Console.WriteLine($"  CSV: {Paths.Relative(resultsDir)}");
        Console.WriteLine($"  графики: {Paths.Relative(figures)}");
    }

    private Result Simulate(string scenarioId, IThreatScenario scenario, Variant variant, Dictionary<double, RouteResult?> plans)
    {
        // Без системы совета нет: plan = null, поездка по базовой стратегии на реальном расписании.
        var declared = Problems.Problem81(variant.Margin ?? 0);
        var plan = variant.Margin is { } margin ? plans[margin] : null;
        var trips = RiskSimulation.Run(declared, plan, scenario, new RiskOptions(_trips, Seed, variant.Measure, variant.ThresholdS));
        return new(scenarioId, variant, trips, RiskStatistics.From(trips));
    }

    private static void SaveAggregates(IEnumerable<Result> results, string path)
    {
        var table = new CsvTable("scenario", "variant", "margin_s", "measure", "threshold_s", "trips", "feasible",
            "new_stop_rate", "advised_new_stop_rate", "measure_rate", "not_advised_rate", "infeasible_rate", "late_rate",
            "mean_delta_energy_kj", "p95_delta_energy_kj", "mean_energy_fact_kj", "p95_energy_fact_kj",
            "mean_delta_time_s", "p95_delta_time_s");
        foreach (var (scenario, v, _, s) in results)
            table.Add(scenario, v.Id, v.Margin, v.Measure, v.Measure ? v.ThresholdS : null, s.Trips, s.Feasible,
                s.NewStopRate, s.AdvisedNewStopRate, s.MeasureRate, s.NotAdvisedRate, s.InfeasibleRate, s.LateRate,
                s.MeanDeltaEnergy / 1000, s.P95DeltaEnergy / 1000, s.MeanEnergyFact / 1000, s.P95EnergyFact / 1000,
                s.MeanDeltaTime, s.P95DeltaTime);
        table.Save(path);
    }

    private static void SaveTrips(IEnumerable<Result> results, string path)
    {
        var table = new CsvTable("scenario", "variant", "margin_s", "trip", "advised", "measure_triggered", "new_stop",
            "infeasible", "late", "energy_fact_kj", "delta_energy_kj", "time_fact_s", "delta_time_s");
        foreach (var (scenario, v, trips, _) in results)
            foreach (var t in trips)
                table.Add(scenario, v.Id, v.Margin, t.Number, t.Advised, t.MeasureTriggered, t.NewStop, t.Infeasible, t.Late,
                    t.EnergyFact / 1000, t.DeltaEnergy / 1000, t.TimeFact, t.DeltaTime);
        table.Save(path);
    }

    private static void PrintTable(List<Result> results)
    {
        Console.WriteLine("  сценарий        вариант         δ   красный  опасн.  мера    E факт ср/P95, кДж   ΔE ср/P95, кДж     ΔT ср/P95, с");
        foreach (var (scenario, v, _, s) in results)
            Console.WriteLine($"  {scenario,-15} {v.Id,-15} {(v.Margin is null ? "—" : v.Margin.ToString()),-3} " +
                $"{s.NewStopRate * 100,6:F2}% {s.AdvisedNewStopRate * 100,6:F2}% {s.MeasureRate * 100,6:F2}%  " +
                $"{s.MeanEnergyFact / 1000,7:F2} / {s.P95EnergyFact / 1000,7:F2}   {s.MeanDeltaEnergy / 1000,7:F2} / {s.P95DeltaEnergy / 1000,7:F2}   " +
                $"{s.MeanDeltaTime,6:F2} / {s.P95DeltaTime,6:F2}");
    }

    /// <summary>Вероятность неожиданного красного: группы — сценарии, столбцы — δ (система без меры).</summary>
    private static void NewRedChart(List<Result> results, string path)
    {
        var plot = Charts.Create("Вероятность неожиданного красного (система без меры)", "Сценарий", "Доля поездок, %");
        var series = Margins.Select((d, i) => (
            $"δ = {d} с",
            Scenarios.Select(sc => Find(results, sc.Id, "system", d).Statistics.NewStopRate * 100).ToArray(),
            Charts.Series(i))).ToArray();
        Charts.GroupedBars(plot, Scenarios.Select(sc => sc.Title).ToArray(), series);
        Charts.Legend(plot, Alignment.UpperLeft);
        Charts.Save(plot, path);
    }

    /// <summary>Гистограммы ΔE при δ = HistogramMargin (система без меры), по панели на сценарий; пунктир — P95.</summary>
    private static void HistogramChart(List<Result> results, string path)
    {
        var plots = Scenarios.Select(sc =>
        {
            var result = Find(results, sc.Id, "system", HistogramMargin);
            var values = result.Trips.Where(t => !t.Infeasible).Select(t => t.DeltaEnergy / 1000).ToArray();
            double p95 = result.Statistics.P95DeltaEnergy!.Value / 1000;
            // Значение P95 — в заголовке: легенда в узкой панели закрывала бы столбцы.
            var plot = Charts.Create($"{sc.Title}\nP95 = {p95:F1} кДж","ΔE, кДж (пунктир — P95)", "Доля поездок, %");
            var (centers, shares) = Bins(values, HistogramBinKj);
            Charts.Histogram(plot, centers, shares, HistogramBinKj, sc.Style);
            Charts.ReferenceLineX(plot, p95);
            return plot;
        }).ToArray();
        Charts.SavePanels(path, plots);
    }

    /// <summary>Столбцы шириной <paramref name="width"/>, кратные ей; высота — доля значений в %.</summary>
    private static (double[] Centers, double[] Shares) Bins(double[] values, double width)
    {
        var groups = values.GroupBy(v => (long)Math.Floor(v / width + 1e-9)).OrderBy(g => g.Key).ToArray();
        return (groups.Select(g => (g.Key + 0.5) * width).ToArray(),
            groups.Select(g => 100.0 * g.Count() / values.Length).ToArray());
    }

    /// <summary>
    /// До и после меры при δ = HistogramMargin: (а) доля опасных советов, (б) средняя (столбец) и P95 (ромб)
    /// фактическая энергия — без системы, система без меры, система с мерой.
    /// </summary>
    private static void MeasureEffectChart(List<Result> results, string path)
    {
        var groups = Scenarios.Select(sc => sc.Short).ToArray();
        var variants = new (string Id, double? Margin, string Title, SeriesStyle Style)[]
        {
            ("no_system", null, "Без системы", Charts.NoSystem),
            ("system", HistogramMargin, "Система без меры", Charts.SystemNoMeasure),
            ("system_measure", HistogramMargin, $"Система с мерой (θ = {Threshold} с)", Charts.SystemWithMeasure),
        };

        var danger = Charts.Create($"(а) Опасные советы, δ = {HistogramMargin} с", "Сценарий", "Совет выдан, но красный, % поездок");
        Charts.GroupedBars(danger, groups, variants.Select(v => (v.Title,
            Scenarios.Select(sc => Find(results, sc.Id, v.Id, v.Margin).Statistics.AdvisedNewStopRate * 100).ToArray(),
            v.Style)).ToArray());
        Charts.Legend(danger, Alignment.UpperLeft);

        var energy = Charts.Create($"(б) Фактическая энергия, δ = {HistogramMargin} с", "Сценарий", "E, кДж: столбец — среднее, ромб — P95");
        var positions = Charts.GroupedBars(energy, groups, variants.Select(v => (v.Title,
            Scenarios.Select(sc => Find(results, sc.Id, v.Id, v.Margin).Statistics.MeanEnergyFact!.Value / 1000).ToArray(),
            v.Style)).ToArray());
        for (int i = 0; i < variants.Length; i++)
            Charts.Accents(energy, positions[i],
                Scenarios.Select(sc => Find(results, sc.Id, variants[i].Id, variants[i].Margin).Statistics.P95EnergyFact!.Value / 1000).ToArray(),
                i == 0 ? "P95" : null);
        Charts.Legend(energy, Alignment.UpperLeft);

        Charts.SavePanels(path, danger, energy);
    }

    /// <summary>Порог θ при δ = HistogramMargin: ложные срабатывания на шуме часов и пропущенные подмены.</summary>
    private static void ThresholdChart(List<Result> sweep, string path)
    {
        var plot = Charts.Create($"Выбор порога меры θ (δ = {HistogramMargin} с)", "Порог θ, с", "Доля поездок, %");
        var xs = Thresholds.ToArray();
        Charts.Line(plot, xs, xs.Select(th => Sweep(sweep, "clock_noise", th).MeasureRate * 100).ToArray(),
            Charts.ClockNoise, "Ложные срабатывания (шум часов)", markers: true);
        Charts.Line(plot, xs, xs.Select(th => Sweep(sweep, "phase_spoofing", th).AdvisedNewStopRate * 100).ToArray(),
            Charts.PhaseSpoofing, "Пропущенные подмены: мера молчит, а красный", markers: true);
        Charts.TicksX(plot, xs);
        Charts.Legend(plot, Alignment.UpperRight);
        Charts.Save(plot, path);
    }

    private static Result Find(List<Result> results, string scenario, string variant, double? margin)
        => results.Single(r => r.Scenario == scenario && r.Variant.Id == variant && r.Variant.Margin == margin);

    private static RiskStatistics Sweep(List<Result> sweep, string scenario, double threshold)
        => sweep.Single(r => r.Scenario == scenario && r.Variant.ThresholdS == threshold).Statistics;
}
