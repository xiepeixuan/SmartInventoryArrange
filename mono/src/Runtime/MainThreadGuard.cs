using System;
using System.Threading;

namespace SmartInventoryArrange.Migration.Runtime;

// Construct only from the confirmed game-main-thread lifecycle callback.
internal sealed class MainThreadGuard
{
    private readonly int _threadId = Thread.CurrentThread.ManagedThreadId;
    internal void AssertCurrent()
    {
        if (Thread.CurrentThread.ManagedThreadId != _threadId)
            throw new InvalidOperationException("Mono runtime access outside the captured main thread.");
    }
}
