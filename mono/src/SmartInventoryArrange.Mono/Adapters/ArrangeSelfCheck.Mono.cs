using System.Collections;
using System.Diagnostics;
using System.Text;
using SmartInventoryArrange.Core;
using UnityEngine;

namespace SmartInventoryArrange;

// Explicit opt-in diagnostic. It never starts the solver or calls Apply,
// Validate, undo, layout-cache writes, or a save/inventory exporter.
internal static class ArrangeSelfCheck
{
    private static readonly int[] Arms={0,1,1,0};
    internal static bool Running {get;private set;}
    private static bool Dragging=>ItemMouseDragHandler.current?.IsDraggingItem==true||
        ItemMultiSelectHandler.current?.IsGroupDragging==true;
    private static void Notice(string chinese,string english)=>ArrangeFeedback.PlacementNotice(chinese,english);

    internal static void Start()
    {
        if(!SmartArrangeMod.Lifecycle.Enabled||!StartupCompatibility.Available(CompatFeature.Scheduling))return;
        if(SmartArrangeMod.Busy||PostInsertArrange.Active||ArrangeUndo.Running||ArrangeUndo.NativeSorting||
            OpenInventoryBatch.PendingCount>0||Dragging)
        {Notice("自检：请先结束整理、拖拽或撤销。","Self-check: wait for arranging, dragging or undo to finish.");return;}
        try
        {
            var target=HoveredInventory.Capture();
            if(target==null)
            {
                var open=OpenInventories.Snapshot();
                if(open.Count==1)target=open[0];
            }
            if(target==null)
            {Notice("自检：把鼠标移到打开的库存格上。","Self-check: point at an open inventory grid.");return;}
            Running=true;
            Notice("自检开始：请勿操作库存；完成后会写入 Timing。","Self-check running. Leave the inventory alone while it records to Timing.");
            GameWork.StartCoroutine(Run(target));
        }
        catch
        {
            Running=false;
            Notice("自检未启动。","Self-check did not start.");
        }
    }

    private const string Header="trial,arm,width,height,item_count,has_gun,keep_containers,capture_wall_ms,capture_active_ms,guard_active_ms,total_wall_ms,unity_cpu_frame_median_ms,gc_gen0_delta,gc_gen1_delta,gc_gen2_delta,baseline_frame_ms,frame_ms_median,frame_ms_max,frame_samples,capture_wait_frames,paused_frames,unity_cpu_frame_samples\n";
    private static IEnumerator Run(OpenInventories.Target target)
    {
        long generation=SmartArrangeMod.Lifecycle.Generation;
        bool orientation=SettingsRuntime.DefaultOrientation;
        bool keep=SmartArrangeMod.ShouldKeepContainers(SettingsRuntime.ShortcutPreserve);
        var rows=new StringBuilder(Header);int completed=0;
        bool failed=false;
        using var trials=RunTrials(target,generation,orientation,keep,rows,()=>completed++).GetEnumerator();
        try
        {
            while(true)
            {
                bool more;
                try{more=trials.MoveNext();}
                catch{failed=true;break;}
                if(!more)break;
                yield return trials.Current;
            }
        }
        finally
        {
            Running=false;
            if(SmartArrangeMod.Lifecycle.IsCurrent(generation)&&completed>0)
            {
                try
                {
                    string suffix=completed==Arms.Length?"":"-partial";
                    MonoDiagnostics.Write($"Timing/selfcheck-{Guid.NewGuid():N}{suffix}.csv",rows.ToString());
                }
                catch{failed=true;}
            }
            if(SmartArrangeMod.Lifecycle.IsCurrent(generation))
            {
                if(!failed&&completed==Arms.Length)
                    Notice("自检完成：Timing/selfcheck-*.csv","Self-check complete: Timing/selfcheck-*.csv");
                else Notice("自检未完成：请保持库存打开且不动，再试一次。","Self-check incomplete: leave the inventory open and unchanged, then retry.");
            }
        }
    }

