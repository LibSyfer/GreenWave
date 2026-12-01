namespace GreenWave.Domain.Risk;

/// <summary>Агрегаты по поездкам Монте-Карло. Энергия — Дж, время — с, доли — от 0 до 1.</summary>
/// <param name="Trips">Всего поездок.</param>
/// <param name="Feasible">Поездок без нехватки длины — по ним считаются ΔE, ΔT и опоздания.</param>
/// <param name="NewStopRate">Доля поездок с неожиданным красным (от всех поездок).</param>
/// <param name="NotAdvisedRate">Доля поездок, где совет не выдан (от всех поездок): плана нет или сработала мера.</param>
/// <param name="MeasureRate">Доля поездок, где сработала мера (от всех поездок).</param>
/// <param name="AdvisedNewStopRate">Доля опасных поездок: совет выдан, но случился неожиданный красный (от всех поездок).</param>
/// <param name="InfeasibleRate">Доля поездок с нехваткой длины (от всех поездок).</param>
/// <param name="LateRate">Доля опозданий (T &gt; Tmax) среди выполнимых поездок.</param>
/// <param name="MeanDeltaEnergy">Среднее ΔE по выполнимым поездкам.</param>
/// <param name="P95DeltaEnergy">95-й процентиль ΔE по выполнимым поездкам.</param>
/// <param name="MeanEnergyFact">Средняя фактическая энергия по выполнимым поездкам.</param>
/// <param name="P95EnergyFact">95-й процентиль фактической энергии по выполнимым поездкам.</param>
/// <param name="MeanDeltaTime">Среднее ΔT по выполнимым поездкам.</param>
/// <param name="P95DeltaTime">95-й процентиль ΔT по выполнимым поездкам.</param>
public sealed record RiskStatistics(
    int Trips, int Feasible, double NewStopRate, double NotAdvisedRate, double MeasureRate, double AdvisedNewStopRate,
    double InfeasibleRate, double? LateRate, double? MeanDeltaEnergy, double? P95DeltaEnergy,
    double? MeanEnergyFact, double? P95EnergyFact, double? MeanDeltaTime, double? P95DeltaTime)
{
    public static RiskStatistics From(IReadOnlyCollection<RiskTrip> trips)
    {
        if (trips.Count == 0)
            throw new ArgumentException("Нет поездок для статистики.");
        var feasible = trips.Where(t => !t.Infeasible).ToArray();
        double Rate(Func<RiskTrip, bool> predicate) => (double)trips.Count(predicate) / trips.Count;
        return new(trips.Count, feasible.Length,
            Rate(t => t.NewStop), Rate(t => !t.Advised), Rate(t => t.MeasureTriggered), Rate(t => t.Advised && t.NewStop),
            Rate(t => t.Infeasible),
            feasible.Length == 0 ? null : (double)feasible.Count(t => t.Late) / feasible.Length,
            feasible.Length == 0 ? null : feasible.Average(t => t.DeltaEnergy),
            Percentile(feasible.Select(t => t.DeltaEnergy), 0.95),
            feasible.Length == 0 ? null : feasible.Average(t => t.EnergyFact),
            Percentile(feasible.Select(t => t.EnergyFact), 0.95),
            feasible.Length == 0 ? null : feasible.Average(t => t.DeltaTime),
            Percentile(feasible.Select(t => t.DeltaTime), 0.95));
    }

    /// <summary>Процентиль p ∈ (0, 1]: элемент с номером ceil(p·count) − 1 в отсортированном массиве; null для пустого набора.</summary>
    public static double? Percentile(IEnumerable<double> values, double p)
    {
        var sorted = values.Order().ToArray();
        return sorted.Length == 0 ? null : sorted[(int)Math.Ceiling(p * sorted.Length) - 1];
    }
}
