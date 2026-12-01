using ScottPlot;
using ScottPlot.Plottables;
using ScottPlot.TickGenerators;

namespace GreenWave.Experiments.Common;

/// <summary>Стиль серии: цвет, толщина линии и штрих.</summary>
public sealed record SeriesStyle(Color Color, float LineWidth, LinePattern Pattern);

/// <summary>
/// Всё оформление графиков ScottPlot: размер картинки, шрифты, цвета и толщины.
/// Эксперименты задают только данные и подписи, а стиль берут отсюда.
/// </summary>
public static class Charts
{
    private const int Width = 1000;
    private const int Height = 600;
    private const float TitleFontSize = 18;
    private const float LabelFontSize = 15;
    private const float TickFontSize = 12;
    private const float LegendFontSize = 12;
    private const float TextFontSize = 12;
    private const float TextOffset = 5; // пикселей

    // Шрифт, в котором есть кириллица; Detect подбирает установленный в системе шрифт под строку.
    private static readonly string FontName = Fonts.Detect("Путь–время, кДж");

    private static readonly IPalette Palette = new ScottPlot.Palettes.Category10();

    /// <summary>Динамическое программирование.</summary>
    public static SeriesStyle Dp { get; } = new(Palette.GetColor(0), 2.5f, LinePattern.Solid);

    /// <summary>Генетический алгоритм.</summary>
    public static SeriesStyle Ga { get; } = new(Palette.GetColor(1), 2, LinePattern.Solid);

    /// <summary>Генетический алгоритм с увеличенным бюджетом (больше популяция и поколений).</summary>
    public static SeriesStyle GaBig { get; } = new(Palette.GetColor(3), 2, LinePattern.Solid);

    /// <summary>Полный перебор.</summary>
    public static SeriesStyle BruteForce { get; } = new(Palette.GetColor(2), 2, LinePattern.Solid);

    /// <summary>Теоретическая оценка роста полного перебора.</summary>
    public static SeriesStyle BruteForceTheory { get; } = new(Palette.GetColor(2), 2, LinePattern.Dashed);

    /// <summary>Базовая стратегия (все участки на vmax).</summary>
    public static SeriesStyle Baseline { get; } = new(Colors.DimGray, 2, LinePattern.Dashed);

    /// <summary>Опорная линия: оптимум, теоретическая оценка.</summary>
    public static SeriesStyle Reference { get; } = new(Colors.Black, 2, LinePattern.Dashed);

    /// <summary>Монте-Карло: поездка без системы (базовая стратегия на реальном расписании).</summary>
    public static SeriesStyle NoSystem { get; } = new(Palette.GetColor(7), 2, LinePattern.Solid);

    /// <summary>Монте-Карло: система советов без меры защиты.</summary>
    public static SeriesStyle SystemNoMeasure { get; } = new(Palette.GetColor(0), 2, LinePattern.Solid);

    /// <summary>Монте-Карло: система советов с мерой «сверка двух источников».</summary>
    public static SeriesStyle SystemWithMeasure { get; } = new(Palette.GetColor(2), 2, LinePattern.Solid);

    /// <summary>Сценарий угрозы «рассинхронизация часов».</summary>
    public static SeriesStyle ClockNoise { get; } = new(Palette.GetColor(4), 2.5f, LinePattern.Solid);

    /// <summary>Сценарий угрозы «подмена расписания».</summary>
    public static SeriesStyle PhaseSpoofing { get; } = new(Palette.GetColor(3), 2.5f, LinePattern.Solid);

    /// <summary>Сценарий угрозы «устаревшие данные».</summary>
    public static SeriesStyle StaleData { get; } = new(Palette.GetColor(5), 2.5f, LinePattern.Solid);

    /// <summary>Однотипные серии без особого смысла цвета (например, зёрна ГА), по порядку.</summary>
    public static SeriesStyle Series(int index) => new(Palette.GetColor(index), 2, LinePattern.Solid);

    private static readonly Color GreenSignal = Colors.Green;
    private static readonly Color RedSignal = Colors.Red.WithAlpha(0.6);
    private const float GreenSignalWidth = 7;
    private const float RedSignalWidth = 2;
    private const float PointAlpha = 0.35f; // отдельные значения рядом с медианой
    private const float PointSize = 6;
    private const float LineMarkerSize = 7;
    private static readonly Color StopColor = Colors.DarkRed;
    private const float StopMarkerSize = 11;
    private const double BarGroupWidth = 0.8; // доля промежутка между группами, занятая столбцами
    private static readonly Color AccentColor = Colors.Black; // P95 и прочие отметки поверх столбцов
    private const float AccentMarkerSize = 9;

