using System.Collections;
using System.Text;
using System.Threading.Tasks;
using HarmonyLib;
using SmartInventoryArrange.Migration.Runtime;

using SmartInventoryArrange.Core;
using UnityEngine;

namespace SmartInventoryArrange;

internal static class SmartArrangeMod
{
    private static bool _busy,_orphanedWorker;
    private static Task? _worker;
    // A host-stopped coroutine must not release search ownership while its pure
    // worker is still running. Existing Busy checks reap it on the main thread;
    // this does no inventory scanning and never waits for an unfinished task.
    internal static bool Busy
    {
        get
        {
            if(_orphanedWorker&&(_worker==null||_worker.IsCompleted))
            {
                if(_worker?.IsFaulted==true)_ = _worker.Exception;
                Search.Reset();_worker=null;_orphanedWorker=false;_busy=false;
            }
            return _busy||SmartInsertController.Busy;
        }
        set=>_busy=value;
    }
    internal static ConfigEntry<bool> KeepContainers = null!;
    internal static readonly RuntimeEpoch Lifecycle = new();
    private static readonly GlobalArrangeController Search = new();

    internal static void Run(GameGridInventory inventory, bool preserveContainers = false, Func<bool>? stillEligible = null, int batchIndex = 0, int batchTotal = 0, ArrangeUndo.Group? undoGroup=null)
    {
        NativeIdentity.AssertMainThread();
        if (!Lifecycle.Enabled) return;
        try{if(stillEligible!=null&&!stillEligible())return;}
        catch(Exception ex){SortErrorRecord.External("target-eligibility",ex);var rejected=ArrangeFeedback.Begin(batchIndex,batchTotal);ArrangeFeedback.Finish(rejected,ArrangeOutcome.Failed);return;}
        if (Busy || ArrangeUndo.Running || ArrangeUndo.NativeSorting || (batchTotal==0&&OpenInventoryBatch.PendingCount>0)) { ArrangeFeedback.Notice("已有整理任务正在执行。","An arrangement is already running."); MonoLog.Warning("Smart arrange ignored: an arrangement is already running."); return; }
        Busy = true;
        OrientationIntro.Preempt();
        var notice=ArrangeFeedback.Begin(batchIndex,batchTotal);
        var timing=ArrangeTiming.Begin();
        var error=new SortErrorRecord(preserveContainers,batchIndex,batchTotal,batchTotal>0?"shortcut":"context-menu");
        long generation=Lifecycle.Generation;
        var export=MonoDiagnostics.CreateExport();
        bool defaultOrientation=SettingsRuntime.DefaultOrientation;
        bool keepContainers=preserveContainers&&KeepContainers.Value;
        try{ModLoader.Instance.StartCoroutine(CaptureAndApply(inventory,keepContainers,preserveContainers,generation,stillEligible,notice,timing,error,export,defaultOrientation,undoGroup));}
        catch(Exception ex){Busy=false;Search.Reset();error.Write(ex);ArrangeFeedback.Finish(notice,ArrangeOutcome.Failed);timing?.Finish(notice.Outcome);}
    }

