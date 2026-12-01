using GreenWave.Domain.Entities;
using GreenWave.Domain.Models;
using GreenWave.Domain.Motion;
using GreenWave.Domain.Risk;
using GreenWave.Domain.Solvers;

namespace GreenWave.Domain.Tests;

public class RiskSimulationTests
{
    /// <summary>Задача 8.1 с Tmax = 125 с, как в экспериментах.</summary>
    private static GreenWaveProblem Problem81(double safetyMargin = 0) => Samples.TestProblem1() with
    {
        Limits = Samples.TestProblem1().Limits with { MaxTime = 125 },
        SafetyMargin = safetyMargin,
    };

    private static RouteResult? Plan(GreenWaveProblem problem)
        => new DynamicProgrammingSolver(new DpOptions(2 / 3.6)).Solve(new MotionModel(problem));

    private static double[] Offsets(GreenWaveProblem problem)
        => problem.Road.Segments.Where(s => s.Light is not null).Select(s => s.Light!.Offset).ToArray();

    public static TheoryData<IThreatScenario> AllScenarios => new()
    {
        new ClockNoise(), new PhaseSpoofing(), new StaleData(), new UniformShift(),
    };

    public static TheoryData<IThreatScenario> ZeroScenarios => new()
    {
        new ClockNoise(0), new PhaseSpoofing(0, 0), new UniformShift(0),
    };

    [Theory]
    [MemberData(nameof(AllScenarios))]
    public void SameSeed_GivesSameTripsAndStatistics(IThreatScenario scenario)
    {
        var problem = Problem81();
        var plan = Plan(problem);
        var a = RiskSimulation.Run(problem, plan, scenario, new(500, 7));
        var b = RiskSimulation.Run(problem, plan, scenario, new(500, 7));
        var c = RiskSimulation.Run(problem, plan, scenario, new(500, 8));

        Assert.Equal(a.Select(t => Offsets(t.Actual)), b.Select(t => Offsets(t.Actual)));
        Assert.Equal(a.Select(t => t.Fact.Speeds), b.Select(t => t.Fact.Speeds));
        Assert.Equal(RiskStatistics.From(a), RiskStatistics.From(b));
        Assert.NotEqual(a.Select(t => Offsets(t.Actual)), c.Select(t => Offsets(t.Actual)));
    }

    [Theory]
    [MemberData(nameof(AllScenarios))]
    public void SameSeed_GivesSameDistortions_ForDifferentPlannerMargins(IThreatScenario scenario)
    {
        var tight = Problem81();
        var safe = Problem81(safetyMargin: 2);
        var a = RiskSimulation.Run(tight, Plan(tight), scenario, new(200));
        var b = RiskSimulation.Run(safe, Plan(safe), scenario, new(200));
        var c = RiskSimulation.Run(safe, null, scenario, new(200));

        Assert.Equal(a.Select(t => Offsets(t.Actual)), b.Select(t => Offsets(t.Actual)));
        Assert.Equal(a.Select(t => Offsets(t.Actual)), c.Select(t => Offsets(t.Actual)));
    }

    [Theory]
    [MemberData(nameof(AllScenarios))]
    public void Replay_MatchesRun(IThreatScenario scenario)
    {
        var problem = Problem81();
        var plan = Plan(problem);
        var trips = RiskSimulation.Run(problem, plan, scenario, new(100, 3));
        foreach (int k in new[] { 0, 1, 42, 99 })
        {
            var replay = RiskSimulation.Replay(problem, plan, scenario, new(100, 3), k);
            Assert.Equal(trips[k].Number, replay.Number);
            Assert.Equal(trips[k].Actual.Road.Segments, replay.Actual.Road.Segments);
            Assert.Equal(trips[k].Fact.Segments, replay.Fact.Segments);
        }
    }

    [Theory]
    [MemberData(nameof(ZeroScenarios))]
    public void ZeroDistortion_KeepsPlan(IThreatScenario scenario)
    {
        var problem = Problem81();
        var plan = Plan(problem)!;
        var trips = RiskSimulation.Run(problem, plan, scenario, new(200));
        var statistics = RiskStatistics.From(trips);

        Assert.All(trips, t =>
        {
            Assert.Equal(Offsets(problem), Offsets(t.Actual));
            Assert.True(t.Advised);
            Assert.False(t.NewStop);
            Assert.False(t.Infeasible);
            Assert.Equal(0, t.DeltaEnergy);
            Assert.Equal(0, t.DeltaTime);
        });
        Assert.Equal(0, statistics.NewStopRate);
        Assert.Equal(0, statistics.P95DeltaEnergy);
    }

