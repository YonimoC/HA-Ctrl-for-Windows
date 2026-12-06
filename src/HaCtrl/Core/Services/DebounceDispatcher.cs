using System.Collections.Concurrent;

namespace HaCtrl.Core.Services;

public sealed class DebounceDispatcher : IDisposable
{
    private readonly ConcurrentDictionary<string, CancellationTokenSource> _pending = new(StringComparer.Ordinal);
    private bool _disposed;

    public void Debounce(string key, int delayMs, Func<Task> action)
    {
        if (_disposed) return;

        var cts = new CancellationTokenSource();
        if (_pending.TryGetValue(key, out var previous))
        {
            previous.Cancel();
            previous.Dispose();
        }
        _pending[key] = cts;

        _ = RunAsync(key, delayMs, action, cts);
    }

    private async Task RunAsync(string key, int delayMs, Func<Task> action, CancellationTokenSource cts)
    {
        try
        {
            await Task.Delay(delayMs, cts.Token).ConfigureAwait(false);
            if (cts.IsCancellationRequested || _disposed) return;
            await action().ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // Superseded by newer call.
        }
        finally
        {
            if (_pending.TryGetValue(key, out var current) && ReferenceEquals(current, cts))
            {
                _pending.TryRemove(key, out _);
            }
            cts.Dispose();
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (var kv in _pending)
        {
            kv.Value.Cancel();
            kv.Value.Dispose();
        }
        _pending.Clear();
    }
}
