using GreenWave.Domain.Models;
using GreenWave.Domain.Motion;
using GreenWave.Domain.Solvers;

namespace GreenWave.Domain.Risk;

/// <param name="Trips">Число поездок.</param>
/// <param name="Seed">Зерно генератора искажений: одно зерно — одинаковые реальные расписания в поездке номер k.</param>
/// <param name="CrossCheck">Включена ли мера «сверка двух источников» (<see cref="Risk.CrossCheck"/>).</param>
/// <param name="CrossCheckThreshold">
/// Порог θ меры, с: при расхождении больше θ хотя бы у одного светофора совет не выдаётся.
/// По умолчанию 3 с — правило 3σ: порог должен превышать нормальный шум синхронизации часов (σ = 1 с),
/// а не подбираться под модель атаки.
/// </param>
public sealed record RiskOptions(int Trips = 10000, int Seed = 1, bool CrossCheck = false, double CrossCheckThreshold = 3);

/// <summary>Одна поездка Монте-Карло.</summary>
/// <param name="Number">Номер поездки, с 1.</param>
/// <param name="Actual">Реальная задача: искажённое расписание, запас δ = 0.</param>
/// <param name="Advised">Был ли выдан совет: план найден и мера не сработала. Без совета едем по базовой стратегии.</param>
/// <param name="MeasureTriggered">Сработала мера: план был, но сверка нашла расхождение больше порога.</param>
/// <param name="Expected">Ожидаемая поездка: план, а если плана нет — базовая стратегия по заявленному расписанию (δ = 0).</param>
/// <param name="Fact">Фактическая поездка по реальному расписанию.</param>
public sealed record RiskTrip(int Number, GreenWaveProblem Actual, bool Advised, bool MeasureTriggered, RouteResult Expected, RouteResult Fact)
{
    /// <summary>В реальной поездке не хватило длины на разгон/торможение — такие поездки учитываются отдельно.</summary>
    public bool Infeasible => Fact.LengthShortage > 0;

    /// <summary>Номер первого участка (с 1) с нехваткой длины; null — поездка выполнима.</summary>
    public int? InfeasibleSegment => Array.FindIndex(Fact.Segments, s => s.LengthShortage > 0) is var i and >= 0 ? i + 1 : null;

    /// <summary>Остановка на светофоре, где в ожидаемой поездке её не было (неожиданный красный).</summary>
    public bool NewStop => Fact.Segments.Where((s, i) => s.Stopped && !Expected.Segments[i].Stopped).Any();

    public double EnergyFact => Fact.Energy;
    public double DeltaEnergy => Fact.Energy - Expected.Energy;
    public double TimeFact => Fact.Time;
    public double DeltaTime => Fact.Time - Expected.Time;
    public bool Late => Fact.Time > Actual.Limits.MaxTime;
}

/// <summary>
/// Монте-Карло оценка риска: план строится по заявленному расписанию, а исполняется по реальному,
/// искажённому сценарием угрозы. Реальный светофор горит зелёным целиком, поэтому в реальной поездке δ = 0.
/// </summary>
public static class RiskSimulation
{
    /// <summary>Базовая стратегия: все участки с максимальной скоростью, на красный тормозим.</summary>
    public static RouteResult Baseline(GreenWaveProblem problem)
        => new MotionModel(problem).DriveRoute(Enumerable.Repeat(problem.Limits.MaxSpeed, problem.Road.Segments.Length).ToArray());

    /// <param name="declared">Заявленная задача; её SafetyMargin — запас δ планировщика.</param>
    /// <param name="plan">План, построенный по <paramref name="declared"/>; null — совет не выдан.</param>
    /// <param name="execution">Как исполняется план; по умолчанию <see cref="FollowPlan"/>.</param>
    public static IReadOnlyList<RiskTrip> Run(GreenWaveProblem declared, RouteResult? plan, IThreatScenario scenario,
        RiskOptions options, IExecutionStrategy? execution = null, CancellationToken cancellationToken = default)
    {
        Validate(declared, plan, options);
        var random = new Random(options.Seed);
        var expected = Expected(declared, plan);
        var trips = new RiskTrip[options.Trips];
        for (int k = 0; k < trips.Length; k++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            trips[k] = Trip(k + 1, declared, plan, expected, scenario.Distort(declared, random), options, execution ?? FollowPlan.Instance);
        }
        return trips;
    }

    /// <summary>Повторяет поездку с индексом <paramref name="index"/> (с 0) из той же последовательности искажений, что и <see cref="Run"/>.</summary>
    public static RiskTrip Replay(GreenWaveProblem declared, RouteResult? plan, IThreatScenario scenario,
        RiskOptions options, int index, IExecutionStrategy? execution = null, CancellationToken cancellationToken = default)
    {
        Validate(declared, plan, options);
        if (index < 0 || index >= options.Trips)
            throw new ArgumentException("Номер поездки вне диапазона.");
        var random = new Random(options.Seed);
        for (int k = 0; k < index; k++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            scenario.Distort(declared, random); // только продвигаем генератор
        }
        return Trip(index + 1, declared, plan, Expected(declared, plan), scenario.Distort(declared, random), options, execution ?? FollowPlan.Instance);
    }

    private static RiskTrip Trip(int number, GreenWaveProblem declared, RouteResult? plan, RouteResult expected,
        GreenWaveProblem distorted, RiskOptions options, IExecutionStrategy execution)
    {
        var actual = distorted with { SafetyMargin = 0 };
        bool triggered = plan is not null && options.CrossCheck
            && CrossCheck.MaxDiscrepancy(declared, actual) > options.CrossCheckThreshold;
        bool advised = plan is not null && !triggered;
        var fact = advised ? execution.Execute(declared, actual, plan!) : Baseline(actual);
        return new(number, actual, advised, triggered, expected, fact);
    }

    private static RouteResult Expected(GreenWaveProblem declared, RouteResult? plan)
        => plan ?? Baseline(declared with { SafetyMargin = 0 });

    private static void Validate(GreenWaveProblem declared, RouteResult? plan, RiskOptions options)
    {
        declared.Validate();
        if (options.Trips < 1)
            throw new ArgumentException("Число поездок должно быть не меньше 1.");
        if (double.IsNaN(options.CrossCheckThreshold) || options.CrossCheckThreshold < 0)
            throw new ArgumentException("Порог сверки должен быть неотрицательным.");
        if (plan is not null && plan.Segments.Length != declared.Road.Segments.Length)
            throw new ArgumentException("Число участков плана не совпадает с задачей.");
    }
}