    public static Plot Create(string title, string xLabel, string yLabel)
    {
        var plot = new Plot();
        plot.Title(title);
        plot.XLabel(xLabel);
        plot.YLabel(yLabel);
        return plot;
    }

    /// <summary>Линия по точкам; <paramref name="markers"/> — отметить сами точки (для редких значений, например по n).</summary>
    public static Scatter Line(Plot plot, double[] xs, double[] ys, SeriesStyle style, string? legend = null, bool markers = false)
    {
        var line = plot.Add.ScatterLine(xs, ys);
        line.Color = style.Color;
        line.LineWidth = style.LineWidth;
        line.LinePattern = style.Pattern;
        line.MarkerSize = markers ? LineMarkerSize : 0;
        if (legend is not null) line.LegendText = legend;
        return line;
    }

    /// <summary>Отдельные значения (полупрозрачные точки без линии) — показывают разброс вокруг медианы.</summary>
    public static Scatter Points(Plot plot, double[] xs, double[] ys, SeriesStyle style, string? legend = null)
    {
        var points = plot.Add.ScatterPoints(xs, ys);
        points.Color = style.Color.WithAlpha(PointAlpha);
        points.MarkerSize = PointSize;
        if (legend is not null) points.LegendText = legend;
        return points;
    }

    /// <summary>Место остановки на красный.</summary>
    public static Marker StopMarker(Plot plot, double x, double y, string? legend = null)
    {
        var marker = plot.Add.Marker(x, y);
        marker.Color = StopColor;
        marker.Size = StopMarkerSize;
        if (legend is not null) marker.LegendText = legend;
        return marker;
    }

    /// <summary>Горизонтальная опорная линия (оптимум и т. п.).</summary>
    public static HorizontalLine ReferenceLine(Plot plot, double y, string? legend = null)
    {
        var line = plot.Add.HorizontalLine(y);
        line.Color = Reference.Color;
        line.LineWidth = Reference.LineWidth;
        line.LinePattern = Reference.Pattern;
        if (legend is not null) line.LegendText = legend;
        return line;
    }

    /// <summary>Отрезок сигнала светофора на графике «путь–время»: зелёный — толстый, красный — тонкий.</summary>
    public static LinePlot Signal(Plot plot, double t1, double t2, double distance, bool green, string? legend = null)
    {
        var line = plot.Add.Line(t1, distance, t2, distance);
        line.Color = green ? GreenSignal : RedSignal;
        line.LineWidth = green ? GreenSignalWidth : RedSignalWidth;
        if (legend is not null) line.LegendText = legend;
        return line;
    }

    /// <summary>Подпись, правый край которой в точке (x, y), над этой точкой.</summary>
    public static Text LabelLeftOf(Plot plot, double x, double y, string text)
    {
        var label = plot.Add.Text(text, x, y);
        label.LabelFontSize = TextFontSize;
        label.LabelAlignment = Alignment.LowerRight;
        label.OffsetY = -TextOffset; // над толстой полосой сигнала
        return label;
    }

    /// <summary>
    /// Логарифмическая ось Y: данные передаются как log10(значение), подписи делений — сами значения.
    /// </summary>
    public static void LogScaleY(Plot plot)
    {
        plot.Axes.Left.TickGenerator = new NumericAutomatic
        {
            MinorTickGenerator = new LogMinorTickGenerator(),
            IntegerTicksOnly = true,
            LabelFormatter = y => y is >= -3 and <= 3
                ? Math.Pow(10, y).ToString("0.###", System.Globalization.CultureInfo.InvariantCulture)
                : $"10^{y:0}",
        };
    }

