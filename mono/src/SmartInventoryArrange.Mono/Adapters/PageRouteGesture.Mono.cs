using System.Collections;
using System.Diagnostics;
using System.Globalization;
using HarmonyLib;
using SmartInventoryArrange.Core;
using UnityEngine;

namespace SmartInventoryArrange;

// Defers only the native slot lookup for the exact original item/owner pair
// inside EndDrag. Native highlight, drag-state and source cleanup still run.
internal sealed class PageRouteGesture
{
    internal static PageRouteGesture? Active;
    internal readonly SmartInsertRequest Request;
    internal readonly PageRouteTiming Timing;
    internal readonly bool MakeRoom=SettingsRuntime.AutoInsert&&SettingsRuntime.IncludeHiddenPages;
    internal readonly Dictionary<GameGridInventory,bool> Receiving=new();
    internal readonly HashSet<GameItem> Intercepted=new();
    internal readonly List<(int Tab,char Layer)> ChangedPages=new();
    internal long AcceptedUnits,DirectWorkNs;
    internal bool Posted,UndoSealed,NativeChanged;
    internal InsertInventorySnapshot[]? DirectAfter;
    private readonly System.Threading.CancellationTokenSource _stop=new();
    internal System.Threading.CancellationToken StopToken=>_stop.Token;
    internal void Stop()=>_stop.Cancel();

    internal sealed class Conflict : OperationCanceledException
    {
        internal Conflict(int tab,string field,object? expected,object? actual)
            :base($"page={tab}; field={field}; expected={expected}; actual={actual}"){}
    }
    private PageRouteGesture(SmartInsertRequest request,long start)
    {
        Request=request with{ContentRoute=this};
        Timing=new(start,request.ClosedScope!.Facility?"facility":"B",request.ClosedScope.Pages.Length);
    }
    internal void Received(GameGridInventory grid,bool reflow)
    {Receiving[grid]=reflow||Receiving.GetValueOrDefault(grid);}

    private static ClosedInsertScope? Scope(GameItem owner,GameItem item)
    {
        bool facility=ClosedInsertScope.IsFacilityCandidate(owner);
        if(owner.contentWindow?.childElement is not MachineryPanelRow||item.parentInventory is not GameGridInventory source||
            item.slotPriorityFunc!=null||ReferenceEquals(item,owner)||item.MayTarget(owner)||owner.MayStack(item)||
            !owner.MayHaveValidInventorySlot(item)||!OpenInventories.Contains(source,requireSortable:false))
            return null;
        var scope=ClosedInsertScope.Capture(owner,null,facility);
        return scope!=null&&scope.Pages.Length>=2&&scope.Current(requireReady:true)?scope:null;
    }
    internal static bool CanDeferPreview(GameItem owner,GameItem item)
        =>SettingsRuntime.RouteByContents&&Scope(owner,item)!=null;
    internal static PageRouteGesture? Begin(GameItem? owner,IReadOnlyList<(GameItem Item,int Amount)> incoming)
    {
        if(owner==null||Active!=null||NativeInsertUndoCapture.Active!=null||!SettingsRuntime.RouteByContents||
            !SmartArrangeMod.Lifecycle.Enabled||SettingsRuntime.Gui?.Model.IsOpen==true||
            incoming.Count==0||incoming.Count>256||!SmartInsertController.CanQueueRoute||SettingsRuntime.FixedPlacement&&
                (Input.GetKey(KeyCode.LeftAlt)||Input.GetKey(KeyCode.RightAlt)))return null;
        long start=Stopwatch.GetTimestamp();
        var scope=Scope(owner,incoming[0].Item);
        if(scope==null||incoming.Any(x=>x.Amount<=0||x.Item.slotPriorityFunc!=null||ReferenceEquals(x.Item,owner)||
            x.Item.MayTarget(owner)||owner.MayStack(x.Item)||!owner.MayHaveValidInventorySlot(x.Item)))return null;
        var request=SmartInsertController.Capture(scope.NativeOrder[0].Grid,incoming,scope,selectPage:true);
        if(request==null||request.Items.Length!=incoming.Count||request.Items.Where((x,i)=>x.Amount!=incoming[i].Amount).Any())return null;
        var gesture=new PageRouteGesture(SmartInsertController.PrepareContent(request),start);
        FacilityDropPreview.Clear();
        Active=gesture;
        return gesture;
    }
    internal static void End(PageRouteGesture? gesture,Exception? nativeError)
    {
        if(gesture==null||!ReferenceEquals(gesture,Active))return;
        Active=null;
        if(nativeError!=null||gesture.Intercepted.Count==0)
        {
            // A known target is only claimed after the exact original lookup ran.
            gesture.Timing.Done(nativeError!=null?"native-error":"native-not-intercepted",gesture.Request.Work);
            return;
        }
        try{SmartInsertController.QueueContent(gesture.Request with{Items=gesture.Request.Items.Where(i=>gesture.Intercepted.Contains(i.Item)).ToArray()});}
        catch(Exception ex){gesture.Timing.Done("queue-failed",gesture.Request.Work);SortErrorRecord.External("storage-routing-queue",ex,true);}
    }
}

