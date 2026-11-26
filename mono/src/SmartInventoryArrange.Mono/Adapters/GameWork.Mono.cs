using System.Collections;
using System.Runtime.CompilerServices;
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
    private static int _hostFrame=-1,_probeFrame;
    private static bool _hostPresent,_hostRunning,_loaderStoppedLogged,_suspended;
    private static bool _noticePending;
    private static bool _loaderReadFailed,_registryReadFailed,_unknownLogged;
    private static object? _loaderIdentity,_entry;
    private static bool _entrySearched;
    private enum HostState { UnknownLoader, Destroyed, Present, MissingId, Enabled, Disabled }
    internal static bool Running
    {
        get
        {
            if(!SmartArrangeMod.Lifecycle.Enabled)return false;
            if(_hostFrame!=Time.frameCount)
            {
                _hostFrame=Time.frameCount;
                RefreshHost();
                if(!_hostRunning&&!_loaderStoppedLogged)
                {
                    _loaderStoppedLogged=true;
                    MonoLog.Warning($"SIA_HOST_STOPPED running=false loader={_hostPresent}; native actions left alone");
                }
                else if(_hostRunning)_loaderStoppedLogged=false;
            }
            return _hostRunning;
        }
    }
    private static void RefreshHost()
    {
        _hostPresent=false;
        _hostRunning=true;
        if(_loaderReadFailed)return;
        HostState loader;
        try{loader=ReadLoader();}
        catch(Exception ex)
        {
            _loaderReadFailed=true;
            UnknownHost("loader-read-"+ex.GetType().Name);
            return;
        }
        if(loader==HostState.Destroyed){_hostRunning=false;return;}
        if(loader==HostState.UnknownLoader){UnknownHost("loader-not-observable");return;}
        _hostPresent=true;
        if(_registryReadFailed)return;
        HostState state;
        try{state=ReadEnabled();}
        catch(Exception ex)
        {
            _registryReadFailed=true;
            UnknownHost("registry-read-"+ex.GetType().Name);
            return;
        }
        if(state==HostState.Disabled)_hostRunning=false;
        if(state==HostState.MissingId)UnknownHost("mod-id-not-found");
    }

    // Keep optional game-member resolution inside these non-inlined calls:
    // if Mono cannot resolve a member while JITing one, RefreshHost can catch it.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static HostState ReadLoader()
    {
        var loader=ModLoader.Instance;
        if(!ReferenceEquals(loader,_loaderIdentity))
        {
            _loaderIdentity=loader;
            _entry=null;
            _entrySearched=_registryReadFailed=false;
        }
        if(ReferenceEquals(loader,null))return HostState.UnknownLoader;
        return loader==null?HostState.Destroyed:HostState.Present;
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static HostState ReadEnabled()
    {
        // Mods returns a shallow copy. Bind once per enabled lifetime/loader;
        // StopRunningMod updates IsEnabled on the same LoadedMod instance.
        if(!_entrySearched){_entrySearched=true;_entry=ReadRegistry();}
        return _entry is LoadedMod mod&&mod.Manifest?.ID==MonoDiagnostics.ModId
            ? (mod.IsEnabled?HostState.Enabled:HostState.Disabled):HostState.MissingId;
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static object? ReadRegistry()
    {
        var mods=ModLoader.Mods;
        if(mods!=null)
            for(int i=0;i<mods.Count;i++)
                if(mods[i]?.Manifest?.ID==MonoDiagnostics.ModId)return mods[i];
        return null;
    }
    private static void UnknownHost(string reason)
    {
        if(_unknownLogged)return;
        _unknownLogged=true;
        try{MonoLog.Warning("SIA_HOST_STATE_UNAVAILABLE reason="+reason+"; treating mod as running");}catch(Exception){}
    }
    internal static bool AutomaticAllowed=>Running&&!_suspended;
    internal static bool LoaderStopped=>_loaderStoppedLogged;
    internal static void Enabled()
    {_hostFrame=-1;_probeFrame=0;_loaderIdentity=_entry=null;_entrySearched=false;_loaderStoppedLogged=_suspended=_noticePending=_loaderReadFailed=_registryReadFailed=false;}
    internal static void Rejected(string api)
    {
        if(_suspended)return;
        _suspended=_noticePending=true;
        _probeFrame=Time.frameCount+120;
        MonoLog.Warning($"SIA_HOST_REJECTED api={api} running={Running} loader={_hostPresent} lifecycle={SmartArrangeMod.Lifecycle.Enabled}");
    }
    internal static void TickHost()
    {
        if(!Running||!_suspended||!StartupCompatibility.Available(CompatFeature.Scheduling))return;
        if(_noticePending&&Application.isFocused&&SettingsRuntime.Gui?.Model.IsOpen!=true)
        {
            _noticePending=false;
            ArrangeFeedback.CompatibilityNotice("游戏暂时停止了 SIA 的后台任务，自动功能暂停。",
                "The game has temporarily stopped SIA background tasks. Automatic features are paused.",
                "Игра временно остановила фоновые задачи SIA. Автоматические функции приостановлены.");
        }
        if(!Application.isFocused||Time.frameCount<_probeFrame)return;
        _probeFrame=Time.frameCount+120;
        try
        {
            bool entered=false;
            if((ModHelper.StartCoroutine(MonoDiagnostics.ModId,Probe(()=>entered=true))==null&&!entered)||
                !ModHelper.RunInBackground(MonoDiagnostics.ModId,ProbeBackground,null))return;
            _suspended=false;
            MonoLog.Msg("SIA_HOST_RECOVERED");
        }
        catch(Exception){/* Keep the episode paused; do not repeat an error each probe. */}
    }
    private static IEnumerator Probe(Action entered){entered();yield return null;}
    private static void ProbeBackground(CancellationToken token){}
    internal sealed class HostRejected : OperationCanceledException
    {internal HostRejected():base("Game scheduler not accepting SIA work."){}}

    internal static Task<T> Run<T>(Func<CancellationToken,T> work)
    {
        if(!StartupCompatibility.Available(CompatFeature.Scheduling))return Task.FromException<T>(new InvalidOperationException("Required game scheduler API is unavailable; see SIA_COMPAT_DISABLED."));
        return AutomaticAllowed?RunHosted(work):Task.FromException<T>(new HostRejected());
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
                Rejected("RunInBackground:false");
                if(Interlocked.CompareExchange(ref state,cancelled,queued)==queued)
                    completion.TrySetException(new HostRejected());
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

    internal static bool StartCoroutine(IEnumerator routine,Action? unstarted=null)
    {
        if(!StartupCompatibility.Available(CompatFeature.Scheduling))throw new InvalidOperationException("Required game scheduler API is unavailable; see SIA_COMPAT_DISABLED.");
        return StartHosted(routine,unstarted);
    }

    private static bool StartHosted(IEnumerator routine,Action? unstarted)
    {
        var owned=new OwnedRoutine(routine,unstarted);
        Coroutines.Add(owned);
        try
        {
            if(!AutomaticAllowed){owned.Dispose();return false;}
            // Unity can finish the iterator during StartCoroutine and return no handle.
            if(ModHelper.StartCoroutine(MonoDiagnostics.ModId,owned)!=null||owned.Entered)return true;
            Rejected("StartCoroutine:null");
            owned.Dispose();
            return false;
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
        internal bool Entered=>_entered;
        internal bool MissedFrameProgress=>_expectsFrame&&Time.frameCount-_lastAdvance>MissedFrames;
        private object? _current;
        public object Current=>_current!;
        public void Reset()=>throw new NotSupportedException();
        public bool MoveNext()
        {
            if(_routine==null)return false;
            if(!Running){Dispose();return false;}
            var previous=_advancing;_advancing=this;_entered=true;_lastAdvance=Time.frameCount;
            try
            {
                if(_routine.MoveNext())
                {
                    _current=_routine.Current;
                    _expectsFrame=_current is null or 0;
                    return true;
                }
            }
            catch(Exception ex){SortErrorRecord.External("owned-coroutine",ex);}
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
            _current=null;
            try{_stop.Cancel();}catch(Exception ex){SortErrorRecord.External("owned-coroutine-cancel",ex);}
            _stop.Dispose();
            try{if(!_entered)_unstarted?.Invoke();}catch(Exception ex){SortErrorRecord.External("owned-coroutine-unstarted",ex);}
            try{(routine as IDisposable)?.Dispose();}catch(Exception ex){SortErrorRecord.External("owned-coroutine-dispose",ex);}
        }
    }
}
