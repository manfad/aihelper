using System.Collections.Concurrent;

namespace Pet.Perception.Uia;

/// <summary>
/// One dedicated MTA background thread for every UI Automation call, so UIA never runs on the WPF UI thread
/// (UIA clients on an STA UI thread can deadlock with providers in the same process) and calls never overlap.
/// </summary>
internal sealed class UiaThread : IDisposable
{
    private readonly BlockingCollection<Action> _queue = [];

    public UiaThread()
    {
        var thread = new Thread(Pump) { IsBackground = true, Name = "UI Automation scanner" };
        thread.SetApartmentState(ApartmentState.MTA);
        thread.Start();
    }

    /// <summary>Runs <paramref name="work"/> on the UIA thread after anything already queued.</summary>
    public Task<T> Run<T>(Func<T> work)
    {
        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        _queue.Add(() =>
        {
            try
            {
                completion.SetResult(work());
            }
            catch (OperationCanceledException ex)
            {
                completion.SetCanceled(ex.CancellationToken);
            }
            catch (Exception ex)
            {
                completion.SetException(ex);
            }
        });
        return completion.Task;
    }

    /// <summary>Stops accepting work. The thread is a background thread and is not joined: it may be inside a UIA
    /// call to a hung app, which must not block shutdown.</summary>
    public void Dispose() => _queue.CompleteAdding();

    private void Pump()
    {
        foreach (var work in _queue.GetConsumingEnumerable())
        {
            work();
        }
    }
}
