using System;
using System.Threading;

namespace GitCodeSearch.Utilities;

/// <summary>
/// The application runs once: a second start (e.g. from the Start menu while it waits in the notification area)
/// brings up the window of the first one and ends.
/// </summary>
internal sealed partial class SingleInstance : IDisposable
{
    /// <summary>
    /// Held while the first instance runs; "Local" names are per session of Windows, so every signed-in user has an instance of their own.
    /// </summary>
    private const string InstanceMutexName = @"Local\GitCodeSearch.Instance";

    /// <summary>
    /// Set by a second instance, which then ends: the first one brings up its window.
    /// </summary>
    private const string BringUpEventName = @"Local\GitCodeSearch.BringUp";

    private readonly Mutex _instanceMutex;
    private readonly EventWaitHandle? _bringUpEvent;
    private RegisteredWaitHandle? _bringUpWait;

    public SingleInstance()
    {
        _instanceMutex = new Mutex(initiallyOwned: true, InstanceMutexName, out bool createdNew);
        IsFirst = createdNew;
        if (createdNew)
            _bringUpEvent = new EventWaitHandle(false, EventResetMode.AutoReset, BringUpEventName);
    }

    public bool IsFirst { get; }

    /// <summary>
    /// Called by a second instance: asks the first one to bring up its window.
    /// </summary>
    public static void BringUpFirst()
    {
        // the first instance may take the foreground, which a process not started by the user may not
        _ = NativeMethods.AllowSetForegroundWindow(NativeMethods.ASFW_ANY);
        if (EventWaitHandle.TryOpenExisting(BringUpEventName, out var bringUp))
        {
            using (bringUp)
                bringUp.Set();
        }
    }

    /// <summary>
    /// Called by the first instance: runs the action, on a thread of the pool, each time a second instance was started.
    /// </summary>
    public void RegisterMainWindowBringUp(MainWindow window)
    {
        if (_bringUpEvent == null)
            throw new InvalidOperationException("Only the first instance is asked to bring up its window.");

        _bringUpWait?.Unregister(null);
        _bringUpWait = ThreadPool.RegisterWaitForSingleObject(_bringUpEvent,
            (state, timedOut) => window.Dispatcher.BeginInvoke(() => window.BringUp()),
            null, Timeout.Infinite, executeOnlyOnce: false);
    }

    public void Dispose()
    {
        _bringUpWait?.Unregister(null);
        _bringUpEvent?.Dispose();
        _instanceMutex.Dispose();
    }
}
