using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using DeliveryEngine.Tasks;
using System.Linq;

namespace DeliveryEngine.Delivery;

// Результат для программ: скриптов, агентов, пакетного режима.
// Имена полей — договор с теми, кто читает вывод: менять их можно только осознанно.
public static class DeliveryResultJson
{
    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        // Кириллица в сообщениях остаётся читаемой, а не превращается в \u041F...
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() },
    };

    public static string Serialize(DeliveryTask task, DeliveryResult result, int exitCode) =>
        JsonSerializer.Serialize(new
        {
            TaskId = task.Id,
            result.Status,
            result.IsSuccess,
            ExitCode = exitCode,
            result.Message,
            result.CommitSha,
            result.PullRequestUrl,
            result.Warnings,
            Stages = result.Stages.Select(s => new
            {
                s.Name,
                s.StartedAt,
                DurationMs = (long)Math.Round(s.Duration.TotalMilliseconds),
            }),
        }, Options);

    public static string SerializePlan(DeliveryTask task, DeliveryMode mode, bool wait, IReadOnlyList<string> steps) =>
        JsonSerializer.Serialize(new { TaskId = task.Id, Mode = mode, Wait = wait, Plan = steps }, Options);
}