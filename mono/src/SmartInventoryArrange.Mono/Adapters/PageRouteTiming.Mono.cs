using System.Diagnostics;
using System.Globalization;
using SmartInventoryArrange.Core;

namespace SmartInventoryArrange;

// Testing build only; one row per intercepted original gesture. A rejected
// guard exports its conflicting field and values, not inventory snapshots.
internal sealed class PageRouteTiming
{
    private readonly long _start;
    private readonly string _category;
    private readonly int _pages;
    private readonly Dictionary<string,double> _phases=new(StringComparer.Ordinal);
    private bool _done;
    internal readonly List<string> Selected=new(),Native=new();
    internal int LocalPasses,GlobalPasses,GroupCount;
    internal string Prompt="none",CancelReason="",RetryReason="";
    internal int Retries;
    internal double MaxMainSlice;
    internal void Retrying(string reason){Retries++;RetryReason=reason;Selected.Clear();Native.Clear();}
    internal PageRouteTiming(long start,string category,int pages)
    {_start=start;_category=category;_pages=pages;}
    internal static long Start()=>Stopwatch.GetTimestamp();
    private static double Elapsed(long start)=>(Stopwatch.GetTimestamp()-start)*1000d/Stopwatch.Frequency;
    internal void Phase(string name,long start)=>_phases[name]=_phases.GetValueOrDefault(name)+Elapsed(start);
    internal void Slice(long start)=>MaxMainSlice=Math.Max(MaxMainSlice,Elapsed(start));
    internal void Done(string result,InsertWork work)
    {
        if(_done)return;_done=true;
        string D(double value)=>value.ToString("F3",CultureInfo.InvariantCulture);
        const string header="operationCategory,pages,groups,selectedLayerAndPage,nativePages,localAttempts,fullReflows,madeRoom,workUsedEqMs,maxMainSliceMs,stageWallMs,totalWallMs,result,finalPrompt,cancelReason,retries,retryReason,reason";
        static string Csv(string value)=>value.Length==0?"":"\""+value.Replace("\r"," ").Replace("\n"," ").Replace("\"","\"\"")+"\"";
        string row=string.Join(",",_category,_pages,GroupCount,string.Join(";",Selected),string.Join(";",Native),
            LocalPasses,GlobalPasses,Selected.Any(s=>s.EndsWith(":local",StringComparison.Ordinal)||s.EndsWith(":full",StringComparison.Ordinal))?"1":"0",
            D(work.Used/1e6),D(MaxMainSlice),string.Join(";",_phases.Select(p=>p.Key+":"+D(p.Value))),D(Elapsed(_start)),result,Prompt,Csv(CancelReason),Retries,Csv(RetryReason),
            string.Join("|","STCFN".Where(layer=>Selected.Any(s=>s[0]==layer))));
        MonoDiagnostics.TryExport(()=>MonoDiagnostics.Write($"Timing/route-{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}-{Guid.NewGuid():N}.csv",header+"\n"+row+"\n"));
    }
}