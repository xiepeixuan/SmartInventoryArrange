using System.Diagnostics;
using System.Globalization;
using SmartInventoryArrange.Core;
namespace SmartInventoryArrange;

// test.1 telemetry only. One file/row per observed gesture; no read/append,
// background I/O or player data. Excluded from the next release package.
internal sealed class InsertTiming
{
    private readonly long _started=Stopwatch.GetTimestamp();
    private readonly List<(int Tab,string Kind,double Ms)> _captures=new();
    private readonly Dictionary<string,double> _seconds=new(StringComparer.Ordinal);
    private bool _finished;
    private int _frames;
    internal string Operation="open";
    internal int Pages=1,AfterFilter=1,Involved;
    internal long Nodes;
    internal int Probes,Moved;
    internal static long Start()=>Stopwatch.GetTimestamp();
    private static double Duration(long start)=>(Stopwatch.GetTimestamp()-start)*1000d/Stopwatch.Frequency;
    internal void Capture(int tab,string kind,long start)=>_captures.Add((tab,kind,Duration(start)));
    internal void Phase(string stage,long start)=>_seconds[stage]=_seconds.GetValueOrDefault(stage)+Duration(start);
    internal void NativeFinished()=>Phase("native",_started);
    internal void WaitFrame()=>_frames++;
    internal void Finish(string outcome,InsertWork work)
    {
        if(_finished)return;
        _finished=true;
        double total=Duration(_started);
        string D(double x)=>x.ToString("F3",CultureInfo.InvariantCulture);
        string fields=string.Join(",",new[]{Operation,Pages.ToString(),AfterFilter.ToString(),D(total),_frames.ToString(),
            _captures.Select(x=>x.Tab).Distinct().Count().ToString(),string.Join(";",_captures.Select(x=>$"{x.Tab}:{x.Kind}:{D(x.Ms)}")),
            string.Join(";",_seconds.Select(x=>x.Key+":"+D(x.Value))),work.Limit.ToString(),work.Used.ToString(),
            string.Join(";",Enum.GetNames(typeof(InsertWork.Stage)).Select((s,i)=>s+":"+work.Debits[i])),
            Nodes.ToString(),Probes.ToString(),Involved.ToString(),Moved.ToString(),outcome});
        const string header="operation,pages,filteredPages,totalWallMs,yieldFrames,capturedPages,perPageCaptureMs,stageWallMs,limitWorkNs,usedWorkNs,stageWorkNs,nodes,localProbes,involvedPages,movedResidents,result";
        MonoDiagnostics.TryExport(()=>MonoDiagnostics.Write($"Timing/insert-{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}-{Guid.NewGuid():N}.csv",header+"\n"+fields+"\n"));
    }
}
