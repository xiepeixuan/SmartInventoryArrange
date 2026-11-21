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
            return _busy||ArrangeSelfCheck.Running||SmartInsertController.Busy||PostInsertArrange.Applying||FixedPlacementController.Busy;
        }
        set=>_busy=value;
    }
    internal static ConfigEntry<bool> KeepContainers = null!;
    internal static bool ShouldKeepContainers(bool preserveMode)=>preserveMode&&KeepContainers.Value;
    internal static readonly RuntimeEpoch Lifecycle = new();
    private static readonly GlobalArrangeController Search = new();
    private static readonly FinalLayoutCache LayeredFinalResults = new();
    internal static void ClearLayeredFinalResults()=>LayeredFinalResults.Clear();
    internal static void ResetNativeComparison()=>Search.Reset();

    internal static void Run(GameGridInventory inventory, bool preserveContainers = false, Func<bool>? stillEligible = null, int batchIndex = 0, int batchTotal = 0, ArrangeUndo.Group? undoGroup=null)
    {
        NativeIdentity.AssertMainThread();
        if (!Lifecycle.Enabled) return;
        if(!StartupCompatibility.Use(CompatFeature.Scheduling))
        {ArrangeFeedback.PlacementNotice("当前游戏缺少整理必需接口，请更新游戏并查看 SIA_COMPAT_DISABLED 日志。","Required arrange APIs are missing. Update the game; see SIA_COMPAT_DISABLED in the log.");return;}
        try{if(stillEligible!=null&&!stillEligible())return;}
        catch(Exception ex){SortErrorRecord.External("target-eligibility",ex);var rejected=ArrangeFeedback.Begin(batchIndex,batchTotal);ArrangeFeedback.Finish(rejected,ArrangeOutcome.Failed);return;}
        if (Busy || ArrangeUndo.Running || ArrangeUndo.NativeSorting || (batchTotal==0&&OpenInventoryBatch.PendingCount>0)) { ArrangeFeedback.Notice("已有整理任务正在执行。","An arrangement is already running."); MonoLog.Warning("Smart arrange ignored: an arrangement is already running."); return; }
        bool defaultOrientation=SettingsRuntime.DefaultOrientation;
        var click=new PlayerClickTiming(defaultOrientation,false,SettingsRuntime.CompareNative63);
        PostInsertArrange.PrioritizePlayer(inventory);
        Busy = true;
        OrientationIntro.Preempt();SettingsIntro.Preempt();
        var notice=ArrangeFeedback.Begin(batchIndex,batchTotal);
        var timing=ArrangeTiming.Begin();
        var error=new SortErrorRecord(preserveContainers,batchIndex,batchTotal,batchTotal>0?"shortcut":"context-menu");
        long generation=Lifecycle.Generation;
        var export=MonoDiagnostics.CreateExport();
        bool keepContainers=ShouldKeepContainers(preserveContainers);
        try{GameWork.StartCoroutine(CaptureAndApply(inventory,keepContainers,preserveContainers,generation,stillEligible,notice,timing,error,export,defaultOrientation,undoGroup,click));}
        catch(Exception ex){Busy=false;Search.Reset();error.Write(ex);ArrangeFeedback.Finish(notice,ArrangeOutcome.Failed);click.Finish(notice.Outcome,timing);}
    }

    internal static void RunAfterInsert(PostInsertArrange.Job job,ArrangeUndo.Group undoGroup)
    {
        var notice=ArrangeFeedback.Begin(silent:true);
        PlayerClickTiming? click=null;
        ArrangeTiming? timing=null;
        try
        {
            if(!PostInsertArrange.Eligible(job)){job.Finished=true;return;}
            bool defaultOrientation=SettingsRuntime.DefaultOrientation;
            click=new PlayerClickTiming(defaultOrientation,true,SettingsRuntime.CompareNative63);
            timing=ArrangeTiming.Begin();
            var error=new SortErrorRecord(job.Preserve,source:"post-insert-arrange");
            GameWork.StartCoroutine(CaptureAndApply(job.Grid,job.Keep,job.Preserve,job.Generation,()=>PostInsertArrange.Eligible(job),notice,timing,error,null,defaultOrientation,undoGroup,click,job));
        }
        catch(Exception ex){job.Finished=true;SortErrorRecord.External("post-insert-start",ex);click?.Finish(ArrangeOutcome.Failed,timing);}
    }

    private static IEnumerator CaptureAndApply(GameGridInventory inventory,bool keepContainers,bool preserveContainers,long generation,Func<bool>? stillEligible,ArrangeNotice notice,ArrangeTiming? timing,SortErrorRecord error,DetailedExport? export,bool defaultOrientation,ArrangeUndo.Group? undoGroup,PlayerClickTiming click,PostInsertArrange.Job? automatic=null)
    {
        var search=automatic?.Search??Search;
        InventoryTransaction? tx=null;
        // Preserve the installed .63 setting on paths outside the test dispatch.
        bool compactLayout=defaultOrientation&&SettingsRuntime.CompactDefaultLayout;
        using var steps=InventoryTransaction.CaptureSteps(inventory,keepContainers,value=>tx=value,export).GetEnumerator();
        var budget=new CaptureFrameBudget(click.BaselineFrameMs);
        bool done=false;
        // Disposal releases Busy even if the host stops the coroutine mid-capture.
        try
        {
            using(timing?.Measure(ArrangePhase.CaptureWall))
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
                    click.SampleFrame();
                    if(budget.BeginFrame(PlayerFrameClock.Delta(),
                        ItemMouseDragHandler.current?.IsDraggingItem??false,
                        false))
                    {
                        using(timing?.Measure(ArrangePhase.Capture))
                            done=budget.RunSlice(steps);
                        budget.EndFrame();
                    }
                }
                catch(Exception ex){failure=ex;}
                if(failure!=null)
                {
                    search.Reset();
                    var outcome=failure is OperationCanceledException?ArrangeOutcome.Cancelled:
                        failure.Message.StartsWith("Game reports this inventory cannot be sorted.",StringComparison.Ordinal)?ArrangeOutcome.NotSortable:
                        failure is InvalidOperationException&&failure.Message.StartsWith("Snapshot guard",StringComparison.Ordinal)?ArrangeOutcome.InventoryChanged:ArrangeOutcome.Failed;
                    ArrangeFeedback.Finish(notice,outcome);
                    if(outcome==ArrangeOutcome.Failed||outcome==ArrangeOutcome.InventoryChanged)error.Write(failure,tx,null,outcome==ArrangeOutcome.InventoryChanged,outcome==ArrangeOutcome.InventoryChanged?"guard-rejection":"failure");
                    else MonoLog.Warning("Smart arrange capture stopped: "+failure.Message);
                    yield break;
                }
                if(!done){click.CaptureWaitFrames++;yield return null;}
            }
            }
            Exception? preparationFailure=null;
            try
            {
                error.Stage="prepare";
                click.ReadDimensions(tx!.Problem);
                MonoLog.Msg($"Smart arrange capture scheduling: slices={budget.Slices}, pausedFrames={budget.PausedFrames}; atomic capture-complete guard included; soft budget, not a hard frame limit.");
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
            if(preparationFailure!=null){search.Reset();error.Write(preparationFailure,tx);ArrangeFeedback.Finish(notice,ArrangeOutcome.Failed);yield break;}
            if(tx!.MovableCount==0)yield break;
            var routine=SolveAndApply(tx,generation,stillEligible,notice,timing,error,undoGroup,search,automatic,compactLayout,click);
            using var solve=routine as IDisposable;
            while(routine.MoveNext())yield return routine.Current;
        }
        finally
        {
            if(notice.Outcome==ArrangeOutcome.Running)ArrangeFeedback.Finish(notice,ArrangeOutcome.Cancelled);
            if(automatic!=null){automatic.Outcome=notice.Outcome;automatic.Finished=true;}
            else
            {
                if(_worker!=null&&!_worker.IsCompleted){_orphanedWorker=true;Busy=true;}
                else{_worker=null;Busy=false;if(!Lifecycle.IsCurrent(generation))Search.Reset();}
                OrientationIntro.ArrangementFinished(defaultOrientation,notice.Outcome);
                if(Lifecycle.IsCurrent(generation))
                {
                    SettingsIntro.ArrangementFinished(notice.Outcome);
                    ReleaseNotice.ManualArrangementFinished(notice.Outcome);
                }
            }
            click.Finish(notice.Outcome,timing);
        }
    }

    private static IEnumerator SolveAndApply(InventoryTransaction tx, long generation, Func<bool>? stillEligible, ArrangeNotice notice, ArrangeTiming? timing, SortErrorRecord error, ArrangeUndo.Group? undoGroup,GlobalArrangeController search,PostInsertArrange.Job? automatic,bool compactLayout,PlayerClickTiming click)
    {
        bool layered=PlayerTestBuild.UseBlockSegment(tx.DefaultOrientation,automatic!=null,tx.FixedCount,click.HasGun,click.NativeEngine);
        if(!layered)click.LegacyPath=automatic==null?ClickPath.LegacyManual:ClickPath.LegacyAutomatic;
        void Track(Task? worker){if(automatic==null)_worker=worker;else automatic.Worker=worker;}
        bool applied=false;
        bool applicationStarted=false;
        bool validatingSnapshot=false;
        error.Stage="prepare";
        // Busy is the sole owner of Search; Invalidate defers Reset while Busy.
        // Begin uses only detached immutable data. Await completion before Reset,
        // cancellation or the main-thread request log can touch this controller.
        Task<GlobalArrangeController.Request?> preparation;
        using(timing?.Measure(ArrangePhase.PrepareWall))
        {
        try{preparation=GameWork.Run(token=>{using var measure=timing?.Measure(ArrangePhase.Solve);tx.PrepareManaged();token.ThrowIfCancellationRequested();return layered?(GlobalArrangeController.Request?)null:search.Begin(tx.Problem,tx.OriginalPlacements,tx.SessionContext,tx.DefaultOrientation,compactLayout);});}catch(Exception ex){preparation=Task.FromException<GlobalArrangeController.Request?>(ex);}
        Track(preparation);
        while(!preparation.IsCompleted){click.PrepareWaitFrames++;yield return null;click.SampleFrame();}
        Track(null);
        }
        GlobalArrangeController.Request? request=null;
        Task<(LayoutResult result,LayoutScore? baseline,string Diagnostic,Native34Solver.SearchProgress progress)> task;
        using(timing?.Measure(ArrangePhase.SolveWall))
        {
        try{
            if(preparation.IsFaulted)throw preparation.Exception!;
            if(preparation.IsCanceled)throw new OperationCanceledException("Detached preparation cancelled.");
            if(!Lifecycle.IsCurrent(generation))throw new OperationCanceledException("Mono lifecycle changed during preparation.");
            if(automatic!=null&&stillEligible?.Invoke()!=true)throw new OperationCanceledException("Post-insert request superseded before search.");
            error.Stage="search-start";
            request=preparation.Result;
            if(request!=null)MonoLog.Msg($"Smart arrange request: action={(request.Restarted ? "fresh-global" : "resume-frontier")}, input={request.InputSignature}, nodeBudget={request.NodeBudget}, previousNodes={request.Session.TotalNodes}");
            error.Stage="solve";
            task=GameWork.Run(token=>
        {
            using var measure=timing?.Measure(ArrangePhase.Solve);
            if(layered)
            {
                using var chooser=new BlockSegmentArrangeController(LayeredFinalResults);
                var pick=chooser.Arrange(tx.Problem,tx.OriginalPlacements,tx.SessionContext,true,cancel:token,routeGunsToCanonical63:true);
                click.Pick=pick;
                if(!pick.Applicable)throw new InvalidOperationException("Detached layout rejected: "+pick.Path+": "+pick.Reason);
                // Legal .63 fallback is an actual final layout, not the native engine's no-op sentinel.
                var detached=new LayoutResult(true,pick.Placements,default,false,false,TimeSpan.FromMilliseconds(pick.TotalMs),pick.Counts.E,0);
                long nodes=pick.Search?.Work??0;
                var layerProgress=new Native34Solver.SearchProgress(detached,1,nodes,nodes,pick.CandidateCount,pick.CandidateCount,
                    pick.CandidateCount,true,true,false,pick.Reason);
                return (result:detached,baseline:(LayoutScore?)null,Diagnostic:"block-segment-rc/"+pick.Path,progress:layerProgress);
            }
            var progress=request!.Session.Advance(request.NodeBudget,request.SolutionBatch,token);
            bool collect=request.Session.CollectsDiagnostics;
            LayoutScore? baseline=collect?DeterministicSolver.Evaluate(tx.Problem,tx.OriginalPlacements):null;
            return (result:tx.OrderInstances(progress.Result,collect),baseline,Diagnostic:request.Session.Diagnostic,progress);
        });}
        catch(OperationCanceledException){task=Task.FromCanceled<(LayoutResult,LayoutScore?,string,Native34Solver.SearchProgress)>(new System.Threading.CancellationToken(true));}
        catch(Exception ex){task=Task.FromException<(LayoutResult,LayoutScore?,string,Native34Solver.SearchProgress)>(ex);}

        Track(task);
        while (!task.IsCompleted){click.SolveWaitFrames++;yield return null;click.SampleFrame();}
        Track(null);
        }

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
            if(!layered)click.LegacySolveMs=solved.progress.Result.Elapsed.TotalMilliseconds;
            notice.CanContinue=solved.progress.CanContinue;
            validatingSnapshot=true;
            using(timing?.Measure(ArrangePhase.Commit))tx.AssertSnapshotCurrent();
            validatingSnapshot=false;
            MonoLog.Msg($"Smart arrange search complete: batch={solved.progress.Batch}, newNodes={solved.progress.NewNodes}, totalNodes={solved.progress.TotalNodes}, newCandidates={solved.progress.NewCandidates}, uniqueCandidates={solved.progress.TotalCandidates}, canContinue={solved.progress.CanContinue}, reason={solved.progress.Reason}");
            int comparison;
            using(timing?.Measure(ArrangePhase.Commit))
            {
                if(!result.UsedFallback)tx.ValidateOrientationPolicy(result.Placements);
                comparison = Native34Solver.SameLayout(result.Placements, tx.OriginalPlacements) ? 0 : 1;
                if (!Native34Solver.ValidateLayout(tx.Problem, result.Placements))
                    throw new InvalidOperationException("Native34 final immutable geometry validation failed.");
            }
            // Still in the same main-thread step, after the snapshot guard and
            // before any Apply. The user opted into this specific data export.
            if(layered)click.SnapshotFallback(tx,timing);
            if (!result.Complete || result.UsedFallback || comparison <= 0)
            {
                if(layered)
                {
                    WriteResult(tx,tx.OriginalPlacements,"kept-original",timing);
                    ArrangeFeedback.Finish(notice,ArrangeOutcome.Unchanged);
                    yield break;
                }
                using(timing?.Measure(ArrangePhase.Commit))search.Complete(request!,tx.Problem,tx.OriginalPlacements);
                WriteResult(tx,tx.OriginalPlacements,"kept-original",timing);
                string reason = result.UsedFallback ? "no-fresh-complete-candidate-original-preserved" : solved.progress.Reason;
                string detail=", diagnostics=not-collected";
                if(solved.baseline is LayoutScore baseline)
                {
                    var space=DeterministicSolver.EvaluateSpaceMetrics(tx.Problem,tx.OriginalPlacements);
                    detail=$", firstDifference={DeterministicSolver.FirstDifferingMetric(tx.Problem,result.Score,baseline)}, baselineSpace=holes:{space.holes},narrow:{space.narrow},ragged:{space.raggedness}, candidateVisual={VisualSummary(result.Score)}, baselineVisual={VisualSummary(baseline)}, diagnostic={solved.Diagnostic}";
                }
                MonoLog.Msg($"Smart arrange kept original layout: reason={reason}, mode={DeterministicSolver.DensityMode(tx.Problem)}, occupancy={DeterministicSolver.OccupancyRatio(tx.Problem):P1}, candidate complete={result.Complete}, timeout={result.TimedOut}, fallback={result.UsedFallback}, candidateSpace=holes:{result.Holes},narrow:{result.NarrowFragments}{detail}");
                ArrangeFeedback.Finish(notice,result.UsedFallback?ArrangeOutcome.NoCandidate:ArrangeOutcome.Unchanged);
                yield break;
            }

            applicationStarted=true;error.Stage="commit";
            if(stillEligible!=null&&!stillEligible())throw new OperationCanceledException("Batch target no longer eligible at commit.");
            if(automatic!=null)PostInsertArrange.Applying=true;
            using(timing?.Measure(ArrangePhase.Commit))tx.Apply(result.Placements);
            applied=true;error.Stage="post-commit";
            WriteResult(tx,result.Placements,"applied",timing);
            if(!layered)using(timing?.Measure(ArrangePhase.Commit))search.Complete(request!,tx.Problem,result.Placements);
            int rotations = result.Placements.Count(p => p.Rotated);
            if(!layered)
            {
                string visual=solved.baseline.HasValue?$", visual={VisualSummary(result.Score)}, splitGroups={DeterministicSolver.DescribeSplits(result.Placements)}, native34={solved.Diagnostic}":", diagnostics=not-collected";
                MonoLog.Msg($"Smart arrange success: mode={DeterministicSolver.DensityMode(tx.Problem)}, occupancy={DeterministicSolver.OccupancyRatio(tx.Problem):P1}, placed={result.Placements.Count}, horizontalExceptions={rotations}, holes={result.Holes}, narrowFragments={result.NarrowFragments}, fallback={result.UsedFallback}{visual}");
            }
            ArrangeFeedback.Finish(notice,ArrangeOutcome.Applied);
            try{using(timing?.Measure(ArrangePhase.Commit)){if(Lifecycle.IsCurrent(generation))ArrangeUndo.Remember(tx.CreateUndo(),undoGroup);else ArrangeUndo.Discard(tx.UndoTarget);}}
            catch(Exception recordError){ArrangeUndo.Discard(tx.UndoTarget);SortErrorRecord.External("mod-undo-record",recordError);}
        }
        catch (Exception ex)
        {
            search.Reset();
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
            if (!Lifecycle.IsCurrent(generation)) search.Reset();
            if(automatic==null)Busy=false;else PostInsertArrange.Applying=false;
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

    internal static void Invalidate() { Lifecycle.Invalidate(); GameWork.CancelPendingAndRunning(); if (!Busy) Search.Reset(); }
    private static string VisualSummary(LayoutScore score) =>
        $"typeSplits={-score.NegativeTypeRuns},typeRows={score.SameTypeRowAlignment},typeEdges={score.SameTypeHorizontalContact},cohortSplits={-score.NegativeCohortRuns},cohortRows={score.CohortRowAlignment},cohortEdges={score.CohortHorizontalContact}";


}
