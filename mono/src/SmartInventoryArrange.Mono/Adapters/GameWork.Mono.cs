using System.Collections;
using System.Threading;
using System.Threading.Tasks;

namespace SmartInventoryArrange;

internal static class GameWork
{
    private static CancellationTokenSource _generation = new();
    private static readonly HashSet<OwnedRoutine> Coroutines = new();

    internal static Task<T> Run<T>(Func<CancellationToken,T> work)
    {
        if(!StartupCompatibility.Available(CompatFeature.Scheduling))return Task.FromException<T>(new InvalidOperationException("Required game scheduler API is unavailable; see SIA_COMPAT_DISABLED."));
        return RunHosted(work);
    }

    private static Task<T> RunHosted<T>(Func<CancellationToken,T> work)
    {
        var token = _generation.Token;
        var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        // The game may cancel its queued delegate before invoking it. Complete a
        // queued ticket on invalidation, but never release an executing search
        // until its delegate exits and relinquishes the mutable search session.
        const int queued=0, running=1, cancelled=2;
        int state=queued;
        void CancelQueued()
        {
            if(Interlocked.CompareExchange(ref state,cancelled,queued)==queued)
                completion.TrySetCanceled();
        }
        var registration=token.Register(CancelQueued);
        try
        {
            if(!ModHelper.RunInBackground(MonoDiagnostics.ModId, hostToken =>
            {
                if(Interlocked.CompareExchange(ref state,running,queued)!=queued)return;
                try
                {
                    using var linked=CancellationTokenSource.CreateLinkedTokenSource(token,hostToken);
                    linked.Token.ThrowIfCancellationRequested();
                    var result=work(linked.Token);
                    linked.Token.ThrowIfCancellationRequested();
                    completion.TrySetResult(result);
                }
                catch(OperationCanceledException){completion.TrySetCanceled();}
                catch(Exception ex){completion.TrySetException(ex);}
                finally{registration.Dispose();}
            },null))
            {
                CancelQueued();
                registration.Dispose();
            }
        }
        catch(Exception ex)
        {
            if(Interlocked.CompareExchange(ref state,cancelled,queued)==queued)
                completion.TrySetException(ex);
            registration.Dispose();
        }
        return completion.Task;
    }

    // Scheduling and invalidation are called on the game's main thread.
    internal static void CancelPendingAndRunning()
    {
        var previous=_generation;
        _generation=new();
        previous.Cancel();
    }

    internal static void StartCoroutine(IEnumerator routine)
    {
        if(!StartupCompatibility.Available(CompatFeature.Scheduling))throw new InvalidOperationException("Required game scheduler API is unavailable; see SIA_COMPAT_DISABLED.");
        StartHosted(routine);
    }

    private static void StartHosted(IEnumerator routine)
    {
        var owned=new OwnedRoutine(routine);
        Coroutines.Add(owned);
        try
        {
            if(ModHelper.StartCoroutine(MonoDiagnostics.ModId,owned)==null)
                throw new OperationCanceledException("The game did not start this mod coroutine.");
        }
        catch
        {
            owned.Dispose();
            throw;
        }
    }

    internal static void DisposeCoroutines()
    {
        // The host stops the Unity handle but its Guarded iterator does not
        // dispose our iterator. Explicit disposal releases Busy/undo ownership.
        foreach(var routine in Coroutines.ToArray())
        {
            try{routine.Dispose();}
            catch(Exception ex){MonoLog.Warning("Coroutine cleanup: "+ex.Message);}
        }
    }

    private sealed class OwnedRoutine : IEnumerator, IDisposable
    {
        private IEnumerator? _routine;
        internal OwnedRoutine(IEnumerator routine)=>_routine=routine;
        public object Current=>_routine!.Current;
        public void Reset()=>throw new NotSupportedException();
        public bool MoveNext()
        {
            try{if(_routine?.MoveNext()==true)return true;}
            catch{Dispose();throw;}
            Dispose();
            return false;
        }
        public void Dispose()
        {
            var routine=_routine;
            _routine=null;
            Coroutines.Remove(this);
            (routine as IDisposable)?.Dispose();
        }
    }
}
