using System.Threading;

namespace DeskNote;

internal sealed class SingleInstance : IDisposable
{
    private readonly Mutex _mutex;
    private readonly EventWaitHandle _activation;
    private RegisteredWaitHandle? _activationWait;

    public bool IsFirstInstance { get; }

    public SingleInstance(string name = @"Local\DeskNote.SingleInstance")
    {
        // Share the lock across executable paths and versions, including older builds.
        _activation = new EventWaitHandle(false, EventResetMode.AutoReset, name + ".Activate");
        _mutex = new Mutex(false, name);
        try
        {
            IsFirstInstance = _mutex.WaitOne(0);
        }
        catch (AbandonedMutexException)
        {
            // A crashed owner leaves the mutex acquired by this thread.
            IsFirstInstance = true;
        }
    }

    public void RequestActivation() => _activation.Set();

    public void ListenForActivation(SynchronizationContext context, Action activate)
    {
        // Retain requests received before the first window and message loop are ready.
        _activationWait = ThreadPool.RegisterWaitForSingleObject(
            _activation,
            (_, _) => context.Post(_ => activate(), null),
            null,
            Timeout.Infinite,
            executeOnlyOnce: false);
    }

    public void StopListening()
    {
        var registration = Interlocked.Exchange(ref _activationWait, null);
        if (registration is not null)
        {
            using var stopped = new ManualResetEvent(false);
            if (registration.Unregister(stopped))
            {
                stopped.WaitOne();
            }
        }
    }

    public void Dispose()
    {
        StopListening();
        _activation.Dispose();
        if (IsFirstInstance)
        {
            _mutex.ReleaseMutex();
        }

        _mutex.Dispose();
    }
}
