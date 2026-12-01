using System.Globalization;
using GreenWave.Domain.Motion;
using GreenWave.Domain.Risk;
using GreenWave.Domain.Solvers;
using GreenWave.Experiments.Common;

namespace GreenWave.Experiments.Experiments;

/// <summary>
/// Влияние настроек ДП на результат (задача 8.1, Tmax = 125 с): запас δ, шаг скорости Δv и ширина ячейки времени Δt.
/// Каждый параметр меняется отдельно, остальные — базовые значения.
/// </summary>
public sealed class SensitivityExperiment(bool quick)
{
    private const string Name = "sensitivity";

    // Базовые значения настроек; в каждой группе меняется один параметр.
    private const double BaseMargin = 0;
    private const double BaseSpeedStepKmh = 2;
    private const double BaseTimeStep = 0.1;

    private static readonly double[] Margins = [0, 1, 2, 4];
    private static readonly double[] SpeedStepsKmh = [1, 2, 4];
    private static readonly double[] TimeSteps = [0.05, 0.1, 0.5];

    private readonly int _repeats = quick ? 1 : 5;

    public void Run()
    {
        Console.WriteLine($"[{Name}] задача 8.1, Tmax = 125 с; базовые δ = {BaseMargin} с, Δv = {BaseSpeedStepKmh} км/ч, Δt = {BaseTimeStep} с");

        var table = new CsvTable("parameter", "value", "margin_s", "speed_step_kmh", "time_step_s", "plan_found", "strategy",
            "energy_kj", "time_s", "stops", "speeds_kmh", "runtime_ms", "dp_max_layer_states");
        var settings = Margins.Select(d => ("margin", d, d, BaseSpeedStepKmh, BaseTimeStep))
            .Concat(SpeedStepsKmh.Select(v => ("speed_step", v, BaseMargin, v, BaseTimeStep)))
            .Concat(TimeSteps.Select(t => ("time_step", t, BaseMargin, BaseSpeedStepKmh, t)));

        // Общий прогрев процесса на базовых настройках: без него первая строка таблицы заметно медленнее
        // таких же настроек в других группах (времена здесь — единицы миллисекунд).
        Timing.Median(() => new DynamicProgrammingSolver(new DpOptions(BaseSpeedStepKmh / 3.6, BaseTimeStep))
            .Solve(new MotionModel(Problems.Problem81(BaseMargin))), _repeats);

        foreach (var (parameter, value, margin, speedStepKmh, timeStep) in settings)
        {
            var problem = Problems.Problem81(margin);
            var model = new MotionModel(problem);
            var solver = new DynamicProgrammingSolver(new DpOptions(speedStepKmh / 3.6, timeStep));
            var (plan, ms) = Timing.Median(() => solver.Solve(model), _repeats);
            int maxStates = solver.SolveTraced(model).Trace.Layers
                .Max(l => l.Candidates.Count(c => c.Status == DpCandidateStatus.Accepted));

            // Нет плана — совет не выдаётся, едем по базовой стратегии; запас δ — решение планировщика, у неё δ = 0.
            var route = plan ?? RiskSimulation.Baseline(problem with { SafetyMargin = 0 });
            string strategy = plan is null ? "baseline" : "dp";
            table.Add(parameter, value, margin, speedStepKmh, timeStep, plan is not null, strategy,
                route.Energy / 1000, route.Time, route.Stops,
                string.Join(" ", route.Speeds.Select(v => Problems.Kmh(v).ToString("0.##", CultureInfo.InvariantCulture))),
                ms, maxStates);
            Console.WriteLine($"  {parameter,-10} = {value,-5}: {(plan is null ? "нет плана, базовая стратегия" : "ДП"),-28} " +
                $"E = {route.Energy / 1000,7:F2} кДж  T = {route.Time,7:F2} с  остановок {route.Stops}  " +
                $"расчёт {ms,8:F2} мс  состояний {maxStates}");
        }

        string results = Paths.Results(Name);
        table.Save(Path.Combine(results, "sensitivity.csv"));
        Console.WriteLine($"  CSV: {Paths.Relative(results)}");
    }
}
