using System.Collections;
using HarmonyLib;
using SmartInventoryArrange.Core;
using UnityEngine;

namespace SmartInventoryArrange;

// Defers only the native slot lookup for the exact original item/owner pair
// inside EndDrag. Native highlight, drag-state and source cleanup still run.
internal static class DropGestureLifetime
{
    internal static void Clear()
    {
        GroupPlacementGuard.ResetDrop();
        PageRouteGesture.Active=null;
        NativeInsertUndoCapture.Active=null;
        FacilityDropPreview.Clear();
    }
}

internal sealed partial class PageRouteGesture
{
    internal static PageRouteGesture? Active;
    internal readonly int Frame=Time.frameCount;
    internal readonly SmartInsertRequest Request;
    internal readonly PageRouteTiming Timing;
    internal readonly bool BatchRoom=SettingsRuntime.BatchPageRoom;
    internal bool WholeGestureClaimed;
    private FacilityDropNotice? _preview;
    internal readonly bool UseNames=SettingsRuntime.ReferenceTabNames;
    internal readonly bool MakeRoom=SettingsRuntime.AutoInsert&&SettingsRuntime.IncludeHiddenPages;
    internal readonly Dictionary<GameGridInventory,bool> Receiving=new();
    internal readonly HashSet<GameItem> Intercepted=new();
    internal readonly List<(int Tab,char Layer)> ChangedPages=new();
    internal string[]? UsedCaptions;
    internal (string Item,int To)[]? CrossPageChanges;
    internal long PlanningSpent,LastPaid;
    internal long AcceptedUnits,DirectWorkNs,CrossAllocated,CrossWorkNs;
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
    private PageRouteGesture(SmartInsertRequest request,long timingStart,bool group)
    {
        Request=request with{ContentRoute=this,IsGroup=group};
        _group=group;
        var owner=request.ClosedScope!.Owner;
        _ownerParent=owner.parentInventory!;_ownerId=owner.identifier;_ownerInstance=owner.uniqueId;
        _world=SmartInsertController.RoutingWorld;
        Timing=new(timingStart,request.ClosedScope!.Facility?"facility":"B",request.ClosedScope.Pages.Length);
    }
    internal void Received(GameGridInventory grid,bool reflow)
    {Receiving[grid]=reflow||Receiving.GetValueOrDefault(grid);}