[HarmonyPatch(typeof(ItemMouseDragHandler),"EndDrag",typeof(bool))]
internal static class PageRouteSingleDrop
{
    [HarmonyPrepare]
    private static bool Prepare()=>StartupCompatibility.Prepare(CompatFeature.ContentRouting,typeof(PageRouteSingleDrop));
    [HarmonyCleanup]
    private static Exception? Cleanup(Exception? __exception,System.Reflection.MethodBase? __originalMethod)
        =>StartupCompatibility.Cleanup(CompatFeature.ContentRouting,__exception,__originalMethod);
    private static readonly System.Reflection.FieldInfo Item=AccessTools.Field(typeof(ItemMouseDragHandler),"currentItem");
    private static readonly System.Reflection.FieldInfo Owner=AccessTools.Field(typeof(ItemMouseDragHandler),"lastItem");
    private static readonly System.Reflection.FieldInfo Inventory=AccessTools.Field(typeof(ItemMouseDragHandler),"lastInventory");
    private static readonly System.Reflection.FieldInfo Amount=AccessTools.Field(typeof(ItemMouseDragHandler),"currentRemove");
    [HarmonyPriority(Priority.First)]
    private static void Prefix(ItemMouseDragHandler __instance,bool __0,out PageRouteGesture? __state)
    {
        __state=null;if(__0||!SettingsRuntime.RouteByContents)return;
        try
        {
            if(Inventory.GetValue(__instance)!=null||Item.GetValue(__instance) is not GameItem item||
                Owner.GetValue(__instance) is not GameItem owner||Amount.GetValue(__instance) is not int amount)return;
            __state=PageRouteGesture.Begin(owner,new[]{(item,amount)});
        }
        catch(Exception ex){SortErrorRecord.External("storage-routing-single",ex,true);}
    }
    private static Exception? Finalizer(PageRouteGesture? __state,Exception? __exception)
    {PageRouteGesture.End(__state,__exception);return __exception;}
}

[HarmonyPatch(typeof(ItemMultiSelectHandler),"EndGroupDrag")]
internal static class PageRouteGroupDrop
{
    [HarmonyPrepare]
    private static bool Prepare()=>StartupCompatibility.Prepare(CompatFeature.ContentRouting,typeof(PageRouteGroupDrop));
    [HarmonyCleanup]
    private static Exception? Cleanup(Exception? __exception,System.Reflection.MethodBase? __originalMethod)
        =>StartupCompatibility.Cleanup(CompatFeature.ContentRouting,__exception,__originalMethod);
    private static readonly System.Reflection.FieldInfo Selected=AccessTools.Field(typeof(ItemMultiSelectHandler),"selectedItems");
    private static readonly System.Reflection.MethodInfo Precise=AccessTools.Method(typeof(ItemMultiSelectHandler),"IsPreciseModifierHeld");
    [HarmonyPriority(Priority.First)]
    private static void Prefix(ItemMultiSelectHandler __instance,out PageRouteGesture? __state)
    {
        __state=null;if(!SettingsRuntime.RouteByContents)return;
        try
        {
            if((bool)Precise.Invoke(null,null)!)return;
            var owner=RenderHandler.RaycastElement<GameItem>(Input.mousePosition);
            if(owner==null)return;
            var items=((IEnumerable)Selected.GetValue(__instance)!).Cast<GameItem>().ToArray();
            if(items.Contains(owner))return;
            __state=PageRouteGesture.Begin(owner,items.Select(i=>(i,i.unitCount)).ToArray());
        }
        catch(Exception ex){SortErrorRecord.External("storage-routing-group",ex,true);}
    }
    private static Exception? Finalizer(PageRouteGesture? __state,Exception? __exception)
    {PageRouteGesture.End(__state,__exception);return __exception;}
}

[HarmonyPatch(typeof(GameItem),nameof(GameItem.TryFindOneValidInventorySlot),typeof(GameItem))]
internal static class PageRouteNativeSlot
{
    [HarmonyPrepare]
    private static bool Prepare()=>StartupCompatibility.Prepare(CompatFeature.ContentRouting,typeof(PageRouteNativeSlot));
    [HarmonyCleanup]
    private static Exception? Cleanup(Exception? __exception,System.Reflection.MethodBase? __originalMethod)
        =>StartupCompatibility.Cleanup(CompatFeature.ContentRouting,__exception,__originalMethod);
    private static bool Prefix(GameItem __instance,GameItem __0,ref SlotMarker? __result)
    {
        if(PageRouteGesture.Active is not {} g||!ReferenceEquals(__instance,g.Request.ClosedScope!.Owner)||
            !g.Request.Items.Any(i=>ReferenceEquals(i.Item,__0)))return true;
        g.Intercepted.Add(__0);__result=null;return false;
    }
}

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
        const string header="operationCategory,pages,groups,selectedLayerAndPage,nativePages,localAttempts,fullReflows,madeRoom,workUsedEqMs,maxMainSliceMs,stageWallMs,totalWallMs,result,finalPrompt,cancelReason,retries,retryReason";
        static string Csv(string value)=>value.Length==0?"":"\""+value.Replace("\r"," ").Replace("\n"," ").Replace("\"","\"\"")+"\"";
        string row=string.Join(",",_category,_pages,GroupCount,string.Join(";",Selected),string.Join(";",Native),
            LocalPasses,GlobalPasses,Selected.Any(s=>s.EndsWith(":local",StringComparison.Ordinal)||s.EndsWith(":full",StringComparison.Ordinal))?"1":"0",
            D(work.Used/1e6),D(MaxMainSlice),string.Join(";",_phases.Select(p=>p.Key+":"+D(p.Value))),D(Elapsed(_start)),result,Prompt,Csv(CancelReason),Retries,Csv(RetryReason));
        MonoDiagnostics.TryExport(()=>MonoDiagnostics.Write($"Timing/route-{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}-{Guid.NewGuid():N}.csv",header+"\n"+row+"\n"));
    }
}