using DeliveryEngine.Git;
using DeliveryEngine.Tasks;

namespace DeliveryEngine.Delivery;

public enum DeliveryStatus
{
    Committed,
    Pushed,
    NotARepository,
    BaseNotFound,
    BranchExists,
    RemoteBranchExists,
    FetchFailed,
    ChangeFailed,
    NothingToCommit,
    CommitFailed,
    PushFailed,
    PullRequestCreated,
    PullRequestFailed,
    AutoMergeFailed,
    PullRequestExists,
    PullRequestClosed,
    AlreadyMerged,
    Merged,
    CiFailed,
    WaitTimedOut,
}

public sealed record DeliveryResult(DeliveryStatus Status, string Message, string? CommitSha = null)
{
    public string? PullRequestUrl { get; init; }

    public IReadOnlyList<string> Warnings { get; init; } = [];

    public IReadOnlyList<StageTiming> Stages { get; init; } = [];

    public bool IsSuccess => Status is DeliveryStatus.Committed
        or DeliveryStatus.Pushed
        or DeliveryStatus.PullRequestCreated
        or DeliveryStatus.PullRequestExists
        or DeliveryStatus.AlreadyMerged
        or DeliveryStatus.Merged;
}
// Remote = null: только локальный коммит, от локальной ветки base
// Remote = "origin": base берется из origin, результат пушится туда же
public sealed record DeliveryOptions(string? Remote = null);

public static class GitDelivery
{
    public static async Task<DeliveryResult> RunAsync(
        string repoPath,
        DeliveryTask task,
        DeliveryOptions? options = null,
        DeliveryTrace? trace = null)
    {
        trace ??= new DeliveryTrace();
        var result = await RunCoreAsync(repoPath, task, options ?? new DeliveryOptions(), trace);
        return result with { Stages = trace.Stages };
    }

    private static async Task<DeliveryResult> RunCoreAsync(string repoPath, DeliveryTask task, DeliveryOptions options, DeliveryTrace trace)
    {
        if (!Directory.Exists(repoPath))
        {
            return new(DeliveryStatus.NotARepository, $"Папка не найдена: {repoPath}");
        }

        var repo = new GitRunner(repoPath);
        var branch = task.Branch!;

        if (!(await repo.RunAsync("rev-parse", "--git-dir")).Success)
        {
            return new(DeliveryStatus.NotARepository, $"'{repoPath}' не является git-репозиторием.");
        }

        // ветку не удаляем и не перезаписываем - вдруг это результат прошлого запуска
        if (await RefExistsAsync(repo, $"refs/heads/{branch}"))
        {
            return new(DeliveryStatus.BranchExists, $"Ветка '{branch}' уже существует локально.");
        }

        string startPoint;
        if (options.Remote is { } remote)
        {
            var fetch = await trace.StageAsync("fetch", $"Обновляю '{task.Base}' из {remote}",
                () => repo.RunAsync("fetch", remote, $"+refs/heads/{task.Base}:refs/remotes/{remote}/{task.Base}"));
            if (!fetch.Success)
            {
                return new(DeliveryStatus.FetchFailed, $"Не удалось получить '{task.Base}' из {remote}: {fetch.StdErr.Trim()}");
            }

            // ls-remote --exit-code: 0 — ветка есть, 2 — ветки нет, остальное — ошибка связи.
            var lsRemote = await trace.StageAsync("check-remote", $"Проверяю, нет ли ветки '{branch}' в {remote}",
                () => repo.RunAsync("ls-remote", "--exit-code", "--heads", remote, $"refs/heads/{branch}"));
            if (lsRemote.ExitCode == 0)
            {
                return new(DeliveryStatus.RemoteBranchExists, $"Ветка '{branch}' уже есть в {remote}.");
            }
            if (lsRemote.ExitCode != 2)
            {
                return new(DeliveryStatus.FetchFailed, $"Не удалось проверить ветки в {remote}: {lsRemote.StdErr.Trim()}");
            }

            startPoint = $"refs/remotes/{remote}/{task.Base}";
        }
        else
        {
            if (!await RefExistsAsync(repo, $"refs/heads/{task.Base}"))
            {
                return new(DeliveryStatus.BaseNotFound, $"Ветка '{task.Base}' не найдена.");
            }
            startPoint = $"refs/heads/{task.Base}";
        }

        // При любой неудаче убираем созданную ветку, чтобы повторный запуск начинался с чистого листа
        DeliveryResult result;
        try
        {
            result = await CommitInWorktreeAsync(repo, task, startPoint, trace);
            if (result.IsSuccess && options.Remote is { } pushRemote)
            {
                var sha = result.CommitSha!;
                result = await trace.StageAsync("push", $"Пушу ветку '{branch}' в {pushRemote}",
                    () => PushAsync(repo, branch, pushRemote, sha));
            }
        }
        catch
        {
            await repo.RunAsync("branch", "-D", branch);
            throw;
        }

        if (!result.IsSuccess)
        {
            await repo.RunAsync("branch", "-D", branch);
        }

        return result;
    }

