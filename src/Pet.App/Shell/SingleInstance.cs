using System.Windows.Threading;

namespace Pet.App.Shell;

/// <summary>
/// One pet per user session. The first launch owns a named mutex and listens on a named event;
/// a later launch sets the event (asking the first to show its pet) and exits.
/// </summary>
internal sealed class SingleInstance : IDisposable
{
    private const string MutexName = @"Local\aihelper.DesktopPet.Instance";
    private const string SignalName = @"Local\aihelper.DesktopPet.Show";

    private readonly Mutex _mutex;
    private readonly EventWaitHandle _signal;
    private RegisteredWaitHandle? _wait;

    private SingleInstance(Mutex mutex, EventWaitHandle signal)
    {
        _mutex = mutex;
        _signal = signal;
    }

    /// <summary>
    /// Claims the instance. Returns null when another instance already runs; in that case it has been
    /// asked to show its pet and this process should exit.
    /// </summary>
    public static SingleInstance? TryAcquire()
    {
        var mutex = new Mutex(initiallyOwned: true, MutexName, out var createdNew);
        var signal = new EventWaitHandle(false, EventResetMode.AutoReset, SignalName);
        if (createdNew)
        {
            return new SingleInstance(mutex, signal);
        }

        signal.Set();
        signal.Dispose();
        mutex.Dispose();
        return null;
    }

    /// <summary>Runs <paramref name="onShowRequested"/> on <paramref name="dispatcher"/> whenever a second launch signals.</summary>
    public void ListenForShowRequests(Dispatcher dispatcher, Action onShowRequested) =>
        _wait = ThreadPool.RegisterWaitForSingleObject(
            _signal,
            (_, _) => dispatcher.BeginInvoke(onShowRequested),
            state: null,
            millisecondsTimeOutInterval: Timeout.Infinite,
            executeOnlyOnce: false);

    /// <inheritdoc />
    public void Dispose()
    {
        _wait?.Unregister(null);
        _signal.Dispose();
        _mutex.ReleaseMutex();
        _mutex.Dispose();
    }
}
