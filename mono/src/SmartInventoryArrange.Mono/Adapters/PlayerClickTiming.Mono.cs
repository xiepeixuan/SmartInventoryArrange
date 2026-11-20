using System.Diagnostics;
using System.Text;
using SmartInventoryArrange.Core;

namespace SmartInventoryArrange;

internal static class PlayerTestBuild
{
    internal const string Version="3.17.64-test.1";
    internal static bool UseBlockSegment(bool defaultOrientation,bool automatic,int fixedCount)=>
        defaultOrientation&&!automatic&&fixedCount==0;
}

// Numeric data only. Group clicks in a small, bounded CSV per process; the
// game's own ModData writer is the only production file sink. No absolute
// paths, save/item/container IDs, placements, error text or logging calls.
internal sealed class ClickTimingCsv
{
    internal const int RowsPerFile=32;
    internal const string Header="seq,trigger,default_orientation,width,height,usable,path,layer,cache,prewarm_done,outcome,cache_lookup_ms,generation_ms,canonical63_ms,fallback_ms,detached_ms,end_to_end_ms,phase_capture_ms,phase_solve_ms,phase_export_ms,phase_commit_ms";
    private readonly string _id=Guid.NewGuid().ToString("N");
    private readonly StringBuilder _body=new();
    private int _rows,_part=1;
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
    double Canonical,double Fallback,double Detached,double Total,double Capture,double Solve,double Export,double Commit)
{
    internal string Csv()=>FormattableString.Invariant($"{Sequence},{Trigger},{DefaultOrientation},{Width},{Height},{Usable},{(int)Path},{Layer},{Cache},{Prewarm},{Outcome},{CacheLookup:F3},{Generation:F3},{Canonical:F3},{Fallback:F3},{Detached:F3},{Total:F3},{Capture:F3},{Solve:F3},{Export:F3},{Commit:F3}");
}

internal sealed class PlayerClickTiming
{
    private static readonly ClickTimingCsv Csv=new();
    private static long _sequence;
    private readonly long _start=Stopwatch.GetTimestamp(),_id=System.Threading.Interlocked.Increment(ref _sequence);
    private readonly bool _ready,_automatic,_defaultOrientation;
    private bool _done;
    internal int Width,Height,Usable;
    internal ClickPath LegacyPath;
    internal double LegacySolveMs;
    internal volatile BlockSegmentArrangeController.Outcome? Pick;

    internal PlayerClickTiming(bool defaultOrientation,bool automatic)
    {
        _automatic=automatic;_defaultOrientation=defaultOrientation;
        var warm=StartupPrewarm.Start();
        _ready=warm.IsCompletedSuccessfully&&warm.GetAwaiter().GetResult().Error.Length==0;
    }
    internal void ReadDimensions(LayoutProblem p)
    {
        Width=p.Width;Height=p.Height;Usable=BlockSegmentArrangeController.UsableCells(p);
    }
    internal void Finish(ArrangeOutcome outcome,ArrangeTiming? phase)
    {
        if(_done)return;
        _done=true;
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
        double Phase(ArrangePhase a)=>phase?.TimeMs(a)??-1;
        var row=new ClickTimingRow(_id,_automatic?1:0,_defaultOrientation?1:0,Width,Height,Usable,path,x?.Layer??0,
            x==null?-1:x.ResultCacheHit?1:0,_ready?1:0,(int)outcome,x?.CacheLookupMs??0,x?.GenerationMs??0,
            canonical,path==ClickPath.Fallback63?canonical:0,x?.TotalMs??LegacySolveMs,ms,
            Phase(ArrangePhase.Capture),Phase(ArrangePhase.Solve),Phase(ArrangePhase.Export),Phase(ArrangePhase.Commit));
        try{Csv.Append(row,MonoDiagnostics.Write);}
        catch{/* An unavailable ModData folder must not change sorting feedback or transactions. */}
    }
}