    private static IEnumerator CaptureAndApply(GameGridInventory inventory,bool keepContainers,bool preserveContainers,long generation,Func<bool>? stillEligible,ArrangeNotice notice,ArrangeTiming? timing,SortErrorRecord error,DetailedExport? export,bool defaultOrientation,ArrangeUndo.Group? undoGroup)
    {
        InventoryTransaction? tx=null;
        using var steps=InventoryTransaction.CaptureSteps(inventory,keepContainers,value=>tx=value,export).GetEnumerator();
        var budget=new CaptureFrameBudget();
        bool done=false;
        // Disposal releases Busy even if the host stops the coroutine mid-capture.
        try
        {
            while(!done)
            {
                Exception? failure=null;
                try
                {
                    NativeIdentity.AssertMainThread();
                    if(!Lifecycle.IsCurrent(generation))throw new OperationCanceledException("Mono lifecycle changed during capture.");
                    if(defaultOrientation!=SettingsRuntime.DefaultOrientation)throw new OperationCanceledException("Orientation setting changed during capture.");
                    if(stillEligible!=null&&!stillEligible())throw new OperationCanceledException("Capture target closed/rebound or batch disabled.");
                    if(budget.BeginFrame(UnityEngine.Time.unscaledDeltaTime*1000d,
                        ItemMouseDragHandler.current?.IsDraggingItem??false,
                        UnityEngine.Input.mouseScrollDelta.y!=0))
                    {
                        using(timing?.Measure(ArrangePhase.Capture))
                            do{done=!steps.MoveNext();}while(!done&&steps.Current!=1&&budget.CanContinue());
                        budget.EndFrame();
                    }
                }
                catch(Exception ex){failure=ex;}
                if(failure!=null)
                {
                    Search.Reset();
                    var outcome=failure is OperationCanceledException?ArrangeOutcome.Cancelled:
                        failure.Message.StartsWith("Game reports this inventory cannot be sorted.",StringComparison.Ordinal)?ArrangeOutcome.NotSortable:
                        failure is InvalidOperationException&&failure.Message.StartsWith("Snapshot guard",StringComparison.Ordinal)?ArrangeOutcome.InventoryChanged:ArrangeOutcome.Failed;
                    ArrangeFeedback.Finish(notice,outcome);
                    if(outcome==ArrangeOutcome.Failed||outcome==ArrangeOutcome.InventoryChanged)error.Write(failure,tx,null,outcome==ArrangeOutcome.InventoryChanged,outcome==ArrangeOutcome.InventoryChanged?"guard-rejection":"failure");
                    else MonoLog.Warning("Smart arrange capture stopped: "+failure.Message);
                    yield break;
                }
                if(!done)yield return null;
            }
            Exception? preparationFailure=null;
            try
            {
                error.Stage="prepare";
                MonoLog.Msg($"Smart arrange capture scheduling: slices={budget.Slices}, pausedFrames={budget.PausedFrames}, activeMs={budget.ActiveMs:F3}, maxSliceMs={budget.MaxSliceMs:F3}; atomic capture-complete guard included; soft budget, not a hard frame limit.");
                MonoLog.Msg("Smart arrange direction: defaultOrientation="+SettingsRuntime.DefaultOrientation);
                MonoLog.Msg($"Smart arrange mode: requested={(preserveContainers ? "preserve-containers" : "smart")}, keepContainers={keepContainers}, preservedContainers={tx!.PreservedContainerCount}");
                WriteInputs(tx,timing);
                MonoLog.Msg($"Smart arrange snapshot: {tx.Width}x{tx.Height}, occupancy={DeterministicSolver.OccupancyRatio(tx.Problem):P1}, mode={DeterministicSolver.DensityMode(tx.Problem)}, movable={tx.MovableCount}, fixed={tx.FixedCount}, categories={tx.CategoryCount}, multi-category={tx.MultiCategoryCount}, unknown={tx.UnknownCategoryCount}, detailedExport={tx.DetailedEnabled}");
                if(tx.MovableCount==0)
                {
                    WriteResult(tx,tx.OriginalPlacements,"empty",timing);
                    MonoLog.Msg("Smart arrange: warehouse is empty or contains only fixed items.");
                    ArrangeFeedback.Finish(notice,ArrangeOutcome.Empty);
                }
            }
            catch(Exception ex){preparationFailure=ex;}
            if(preparationFailure!=null){Search.Reset();error.Write(preparationFailure,tx);ArrangeFeedback.Finish(notice,ArrangeOutcome.Failed);yield break;}
            if(tx!.MovableCount==0)yield break;
            var routine=SolveAndApply(tx,generation,stillEligible,notice,timing,error,undoGroup);
            using var solve=routine as IDisposable;
            while(routine.MoveNext())yield return routine.Current;
        }
        finally
        {
            if(notice.Outcome==ArrangeOutcome.Running)ArrangeFeedback.Finish(notice,ArrangeOutcome.Cancelled);
            if(_worker!=null&&!_worker.IsCompleted){_orphanedWorker=true;Busy=true;}
            else{_worker=null;Busy=false;if(!Lifecycle.IsCurrent(generation))Search.Reset();}
            timing?.Finish(notice.Outcome);
            OrientationIntro.ArrangementFinished(defaultOrientation,notice.Outcome);
        }
    }

