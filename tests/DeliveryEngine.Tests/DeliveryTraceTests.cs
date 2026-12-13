using DeliveryEngine.Delivery;

namespace DeliveryEngine.Tests;

public class DeliveryTraceTests
{
    [Fact]
    public async Task Stage_RecordsNameStartAndDuration()
    {
        var trace = new DeliveryTrace();
        var before = DateTimeOffset.UtcNow;

        var value = await trace.StageAsync("fetch", "Обновляю", async () =>
        {
            await Task.Delay(50);
            return 42;
        });

        Assert.Equal(42, value);
        var stage = Assert.Single(trace.Stages);
        Assert.Equal("fetch", stage.Name);
        Assert.True(stage.StartedAt >= before);
        Assert.True(stage.Duration >= TimeSpan.FromMilliseconds(40));
    }

    [Fact]
    public async Task Stage_IsRecordedEvenWhenItThrows()
    {
        var trace = new DeliveryTrace();

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            trace.StageAsync("push", "Пушу", () => Task.FromException(new InvalidOperationException("boom"))));

        Assert.Equal("push", Assert.Single(trace.Stages).Name);
    }

    [Fact]
    public async Task Stage_AnnouncesItselfBeforeRunning()
    {
        var events = new List<string>();
        var trace = new DeliveryTrace(events.Add);

        await trace.StageAsync("commit", "Коммичу", () =>
        {
            events.Add("работа");
            return Task.CompletedTask;
        });

        Assert.Equal(["→ Коммичу", "работа"], events);
    }

    [Fact]
    public async Task Stages_ReturnsSnapshot()
    {
        var trace = new DeliveryTrace();
        await trace.StageAsync("a", "A", () => Task.CompletedTask);
        var snapshot = trace.Stages;

        await trace.StageAsync("b", "B", () => Task.CompletedTask);

        Assert.Single(snapshot);
        Assert.Equal(2, trace.Stages.Count);
    }
}