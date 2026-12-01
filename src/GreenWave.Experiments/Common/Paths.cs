namespace GreenWave.Experiments.Common;

/// <summary>Папки результатов экспериментов — относительно корня репозитория, а не папки bin.</summary>
public static class Paths
{
    private static readonly Lazy<string> RootDirectory = new(FindRoot);

    /// <summary>experiments/results/&lt;эксперимент&gt;; папка создаётся при обращении.</summary>
    public static string Results(string experiment) => Ensure(Path.Combine(RootDirectory.Value, "experiments", "results", experiment));

    /// <summary>experiments/figures/&lt;эксперимент&gt;; папка создаётся при обращении.</summary>
    public static string Figures(string experiment) => Ensure(Path.Combine(RootDirectory.Value, "experiments", "figures", experiment));

    /// <summary>Путь относительно корня репозитория — для вывода в консоль.</summary>
    public static string Relative(string path) => Path.GetRelativePath(RootDirectory.Value, path);

    private static string Ensure(string directory)
    {
        Directory.CreateDirectory(directory);
        return directory;
    }

    // Корень — ближайшая вверх папка с GreenWave.slnx: сначала от сборки, затем от текущей папки.
    private static string FindRoot()
    {
        foreach (var start in new[] { AppContext.BaseDirectory, Directory.GetCurrentDirectory() })
        {
            for (var dir = new DirectoryInfo(start); dir is not null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "GreenWave.slnx")))
                    return dir.FullName;
        }
        throw new InvalidOperationException("Не найден корень репозитория (папка с GreenWave.slnx).");
    }
}
