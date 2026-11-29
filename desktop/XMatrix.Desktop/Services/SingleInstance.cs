using System.Threading;
using Avalonia.Threading;

namespace XMatrix.Desktop.Services;

/// <summary>
/// Process-wide single-instance guard plus the wake-up channel the second copy
/// uses to bring the first window to the front.
///
/// <para>
/// Two kernel objects do the work, both in the <c>Global\</c> namespace so a
/// second copy started in another session (or by a different token) still sees
/// the same instance:
/// </para>
/// <list type="bullet">
///   <item><description>Mutex <c>Global\XMatrixDesktop.SingleInstance</c> — owning
///   it means "I am the first copy". A second copy fails to acquire it and exits.</description></item>
///   <item><description>Auto-reset event <c>Global\XMatrixDesktop.Wakeup</c> — the
///   second copy sets it; the first copy's waiter posts a UI-thread callback that
///   restores and fronts its window.</description></item>
/// </list>
/// <para>
/// If <c>Global\</c> creation is denied (a lockdown policy, a fresher Windows
/// build with a narrower default DACL), both objects are created in the
/// <c>Local\</c> namespace instead, which is still enough to serialise copies
/// running inside one logon session.
/// </para>
/// </summary>
internal sealed class SingleInstance : IDisposable
{
    internal const string GlobalMutexName = @"Global\XMatrixDesktop.SingleInstance";
    internal const string GlobalEventName = @"Global\XMatrixDesktop.Wakeup";
    internal const string LocalMutexName = @"Local\XMatrixDesktop.SingleInstance";
    internal const string LocalEventName = @"Local\XMatrixDesktop.Wakeup";

    private readonly Mutex _mutex;
    private readonly EventWaitHandle? _wake;
    private readonly bool _ownsMutex;
    private volatile bool _stopped;

    private SingleInstance(Mutex mutex, EventWaitHandle? wake, bool ownsMutex)
    {
        _mutex = mutex;
        _wake = wake;
        _ownsMutex = ownsMutex;
    }

    /// <summary>
    /// Acquire ownership for this process. Returns <c>false</c> when another copy
    /// already owns the mutex — the caller should then call
    /// <see cref="SignalExisting"/>, dispose what it got, and exit without
    /// creating any window.
    /// </summary>
    internal static bool TryAcquire(out SingleInstance? instance)
    {
        instance = null;

        foreach ((string mutexName, string eventName) in Candidates())
        {
            Mutex mutex;
            try
            {
                mutex = new Mutex(initiallyOwned: true, mutexName, out bool createdNew);
                if (!createdNew)
                {
                    mutex.Dispose();
                    return false;
                }
            }
            catch (Exception failure) when (
                failure is UnauthorizedAccessException
                    or WaitHandleCannotBeOpenedException
                    or IOException)
            {
                // This namespace is not usable from here; fall through to the next.
                continue;
            }

            EventWaitHandle? wake = null;
            try
            {
                wake = new EventWaitHandle(
                    initialState: false,
                    mode: EventResetMode.AutoReset,
                    name: eventName);
            }
            catch (Exception failure) when (
                failure is UnauthorizedAccessException
                    or IOException
                    or NotSupportedException)
            {
                // Wake-up channel is optional; a lone instance can run without it.
            }

            instance = new SingleInstance(mutex, wake, ownsMutex: true);
            return true;
        }

        // Both namespaces refused: never refuse to start the product because of a
        // policy — run unserialised and let the core's own guard prevent harm.
        instance = new SingleInstance(
            new Mutex(initiallyOwned: true, name: "Local\\XMatrixDesktop.Fallback." + Guid.NewGuid().ToString("N")),
            wake: null,
            ownsMutex: true);
        return true;
    }

    private static IEnumerable<(string Mutex, string Event)> Candidates()
    {
        yield return (GlobalMutexName, GlobalEventName);
        yield return (LocalMutexName, LocalEventName);
    }

    /// <summary>
    /// Tell the copy that owns the mutex to show itself. False means no listener
    /// answered (the first copy is still starting up or already dying).
    /// </summary>
    internal static bool SignalExisting()
    {
        if (!OperatingSystem.IsWindows())
        {
            return false;
        }

        foreach (string name in new[] { GlobalEventName, LocalEventName })
        {
            try
            {
                using EventWaitHandle handle = EventWaitHandle.OpenExisting(name);
                handle.Set();
                return true;
            }
            catch (Exception failure) when (
                failure is WaitHandleCannotBeOpenedException
                    or UnauthorizedAccessException
                    or IOException)
            {
                // Try the other namespace.
            }
        }

        return false;
    }

    /// <summary>
    /// Start the background waiter that turns a wake-up signal into a UI-thread
    /// callback. Safe to call once, after the window exists.
    /// </summary>
    internal void Listen(Action onWake)
    {
        ArgumentNullException.ThrowIfNull(onWake);
        EventWaitHandle? wake = _wake;
        if (wake is null)
        {
            return;
        }

        var thread = new Thread(() =>
        {
            while (!_stopped)
            {
                try
                {
                    if (!wake.WaitOne(TimeSpan.FromMilliseconds(500)))
                    {
                        continue;
                    }
                }
                catch (Exception failure) when (failure is ObjectDisposedException or AbandonedMutexException)
                {
                    return;
                }

                if (_stopped)
                {
                    return;
                }

                Dispatcher.UIThread.Post(onWake);
            }
        })
        {
            IsBackground = true,
            Name = "XMatrix.SingleInstance",
        };
        thread.Start();
    }

    public void Dispose()
    {
        if (_stopped)
        {
            return;
        }

        _stopped = true;

        try
        {
            _wake?.Set(); // unblock the waiter so the thread can observe _stopped
        }
        catch (ObjectDisposedException)
        {
        }

        _wake?.Dispose();

        if (_ownsMutex)
        {
            try
            {
                _mutex.ReleaseMutex();
            }
            catch (ApplicationException)
            {
                // Not the owner any more (or already released): nothing to undo.
            }
        }

        _mutex.Dispose();
    }
}