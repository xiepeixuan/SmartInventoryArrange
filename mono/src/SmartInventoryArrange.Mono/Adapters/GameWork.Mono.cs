using System.Collections;
using System.Threading;
using System.Threading.Tasks;
using UnityEngine;

namespace SmartInventoryArrange;

internal static class GameWork
{
    private static CancellationTokenSource _generation = new();
    private static readonly HashSet<OwnedRoutine> Coroutines = new();
    private static OwnedRoutine? _advancing;
    private const int MissedFrames=8;

    internal static Task<T> Run<T>(Func<CancellationToken,T> work)
    {
        if(!StartupCompatibility.Available(CompatFeature.Scheduling))return Task.FromException<T>(new InvalidOperationException("Required game scheduler API is unavailable; see SIA_COMPAT_DISABLED."));
        return RunHosted(work);
    }

    private static Task<T> RunHosted<T>(Func<CancellationToken,T> work)
    {
        var token = _advancing?.Token??_generation.Token;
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

    internal static void StartCoroutine(IEnumerator routine,Action? unstarted=null)
    {
        if(!StartupCompatibility.Available(CompatFeature.Scheduling))throw new InvalidOperationException("Required game scheduler API is unavailable; see SIA_COMPAT_DISABLED.");
        StartHosted(routine,unstarted);
    }

    private static void StartHosted(IEnumerator routine,Action? unstarted)
    {
        var owned=new OwnedRoutine(routine,unstarted);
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

    // The game owns the coroutine handle. Its outer iterator can be stopped
    // without disposing our inner iterator. Watch only known frame-yields,
    // not the duration of a solve or scaled/real time.
    internal static void ReapStopped()
    {
        if(!Application.isFocused)return;
        while(true)
        {
            OwnedRoutine? stopped=null;
            foreach(var routine in Coroutines)
                if(routine.MissedFrameProgress){stopped=routine;break;}
            if(stopped==null)return;
            InputRecovery.PatchFault("owned-coroutine-stopped",new OperationCanceledException("The game's coroutine stopped advancing; releasing this mod's operation."));
            try{stopped.Dispose();}catch(Exception ex){InputRecovery.PatchFault("owned-coroutine-dispose",ex);}
        }
    }

    private sealed class OwnedRoutine : IEnumerator, IDisposable
    {
        private IEnumerator? _routine;
        private readonly Action? _unstarted;
        private readonly CancellationTokenSource _stop=CancellationTokenSource.CreateLinkedTokenSource(_generation.Token);
        private int _lastAdvance=Time.frameCount;
        private bool _entered,_expectsFrame=true;
        internal OwnedRoutine(IEnumerator routine,Action? unstarted){_routine=routine;_unstarted=unstarted;}
        internal CancellationToken Token=>_stop.Token;
        internal bool MissedFrameProgress=>_expectsFrame&&Time.frameCount-_lastAdvance>MissedFrames;
        public object Current=>_routine?.Current!;
        public void Reset()=>throw new NotSupportedException();
        public bool MoveNext()
        {
            if(_routine==null)return false;
            var previous=_advancing;_advancing=this;_entered=true;_lastAdvance=Time.frameCount;
            try
            {
                if(_routine.MoveNext())
                {
                    _expectsFrame=_routine.Current is null or 0;
                    return true;
                }
            }
            catch{Dispose();throw;}
            finally{_advancing=previous;}
            Dispose();
            return false;
        }
        public void Dispose()
        {
            var routine=_routine;
            if(routine==null)return;
            _routine=null;
            Coroutines.Remove(this);
            try{_stop.Cancel();}
            finally
            {
                _stop.Dispose();
                if(!_entered)_unstarted?.Invoke();
                (routine as IDisposable)?.Dispose();
            }
        }
    }
}
