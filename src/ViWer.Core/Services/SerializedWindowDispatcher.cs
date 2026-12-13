using System.Collections.Concurrent;

namespace ViWer.Core.Services;

/// <summary>Runs the operations on one window through a per-handle gate, on the thread pool.</summary>
public sealed class SerializedWindowDispatcher
{
    private readonly ConcurrentDictionary<nint, SemaphoreSlim> _gates = new();

    public async Task RunAsync(nint handle, Action action, CancellationToken cancellationToken = default)
    {
        await RunAsync(
            handle,
            () =>
            {
                action();
                return true;
            },
            cancellationToken).ConfigureAwait(false);
    }

    public async Task<T> RunAsync<T>(nint handle, Func<T> action, CancellationToken cancellationToken = default)
    {
        var gate = _gates.GetOrAdd(handle, _ => new SemaphoreSlim(1, 1));
        await gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await Task.Run(action, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            gate.Release();
        }
    }
}