    [Fact]
    public void Problem81_DpOptimum_MatchesFormalization()
    {
        var plan = Plan(Problem81())!;

        Assert.Equal(168_750, plan.Energy, 6);
        Assert.Equal(0, plan.Stops);
        Assert.All(plan.Speeds, v => Assert.Equal(54 / 3.6, v, 9));
    }

    [Fact]
    public void ActualTrip_UsesZeroSafetyMargin()
    {
        var problem = Problem81(safetyMargin: 2);
        var trips = RiskSimulation.Run(problem, Plan(problem), new ClockNoise(), new(50));

        Assert.All(trips, t => Assert.Equal(0, t.Actual.SafetyMargin));
        Assert.Equal(2, problem.SafetyMargin);
    }

    [Fact]
    public void StaleData_OffsetsWithinCycle()
    {
        var problem = Problem81();
        var trips = RiskSimulation.Run(problem, Plan(problem), new StaleData(), new(2000));

        foreach (var light in trips.SelectMany(t => t.Actual.Road.Segments).Select(s => s.Light).OfType<TrafficLight>())
            Assert.InRange(light.Offset, 0, light.CycleDuration - 1e-12);
    }

    [Fact]
    public void PhaseSpoofing_ShiftsExactlyOneLight_WithinBounds()
    {
        var problem = Problem81();
        var declared = Offsets(problem);
        var trips = RiskSimulation.Run(problem, Plan(problem), new PhaseSpoofing(3, 10), new(1000));
        var targets = new HashSet<int>();
        var signs = new HashSet<int>();

        foreach (var trip in trips)
        {
            var shifts = Offsets(trip.Actual).Zip(declared, (a, d) => a - d).ToArray();
            var changed = Enumerable.Range(0, shifts.Length).Where(i => shifts[i] != 0).ToArray();
            Assert.Single(changed);
            Assert.InRange(Math.Abs(shifts[changed[0]]), 3, 10);
            targets.Add(changed[0]);
            signs.Add(Math.Sign(shifts[changed[0]]));
        }
        Assert.Equal(declared.Length, targets.Count);
        Assert.Equal(2, signs.Count);
    }

    [Fact]
    public void ClockNoise_HasRequestedSpread()
    {
        var problem = Problem81();
        var declared = Offsets(problem);
        var shifts = RiskSimulation.Run(problem, Plan(problem), new ClockNoise(2), new(5000))
            .SelectMany(t => Offsets(t.Actual).Zip(declared, (a, d) => a - d)).ToArray();
        double mean = shifts.Average();
        double sigma = Math.Sqrt(shifts.Average(x => (x - mean) * (x - mean)));

        Assert.InRange(mean, -0.05, 0.05);
        Assert.InRange(sigma, 1.95, 2.05);
    }

    [Fact]
    public void NoPlan_DrivesBaseline_AndMarksNotAdvised()
    {
        var problem = Samples.StopIsBetter(90);
        Assert.Null(Plan(problem));

        var trips = RiskSimulation.Run(problem, null, new UniformShift(0), new(20));
        var statistics = RiskStatistics.From(trips);

        Assert.All(trips, t =>
        {
            Assert.False(t.Advised);
            Assert.All(t.Fact.Speeds, v => Assert.Equal(problem.Limits.MaxSpeed, v));
            Assert.Equal(0, t.DeltaEnergy);
        });
        Assert.Equal(1, statistics.NotAdvisedRate);
    }

    [Fact]
    public void InfeasibleTrips_ExcludedFromEnergyAndTimeStatistics()
    {
        // Отрезок 1 м: разгона не хватает ни в одной поездке.
        var problem = new GreenWaveProblem(new Road([new Segment(1, null)]),
            new Vehicle(1500, 1.5, 2.5), new Limits(5, 20, 100), 0, 0);
        var plan = new MotionModel(problem).DriveRoute([20.0]);
        var statistics = RiskStatistics.From(RiskSimulation.Run(problem, plan, new ClockNoise(), new(10)));

        Assert.Equal(0, statistics.Feasible);
        Assert.Equal(1, statistics.InfeasibleRate);
        Assert.Null(statistics.MeanDeltaEnergy);
        Assert.Null(statistics.P95DeltaTime);
        Assert.Null(statistics.LateRate);
    }

