using RemoteAi.Core;
using Xunit;

namespace RemoteAi.Core.Tests;

public sealed class RequestCacheTests
{
    [Fact]
    public async Task ReturnsSameTaskForDuplicateRequest()
    {
        var cache = new RequestCache<CommandResult>();
        var calls = 0;
        var completion = new TaskCompletionSource<CommandResult>();

        var first = cache.GetOrAdd("req-1", () =>
        {
            calls++;
            return completion.Task;
        });
        var second = cache.GetOrAdd("req-1", () =>
        {
            calls++;
            return Task.FromResult(new CommandResult("other", CommandStatus.Failed, "duplicado"));
        });

        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.Same(first!, second!);
        Assert.Equal(1, calls);
        completion.SetResult(new CommandResult("req-1", CommandStatus.Succeeded, "ok"));
        await first!;
    }

    [Fact]
    public void RejectsNewIdsAtEntryLimitWithoutEvictingExisting()
    {
        var cache = new RequestCache<CommandResult>(maxEntries: 2);
        var first = cache.GetOrAdd("req-1", () => Task.FromResult(Result("req-1")));
        _ = cache.GetOrAdd("req-2", () => Task.FromResult(Result("req-2")));

        Assert.Null(cache.GetOrAdd("req-3", () => Task.FromResult(Result("req-3"))));
        Assert.Same(first!, cache.GetOrAdd("req-1", () => Task.FromResult(Result("other")))!);
        Assert.Equal(2, cache.Count);
    }

    [Fact]
    public async Task RejectsNewIdsAtPendingLimitAndRecoversAfterCompletion()
    {
        var cache = new RequestCache<CommandResult>(maxPending: 1);
        var completion = new TaskCompletionSource<CommandResult>();
        _ = cache.GetOrAdd("req-1", () => completion.Task);

        Assert.Null(cache.GetOrAdd("req-2", () => Task.FromResult(Result("req-2"))));
        completion.SetResult(Result("req-1"));
        await completion.Task;

        Assert.NotNull(cache.GetOrAdd("req-2", () => Task.FromResult(Result("req-2"))));
    }

    [Fact]
    public async Task ExpiresCompletedEntriesButNeverPendingEntries()
    {
        var time = new FakeTimeProvider(DateTimeOffset.UtcNow);
        var cache = new RequestCache<CommandResult>(ttl: TimeSpan.FromMinutes(1), timeProvider: time);
        var pending = new TaskCompletionSource<CommandResult>();
        _ = cache.GetOrAdd("pending", () => pending.Task);
        _ = cache.GetOrAdd("completed", () => Task.FromResult(Result("completed")));

        time.Advance(TimeSpan.FromMinutes(2));

        Assert.Same(pending.Task, cache.GetOrAdd("pending", () => Task.FromResult(Result("other")))!);
        Assert.NotNull(cache.GetOrAdd("completed", () => Task.FromResult(Result("new"))));
        Assert.Equal(2, cache.Count);
        pending.SetResult(Result("pending"));
        await pending.Task;
    }

    private static CommandResult Result(string id)
    {
        return new CommandResult(id, CommandStatus.Succeeded, "ok");
    }

    private sealed class FakeTimeProvider : TimeProvider
    {
        private DateTimeOffset _now;

        public FakeTimeProvider(DateTimeOffset now)
        {
            _now = now;
        }

        public override DateTimeOffset GetUtcNow() => _now;

        public void Advance(TimeSpan duration) => _now += duration;
    }
}