    private static async Task<DeliveryResult> CommitInWorktreeAsync(GitRunner repo, DeliveryTask task, string startPoint, DeliveryTrace trace)
    {
        await using var worktree = await trace.StageAsync("worktree", $"Создаю ветку '{task.Branch}' во временной папке",
            () => Worktree.CreateAsync(repo, task.Branch!, startPoint));

        try
        {
            await trace.StageAsync("apply", $"Применяю изменения: {task.Changes!.Count}",
                () => ChangeApplier.ApplyAsync(worktree.Git, task.Changes!));
        }
        catch (ChangeApplyException ex)
        {
            return new(DeliveryStatus.ChangeFailed, ex.Message);
        }

        return await trace.StageAsync("commit", "Коммичу", () => CommitAsync(worktree.Git, task));
    }

    private static async Task<DeliveryResult> CommitAsync(GitRunner git, DeliveryTask task)
    {
        await git.RunCheckedAsync("add", "-A");

        if ((await git.RunAsync("diff", "--cached", "--quiet")).Success)
        {
            return new(DeliveryStatus.NothingToCommit, "Изменения ничего не меняют: файлы уже в таком состоянии.");
        }

        // Сообщение через stdin, чтобы многострочный текст передался без искажений.
        // Trailer связывает коммит с задачей; git сам ставит его в конец сообщения по своим правилам.
        var commit = await git.RunAsync(
            ["commit", "--file=-", "--trailer", DeliveryMetadata.CommitTrailer(task.Id!)], stdin: task.CommitMessage);

        if (!commit.Success)
        {
            var details = string.Join(" ", commit.StdErr.Trim(), commit.StdOut.Trim()).Trim();
            return new(DeliveryStatus.CommitFailed, $"git commit не удался: {details}");
        }

        var sha = await git.RunCheckedAsync("rev-parse", "HEAD");
        return new(DeliveryStatus.Committed, $"Ветка '{task.Branch}' создана, коммит {sha[..7]}.", sha);
    }

    private static async Task<DeliveryResult> PushAsync(GitRunner repo, string branch, string remote, string sha)
    {
        // Без -f: если ветка в remote появилась после проверки, push просто откажет
        var push = await repo.RunAsync("push", remote, $"refs/heads/{branch}:refs/heads/{branch}");
        if (!push.Success)
        {
            return new(DeliveryStatus.PushFailed, $"git push не удался: {push.StdErr.Trim()}");
        }

        return new(DeliveryStatus.Pushed, $"Ветка '{branch}' запушена в {remote}, коммит {sha[..7]}.", sha);
    }

    private static async Task<bool> RefExistsAsync(GitRunner repo, string refName) =>
        (await repo.RunAsync("rev-parse", "--verify", "--quiet", refName + "^{commit}")).Success;
}