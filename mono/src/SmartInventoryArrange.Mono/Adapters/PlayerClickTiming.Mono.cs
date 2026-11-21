using System.Diagnostics;
using System.Text;
using SmartInventoryArrange.Core;

namespace SmartInventoryArrange;

internal static class PlayerTestBuild
{
    internal const string Version="3.17.64-test.6";
    internal static bool UseBlockSegment(bool defaultOrientation,bool automatic,int fixedCount,bool hasGun=false,bool native=false)=>
        defaultOrientation&&!automatic&&!native&&(fixedCount==0||hasGun);
}

// Numeric data only. Group clicks in a small, bounded CSV per process; the
// game's own ModData writer is the only production file sink. No absolute
// paths, save/item/container IDs, placements, error text or logging calls.
internal sealed class ClickTimingCsv
{
    internal const int RowsPerFile=32;
    internal const string Header="seq,trigger,default_orientation,width,height,usable,path,layer,cache,prewarm_done,outcome,cache_lookup_ms,generation_ms,canonical63_ms,fallback_ms,detached_ms,end_to_end_ms,phase_capture_ms,phase_solve_ms,phase_export_ms,phase_commit_ms,has_gun,has_fixed,has_disabled,item_count,group_count,engine,engine_setting,fallback_snapshot,capture_wall_ms,prepare_wall_ms,solve_wall_ms,capture_wait_frames,prepare_wait_frames,solve_wait_frames,gc_gen0_delta,gc_gen1_delta,gc_gen2_delta,baseline_frame_ms,frame_ms_median,frame_ms_max,frame_samples";
    private readonly string _id=Guid.NewGuid().ToString("N");
    private readonly StringBuilder _body=new();
    private int _rows,_part=1;
    internal string RunId=>_id;
    internal void Append(in ClickTimingRow row,Action<string,string> sink)
    {
        if(_rows==RowsPerFile){_part++;_rows=0;_body.Clear();}
        if(_rows==0)_body.Append(Header).Append('\n');
        _body.Append(row.Csv()).Append('\n');
        _rows++;
        sink(FormattableString.Invariant($"Timing/clicks-{_id}-{_part:D4}.csv"),_body.ToString());
    }
}

internal enum ClickPath { NotReached=0, Direct63=1, Certified=2, Compared=3, Fallback63=4, LegacyManual=5, LegacyAutomatic=6 }
internal readonly record struct ClickTimingRow(long Sequence,int Trigger,int DefaultOrientation,int Width,int Height,
    int Usable,ClickPath Path,int Layer,int Cache,int Prewarm,int Outcome,double CacheLookup,double Generation,
    double Canonical,double Fallback,double Detached,double Total,double Capture,double Solve,double Export,double Commit,
    int HasGun=0,int HasFixed=0,int HasDisabled=0,int ItemCount=0,int GroupCount=0,int Engine=-1,int EngineSetting=0,int FallbackSnapshot=0,
    double CaptureWall=0,double PrepareWall=0,double SolveWall=0,int CaptureWaitFrames=0,int PrepareWaitFrames=0,int SolveWaitFrames=0,
    int Gc0=0,int Gc1=0,int Gc2=0,double FrameBaseline=0,double FrameMedian=0,double FramePeak=0,int FrameSamples=0)
{
    internal string Csv()=>FormattableString.Invariant($"{Sequence},{Trigger},{DefaultOrientation},{Width},{Height},{Usable},{(int)Path},{Layer},{Cache},{Prewarm},{Outcome},{CacheLookup:F3},{Generation:F3},{Canonical:F3},{Fallback:F3},{Detached:F3},{Total:F3},{Capture:F3},{Solve:F3},{Export:F3},{Commit:F3},{HasGun},{HasFixed},{HasDisabled},{ItemCount},{GroupCount},{Engine},{EngineSetting},{FallbackSnapshot},{CaptureWall:F3},{PrepareWall:F3},{SolveWall:F3},{CaptureWaitFrames},{PrepareWaitFrames},{SolveWaitFrames},{Gc0},{Gc1},{Gc2},{FrameBaseline:F3},{FrameMedian:F3},{FramePeak:F3},{FrameSamples}");
}

