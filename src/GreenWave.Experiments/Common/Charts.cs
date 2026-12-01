using ScottPlot;

namespace GreenWave.Experiments.Common;

/// <summary>Общее оформление графиков ScottPlot.</summary>
public static class Charts
{
    // Шрифт, в котором есть кириллица; Detect подбирает установленный в системе шрифт под строку.
    private static readonly string FontName = Fonts.Detect("Путь–время, кДж");

    public static Plot Create(string title, string xLabel, string yLabel)
    {
        var plot = new Plot();
        plot.Title(title);
        plot.XLabel(xLabel);
        plot.YLabel(yLabel);
        return plot;
    }

    /// <summary>Сохраняет PNG; шрифт задаётся перед сохранением, чтобы применился ко всем подписям и легенде.</summary>
    public static void Save(Plot plot, string path, int width = 1000, int height = 600)
    {
        plot.Font.Set(FontName);
        plot.SavePng(path, width, height);
    }
}
