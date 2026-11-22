using System.Diagnostics;
using System.Globalization;
using SmartInventoryArrange.Core;
using UnityEngine;
namespace SmartInventoryArrange;

// Test build only. Finish takes the wall-clock endpoint immediately; writing
// waits for the next frame only to sample the frame that included commit.
internal sealed class InsertTiming
{
    private static readonly List<InsertTiming> Pending=new();
    private readonly long _started;
    private readonly List<(int Tab,string Kind,double Ms)> _captures=new();
    private readonly List<(string Key,double Ms)> _workers=new();
    private readonly Dictionary<string,double> _stages=new(StringComparer.Ordinal);
    private readonly List<int> _commitFrames=new();
    private bool _finished;
    private int _frames;
    private int _usable, _tier=-1,_maxLocals;
    private bool _extra;
    private double _commitElapsed,_commitFrameMs,_total;
    private string _result="";
    private InsertWork? _work;
    internal string Operation="open";
    internal string Category="C",SkipReason="",Prompt="none";
    private static GameItem? _previewItem,_previewOwner;
    private static string _preview="none";
    internal static string CategoryOf(GameItem? owner,GameGridInventory? exact)
        =>exact!=null?"A":owner==null?"C":ClosedInsertScope.IsFacilityCandidate(owner)?"facility":owner.contentWindow?.childElement!=null?"B":"C";
    internal void Identified(string category)
    {
        Category=category;
        Operation=category=="facility"?"B":category is "A" or "B"?category:"open";
    }
    internal static void Preview(GameItem item,GameItem owner,string kind)
    {_previewItem=item;_previewOwner=owner;_preview=kind;}
    internal static string TakePreview(GameItem? item=null,GameItem? owner=null)
    {
        string kind=item!=null&&owner!=null&&ReferenceEquals(_previewItem,item)&&ReferenceEquals(_previewOwner,owner)?_preview:"none";
        _previewItem=_previewOwner=null;_preview="none";
        return kind;
    }
    internal int Pages=1,AfterFilter=1,Involved,Early;
    internal long Nodes;
    internal int Probes,Moved;
    internal InsertTiming(long from=0)=>_started=from>0?from:Start();
    internal static long Start()=>Stopwatch.GetTimestamp();
    private static double Duration(long start)=>(Stopwatch.GetTimestamp()-start)*1000d/Stopwatch.Frequency;
    internal void Geometry(int usable){_usable=usable;_tier=InsertBudgetTable.Tier(usable);}
    internal void Budget(int usable,InsertBudgetTable.Rule rule)
    {Geometry(usable);_maxLocals=rule.LocalPages;_extra=rule.Extra;}
    internal void Capture(int tab,string kind,long start)=>_captures.Add((tab,kind,Duration(start)));
    internal void Phase(string stage,long start)=>_stages[stage]=_stages.GetValueOrDefault(stage)+Duration(start);
    internal void NativeFinished()=>Phase("native",_started);
    internal void WaitFrame()=>_frames++;
    internal InsertPlan Solve(LayoutProblem problem,IReadOnlyList<Placement> before,IReadOnlyList<LayoutItem> incoming,Cell? anchor,
        InsertPlanner.Pass pass,int better,int nodes,InsertWork.Page ticket,long available,Func<bool> cancelled)
    {
        string key=InsertReplayKey.Of(problem,before,incoming,anchor,pass,better,nodes,available,ticket.Proof);
        long start=Start();
        try{return InsertPlanner.Plan(problem,before,incoming,cancelled,nodes,anchor,pass,ticket,better);}
        finally
        {
            double elapsed=Duration(start);
            lock(_workers)_workers.Add((key,elapsed));
        }
    }
    internal void Commit(long start)
    {
        _commitElapsed+=Duration(start);
        int frame=Time.frameCount;
        if(!_commitFrames.Contains(frame))_commitFrames.Add(frame);
        if(!Pending.Contains(this))Pending.Add(this);
    }
    internal void Finish(string outcome,InsertWork? work=null)
    {
        if(_finished)return;
        _finished=true;_total=Duration(_started);_result=outcome;_work=work??new(0);
        if(_commitFrames.Contains(Time.frameCount))return;
        Pending.Remove(this);
        Write();
    }
    internal static void OnFrame()
    {
        if(Pending.Count==0)return;
        for(int i=Pending.Count-1;i>=0;i--)
        {
            var a=Pending[i];
            if(a._commitFrames.Contains(Time.frameCount-1)&&Time.unscaledDeltaTime>0)
                a._commitFrameMs=Math.Max(a._commitFrameMs,Time.unscaledDeltaTime*1000d);
            a._commitFrames.RemoveAll(frame=>frame<Time.frameCount);
            if(a._commitFrames.Contains(Time.frameCount))continue;
            Pending.RemoveAt(i);if(a._finished)a.Write();
        }
    }
    internal static void Flush()
    {foreach(var a in Pending){a._commitFrames.Clear();if(a._finished)a.Write();}Pending.Clear();TakePreview();}
    private void Write()
    {
        var work=_work!;
        string D(double x)=>x.ToString("F3",CultureInfo.InvariantCulture);
        string Series(string kind)=>string.Join(";",_captures.Where(x=>x.Kind==kind).Select(x=>$"{x.Tab}:{D(x.Ms)}"));
        (string Key,double Ms)[] samples;
        lock(_workers)samples=_workers.ToArray();
        int light=_captures.Where(a=>a.Kind is "light" or "expand").Select(a=>a.Tab).Distinct().Count();
        string fields=string.Join(",",new[]{Operation,Pages.ToString(),AfterFilter.ToString(),_usable.ToString(),
            _tier<0?"not-searched":InsertBudgetTable.Label(_tier),_maxLocals.ToString(),_extra?"1":"0",
            D(work.Limit/1e6),D(work.Used/1e6),D(samples.Sum(a=>a.Ms)),
            string.Join(";",samples.Select(w=>w.Key+":"+D(w.Ms))),
            light.ToString(),Series("light"),Series("expand"),Series("full"),D(_commitElapsed),
            _commitFrameMs>0?D(_commitFrameMs):"",D(_total),_frames.ToString(),
            string.Join(";",_stages.Select(x=>x.Key+":"+D(x.Value))),
            string.Join(";",Enum.GetNames(typeof(InsertWork.Stage)).Select((s,i)=>s+":"+work.Debits[i])),
            Nodes.ToString(),Probes.ToString(),(Early+work.EarlyStops).ToString(),Involved.ToString(),Moved.ToString(),_result,Category,SkipReason,Prompt});
        const string header="operation,pages,filteredPages,usableCells,tier,maxLightPages,appendSecond,allocatedEqMs,usedEqMs,solverWorkerWallMs,solverKeyWallMs,lightPages,lightPageWallMs,expandedGeometryWallMs,fullPageWallMs,commitWallMs,commitFrameMs,totalWallMs,yieldFrames,stageWallMs,stageWorkNs,nodes,localProbes,provenEarlyStops,involvedPages,movedResidents,result,operationCategory,noTriggerReason,finalPrompt";
        MonoDiagnostics.TryExport(()=>MonoDiagnostics.Write($"Timing/insert-{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}-{Guid.NewGuid():N}.csv",header+"\n"+fields+"\n"));
    }
}
