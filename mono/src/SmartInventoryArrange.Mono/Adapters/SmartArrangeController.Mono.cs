using System.Collections;
using System.Text;
using System.Threading;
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
            return _busy||SmartInsertController.Busy||PostInsertArrange.Applying||FixedPlacementController.Busy;
        }
        set=>_busy=value;
    }
    internal static ConfigEntry<bool> KeepContainers = null!;
    internal static bool ShouldKeepContainers(bool preserveMode)=>preserveMode&&KeepContainers.Value;
    internal static readonly RuntimeEpoch Lifecycle = new();
    private static readonly GlobalArrangeController Search = new();
    private static readonly FinalLayoutCache LayeredFinalResults = new();
    internal static void ClearLayeredFinalResults()=>LayeredFinalResults.Clear();

    internal static void Run(GameGridInventory inventory, bool preserveContainers = false, Func<bool>? stillEligible = null, int batchIndex = 0, int batchTotal = 0, ArrangeUndo.Group? undoGroup=null)
    {
        NativeIdentity.AssertMainThread();
        if (!Lifecycle.Enabled) return;
        if(!StartupCompatibility.Use(CompatFeature.Scheduling))
        {CompatibilityMessages.Show(CompatFeature.Scheduling);return;}
        try{if(stillEligible!=null&&!stillEligible())return;}
        catch(Exception ex){SortErrorRecord.External("target-eligibility",ex);var rejected=ArrangeFeedback.Begin(batchIndex,batchTotal);ArrangeFeedback.Finish(rejected,ArrangeOutcome.Failed);return;}
        if (Busy || ArrangeUndo.Running || ArrangeUndo.NativeSorting || (batchTotal==0&&OpenInventoryBatch.PendingCount>0)) { ArrangeFeedback.Notice("已有整理任务正在执行。","An arrangement is already running."); MonoLog.Warning("Smart arrange ignored: an arrangement is already running."); return; }
        bool defaultOrientation=SettingsRuntime.DefaultOrientation;
        double baselineFrameMs=CaptureFrameClock.Baseline();
        PostInsertArrange.PrioritizePlayer(inventory);
        Busy = true;
        OrientationIntro.Preempt();SettingsIntro.Preempt();
        var notice=ArrangeFeedback.Begin(batchIndex,batchTotal);
        var error=new SortErrorRecord(preserveContainers,batchIndex,batchTotal,batchTotal>0?"shortcut":"context-menu");
        long generation=Lifecycle.Generation;
        var export=MonoDiagnostics.CreateExport();
        bool keepContainers=ShouldKeepContainers(preserveContainers);
        try{GameWork.StartCoroutine(CaptureAndApply(inventory,keepContainers,preserveContainers,generation,stillEligible,notice,error,export,defaultOrientation,undoGroup,baselineFrameMs),
            ()=>{Busy=false;Search.Reset();ArrangeFeedback.Finish(notice,ArrangeOutcome.Cancelled);});}
        catch(Exception ex){Busy=false;Search.Reset();error.Write(ex);ArrangeFeedback.Finish(notice,ArrangeOutcome.Failed);}
    }

    internal static void RunAfterInsert(PostInsertArrange.Job job,ArrangeUndo.Group undoGroup)
    {
        var notice=ArrangeFeedback.Begin(silent:true);
        try
        {
            if(!PostInsertArrange.Eligible(job)){job.Finished=true;return;}
            bool defaultOrientation=SettingsRuntime.DefaultOrientation;
            double baselineFrameMs=CaptureFrameClock.Baseline();
            var error=new SortErrorRecord(job.Preserve,source:"post-insert-arrange");
            GameWork.StartCoroutine(CaptureAndApply(job.Grid,job.Keep,job.Preserve,job.Generation,()=>PostInsertArrange.Eligible(job),notice,error,null,defaultOrientation,undoGroup,baselineFrameMs,job),()=>job.Finished=true);
        }
        catch(Exception ex){job.Finished=true;SortErrorRecord.External("post-insert-start",ex);}
    }

    private static IEnumerator CaptureAndApply(GameGridInventory inventory,bool keepContainers,bool preserveContainers,long generation,Func<bool>? stillEligible,ArrangeNotice notice,SortErrorRecord error,DetailedExport? export,bool defaultOrientation,ArrangeUndo.Group? undoGroup,double baselineFrameMs,PostInsertArrange.Job? automatic=null)
    {
        var search=automatic?.Search??Search;
        InventoryTransaction? tx=null;
        using var steps=InventoryTransaction.CaptureSteps(inventory,keepContainers,value=>tx=value,export).GetEnumerator();
        var budget=new CaptureFrameBudget(baselineFrameMs);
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
                    if(budget.BeginFrame(CaptureFrameClock.Delta(),
                        ItemMouseDragHandler.current?.IsDraggingItem??false,
                        false))
                    {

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
                    if(outcome==ArrangeOutcome.NotSortable&&automatic==null&&GroundNotice.Blocked(inventory))
                    {
                        string message=GroundNotice.Message;
                        ArrangeFeedback.NoticeRestricted(message,message,message,0);
                        SettingsRuntime.Status(message);
                    }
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
                MonoLog.Msg("Smart arrange direction: defaultOrientation="+SettingsRuntime.DefaultOrientation);
                MonoLog.Msg($"Smart arrange mode: requested={(preserveContainers ? "preserve-containers" : "smart")}, keepContainers={keepContainers}, preservedContainers={tx!.PreservedContainerCount}");
                WriteInputs(tx);
                MonoLog.Msg($"Smart arrange snapshot: {tx.Width}x{tx.Height}, occupancy={DeterministicSolver.OccupancyRatio(tx.Problem):P1}, mode={DeterministicSolver.DensityMode(tx.Problem)}, movable={tx.MovableCount}, fixed={tx.FixedCount}, categories={tx.CategoryCount}, multi-category={tx.MultiCategoryCount}, unknown={tx.UnknownCategoryCount}, detailedExport={tx.DetailedEnabled}");
                if(tx.MovableCount==0)
                {
                    WriteResult(tx,tx.OriginalPlacements,"empty");
                    MonoLog.Msg("Smart arrange: warehouse is empty or contains only fixed items.");
                    ArrangeFeedback.Finish(notice,ArrangeOutcome.Empty);
                }
            }
            catch(Exception ex){preparationFailure=ex;}
            if(preparationFailure!=null){search.Reset();error.Write(preparationFailure,tx);ArrangeFeedback.Finish(notice,ArrangeOutcome.Failed);yield break;}
            if(tx!.MovableCount==0)yield break;
            var routine=SolveAndApply(tx,generation,stillEligible,notice,error,undoGroup,search,automatic);
            using var solve=routine as IDisposable;
            while(routine.MoveNext())yield return routine.Current;
        }
        finally
        {
            if(notice.Outcome==ArrangeOutcome.Running)ArrangeFeedback.Finish(notice,ArrangeOutcome.Cancelled);
            if(automatic!=null)
            {
                if(automatic.Worker is {IsCompleted:false})automatic.Cancel();
                automatic.Outcome=notice.Outcome;automatic.RestrictedCount=notice.RestrictedCount;automatic.Finished=true;
            }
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
        }
    }

    private static Task<T> ArrangeWork<T>(PostInsertArrange.Job? automatic,Func<CancellationToken,T> work)
    {
        if(automatic==null)return GameWork.Run(work);
        var request=automatic.StopToken;
        return GameWork.Run(host=>
        {
            using var linked=CancellationTokenSource.CreateLinkedTokenSource(host,request);
            linked.Token.ThrowIfCancellationRequested();
            var result=work(linked.Token);
            linked.Token.ThrowIfCancellationRequested();
            return result;
        });
    }

    private static IEnumerator SolveAndApply(InventoryTransaction tx,long generation,Func<bool>? stillEligible,ArrangeNotice notice,SortErrorRecord error,ArrangeUndo.Group? undoGroup,GlobalArrangeController search,PostInsertArrange.Job? automatic)
    {
        try
        {
            while(true)
            {
                int before=tx.ArrangementPinCount;
                var attempt=SolveAttempt(tx,generation,stillEligible,notice,error,undoGroup,search,automatic);
                using var disposal=attempt as IDisposable;
                while(attempt.MoveNext())yield return attempt.Current;
                if(notice.Outcome!=ArrangeOutcome.Running||tx.ArrangementPinCount==before)yield break;
            }
        }
        finally
        {
            if(!Lifecycle.IsCurrent(generation))search.Reset();
            if(automatic==null)Busy=false;else PostInsertArrange.Applying=false;
        }
    }

    private static IEnumerator SolveAttempt(InventoryTransaction tx,long generation,Func<bool>? stillEligible,ArrangeNotice notice,SortErrorRecord error,ArrangeUndo.Group? undoGroup,GlobalArrangeController search,PostInsertArrange.Job? automatic)
    {
        if(tx.MovableCount==0)
        {
            WriteResult(tx,tx.OriginalPlacements,"kept-original");
            ArrangeFeedback.Finish(notice,ArrangeOutcome.Unchanged);
            yield break;
        }
        // BC5FDC3C's native route for after-insert gun pages. Keep the
        // current manual route, and its no-movable-gun sibling, unchanged.
        bool layered=tx.DefaultOrientation&&(automatic==null
            ? tx.FixedCount==0||GunUnlockBound.HasMovableGun(tx.Problem)
            : tx.FixedCount==0&&!GunUnlockBound.HasMovableGun(tx.Problem));
        var watch=automatic==null?null:new InventoryTransaction.PostInsertSnapshot(tx);
        void StopIfChanged()
        {
            if(automatic==null||automatic.Cancelled)return;
            try
            {
                if(Lifecycle.IsCurrent(generation)&&watch!.Matches())return;
            }
            catch(Exception ex){SortErrorRecord.External("post-insert-watch",ex,true);}
            automatic.Cancel();
        }
        void Track(Task? worker){if(automatic==null)_worker=worker;else automatic.Worker=worker;}
        bool applied=false;
        bool applicationStarted=false;
        bool validatingSnapshot=false;
        error.Stage="prepare";
        // Busy is the sole owner of Search; Invalidate defers Reset while Busy.
        // Begin uses only detached immutable data. Await completion before Reset,
        // cancellation or the main-thread request log can touch this controller.
        Task<GlobalArrangeController.Request?> preparation;

        bool afterInsert=automatic!=null;
        try
        {
            preparation=ArrangeWork(automatic,token=>
            {
                if(!afterInsert)tx.PrepareManaged();else tx.PrepareManaged(token);
                token.ThrowIfCancellationRequested();
                return layered?(GlobalArrangeController.Request?)null:search.Begin(tx.Problem,tx.OriginalPlacements,tx.SessionContext,tx.DefaultOrientation,false);
            });
        }
        catch(Exception ex){preparation=Task.FromException<GlobalArrangeController.Request?>(ex);}
        Track(preparation);
        while(!preparation.IsCompleted){yield return null;if(automatic!=null)StopIfChanged();}
        Track(null);

        GlobalArrangeController.Request? request=null;
        Task<(LayoutResult result,LayoutScore? baseline,string Diagnostic,Native34Solver.SearchProgress progress)> task;

        try{
            if(preparation.IsFaulted)throw preparation.Exception!;
            if(preparation.IsCanceled)throw new OperationCanceledException("Detached preparation cancelled.");
            if(!Lifecycle.IsCurrent(generation))throw new OperationCanceledException("Mono lifecycle changed during preparation.");
            if(automatic!=null&&stillEligible?.Invoke()!=true)throw new OperationCanceledException("Post-insert request superseded before search.");
            error.Stage="search-start";
            request=preparation.Result;
            if(request!=null)MonoLog.Msg($"Smart arrange request: action={(request.Restarted ? "fresh-global" : "resume-frontier")}, input={request.InputSignature}, nodeBudget={request.NodeBudget}, previousNodes={request.Session.TotalNodes}");
            error.Stage="solve";
            task=ArrangeWork(automatic,token=>
        {

            if(layered)
            {
                using var chooser=new BlockSegmentArrangeController(LayeredFinalResults);
                var pick=chooser.Arrange(tx.Problem,tx.OriginalPlacements,tx.SessionContext,true,cancel:token,routeGunsToCanonical63:true);
                if(!pick.Applicable)throw new InvalidOperationException("Detached layout rejected: "+pick.Path+": "+pick.Reason);
                // Legal .63 fallback is an actual final layout, not the native engine's no-op sentinel.
                // The cache owns the solver layout; order these captured instances
                // after lookup, before comparing or committing the live layout.
                var detached=tx.OrderLayeredInstances(new LayoutResult(true,pick.Placements,default,false,false,TimeSpan.Zero,pick.Counts.E,0));
                long nodes=pick.Search?.Work??0;
                var layerProgress=new Native34Solver.SearchProgress(detached,1,nodes,nodes,pick.CandidateCount,pick.CandidateCount,
                    pick.CandidateCount,true,true,false,pick.Reason);
                return (result:detached,baseline:(LayoutScore?)null,Diagnostic:"block-segment/"+pick.Path,progress:layerProgress);
            }
            var progress=request!.Session.Advance(request.NodeBudget,request.SolutionBatch,token,cancelDetachedRefills:afterInsert);
            bool collect=request.Session.CollectsDiagnostics;
            LayoutScore? baseline=collect?DeterministicSolver.Evaluate(tx.Problem,tx.OriginalPlacements):null;
            return (result:tx.OrderInstances(progress.Result,collect),baseline,Diagnostic:request.Session.Diagnostic,progress);
        });}
        catch(OperationCanceledException){task=Task.FromCanceled<(LayoutResult,LayoutScore?,string,Native34Solver.SearchProgress)>(new System.Threading.CancellationToken(true));}
        catch(Exception ex){task=Task.FromException<(LayoutResult,LayoutScore?,string,Native34Solver.SearchProgress)>(ex);}

        Track(task);
        while (!task.IsCompleted){yield return null;if(automatic!=null)StopIfChanged();}
        Track(null);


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
            tx.AssertArrangementCurrent();
            validatingSnapshot=false;
            MonoLog.Msg($"Smart arrange search complete: batch={solved.progress.Batch}, newNodes={solved.progress.NewNodes}, totalNodes={solved.progress.TotalNodes}, newCandidates={solved.progress.NewCandidates}, uniqueCandidates={solved.progress.TotalCandidates}, canContinue={solved.progress.CanContinue}, reason={solved.progress.Reason}");
            int comparison;

            {
                if(!result.UsedFallback)tx.ValidateOrientationPolicy(result.Placements);
                comparison = Native34Solver.SameLayout(result.Placements, tx.OriginalPlacements) ? 0 : 1;
                if (!Native34Solver.ValidateLayout(tx.Problem, result.Placements))
                    throw new InvalidOperationException("Native34 final immutable geometry validation failed.");
            }
            if (!result.Complete || result.UsedFallback || comparison <= 0)
            {
                if(layered)
                {
                    WriteResult(tx,tx.OriginalPlacements,"kept-original");
                    ArrangeFeedback.Finish(notice,ArrangeOutcome.Unchanged);
                    yield break;
                }
                search.Complete(request!,tx.Problem,tx.OriginalPlacements);
                WriteResult(tx,tx.OriginalPlacements,"kept-original");
                string reason = result.UsedFallback ? "no-fresh-complete-candidate-original-preserved" : solved.progress.Reason;
                string detail=", diagnostics=not-collected";
                if(solved.baseline is LayoutScore baseline)
                {
                    var space=DeterministicSolver.EvaluateSpaceMetrics(tx.Problem,tx.OriginalPlacements);
                    detail=$", firstDifference={DeterministicSolver.FirstDifferingMetric(tx.Problem,result.Score,baseline)}, baselineSpace=holes:{space.holes},narrow:{space.narrow},ragged:{space.raggedness}, candidateVisual={VisualSummary(result.Score)}, baselineVisual={VisualSummary(baseline)}, diagnostic={solved.Diagnostic}";
                }
                MonoLog.Msg($"Smart arrange kept original layout: reason={reason}, mode={DeterministicSolver.DensityMode(tx.Problem)}, occupancy={DeterministicSolver.OccupancyRatio(tx.Problem):P1}, candidate complete={result.Complete}, timeout={result.TimedOut}, fallback={result.UsedFallback}, candidateSpace=holes:{result.Holes},narrow:{result.NarrowFragments}{detail}");
                ArrangeFeedback.Finish(notice,result.UsedFallback&&tx.ArrangementPinCount==0?ArrangeOutcome.NoCandidate:ArrangeOutcome.Unchanged);
                yield break;
            }

            applicationStarted=true;error.Stage="commit";
            if(stillEligible!=null&&!stillEligible())throw new OperationCanceledException("Batch target no longer eligible at commit.");
            if(automatic!=null)PostInsertArrange.Applying=true;
            tx.ApplyArrangement(result.Placements);
            applied=true;error.Stage="post-commit";
            WriteResult(tx,result.Placements,"applied");
            if(!layered)search.Complete(request!,tx.Problem,result.Placements);
            int rotations = result.Placements.Count(p => p.Rotated);
            if(!layered)
            {
                string visual=solved.baseline.HasValue?$", visual={VisualSummary(result.Score)}, splitGroups={DeterministicSolver.DescribeSplits(result.Placements)}, native34={solved.Diagnostic}":", diagnostics=not-collected";
                MonoLog.Msg($"Smart arrange success: mode={DeterministicSolver.DensityMode(tx.Problem)}, occupancy={DeterministicSolver.OccupancyRatio(tx.Problem):P1}, placed={result.Placements.Count}, horizontalExceptions={rotations}, holes={result.Holes}, narrowFragments={result.NarrowFragments}, fallback={result.UsedFallback}{visual}");
            }
            ArrangeFeedback.Finish(notice,ArrangeOutcome.Applied);
            try
            {
                if(!Lifecycle.IsCurrent(generation))ArrangeUndo.Discard(tx.UndoTarget);
                else if(automatic?.RouteUndo is {} insertion)ArrangeUndo.RememberRoutedArrangement(tx.CreateUndo(),undoGroup!,insertion);
                else if(automatic?.SuppressUndo!=true)ArrangeUndo.Remember(tx.CreateUndo(),undoGroup);
            }
            catch(Exception recordError){ArrangeUndo.Discard(tx.UndoTarget);SortErrorRecord.External("mod-undo-record",recordError);}
        }
        catch (Exception ex)
        {
            search.Reset();
            bool retry=false;
            if(ex is InventoryTransaction.ArrangementSlotRejection rejection)
            {
                string decision;
                try{decision=tx.PinRejectedArrangementItem(rejection);}
                catch(Exception guard)
                {
                    decision="restored-guard-rejected";
                    ex=new AggregateException("Arrangement retry check failed.",rejection,guard);
                }
                MonoLog.Warning($"SIA_SORT_SLOT_REJECT item={rejection.ItemId} instance={rejection.StableId} target={rejection.AttemptedPose} decision={decision}");
                retry=decision=="pinned";
                if(retry)notice.RestrictedCount=tx.ArrangementPinCount;
            }
            if(!retry)
            {
                Exception? recovery=null;
                try {if(applied){tx.RestoreCapturedSnapshot();}}
                catch(Exception recoveryError){recovery=recoveryError;}
                WriteResult(tx,tx.OriginalPlacements,applied?"cancelled-restored":applicationStarted?"application-failed":"cancelled-before-apply");
                bool changed=ex is InvalidOperationException&&ex.Message.StartsWith("Snapshot guard",StringComparison.Ordinal);
                var outcome=recovery!=null||tx.RollbackException!=null?ArrangeOutcome.Failed:ex is OperationCanceledException?ArrangeOutcome.Cancelled:validatingSnapshot&&changed?ArrangeOutcome.InventoryChanged:ArrangeOutcome.Failed;
                ArrangeFeedback.Finish(notice,outcome);
                if(outcome==ArrangeOutcome.Cancelled&&recovery==null&&tx.RollbackException==null)
                    MonoLog.Warning("Smart arrange cancelled: "+ex.Message);
                else error.Write(ex,tx,recovery,outcome!=ArrangeOutcome.Failed,outcome==ArrangeOutcome.InventoryChanged?"guard-rejection":"failure");
            }
        }
        finally
        {
            if(automatic!=null)PostInsertArrange.Applying=false;
        }
    }

    private static void WriteInputs(InventoryTransaction tx)
    {
        if(!tx.DetailedEnabled)return;
        WriteInputsCore(tx);
    }
    private static void WriteInputsCore(InventoryTransaction tx)
    {

        {
            MonoDiagnostics.TryExport(()=>MonoLog.Msg($"Smart arrange detail: {tx.WriteDiagnosticSnapshot()}"));
            MonoDiagnostics.TryExport(()=>MonoLog.Msg($"Smart arrange exact input: {tx.WriteExactInput()}"));
        }
    }
    private static void WriteResult(InventoryTransaction tx,IReadOnlyList<Placement> placements,string outcome)
    {
        if(!tx.DetailedEnabled)return;
        WriteResultCore(tx,placements,outcome);
    }
    private static void WriteResultCore(InventoryTransaction tx,IReadOnlyList<Placement> placements,string outcome)
    {
        MonoDiagnostics.TryExport(()=>tx.WriteResultSnapshot(placements,outcome));
    }

    internal static void Invalidate() { Lifecycle.Invalidate(); GameWork.CancelPendingAndRunning(); if (!Busy) Search.Reset(); }
    private static string VisualSummary(LayoutScore score) =>
        $"typeSplits={-score.NegativeTypeRuns},typeRows={score.SameTypeRowAlignment},typeEdges={score.SameTypeHorizontalContact},cohortSplits={-score.NegativeCohortRuns},cohortRows={score.CohortRowAlignment},cohortEdges={score.CohortHorizontalContact}";


}
