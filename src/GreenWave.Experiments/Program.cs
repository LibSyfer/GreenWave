using GreenWave.Experiments.Experiments;

// Запуск: dotnet run --project src/GreenWave.Experiments -c Release -- <команда> [--quick]
bool quick = args.Contains("--quick");
string? command = args.FirstOrDefault(a => !a.StartsWith("--"));

var experiments = new Dictionary<string, Action>
{
    ["compare"] = () => new CompareExperiment(quick).Run(),
    ["scale"] = () => new ScaleExperiment(quick).Run(),
    ["sensitivity"] = () => new SensitivityExperiment(quick).Run(),
    ["montecarlo"] = () => NotImplemented("montecarlo", 6),
};

if (command == "all")
{
    foreach (var experiment in experiments.Values) experiment();
    return 0;
}
if (command is not null && experiments.TryGetValue(command, out var run))
{
    run();
    return 0;
}
if (command is not null)
    Console.WriteLine($"Неизвестная команда: {command}\n");

Console.WriteLine("""
    Эксперименты GreenWave.

    Использование:
      dotnet run --project src/GreenWave.Experiments -c Release -- <команда> [--quick]

    Команды:
      compare      сравнение ДП, полного перебора, базовой стратегии и ГА на задаче 8.1
      scale        рост времени расчёта с числом светофоров
      sensitivity  влияние δ, Δv и Δt на результат ДП
      montecarlo   оценка рисков методом Монте-Карло
      all          все эксперименты по очереди

    --quick        уменьшенные объёмы для быстрой проверки

    Результаты: experiments/results/<эксперимент>/*.csv, графики: experiments/figures/<эксперимент>/*.png
    """);
return command is null ? 0 : 1;

static void NotImplemented(string name, int stage) => Console.WriteLine($"[{name}] ещё не реализован (этап {stage}).");