    private static ClosedInsertScope? Scope(GameItem owner,GameItem item)
    {
        bool facility=ClosedInsertScope.IsFacilityCandidate(owner);
        if(owner.contentWindow?.childElement is not MachineryPanelRow||item.parentInventory is not GameGridInventory source||
            item.slotPriorityFunc!=null||ReferenceEquals(item,owner)||item.MayTarget(owner)||owner.MayStack(item))
            return null;
        var scope=ClosedInsertScope.Capture(owner,null,facility);
        return scope!=null&&scope.Pages.Length>=2&&scope.Current(requireReady:true)?scope:null;
    }
    private static bool CanClaim=>GameWork.AutomaticAllowed&&!SmartInsertController.NativeFallbackRunning&&Active==null&&NativeInsertUndoCapture.Active==null&&SettingsRuntime.RouteByContents&&
        SmartArrangeMod.Lifecycle.Enabled&&Application.isFocused&&SettingsRuntime.Gui?.Model.IsOpen!=true&&
        SmartInsertController.CanQueueRoute&&StartupCompatibility.Available(CompatFeature.MakeRoom)&&
        !(SettingsRuntime.FixedPlacement&&InputRecovery.Read().Alt);
    private static SmartInsertRequest? Preflight(GameItem? owner,IReadOnlyList<(GameItem Item,int Amount)> incoming,out string? reason)
    {
        reason=null;
        if(owner==null||owner is GameItemElement hit&&hit.IsDestroyed()||incoming.Count==0||incoming.Count>256||!CanClaim)return null;
        var scope=Scope(owner,incoming[0].Item);
        if(scope==null)return null;
        if(incoming.Any(x=>x.Amount<=0||x.Item.slotPriorityFunc!=null||ReferenceEquals(x.Item,owner)||
            x.Item.MayTarget(owner)||owner.MayStack(x.Item)))
        {reason="partial-drag-or-unsupported-drag";return null;}
        // Commerce callbacks and purchase/ownership state are not reversible
        // inventory receipts. Leave these sources to the original drop.
        if(incoming.Any(x=>x.Item is GameItemElement source&&source.IsDestroyed()||!GeneralHelper.IsItemOwned(x.Item)||
            ReferenceEquals(x.Item.parentInventory,EmporiumEntry.Instance?.bazarLeftinvElement)))return null;
        if(incoming.Any(x=>!owner.MayHaveValidInventorySlot(x.Item))){reason="page-admission";return null;}
        string? detail=null;
        var request=SmartInsertController.Capture(scope.NativeOrder[0].Grid,incoming,scope,selectPage:true,reject:r=>detail??=r);
        if(request==null||request.Items.Length!=incoming.Count||request.Items.Where((x,i)=>x.Amount!=incoming[i].Amount).Any())
        {reason=detail??"partial-drag";return null;}
        return request;
    }
    internal static bool CanDeferPreview(GameItem owner,GameItem item,int amount)=>Preflight(owner,new[]{(item,amount)},out _)!=null;
    internal static PageRouteGesture? Begin(GameItem? owner,IReadOnlyList<(GameItem Item,int Amount)> incoming,bool group=false)
    {
        long timingStart=PageRouteTiming.Start();
        var request=Preflight(owner,incoming,out var reason);
        if(request==null)
        {
            if(owner!=null&&reason!=null)
            {
                MonoLog.Msg($"SIA_INSERT_CANCEL stage=preflight operation=route reason={reason}");
                if(incoming.Count==1)FacilityDropPreview.Remember(incoming[0].Item,owner,refresh:true);
            }
            return null;
        }
        if(group&&GroupPlacementGuard.Defer(owner,request.Items.Select(x=>x.Item).ToArray()))return null;
        var gesture=new PageRouteGesture(SmartInsertController.PrepareContent(request),timingStart,group);
        gesture._preview=FacilityDropPreview.Take(incoming[0].Item,owner);
        Active=gesture;
        return gesture;
    }
    internal static void End(PageRouteGesture? gesture,bool originalSucceeded)
    {
        if(gesture==null||gesture._ended)return;
        gesture._ended=true;
        bool owned=ReferenceEquals(gesture,Active);
        if(owned)Active=null;
        if(gesture._group&&GroupPlacementGuard.GroupHandedOff)
        {
            if(gesture.Intercepted.Count!=0&&owned&&originalSucceeded)
                SmartInsertController.AbortRoute(gesture.Request,"external-group");
            return;
        }
        if(GroupPlacementGuard.Intervened&&gesture.Intercepted.Count==0)return;
        if(gesture.Intercepted.Count==0)
        {
            if(owned&&originalSucceeded)gesture._preview?.ShowFailure(onlyIfNativeUnchanged:true);
            gesture.Timing.Done(originalSucceeded?"native-not-intercepted":"native-error",gesture.Request.Work);
            return;
        }
        if(!owned||!originalSucceeded)
        {
            SmartInsertController.AbortRoute(gesture.Request,owned?"native-drag-error":"gesture-invalidated");
            return;
        }
        gesture.WholeGestureClaimed=gesture.Intercepted.Count==gesture.Request.Items.Length;
        if(gesture._group&&!gesture.WholeGestureClaimed)
        {SmartInsertController.AbortRoute(gesture.Request,"group-incomplete-interception");return;}
        var claimed=gesture.Request with{Items=gesture.Request.Items.Where(i=>gesture.Intercepted.Contains(i.Item)).ToArray()};
        try{SmartInsertController.QueueContent(claimed);}
        catch(Exception ex)
        {
            SmartInsertController.AbortRoute(claimed,"queue-failed");
            InputRecovery.PatchFault("storage-routing-queue",ex);
        }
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
    internal static int Requested(ItemMouseDragHandler handler)=>Amount.GetValue(handler) is int amount?amount:0;
    [HarmonyPriority(Priority.First)]
    private static void Prefix(ItemMouseDragHandler __instance,bool __0,bool __runOriginal,out PageRouteGesture? __state)
    {
        __state=null;
        try
        {
            if(!GameWork.AutomaticAllowed||!__runOriginal||__0||!(SettingsRuntime.RouteByContents||SettingsRuntime.AutoInsert))return;
            if(Inventory.GetValue(__instance)!=null||Item.GetValue(__instance) is not GameItem item||
                Owner.GetValue(__instance) is not GameItem owner||Amount.GetValue(__instance) is not int amount)return;
            GroupPlacementGuard.Watch(owner,item,amount);
            if(SettingsRuntime.RouteByContents)__state=PageRouteGesture.Begin(owner,new[]{(item,amount)});
        }
        catch(Exception ex){InputRecovery.PatchFault("storage-routing-single",ex);}
    }
    private static Exception? Finalizer(PageRouteGesture? __state,bool __runOriginal,Exception? __exception)
    {
        try{PageRouteGesture.End(__state,__runOriginal&&__exception==null);}
        catch(Exception ex){InputRecovery.PatchFault("storage-routing-finish",ex);}
        try{GroupPlacementGuard.Finish(__exception!=null);}
        catch(Exception ex){InputRecovery.PatchFault("storage-external-notice",ex);}
        return __exception;
    }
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
    private static void Prefix(ItemMultiSelectHandler __instance,bool __runOriginal,out PageRouteGesture? __state)
    {
        __state=null;
        try
        {
            GroupPlacementGuard.ResetDrop();
            if(!GameWork.AutomaticAllowed||!__runOriginal||!SettingsRuntime.RouteByContents)return;
            if((bool)Precise.Invoke(null,null)!)return;
            var owner=RenderHandler.RaycastElement<GameItem>(Input.mousePosition);
            if(owner==null)return;
            var items=((IEnumerable)Selected.GetValue(__instance)!).Cast<GameItem>().ToArray();
            if(items.Contains(owner)||GroupPlacementGuard.Unsupported(items,forContentRoute:true))return;
            __state=PageRouteGesture.Begin(owner,items.Select(i=>(i,i.unitCount)).ToArray(),group:true);
        }
        catch(Exception ex){InputRecovery.PatchFault("storage-routing-group",ex);}
    }
    private static Exception? Finalizer(PageRouteGesture? __state,bool __runOriginal,Exception? __exception)
    {
        try{PageRouteGesture.End(__state,__runOriginal&&__exception==null);}
        catch(Exception ex){InputRecovery.PatchFault("storage-routing-finish",ex);}
        finally{GroupPlacementGuard.ResetDrop();}
        return __exception;
    }
}

[HarmonyPatch(typeof(GameItem),nameof(GameItem.TryFindOneValidInventorySlot),typeof(GameItem))]
internal static class PageRouteNativeSlot
{
    [HarmonyPrepare]
    private static bool Prepare()=>StartupCompatibility.Prepare(CompatFeature.ContentRouting,typeof(PageRouteNativeSlot));
    [HarmonyCleanup]
    private static Exception? Cleanup(Exception? __exception,System.Reflection.MethodBase? __originalMethod)
        =>StartupCompatibility.Cleanup(CompatFeature.ContentRouting,__exception,__originalMethod);