    [Theory]
    [InlineData(new double[] { 5, 1, 4, 2, 3 }, 0.95, 5)]
    [InlineData(new double[] { 5, 1, 4, 2, 3 }, 0.5, 3)]
    [InlineData(new double[] { 7 }, 0.95, 7)]
    public void Percentile_UsesCeilFormula(double[] values, double p, double expected)
        => Assert.Equal(expected, RiskStatistics.Percentile(values, p));

    [Fact]
    public void Percentile_EmptyIsNull() => Assert.Null(RiskStatistics.Percentile([], 0.95));

    [Theory]
    [MemberData(nameof(AllScenarios))]
    public void InfiniteThreshold_SameAsWithoutMeasure(IThreatScenario scenario)
    {
        var problem = Problem81(safetyMargin: 2);
        var plan = Plan(problem);
        var without = RiskSimulation.Run(problem, plan, scenario, new(1000));
        var with = RiskSimulation.Run(problem, plan, scenario, new(1000, CrossCheck: true, CrossCheckThreshold: double.PositiveInfinity));

        Assert.Equal(RiskStatistics.From(without), RiskStatistics.From(with));
        Assert.All(with, t => Assert.False(t.MeasureTriggered));
    }

    [Fact]
    public void Spoofing5s_AlwaysCaught_AtThreshold2()
    {
        var problem = Problem81();
        var plan = Plan(problem)!;
        var trips = RiskSimulation.Run(problem, plan, new PhaseSpoofing(5, 5), new(1000, CrossCheck: true, CrossCheckThreshold: 2));
        var statistics = RiskStatistics.From(trips);

        Assert.All(trips, t =>
        {
            Assert.True(t.MeasureTriggered);
            Assert.False(t.Advised);
            Assert.All(t.Fact.Speeds, v => Assert.Equal(problem.Limits.MaxSpeed, v));
            Assert.Same(plan, t.Expected); // цена отказа от совета считается от плана
        });
        Assert.Equal(1, statistics.MeasureRate);
        Assert.Equal(0, statistics.AdvisedNewStopRate);
    }

    [Fact]
    public void Measure_WithoutPlan_DoesNotTrigger()
    {
        var problem = Samples.StopIsBetter(90);
        var trips = RiskSimulation.Run(problem, null, new StaleData(), new(100, CrossCheck: true));

        Assert.All(trips, t => Assert.False(t.MeasureTriggered));
        Assert.Equal(1, RiskStatistics.From(trips).NotAdvisedRate);
    }

    [Fact]
    public void Measure_ClockNoiseFalseAlarms_MatchNormalTail()
    {
        // P(хотя бы один из 4 светофоров |N(0, 1)| > 2) = 1 − 0,9545⁴ ≈ 0,170.
        var problem = Problem81();
        var statistics = RiskStatistics.From(RiskSimulation.Run(problem, Plan(problem), new ClockNoise(1),
            new(10000, CrossCheck: true, CrossCheckThreshold: 2)));

        Assert.InRange(statistics.MeasureRate, 0.155, 0.185);
    }

    [Theory]
    [InlineData(10, 10, 0)]
    [InlineData(10, 12.5, 2.5)]
    [InlineData(10, 7, 3)]
    [InlineData(1, 59, 2)]   // через границу цикла
    [InlineData(59, 1, 2)]
    [InlineData(10, 70, 0)]  // сдвиг на целый цикл
    [InlineData(10, 40, 30)] // максимум — половина цикла
    public void MaxDiscrepancy_IsCircular(double declaredOffset, double actualOffset, double expected)
    {
        static GreenWaveProblem WithOffset(double offset) => new(new Road([new Segment(100, new TrafficLight(60, offset, 30)), new Segment(100, null)]),
            new Vehicle(1500, 1.5, 2.5), new Limits(5, 20, 100), 0, 0);

        Assert.Equal(expected, CrossCheck.MaxDiscrepancy(WithOffset(declaredOffset), WithOffset(actualOffset)), 9);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(double.NaN)]
    public void InvalidThreshold_Rejected(double threshold)
        => Assert.Throws<ArgumentException>(() => RiskSimulation.Run(Problem81(), null, new StaleData(),
            new(10, CrossCheck: true, CrossCheckThreshold: threshold)));

    [Fact]
    public void Replay_RejectsIndexOutsideRange()
    {
        var problem = Problem81();
        Assert.Throws<ArgumentException>(() => RiskSimulation.Replay(problem, null, new StaleData(), new(10), 10));
    }
}
