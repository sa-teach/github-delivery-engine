using DeliveryEngine.Delivery;
using DeliveryEngine.Planning;
using DeliveryEngine.Tasks;

namespace DeliveryEngine.Tests
{
    public class DeliveryPlannerTests
    {
        private static string Plan(DeliveryMode mode, bool wait = false, bool autoMerge = true)
        {
            var task = TaskValidatorTests.ValidTask() with
            {
                Pr = new PrOptions { Title = "Fix something", Labels = ["bot"], AutoMerge = autoMerge },
            };
            return string.Join("\n", DeliveryPlanner.BuildPlan(task, mode, wait));
        }

        [Theory]
        [InlineData(DeliveryMode.LocalCommit)]
        [InlineData(DeliveryMode.Push)]
        [InlineData(DeliveryMode.PullRequest)]
        public void EveryMode_CommitsWithTaskId(DeliveryMode mode)
        {
            Assert.Contains("с пометкой Delivery-Task: task-1", Plan(mode));
        }

        [Fact]
        public void LocalCommit_StaysLocal()
        {
            var plan = Plan(DeliveryMode.LocalCommit);

            Assert.Contains("от локальной 'main'", plan);
            Assert.Contains("Ничего не отправлять в origin", plan);
            Assert.DoesNotContain("Обновить 'main' из origin", plan);
            Assert.DoesNotContain("Запушить", plan);
            Assert.DoesNotContain("Открыть PR", plan);
        }

        [Fact]
        public void Push_PushesButOpensNoPullRequest()
        {
            var plan = Plan(DeliveryMode.Push);

            Assert.Contains("Обновить 'main' из origin", plan);
            Assert.Contains("Запушить ветку 'fix/task-1' в origin", plan);
            Assert.Contains("нужен --pr", plan);
            Assert.DoesNotContain("Открыть PR", plan);
            Assert.DoesNotContain("auto-merge", plan);
        }

        [Fact]
        public void PullRequest_WithoutWait_DoesNotPromiseWaiting()
        {
            var plan = Plan(DeliveryMode.PullRequest);

            Assert.Contains("Открыть PR 'fix/task-1' → 'main'", plan);
            Assert.Contains("Добавить метки: bot", plan);
            Assert.Contains("Включить auto-merge", plan);
            Assert.Contains("нужен --wait", plan);
            Assert.DoesNotContain("Дождаться", plan);
        }

        [Fact]
        public void PullRequest_WithWait_EndsWithWaitingAndTimeout()
        {
            var plan = Plan(DeliveryMode.PullRequest, wait: true);

            Assert.EndsWith("Дождаться результата: слияние, закрытие, падение CI или 30 мин", plan);
        }

        [Fact]
        public void PullRequest_WithoutAutoMerge_LeavesForReview()
        {
            var plan = Plan(DeliveryMode.PullRequest, autoMerge: false);

            Assert.Contains("ручного ревью", plan);
            Assert.DoesNotContain("auto-merge", plan);
        }
    }
}
