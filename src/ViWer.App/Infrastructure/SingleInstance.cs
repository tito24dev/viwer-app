using System.Threading;
using ViWer.Core.Interop;

namespace ViWer.App.Infrastructure;

/// <summary>Named-mutex single instance. A second launch asks the first to show itself, then exits.</summary>
public sealed class SingleInstance : IDisposable
{
    private const string MutexName = @"Local\ViWer.SingleInstance";
    private const string ActivationMessageName = "ViWer.ActivateExistingInstance";

    private readonly Mutex _mutex;
    private bool _ownsMutex;

    private SingleInstance(Mutex mutex, bool ownsMutex)
    {
        _mutex = mutex;
        _ownsMutex = ownsMutex;
    }

    public bool IsFirstInstance => _ownsMutex;

    public static SingleInstance Create()
    {
        // The Mutex constructor returns a handle even when the name exists; initiallyOwned only
        // controls whether this process owns it, so createdNew is the reliable first-instance test.
        var mutex = new Mutex(initiallyOwned: true, MutexName, out var createdNew);
        return new SingleInstance(mutex, createdNew);
    }

    public static void SignalFirstInstance()
    {
        var message = WindowInterop.RegisterWindowMessage(ActivationMessageName);
        if (message != 0)
        {
            WindowInterop.BroadcastMessage(message);
        }
    }

    public static int ActivationMessage => WindowInterop.RegisterWindowMessage(ActivationMessageName);

    public void Dispose()
    {
        if (_ownsMutex)
        {
            try
            {
                _mutex.ReleaseMutex();
            }
            catch (ApplicationException)
            {
                // Not owned on this thread; nothing to release.
            }

            _ownsMutex = false;
        }

        _mutex.Dispose();
    }
}
