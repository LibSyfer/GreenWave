namespace GreenWave.Experiments.Common;

/// <summary>Простые статистики для сводных таблиц.</summary>
public static class Stats
{
    /// <summary>Медиана; для чётного числа значений — среднее двух средних. null для пустого набора.</summary>
    public static double? Median(IEnumerable<double> values)
    {
        var sorted = values.Order().ToArray();
        if (sorted.Length == 0) return null;
        int mid = sorted.Length / 2;
        return sorted.Length % 2 == 1 ? sorted[mid] : (sorted[mid - 1] + sorted[mid]) / 2;
    }
}