    private static IEnumerator SolveAndApply(InventoryTransaction tx, long generation, Func<bool>? stillEligible, ArrangeNotice notice, ArrangeTiming? timing, SortErrorRecord error, ArrangeUndo.Group? undoGroup)
    {
        bool applied=false;
        bool applicationStarted=false;
        bool validatingSnapshot=false;
        error.Stage="prepare";
        // Busy is the sole owner of Search; Invalidate defers Reset while Busy.
        // Begin uses only detached immutable data. Await completion before Reset,
        // cancellation or the main-thread request log can touch this controller.
        Task<GlobalArrangeController.Request> preparation;
        try{preparation=Task.Run(()=>{using var measure=timing?.Measure(ArrangePhase.Solve);tx.PrepareManaged();return Search.Begin(tx.Problem,tx.OriginalPlacements,tx.SessionContext,tx.DefaultOrientation);});}catch(Exception ex){preparation=Task.FromException<GlobalArrangeController.Request>(ex);}
        _worker=preparation;
        while(!preparation.IsCompleted)yield return null;
        _worker=null;
        GlobalArrangeController.Request? request=null;
        Task<(LayoutResult result,LayoutScore baseline,string Diagnostic,Native34Solver.SearchProgress progress)> task;
        try{
            if(preparation.IsFaulted)throw preparation.Exception!;
            if(preparation.IsCanceled)throw new OperationCanceledException("Detached preparation cancelled.");
            if(!Lifecycle.IsCurrent(generation))throw new OperationCanceledException("Mono lifecycle changed during preparation.");
            error.Stage="search-start";
            request=preparation.Result;
            MonoLog.Msg($"Smart arrange request: action={(request.Restarted ? "fresh-global" : "resume-frontier")}, input={request.InputSignature}, nodeBudget={request.NodeBudget}, previousNodes={request.Session.TotalNodes}");
            error.Stage="solve";
            task=Task.Run(()=>
        {
            using var measure=timing?.Measure(ArrangePhase.Solve);
            var progress=request.Session.Advance(request.NodeBudget,request.SolutionBatch);
            var baseline=DeterministicSolver.Evaluate(tx.Problem,tx.OriginalPlacements); // telemetry only
            return (result:tx.OrderInstances(progress.Result),baseline,Diagnostic:request.Session.Diagnostic,progress);
        });}
        catch(OperationCanceledException){task=Task.FromCanceled<(LayoutResult,LayoutScore,string,Native34Solver.SearchProgress)>(new System.Threading.CancellationToken(true));}
        catch(Exception ex){task=Task.FromException<(LayoutResult,LayoutScore,string,Native34Solver.SearchProgress)>(ex);}

        _worker=task;
        while (!task.IsCompleted) yield return null;
        _worker=null;

        try
        {
            if (task.IsFaulted)
                throw task.Exception ?? (Exception)new InvalidOperationException("Background solver failed.");
            if (task.IsCanceled)
                throw new OperationCanceledException("Background solver was cancelled.");

            error.Stage="pre-apply-validation";
            if (!Lifecycle.IsCurrent(generation)) throw new OperationCanceledException("Mono lifecycle changed before application; candidate discarded.");
            if(stillEligible!=null&&!stillEligible())throw new OperationCanceledException("Batch target closed/rebound or batch disabled; candidate discarded.");
            var solved = task.Result;
            var result = solved.result;
            notice.CanContinue=solved.progress.CanContinue;
            validatingSnapshot=true;
            using(timing?.Measure(ArrangePhase.Commit))tx.AssertSnapshotCurrent();
            validatingSnapshot=false;
            MonoLog.Msg($"Smart arrange search complete: batch={solved.progress.Batch}, newNodes={solved.progress.NewNodes}, totalNodes={solved.progress.TotalNodes}, newCandidates={solved.progress.NewCandidates}, uniqueCandidates={solved.progress.TotalCandidates}, canContinue={solved.progress.CanContinue}, reason={solved.progress.Reason}");
            if(!result.UsedFallback)tx.ValidateOrientationPolicy(result.Placements);
            int comparison = Native34Solver.SameLayout(result.Placements, tx.OriginalPlacements) ? 0 : 1;
            if (!Native34Solver.ValidateLayout(tx.Problem, result.Placements))
                throw new InvalidOperationException("Native34 final immutable geometry validation failed.");
            if (!result.Complete || result.UsedFallback || comparison <= 0)
            {
                Search.Complete(request!,tx.Problem,tx.OriginalPlacements);
                WriteResult(tx,tx.OriginalPlacements,"kept-original",timing);
                string reason = result.UsedFallback ? "no-fresh-complete-candidate-original-preserved" : solved.progress.Reason;
                var baselineSpace = DeterministicSolver.EvaluateSpaceMetrics(tx.Problem, tx.OriginalPlacements);
                string firstDifference = DeterministicSolver.FirstDifferingMetric(tx.Problem, result.Score, solved.baseline);
                MonoLog.Msg($"Smart arrange kept original layout: reason={reason}, firstDifference={firstDifference}, mode={DeterministicSolver.DensityMode(tx.Problem)}, occupancy={DeterministicSolver.OccupancyRatio(tx.Problem):P1}, candidate complete={result.Complete}, timeout={result.TimedOut}, fallback={result.UsedFallback}, elapsed={result.Elapsed.TotalMilliseconds:F1}ms, candidateSpace=holes:{result.Holes},narrow:{result.NarrowFragments}, baselineSpace=holes:{baselineSpace.holes},narrow:{baselineSpace.narrow},ragged:{baselineSpace.raggedness}, candidateVisual={VisualSummary(result.Score)}, baselineVisual={VisualSummary(solved.baseline)}, diagnostic={solved.Diagnostic}");
                ArrangeFeedback.Finish(notice,result.UsedFallback?ArrangeOutcome.NoCandidate:ArrangeOutcome.Unchanged);
                yield break;
            }

            applicationStarted=true;error.Stage="commit";
            if(stillEligible!=null&&!stillEligible())throw new OperationCanceledException("Batch target no longer eligible at commit.");
            using(timing?.Measure(ArrangePhase.Commit))tx.Apply(result.Placements);
            applied=true;error.Stage="post-commit";
            WriteResult(tx,result.Placements,"applied",timing);
            Search.Complete(request!,tx.Problem,result.Placements);
            int rotations = result.Placements.Count(p => p.Rotated);
            MonoLog.Msg($"Smart arrange success: mode={DeterministicSolver.DensityMode(tx.Problem)}, occupancy={DeterministicSolver.OccupancyRatio(tx.Problem):P1}, placed={result.Placements.Count}, horizontalExceptions={rotations}, holes={result.Holes}, narrowFragments={result.NarrowFragments}, elapsed={result.Elapsed.TotalMilliseconds:F1}ms, fallback={result.UsedFallback}, visual={VisualSummary(result.Score)}, splitGroups={DeterministicSolver.DescribeSplits(result.Placements)}, native34={solved.Diagnostic}");
            ArrangeFeedback.Finish(notice,ArrangeOutcome.Applied);
            try{if(Lifecycle.IsCurrent(generation))ArrangeUndo.Remember(tx.CreateUndo(),undoGroup);else ArrangeUndo.Discard(tx.UndoTarget);}
            catch(Exception recordError){ArrangeUndo.Discard(tx.UndoTarget);SortErrorRecord.External("mod-undo-record",recordError);}
        }
        catch (Exception ex)
        {
            Search.Reset();
            Exception? recovery=null;
            try {if(applied){using(timing?.Measure(ArrangePhase.Commit))tx.RestoreCapturedSnapshot();}}
            catch(Exception recoveryError){recovery=recoveryError;}
            WriteResult(tx,tx.OriginalPlacements,applied?"cancelled-restored":applicationStarted?"application-failed":"cancelled-before-apply",timing);
            bool changed=ex is InvalidOperationException&&ex.Message.StartsWith("Snapshot guard",StringComparison.Ordinal);
            var outcome=recovery!=null||tx.RollbackException!=null?ArrangeOutcome.Failed:ex is OperationCanceledException?ArrangeOutcome.Cancelled:validatingSnapshot&&changed?ArrangeOutcome.InventoryChanged:ArrangeOutcome.Failed;
            ArrangeFeedback.Finish(notice,outcome);
            if(outcome==ArrangeOutcome.Cancelled&&recovery==null&&tx.RollbackException==null)
                MonoLog.Warning("Smart arrange cancelled: "+ex.Message);
            else error.Write(ex,tx,recovery,outcome!=ArrangeOutcome.Failed,outcome==ArrangeOutcome.InventoryChanged?"guard-rejection":"failure");
        }
        finally
        {
            if (!Lifecycle.IsCurrent(generation)) Search.Reset();
            Busy = false;
        }
    }