    [HarmonyPrefix, HarmonyPriority(Priority.First+1)]
    private static void EnterLookup()=>GroupPlacementGuard.BeginLookup();
    [HarmonyPrefix, HarmonyPriority(Priority.Last)]
    private static void ObserveSkip(System.Reflection.MethodBase __originalMethod,bool __runOriginal,bool __state)
    {
        if(!GroupPlacementGuard.InGroup&&!GroupPlacementGuard.Nested&&!__runOriginal&&!__state)RuntimeConflictEvidence.Skipped(__originalMethod,typeof(PageRouteNativeSlot));
    }
    [HarmonyFinalizer]
    private static Exception? ObserveResult(GameItem __instance,GameItem __0,bool __runOriginal,bool __state,SlotMarker? __result,Exception? __exception)
    {
        try
        {
            if(!GroupPlacementGuard.Nested&&!__state&&(!__runOriginal||__exception!=null))GroupPlacementGuard.Observed(__instance,__0,__result,__exception);
        }
        catch(Exception ex){InputRecovery.PatchFault("storage-slot-observation",ex);}
        finally{GroupPlacementGuard.Leave();}
        return __exception;
    }
    [HarmonyPriority(Priority.VeryLow)]
    private static bool Prefix(GameItem __instance,GameItem __0,ref SlotMarker? __result,out bool __state)
    {
        __state=false;
        if(GroupPlacementGuard.Nested)return true;
        GroupPlacementGuard.ReachedClaim=true;
        // A later bool prefix must get its actual turn; an installed prefix
        // alone is never evidence. Hold its result only if the game ran.
        if(GroupPlacementGuard.WatchLate)return true;
        return !Hold(__instance,__0,ref __result,out __state);
    }
    [HarmonyPostfix,HarmonyPriority(Priority.Last)]
    private static void AfterLookup(GameItem __instance,GameItem __0,bool __runOriginal,ref SlotMarker? __result)
    {
        if(__runOriginal&&GroupPlacementGuard.WatchLate)
            Hold(__instance,__0,ref __result,out _);
    }
    private static bool Hold(GameItem __instance,GameItem __0,ref SlotMarker? __result,out bool __state)
    {
        __state=false;
        try
        {
            if(GroupPlacementGuard.Nested||GroupPlacementGuard.Intervened||!GameWork.AutomaticAllowed||PageRouteGesture.Active is not {} g||g.Frame!=Time.frameCount||!Application.isFocused||
                !SmartArrangeMod.Lifecycle.IsCurrent(g.Request.Lifecycle)||!SmartInsertController.RequestCurrent(g.Request.Epoch)||
                !SettingsRuntime.RouteByContents||!SmartInsertController.CanQueueRoute||
                !ReferenceEquals(__instance,g.Request.ClosedScope?.Owner)||!g.Request.Items.Any(i=>ReferenceEquals(i.Item,__0)))return false;
            if(GroupPlacementGuard.WatchLate)
            {
                var i=g.Request.Items.First(x=>ReferenceEquals(x.Item,__0));
                if(!g.Untouched(i))return false;
            }
            g.Intercepted.Add(__0);__state=true;__result=null;return true;
        }
        catch(Exception ex){InputRecovery.PatchFault("storage-routing-native-slot",ex);return false;}
    }
}
