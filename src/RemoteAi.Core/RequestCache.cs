namespace RemoteAi.Core;

public sealed class RequestCache<TResult> where TResult : class
{
    private readonly int _maxEntries;
    private readonly int _maxPending;
    private readonly TimeSpan _ttl;
    private readonly TimeProvider _timeProvider;
    private readonly Dictionary<string, CacheEntry> _entries = new(StringComparer.Ordinal);
    private readonly object _sync = new();

    public RequestCache(
        int maxEntries = 1024,
        int? maxPending = null,
        TimeSpan? ttl = null,
        TimeProvider? timeProvider = null)
    {
        if (maxEntries <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxEntries));
        }
        var pendingLimit = maxPending ?? Math.Min(16, maxEntries);
        if (pendingLimit <= 0 || pendingLimit > maxEntries)
        {
            throw new ArgumentOutOfRangeException(nameof(maxPending));
        }

        _maxEntries = maxEntries;
        _maxPending = pendingLimit;
        _ttl = ttl ?? TimeSpan.FromHours(24);
        if (_ttl <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(ttl));
        }
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    public int Count
    {
        get
        {
            lock (_sync)
            {
                return _entries.Count;
            }
        }
    }

    public Task<TResult>? GetOrAdd(string requestId, Func<Task<TResult>> factory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(requestId);
        ArgumentNullException.ThrowIfNull(factory);
        Lazy<Task<TResult>> lazy;
        CacheEntry entry;
        var created = false;
        lock (_sync)
        {
            RemoveExpiredCompleted();
            if (_entries.TryGetValue(requestId, out var existing))
            {
                lazy = existing.Task;
                entry = existing;
            }
            else
            {
                if (_entries.Count >= _maxEntries || _entries.Values.Count(item => !item.IsCompleted) >= _maxPending)
                {
                    return null;
                }

                entry = new CacheEntry(
                    new Lazy<Task<TResult>>(factory, LazyThreadSafetyMode.ExecutionAndPublication),
                    _timeProvider.GetUtcNow().UtcTicks);
                _entries.Add(requestId, entry);
                lazy = entry.Task;
                created = true;
            }
        }

        var task = lazy.Value;
        if (created)
        {
            _ = task.ContinueWith(
                _ => Interlocked.Exchange(ref entry.UpdatedAtUtcTicks, _timeProvider.GetUtcNow().UtcTicks),
                CancellationToken.None,
                TaskContinuationOptions.ExecuteSynchronously,
                TaskScheduler.Default);
        }
        return task;
    }

    private void RemoveExpiredCompleted()
    {
        var now = _timeProvider.GetUtcNow().UtcTicks;
        foreach (var pair in _entries.Where(pair =>
                     pair.Value.IsCompleted &&
                     now - Interlocked.Read(ref pair.Value.UpdatedAtUtcTicks) >= _ttl.Ticks)
                 .Select(pair => pair.Key)
                 .ToArray())
        {
            _entries.Remove(pair);
        }
    }

    private sealed class CacheEntry
    {
        public CacheEntry(Lazy<Task<TResult>> task, long updatedAtUtcTicks)
        {
            Task = task;
            UpdatedAtUtcTicks = updatedAtUtcTicks;
        }

        public Lazy<Task<TResult>> Task { get; }
        public bool IsCompleted => Task.IsValueCreated && Task.Value.IsCompleted;
        public long UpdatedAtUtcTicks;
    }
}
