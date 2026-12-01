using GreenWave.Domain.Models;
using GreenWave.Domain.Motion;
using GreenWave.Domain.Solvers;

namespace GreenWave.Domain.Risk;

/// <summary>Как автомобиль исполняет выданный совет, когда реальное расписание отличается от заявленного.</summary>
public interface IExecutionStrategy
{
    /// <param name="declared">Заявленная задача, по которой строился план.</param>
    /// <param name="actual">Реальная задача: искажённое расписание, запас δ = 0.</param>
    /// <param name="plan">Выданный совет.</param>
    /// <returns>Фактическая поездка по реальному расписанию.</returns>
    RouteResult Execute(GreenWaveProblem declared, GreenWaveProblem actual, RouteResult plan);
}

/// <summary>Едем по плану с фиксированными скоростями, без перерасчёта (худший случай: система не реагирует на отклонение).</summary>
public sealed class FollowPlan : IExecutionStrategy
{
    public static FollowPlan Instance { get; } = new();

    public RouteResult Execute(GreenWaveProblem declared, GreenWaveProblem actual, RouteResult plan)
        => new MotionModel(actual).DriveRoute(plan.Speeds);
}
