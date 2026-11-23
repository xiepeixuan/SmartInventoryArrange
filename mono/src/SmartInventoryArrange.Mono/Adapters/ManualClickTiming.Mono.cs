#if SIA_TEST_MANUAL_TIMING
using System.Diagnostics;
using System.Text;

namespace SmartInventoryArrange;

// Test package only. One bounded numeric CSV stream; never reads prior data
// or stores item names, inventory identifiers, layout contents or saves.
internal sealed class ManualClickTiming
{
    private const int RowsPerFile=32;
    private const string Header="seq,trigger,batch_index,batch_total,default_orientation,preserve,width,height,movable,fixed,outcome,end_to_end_ms,phase_capture_ms,phase_solve_ms,phase_commit_ms";
    private static readonly string Session=Guid.NewGuid().ToString("N");
    private static readonly StringBuilder Csv=new();
    private static long _next;
    private static int _rows,_part=1;

    private readonly long _start,_seq=++_next;
    private readonly int _index,_total;
    private readonly bool _orientation,_preserve;
    private long _capture=-1,_solveStart=-1,_solve=-1,_commitStart=-1,_commit=-1;
    private int _width,_height,_movable,_fixed;
    private bool _written;

    internal ManualClickTiming(long start,int index,int total,bool orientation,bool preserve)
    {_start=start;_index=index;_total=total;_orientation=orientation;_preserve=preserve;}

    internal void Captured(InventoryTransaction tx)
    {
        _capture=Stopwatch.GetTimestamp()-_start;
        _width=tx.Width;_height=tx.Height;_movable=tx.MovableCount;_fixed=tx.FixedCount;
    }
    internal void SolveStarted()=>_solveStart=Stopwatch.GetTimestamp();
    internal void SolveFinished()=>_solve=Stopwatch.GetTimestamp()-_solveStart;
    internal void CommitStarted()=>_commitStart=Stopwatch.GetTimestamp();
    internal void CommitFinished()=>_commit=Stopwatch.GetTimestamp()-_commitStart;

    internal void Finish(ArrangeOutcome outcome)
    {
        if(_written)return;
        _written=true;
        try
        {
            long end=Stopwatch.GetTimestamp();
            double Ms(long value)=>value<0?-1:value*1000.0/Stopwatch.Frequency;
            if(_rows==RowsPerFile){_part++;_rows=0;Csv.Clear();}
            if(_rows==0)Csv.Append(Header).Append('\n');
            string trigger=_total>0?"shortcut":"context-menu";
            Csv.Append(FormattableString.Invariant($"{_seq},{trigger},{_index},{_total},{(_orientation?1:0)},{(_preserve?1:0)},{_width},{_height},{_movable},{_fixed},{outcome},{Ms(end-_start):F3},{Ms(_capture):F3},{Ms(_solve):F3},{Ms(_commit):F3}")).Append('\n');
            _rows++;
            MonoDiagnostics.Write(FormattableString.Invariant($"Timing/clicks-{Session}-{_part:D4}.csv"),Csv.ToString());
        }
        catch{/* Test telemetry must not change the arrangement outcome. */}
    }
}
#endif