    private static IEnumerable<object?> RunTrials(OpenInventories.Target target,long generation,bool orientation,bool keep,
        StringBuilder rows,Action complete)
    {
        var grid=target.Inventory;
        var baselineSamples=new double[21];
        for(int trial=0;trial<Arms.Length;trial++)
        {
            // Hold the measured workload constant across arms, and let the
            // game return to rendering before taking the next baseline.
            int n=0,last=Time.frameCount;
            for(int i=0;i<21;i++)
            {
                yield return null;
                CheckCurrent(target,generation,orientation);
                int frame=Time.frameCount;
                if(last==frame)continue;
                last=frame;
                double d=PlayerFrameClock.Delta();
                if(PlayerFrameClock.Valid(d))baselineSamples[n++]=d;
            }
            double baseline=PlayerFrameClock.Median(baselineSamples,n);
            int arm=Arms[trial];
            var budget=arm==0?new CaptureFrameBudget():new CaptureFrameBudget(baseline);
            var frames=new PlayerFrameSamples();
            var cpu=new FrameCpuSamples();
            int g0=Gc(0),g1=Gc(1),g2=Gc(2);
            long start=Stopwatch.GetTimestamp();
            InventoryTransaction? tx=null;
            using var steps=InventoryTransaction.CaptureSteps(grid,keep,p=>tx=p).GetEnumerator();
            bool done=false;int waits=0;
            while(!done)
            {
                CheckCurrent(target,generation,orientation);
                frames.Observe();cpu.Observe();
                if(budget.BeginFrame(PlayerFrameClock.Delta(),false,arm==0&&Input.mouseScrollDelta.y!=0))
                {done=budget.RunSlice(steps);budget.EndFrame();}
                if(!done){waits++;yield return null;}
            }
            double capture=MsSince(start);
            var snapshot=tx??throw new InvalidOperationException("Capture did not complete.");
            CheckCurrent(target,generation,orientation);
            long verify=Stopwatch.GetTimestamp();
            snapshot.AssertSnapshotCurrent();
            double guard=MsSince(verify);
            double wall=MsSince(start);
            int d0=Gc(0)-g0,d1=Gc(1)-g1,d2=Gc(2)-g2;
            // Capture the actual frame that contained the final native guard,
            // without charging this extra yield to either wall measurement.
            yield return null;
            CheckCurrent(target,generation,orientation);
            frames.Observe();cpu.Observe();
            bool hasGun=GunUnlockBound.HasMovableGun(snapshot.Problem);
            rows.Append(FormattableString.Invariant($"{trial+1},{arm},{snapshot.Width},{snapshot.Height},{snapshot.MovableCount},{(hasGun?1:0)},{(keep?1:0)},{capture:F3},{budget.ActiveMs:F3},{guard:F3},{wall:F3},{cpu.Median():F3},{d0},{d1},{d2},{baseline:F3},{frames.Median():F3},{frames.Max:F3},{frames.Count},{waits},{budget.PausedFrames},{cpu.Count}\n"));
            complete();
        }
    }

    private static void CheckCurrent(OpenInventories.Target target,long generation,bool orientation)
    {
        var w=target.Window;var grid=target.Inventory;
        if(!SmartArrangeMod.Lifecycle.IsCurrent(generation)||orientation!=SettingsRuntime.DefaultOrientation||
            !Application.isFocused||SettingsRuntime.Gui?.Model.IsOpen==true||Dragging||Input.GetKeyDown(KeyCode.Escape)||
            w==null||!w.IsVisible()||!ReferenceEquals(w.childElement,target.Root)||grid.handler==null||
            !grid.handler.gameObject.activeInHierarchy||!ReferenceEquals(grid.handler.element,grid))
            throw new OperationCanceledException("Self-check target changed.");
    }
    private static double MsSince(long start)=>(Stopwatch.GetTimestamp()-start)*1000d/Stopwatch.Frequency;
    private static int Gc(int g)=>g<=GC.MaxGeneration?GC.CollectionCount(g):0;
    // Built-in Unity CPU frame metric, when the Player makes frame
    // timings available. It is not OS process CPU or mod-only CPU.
    private sealed class FrameCpuSamples
    {
        private readonly FrameTiming[] _latest=new FrameTiming[1];
        private readonly List<double> _values=new(64);
        private ulong _last;
        private int _frame=int.MinValue;
        private bool _supported=true;
        internal int Count=>_values.Count;
        internal void Observe()
        {
            if(!_supported||_frame==Time.frameCount)return;
            _frame=Time.frameCount;
            try
            {
                FrameTimingManager.CaptureFrameTimings();
                if(FrameTimingManager.GetLatestTimings(1,_latest)==0)return;
                var sample=_latest[0];
                if(sample.cpuTimeFrameComplete<=_last||!PlayerFrameClock.Valid(sample.cpuFrameTime))return;
                _last=sample.cpuTimeFrameComplete;_values.Add(sample.cpuFrameTime);
            }
            catch{_supported=false;}
        }
        internal double Median()
        {
            _values.Sort();int n=_values.Count;
            return n==0?-1:(_values[(n-1)/2]+_values[n/2])/2;
        }
    }
}