internal sealed class PlayerClickTiming
{
    private static readonly ClickTimingCsv Csv=new();
    private static long _sequence;
    private readonly long _start=Stopwatch.GetTimestamp(),_id=System.Threading.Interlocked.Increment(ref _sequence);
    private readonly bool _ready,_automatic,_defaultOrientation;
    private readonly int _gc0=Gc(0),_gc1=Gc(1),_gc2=Gc(2);
    private bool _done;
    private readonly PlayerFrameSamples _frames=new();
    internal double BaselineFrameMs {get;}=PlayerFrameClock.Baseline();
    internal void SampleFrame()=>_frames.Observe();
    internal int Width,Height,Usable;
    internal int ItemCount,GroupCount,CaptureWaitFrames,PrepareWaitFrames,SolveWaitFrames;
    internal bool HasGun,HasFixed,HasDisabled;
    internal bool NativeEngine { get; }
    private int _fallbackSnapshot;
    internal ClickPath LegacyPath;
    internal double LegacySolveMs;
    internal volatile BlockSegmentArrangeController.Outcome? Pick;

    internal PlayerClickTiming(bool defaultOrientation,bool automatic,bool nativeEngine)
    {
        _automatic=automatic;_defaultOrientation=defaultOrientation;NativeEngine=nativeEngine;
        var warm=StartupPrewarm.Start();
        _ready=warm.IsCompletedSuccessfully&&warm.GetAwaiter().GetResult().Error.Length==0;
    }
    internal void ReadDimensions(LayoutProblem p)
    {
        Width=p.Width;Height=p.Height;Usable=BlockSegmentArrangeController.UsableCells(p);
        HasGun=GunUnlockBound.HasMovableGun(p);HasFixed=p.Fixed.Count!=0;HasDisabled=Usable!=p.Usable.Length;
        ItemCount=p.Items.Count;GroupCount=p.Items.Select(i=>i.ItemId).Distinct(StringComparer.Ordinal).Count();
    }
    internal void SnapshotFallback(InventoryTransaction tx,ArrangeTiming? phase)
    {
        if(HasGun||Usable<=BlockSegmentArrangeController.Direct63UsableCellLimit||
            Pick is not {Path:"fallback-31763",ResultCacheHit:false,Applicable:true})return;
        using(phase?.Measure(ArrangePhase.Export))
        {
            try{tx.WriteFallbackInventory(Csv.RunId,_id);_fallbackSnapshot=1;}
            catch{_fallbackSnapshot=-1;}
        }
    }
    private static int Gc(int generation)=>generation<=GC.MaxGeneration?GC.CollectionCount(generation):0;
    internal void Finish(ArrangeOutcome outcome,ArrangeTiming? phase)
    {
        if(_done)return;
        _done=true;
        SampleFrame();
        double ms=(Stopwatch.GetTimestamp()-_start)*1000.0/Stopwatch.Frequency;
        var x=Pick;
        ClickPath path=x?.Path switch
        {
            "direct-31763"=>ClickPath.Direct63,
            "skip-reference"=>ClickPath.Certified,
            "compute-reference"=>ClickPath.Compared,
            "fallback-31763"=>ClickPath.Fallback63,
            _=>LegacyPath
        };
        double canonical=x?.Legacy63Ms??0;
        double Phase(ArrangePhase a)=>phase?.TimeMs(a)??0;
        var row=new ClickTimingRow(_id,_automatic?1:0,_defaultOrientation?1:0,Width,Height,Usable,path,x?.Layer??0,
            x==null?-1:x.ResultCacheHit?1:0,_ready?1:0,(int)outcome,x?.CacheLookupMs??0,x?.GenerationMs??0,
            canonical,path==ClickPath.Fallback63?canonical:0,x?.TotalMs??LegacySolveMs,ms,
            Phase(ArrangePhase.Capture),Phase(ArrangePhase.Solve),Phase(ArrangePhase.Export),Phase(ArrangePhase.Commit),
            HasGun?1:0,HasFixed?1:0,HasDisabled?1:0,ItemCount,GroupCount,x!=null?0:LegacyPath==ClickPath.NotReached?-1:1,
            NativeEngine?1:0,_fallbackSnapshot,Phase(ArrangePhase.CaptureWall),Phase(ArrangePhase.PrepareWall),Phase(ArrangePhase.SolveWall),
            CaptureWaitFrames,PrepareWaitFrames,SolveWaitFrames,Gc(0)-_gc0,Gc(1)-_gc1,Gc(2)-_gc2,
            BaselineFrameMs,_frames.Median(),_frames.Max,_frames.Count);
        try{Csv.Append(row,MonoDiagnostics.Write);}
        catch{/* An unavailable ModData folder must not change sorting feedback or transactions. */}
    }
}
