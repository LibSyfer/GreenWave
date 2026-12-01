using System.Globalization;
using System.Text;

namespace GreenWave.Experiments.Common;

/// <summary>
/// Таблица для записи в CSV: UTF-8 без BOM, разделитель «,», десятичная точка (InvariantCulture),
/// первая строка — заголовки. Числа пишутся без округления, null — пустая ячейка.
/// </summary>
public sealed class CsvTable(params string[] headers)
{
    private readonly List<string[]> _rows = [];

    public void Add(params object?[] values)
    {
        if (values.Length != headers.Length)
            throw new ArgumentException($"Ожидалось {headers.Length} значений, получено {values.Length}.");
        _rows.Add(values.Select(Format).ToArray());
    }

    public void Save(string path)
    {
        var text = new StringBuilder();
        text.AppendLine(string.Join(",", headers.Select(Escape)));
        foreach (var row in _rows)
            text.AppendLine(string.Join(",", row.Select(Escape)));
        File.WriteAllText(path, text.ToString(), new UTF8Encoding(false));
    }

    private static string Format(object? value) => value switch
    {
        null => "",
        double d => d.ToString("R", CultureInfo.InvariantCulture),
        bool b => b ? "true" : "false",
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? "",
    };

    private static string Escape(string cell)
        => cell.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? $"\"{cell.Replace("\"", "\"\"")}\"" : cell;
}
