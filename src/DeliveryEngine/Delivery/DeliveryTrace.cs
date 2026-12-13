using System.Diagnostics;

namespace DeliveryEngine.Delivery;

// Сколько длился один этап доставки. Чем закончилась доставка, говорит DeliveryResult,
// а здесь только время: где именно уходят секунды.
public sealed record StageTiming(string Name, DateTimeOffset StartedAt, TimeSpan Duration);

// Ход одной доставки: время этапов для отчета и сообщения для человека.
public sealed class DeliveryTrace(Action<string>? onProgress = null)
{
    private readonly List<StageTiming> _stages = [];

    // Копия, а не живой список: результат не должен меняться после того, как его вернули.
    public IReadOnlyList<StageTiming> Stages => _stages.ToArray();

    public void Progress(string message) => onProgress?.Invoke(message);

    public async Task<T> StageAsync<T>(string name, string description, Func<Task<T>> action)
    {
        Progress($"→ {description}");
        var startedAt = DateTimeOffset.UtcNow;
        var timer = Stopwatch.StartNew();
        try
        {
            return await action();
        }
        finally
        {
            // Время пишем и при исключении: упавший этап тоже должен быть виден в отчете.
            _stages.Add(new StageTiming(name, startedAt, timer.Elapsed));
        }
    }

    public Task StageAsync(string name, string description, Func<Task> action) =>
        StageAsync(name, description, async () =>
        {
            await action();
            return true;
        });
}