    private static void WriteInputs(InventoryTransaction tx,ArrangeTiming? timing)
    {
        if(!tx.DetailedEnabled)return;
        WriteInputsCore(tx,timing);
    }
    private static void WriteInputsCore(InventoryTransaction tx,ArrangeTiming? timing)
    {
        using(timing?.Measure(ArrangePhase.Export))
        {
            MonoDiagnostics.TryExport(()=>MonoLog.Msg($"Smart arrange detail: {tx.WriteDiagnosticSnapshot()}"));
            MonoDiagnostics.TryExport(()=>MonoLog.Msg($"Smart arrange exact input: {tx.WriteExactInput()}"));
        }
    }
    private static void WriteResult(InventoryTransaction tx,IReadOnlyList<Placement> placements,string outcome,ArrangeTiming? timing)
    {
        if(!tx.DetailedEnabled)return;
        WriteResultCore(tx,placements,outcome,timing);
    }
    private static void WriteResultCore(InventoryTransaction tx,IReadOnlyList<Placement> placements,string outcome,ArrangeTiming? timing)
    {
        using(timing?.Measure(ArrangePhase.Export))MonoDiagnostics.TryExport(()=>tx.WriteResultSnapshot(placements,outcome));
    }

    internal static void Invalidate() { Lifecycle.Invalidate(); if (!Busy) Search.Reset(); }
    private static string VisualSummary(LayoutScore score) =>
        $"typeSplits={-score.NegativeTypeRuns},typeRows={score.SameTypeRowAlignment},typeEdges={score.SameTypeHorizontalContact},cohortSplits={-score.NegativeCohortRuns},cohortRows={score.CohortRowAlignment},cohortEdges={score.CohortHorizontalContact}";


}
