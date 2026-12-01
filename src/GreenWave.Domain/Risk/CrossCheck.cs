using GreenWave.Domain.Models;

namespace GreenWave.Domain.Risk;

/// <summary>
/// Мера защиты «сверка двух источников»: перед выдачей совета заявленное расписание сравнивается
/// с текущей фазой из второго независимого источника (считаем его верным, т. е. равным реальному расписанию).
/// </summary>
public static class CrossCheck
{
    /// <summary>
    /// Наибольшее по светофорам круговое расхождение сдвигов, с: d = |Δφ mod C|, берётся min(d, C − d).
    /// Сдвиг на целый цикл расхождением не считается — фазы совпадают.
    /// </summary>
    public static double MaxDiscrepancy(GreenWaveProblem declared, GreenWaveProblem actual)
    {
        double max = 0;
        for (int i = 0; i < declared.Road.Segments.Length; i++)
        {
            if (declared.Road.Segments[i].Light is not { } stated) continue;
            double cycle = stated.CycleDuration;
            double d = Extensions.Mod(actual.Road.Segments[i].Light!.Offset - stated.Offset, cycle);
            max = Math.Max(max, Math.Min(d, cycle - d));
        }
        return max;
    }
}