    /// <summary>Деления оси X только в заданных точках (например, в значениях n).</summary>
    public static void TicksX(Plot plot, IEnumerable<double> positions)
    {
        var xs = positions.Distinct().Order().ToArray();
        plot.Axes.Bottom.SetTicks(xs, xs.Select(x => x.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToArray());
    }

    /// <summary>
    /// Группы столбцов: по оси X — группы (подписи <paramref name="groups"/>), внутри группы — серии.
    /// </summary>
    /// <returns>Координаты X столбцов: [серия][группа] — чтобы поставить поверх отметки.</returns>
    public static double[][] GroupedBars(Plot plot, string[] groups,
        IReadOnlyList<(string Legend, double[] Values, SeriesStyle Style)> series)
    {
        double width = BarGroupWidth / series.Count;
        var positions = new double[series.Count][];
        for (int s = 0; s < series.Count; s++)
        {
            var (legend, values, style) = series[s];
            positions[s] = groups.Select((_, g) => g - BarGroupWidth / 2 + width * (s + 0.5)).ToArray();
            var bars = values.Select((v, g) => new Bar { Position = positions[s][g], Value = v, Size = width, FillColor = style.Color }).ToList();
            plot.Add.Bars(bars).LegendText = legend;
        }
        plot.Axes.Bottom.SetTicks(groups.Select((_, g) => (double)g).ToArray(), groups);
        return positions;
    }

    /// <summary>Гистограмма: столбцы шириной <paramref name="binWidth"/> с центрами <paramref name="centers"/>.</summary>
    public static BarPlot Histogram(Plot plot, double[] centers, double[] values, double binWidth, SeriesStyle style, string? legend = null)
    {
        var bars = plot.Add.Bars(centers.Zip(values, (x, v) => new Bar { Position = x, Value = v, Size = binWidth, FillColor = style.Color }).ToList());
        if (legend is not null) bars.LegendText = legend;
        return bars;
    }

    /// <summary>Вертикальная опорная линия (например, 95-й процентиль).</summary>
    public static VerticalLine ReferenceLineX(Plot plot, double x, string? legend = null)
    {
        var line = plot.Add.VerticalLine(x);
        line.Color = Reference.Color;
        line.LineWidth = Reference.LineWidth;
        line.LinePattern = Reference.Pattern;
        if (legend is not null) line.LegendText = legend;
        return line;
    }

    /// <summary>Отметки поверх столбцов (например, P95 при столбце-среднем).</summary>
    public static Scatter Accents(Plot plot, double[] xs, double[] ys, string? legend = null)
    {
        var points = plot.Add.ScatterPoints(xs, ys);
        points.Color = AccentColor;
        points.MarkerSize = AccentMarkerSize;
        points.MarkerShape = MarkerShape.FilledDiamond;
        if (legend is not null) points.LegendText = legend;
        return points;
    }

    public static void Legend(Plot plot, Alignment alignment) => plot.ShowLegend(alignment);

    /// <summary>Легенда справа за областью построения — для плотных графиков, где внутри ей нет места.</summary>
    public static void LegendOutside(Plot plot) => plot.ShowLegend(Edge.Right);

    /// <summary>Несколько панелей в одном PNG, слева направо; размер картинки — как у одиночного графика.</summary>
    public static void SavePanels(string path, params Plot[] plots)
    {
        var multiplot = new Multiplot();
        foreach (var plot in plots) Style(plot);
        multiplot.Reset(plots[0]); // иначе первой панелью останется пустой график по умолчанию
        foreach (var plot in plots.Skip(1)) multiplot.AddPlot(plot);
        multiplot.Layout = new ScottPlot.MultiplotLayouts.Columns();
        multiplot.SavePng(path, Width, Height);
    }

    /// <summary>Сохраняет PNG; шрифт и размеры задаются перед сохранением, чтобы применились ко всем подписям и легенде.</summary>
    public static void Save(Plot plot, string path)
    {
        Style(plot);
        plot.SavePng(path, Width, Height);
    }

    private static void Style(Plot plot)
    {
        // Столбцы растут от нуля; поля задаются в конце, когда добавлены все серии и отметки.
        if (plot.GetPlottables().OfType<BarPlot>().Any())
            plot.Axes.Margins(bottom: 0);
        plot.Font.Set(FontName);
        plot.Axes.Title.Label.FontSize = TitleFontSize;
        foreach (var axis in plot.Axes.GetAxes())
        {
            axis.Label.FontSize = LabelFontSize;
            axis.TickLabelStyle.FontSize = TickFontSize;
        }
        plot.Legend.FontSize = LegendFontSize;
    }
}
