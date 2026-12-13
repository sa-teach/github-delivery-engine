using DeliveryEngine.Tasks;
using DeliveryEngine.Delivery;

namespace DeliveryEngine.Planning;

public static class DeliveryPlanner
{
    public static IReadOnlyList<string> BuildPlan(DeliveryTask task, DeliveryMode mode, bool wait)
    {
        var steps = new List<string>();

        if (mode == DeliveryMode.LocalCommit)
        {
            steps.Add($"Создать ветку '{task.Branch}' от локальной '{task.Base}'");
        }
        else
        {
            steps.Add($"Обновить '{task.Base}' из origin");
            steps.Add($"Создать ветку '{task.Branch}' от свежей '{task.Base}'");
        }

        foreach (var change in task.Changes ?? [])
        {
            steps.Add(change.Op switch
            {
                ChangeOperation.Write => $"Записать файл '{TaskValidator.NormalizePath(change.File!)}' ({FormatSize(change.Content!)})",
                ChangeOperation.Delete => $"Удалить файл '{TaskValidator.NormalizePath(change.File!)}'",
                ChangeOperation.Patch => $"Применить patch ({CountLines(change.Diff!)} строк diff)",
                _ => throw new InvalidOperationException($"Неизвестная операция: {change.Op}"),
            });
        }

        steps.Add($"Закоммитить: \"{FirstLine(task.CommitMessage!)}\" с пометкой {DeliveryMetadata.CommitTrailer(task.Id!)}");

        if (mode == DeliveryMode.LocalCommit)
        {
            steps.Add("Ничего не отправлять в origin: ветка останется локальной");
            return steps;
        }

        steps.Add($"Запушить ветку '{task.Branch}' в origin");

        if (mode == DeliveryMode.Push)
        {
            steps.Add("PR не создавать: для этого нужен --pr");
            return steps;
        }

        steps.Add($"Открыть PR '{task.Branch}' → '{task.Base}': \"{task.Pr!.Title}\"");

        if (task.Pr.Labels is { Count: > 0 } labels)
        {
            steps.Add($"Добавить метки: {string.Join(", ", labels)}");
        }

        steps.Add(task.Pr.AutoMerge
            ? "Включить auto-merge "
            : "Оставить PR открытым для ручного ревью");

        steps.Add(wait
            ? $"Дождаться результата: слияние, закрытие, падение CI или {PullRequestOptions.DefaultTimeout.TotalMinutes:0} мин"
            : "Результата не ждать: для этого нужен --wait");

        return steps;
    }

    private static string FormatSize(string content)
    {
        var bytes = System.Text.Encoding.UTF8.GetByteCount(content);
        return bytes < 1024 ? $"{bytes} Б" : $"{bytes / 1024.0:0.#} КБ";
    }

    private static int CountLines(string text) => text.TrimEnd('\n').Split('\n').Length;

    private static string FirstLine(string text) => text.Split('\n')[0].TrimEnd('\r');
}