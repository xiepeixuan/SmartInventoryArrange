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
    internal static bool Busy;
    internal static ConfigEntry<bool> KeepContainers = null!;
    internal static readonly RuntimeEpoch Lifecycle = new();
    private static readonly GlobalArrangeController Search = new();

    internal static void Run(GameGridInventory inventory, bool preserveContainers = false, Func<bool>? stillEligible = null, int batchIndex = 0, int batchTotal = 0)
    {
        NativeIdentity.AssertMainThread();
        if (!Lifecycle.Enabled) return;
        try{if(stillEligible!=null&&!stillEligible())return;}
        catch(Exception ex){SortErrorRecord.External("target-eligibility",ex);var rejected=ArrangeFeedback.Begin(batchIndex,batchTotal);ArrangeFeedback.Finish(rejected,ArrangeOutcome.Failed);return;}
        if (Busy) { ArrangeFeedback.Notice("已有整理任务正在执行。","An arrangement is already running."); MonoLog.Warning("Smart arrange ignored: an arrangement is already running."); return; }
        Busy = true;
        var notice=ArrangeFeedback.Begin(batchIndex,batchTotal);
        bool capturing=true;
        var timing=ArrangeTiming.Begin();
        var error=new SortErrorRecord(preserveContainers,batchIndex,batchTotal,batchTotal>0?"shortcut":"context-menu");
        InventoryTransaction? captured=null;
        try
        {
            bool keepContainers = preserveContainers && KeepContainers.Value;
            InventoryTransaction tx;
            using(timing?.Measure(ArrangePhase.Capture))tx=InventoryTransaction.Capture(inventory, keepContainers);
            capturing=false;captured=tx;error.Stage="prepare";
            MonoLog.Msg("Smart arrange direction: defaultOrientation="+SettingsRuntime.DefaultOrientation);
            MonoLog.Msg($"Smart arrange mode: requested={(preserveContainers ? "preserve-containers" : "smart")}, keepContainers={keepContainers}, preservedContainers={tx.PreservedContainerCount}");
            WriteInputs(tx,timing);
            double occupancy = DeterministicSolver.OccupancyRatio(tx.Problem);
            string mode = DeterministicSolver.DensityMode(tx.Problem);
            MonoLog.Msg($"Smart arrange snapshot: {tx.Width}x{tx.Height}, occupancy={occupancy:P1}, mode={mode}, movable={tx.MovableCount}, fixed={tx.FixedCount}, categories={tx.CategoryCount}, multi-category={tx.MultiCategoryCount}, unknown={tx.UnknownCategoryCount}, detailedExport={tx.DetailedEnabled}");
            if (tx.MovableCount == 0)
            {
                WriteResult(tx,tx.OriginalPlacements,"empty",timing);
                MonoLog.Msg("Smart arrange: warehouse is empty or contains only fixed items.");
                ArrangeFeedback.Finish(notice,ArrangeOutcome.Empty);
                timing?.Finish(notice.Outcome);
                Busy = false;
                return;
            }

            error.Stage="search-start";
            var request=Search.Begin(tx.Problem,tx.OriginalPlacements,tx.SessionContext);
            MonoLog.Msg($"Smart arrange request: action={(request.Restarted ? "fresh-global" : "resume-frontier")}, input={request.InputSignature}, nodeBudget={request.NodeBudget}, previousNodes={request.Session.TotalNodes}");
            ModLoader.Instance.StartCoroutine(SolveAndApply(tx,request,Lifecycle.Generation,stillEligible,notice,timing,error));
        }
        catch (Exception ex)
        {
            Busy = false;
            Search.Reset();
            var outcome=capturing&&ex.Message.StartsWith("Game reports this inventory cannot be sorted.",StringComparison.Ordinal)?ArrangeOutcome.NotSortable:ArrangeOutcome.Failed;
            ArrangeFeedback.Finish(notice,outcome);
            if(outcome==ArrangeOutcome.NotSortable)MonoLog.Warning("Smart arrange not sortable: "+ex.Message);
            else error.Write(ex,captured);
            timing?.Finish(notice.Outcome);
        }
    }

    private static IEnumerator SolveAndApply(InventoryTransaction tx, GlobalArrangeController.Request request, long generation, Func<bool>? stillEligible, ArrangeNotice notice, ArrangeTiming? timing, SortErrorRecord error)
    {
        bool applied=false;
        bool applicationStarted=false;
        bool validatingSnapshot=false;
        error.Stage="solve";
        Task<(LayoutResult result,LayoutScore baseline,string Diagnostic,Native34Solver.SearchProgress progress)> task;
        try{task=Task.Run(()=>
        {
            using var measure=timing?.Measure(ArrangePhase.Solve);
            var progress=request.Session.Advance(request.NodeBudget,request.SolutionBatch);
            var baseline=DeterministicSolver.Evaluate(tx.Problem,tx.OriginalPlacements); // telemetry only
            return (result:tx.OrderInstances(progress.Result),baseline,Diagnostic:request.Session.Diagnostic,progress);
        });}
        catch(Exception ex){task=Task.FromException<(LayoutResult,LayoutScore,string,Native34Solver.SearchProgress)>(ex);}

        while (!task.IsCompleted) yield return null;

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
            if(!result.UsedFallback)DefaultOrientationPolicy.Validate(SettingsRuntime.DefaultOrientation,result.Placements);
            int comparison = Native34Solver.SameLayout(result.Placements, tx.OriginalPlacements) ? 0 : 1;
            if (!Native34Solver.ValidateLayout(tx.Problem, result.Placements))
                throw new InvalidOperationException("Native34 final immutable geometry validation failed.");
            if (!result.Complete || result.UsedFallback || comparison <= 0)
            {
                Search.Complete(request,tx.Problem,tx.OriginalPlacements);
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
            Search.Complete(request,tx.Problem,result.Placements);
            int rotations = result.Placements.Count(p => p.Rotated);
            MonoLog.Msg($"Smart arrange success: mode={DeterministicSolver.DensityMode(tx.Problem)}, occupancy={DeterministicSolver.OccupancyRatio(tx.Problem):P1}, placed={result.Placements.Count}, horizontalExceptions={rotations}, holes={result.Holes}, narrowFragments={result.NarrowFragments}, elapsed={result.Elapsed.TotalMilliseconds:F1}ms, fallback={result.UsedFallback}, visual={VisualSummary(result.Score)}, splitGroups={DeterministicSolver.DescribeSplits(result.Placements)}, native34={solved.Diagnostic}");
            ArrangeFeedback.Finish(notice,ArrangeOutcome.Applied);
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
            timing?.Finish(notice.Outcome);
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
