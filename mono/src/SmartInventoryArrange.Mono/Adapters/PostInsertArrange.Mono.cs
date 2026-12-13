using System.Collections;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using HarmonyLib;
using SmartInventoryArrange.Core;
using UnityEngine;

namespace SmartInventoryArrange;

// The UI gesture delimits intent; the native slot delimits actual acceptance.
// This feature never transfers an item or guesses a receiving inventory.
internal static class PostInsertArrange
{
    private const double QuietSeconds=.4, MaxWaitSeconds=15;
    private const int MaxPending=32;
    private static readonly Dictionary<IntPtr,Pending> Queue=new();
    [ThreadStatic] private static Gesture? _gesture;
    private static Job? _active;
    private static double _lastDeposit;
    private static int _applied,_restricted;
    private static ArrangeUndo.Group? _undoGroup;
    internal static bool Applying {get;set;}
    internal static int PendingCount=>Queue.Count;
    internal static bool Active=>_active!=null;
    private static bool HasScope=>PostInsertScopes.Any;
    private static bool AllowsScope(GameGridInventory grid)=>PostInsertScopes.Allows(grid);
    internal static bool Observing=>GameWork.AutomaticAllowed&&SettingsRuntime.ArrangeAfterInsert&&HasScope&&SmartArrangeMod.Lifecycle.Enabled&&SettingsRuntime.Gui?.Model.IsOpen!=true;
    private sealed record Pending(GameGridInventory Grid,GameItem? Owner,long Generation,double Ready,double Expires,bool WaitingForClose=false,InsertUndo? RouteUndo=null,bool SuppressUndo=false);
    internal sealed class Gesture
    {
        internal readonly HashSet<IntPtr> Items=new();
        internal readonly Dictionary<IntPtr,GameGridInventory> Accepted=new();
        internal readonly long Generation=SmartArrangeMod.Lifecycle.Generation;
        internal bool RoomMaking;
    }
    internal sealed class Job
    {
        internal readonly GameGridInventory Grid;
        internal readonly GameItem? Owner;
        internal readonly long Generation;
        internal readonly InsertUndo? RouteUndo;
        internal readonly bool SuppressUndo;
        internal readonly bool Preserve=SettingsRuntime.ShortcutPreserve;
        internal readonly bool Keep=SmartArrangeMod.ShouldKeepContainers(SettingsRuntime.ShortcutPreserve);
        internal readonly GlobalArrangeController Search=new();
        private readonly CancellationTokenSource _superseded=new();
        internal CancellationToken StopToken=>_superseded.Token;
        internal Task? Worker;
        internal bool Cancelled,Finished,WaitRequested,ResumeAfterRouting;
        internal ArrangeOutcome Outcome;
        internal int RestrictedCount;
        internal Job(GameGridInventory grid,GameItem? owner,long generation,InsertUndo? routeUndo=null,bool suppressUndo=false){Grid=grid;Owner=owner;Generation=generation;RouteUndo=routeUndo;SuppressUndo=suppressUndo;}
        internal void Cancel()
        {
            if(Cancelled)return;
            Cancelled=true;
            _superseded.Cancel();
        }
        internal void DisposeCompleted()
        {
            Search.Dispose();
            _superseded.Dispose();
        }
    }
    internal sealed record Acceptance(Gesture Gesture,GameItem Item,GameInventory? Source,int Before,GameGridInventory Grid,GameItem? Receiver,int ReceiverBefore);

    internal static Gesture? Begin(GameItem? item)
    {
        if(!Observing||_gesture!=null||item==null)return null;
        try{var g=new Gesture();g.Items.Add(NativeIdentity.Of(item));return _gesture=g;}
        catch(Exception ex){SortErrorRecord.External("post-insert-gesture-start",ex,true);return null;}
    }
    internal static Gesture? BeginGroup(IEnumerable items)
    {
        if(!Observing||_gesture!=null)return null;
        try
        {
            var g=new Gesture();
            foreach(var value in items)if(value is GameItem item)g.Items.Add(NativeIdentity.Of(item));
            return g.Items.Count==0?null:_gesture=g;
        }
        catch(Exception ex){SortErrorRecord.External("post-insert-group-start",ex,true);return null;}
    }
    internal static void Finish(Gesture? gesture,bool success)
    {
        if(gesture==null||!ReferenceEquals(gesture,_gesture))return;
        _gesture=null;
        if(!success||gesture.RoomMaking||!Observing||!SmartArrangeMod.Lifecycle.IsCurrent(gesture.Generation))return;
        EnqueueReceived(gesture.Accepted,gesture.Generation);
    }
    internal static void RoutedReceipt(GameGridInventory grid,long generation,InsertUndo? undo=null,bool suppressUndo=false)
    {
        if(!Observing||!SmartArrangeMod.Lifecycle.IsCurrent(generation))return;
        if(ReferenceEquals(_active?.Grid,grid))_active!.Cancel();
        EnqueueReceived(new[]{new KeyValuePair<IntPtr,GameGridInventory>(NativeIdentity.Of(grid),grid)},generation,undo,suppressUndo);
    }
    private static void EnqueueReceived(IEnumerable<KeyValuePair<IntPtr,GameGridInventory>> accepted,long generation,InsertUndo? undo=null,bool suppressUndo=false)
    {
        double now=SmartInsertFeedback.Now;
        foreach(var entry in accepted)
        {
            var grid=entry.Value;
            if(!AllowsScope(grid))continue;
            if(Queue.Count>=MaxPending&&!Queue.ContainsKey(entry.Key))break;
            Queue[entry.Key]=new(grid,grid.GetParentItem(),generation,now+QuietSeconds,now+MaxWaitSeconds,PostInsertScopes.ShouldWait(grid),undo,suppressUndo);
            _lastDeposit=now;
        }
    }
    internal static void SuspendForRouting()
    {
        // A new route can monopolize the main-thread commit gate while an
        // older receipt is being solved. Its plan is stale, its receipt isn't.
        if(_active is not {Finished:false,Cancelled:false} job)return;
        job.ResumeAfterRouting=true;
        job.Cancel();
    }
    internal static void RoomMakingClaimed()
    {if(_gesture!=null)_gesture.RoomMaking=true;}
    internal static void RoomMakingQueued(GameGridInventory grid)
    {
        if(_gesture!=null)_gesture.RoomMaking=true;
        if(Queue.Count>0)Queue.Remove(NativeIdentity.Of(grid));
        if(ReferenceEquals(_active?.Grid,grid))
        {
            _active!.ResumeAfterRouting=false;
            _active.Cancel();
        }
    }
    internal static Acceptance? BeforeAccept(SlotMarker slot)
    {
        var gesture=_gesture;if(gesture==null||SmartInsertController.NativeFallbackRunning)return null;
        var item=slot.item;
        if(item==null||!gesture.Items.Contains(NativeIdentity.Of(item)))return null;
        var receiver=slot.targetItem;
        if((receiver==null?slot.inventory:receiver.parentInventory) is not GameGridInventory grid||ReferenceEquals(grid,item.parentInventory))return null;
        // Restrict to the verified physical native grid types, not arbitrary
        // derived inventory views. A native tab selects its own grid instance.
        if(grid.GetType()!=typeof(GameGridInventory))return null;
        return new(gesture,item,item.parentInventory,item.unitCount,grid,receiver,receiver?.unitCount??0);
    }
    internal static void AfterAccept(SlotMarker slot,int accepted,Acceptance? before)
    {
        if(before==null||accepted<=0||!ReferenceEquals(_gesture,before.Gesture))return;
        var received=before.Receiver??slot.item;
        if(received==null||!ReferenceEquals(received.parentInventory,before.Grid))return;
        if(ReferenceEquals(received,before.Item))
        {
            if(before.Receiver!=null||accepted!=before.Before||received.unitCount!=accepted)return;
        }
        else
        {
            if(before.Before-before.Item.unitCount!=accepted||received.unitCount-before.ReceiverBefore!=accepted)return;
            if(before.Item.unitCount>0&&!ReferenceEquals(before.Item.parentInventory,before.Source))return;
        }
        // A confirmed native mutation supersedes the old snapshot immediately,
        // even before the finalizer has seen the rest of a multi-item gesture.
        if(ReferenceEquals(_active?.Grid,before.Grid))_active!.Cancel();
        before.Gesture.Accepted[NativeIdentity.Of(before.Grid)]=before.Grid;
    }

    // User operations may run while the detached worker finishes, but not
    // reentrantly during the automatic transaction's atomic main-thread commit.
    private static bool Idle=>Application.isFocused&&SettingsRuntime.Gui?.Model.IsOpen!=true&&
        ItemMouseDragHandler.current?.IsDraggingItem!=true&&ItemMultiSelectHandler.current?.IsGroupDragging!=true&&
        !SmartArrangeMod.Busy&&!ArrangeUndo.Running&&!ArrangeUndo.NativeSorting&&SmartInsertController.PendingCount==0&&OpenInventoryBatch.PendingCount==0;
    private static bool Ready(GameGridInventory grid)=>grid.handler!=null&&ReferenceEquals(grid.handler.element,grid);
    internal static bool Eligible(Job job)
    {
        bool eligible=SettingsRuntime.ArrangeAfterInsert&&!job.Cancelled&&AllowsScope(job.Grid)&&
            SmartArrangeMod.Lifecycle.IsCurrent(job.Generation)&&Idle&&Ready(job.Grid)&&
            ReferenceEquals(job.Grid.GetParentItem(),job.Owner)&&job.Preserve==SettingsRuntime.ShortcutPreserve&&
            job.Keep==SmartArrangeMod.ShouldKeepContainers(job.Preserve);
        if(eligible&&PostInsertScopes.ShouldWait(job.Grid)){job.WaitRequested=true;return false;}
        return eligible;
    }
    internal static void PrioritizePlayer(GameGridInventory? target=null)
    {
        if(_active is {} job){job.ResumeAfterRouting=false;job.Cancel();}
        if(Queue.Count>0)
        {
            if(target==null)Queue.Clear();else Queue.Remove(NativeIdentity.Of(target));
        }
        _undoGroup=null;_applied=_restricted=0;
    }
    internal static void Clear(){PrioritizePlayer();_gesture=null;}
    internal static void Tick(double now)
    {
        if(_active is {} job)
        {
            if((!job.Finished&&SmartArrangeMod.Lifecycle.IsCurrent(job.Generation))||job.Worker is {IsCompleted:false})return;
            if(job.Worker?.IsFaulted==true)_=job.Worker.Exception;
            job.DisposeCompleted();_active=null;
            // Reopening a container during search cancels the stale plan, not
            // its pending deposit. Re-capture once the container closes again.
            if((job.WaitRequested&&!job.Cancelled||job.ResumeAfterRouting)&&SettingsRuntime.ArrangeAfterInsert&&AllowsScope(job.Grid)&&
                SmartArrangeMod.Lifecycle.IsCurrent(job.Generation)&&ReferenceEquals(job.Grid.GetParentItem(),job.Owner))
                Queue.TryAdd(NativeIdentity.Of(job.Grid),new(job.Grid,job.Owner,job.Generation,now+QuietSeconds,now+MaxWaitSeconds,PostInsertScopes.ShouldWait(job.Grid),job.RouteUndo,job.SuppressUndo));
            if(!job.Cancelled&&SmartArrangeMod.Lifecycle.IsCurrent(job.Generation))
            {
                if(job.Outcome==ArrangeOutcome.Applied)_applied++;
                if(job.Outcome is ArrangeOutcome.Applied or ArrangeOutcome.Unchanged)_restricted+=job.RestrictedCount;
            }
        }
        if(!SettingsRuntime.ArrangeAfterInsert){if(Queue.Count>0)Clear();return;}
        if(Queue.Count==0&&_applied==0&&_restricted==0){_undoGroup=null;return;}
        // Quiet time is only a debounce gate. While the native gesture is
        // still open there can be more accepted items on this same page.
        if(_gesture!=null||!Idle||now<_lastDeposit+QuietSeconds)return;
        if(Queue.Count>0)
        {
            foreach(var pair in Queue.ToArray())
            {
                var p=pair.Value;
                if(!AllowsScope(p.Grid)||!SmartArrangeMod.Lifecycle.IsCurrent(p.Generation)||!ReferenceEquals(p.Grid.GetParentItem(),p.Owner))
                {Queue.Remove(pair.Key);continue;}
                if(PostInsertScopes.ShouldWait(p.Grid))
                {
                    if(!p.WaitingForClose)Queue[pair.Key]=p with{WaitingForClose=true};
                    continue;
                }
                if(p.WaitingForClose)
                {
                    p=p with{WaitingForClose=false,Ready=now+QuietSeconds,Expires=now+MaxWaitSeconds};Queue[pair.Key]=p;
                }
                if(now>=p.Expires){Queue.Remove(pair.Key);continue;}
                if(now<p.Ready)continue;
                // Native Validate touches initialized render parts, even when
                // the window is hidden. Visibility/activeInHierarchy is not required.
                if(!Ready(p.Grid)){Queue[pair.Key]=p with{Ready=now+.5};continue;}
                Queue.Remove(pair.Key);
                if(!AllowsScope(p.Grid))continue;
                if(_undoGroup?.Contains(p.Grid)==true)_undoGroup=null;
                var next=new Job(p.Grid,p.Owner,p.Generation,p.RouteUndo,p.SuppressUndo);_active=next;
                SmartArrangeMod.RunAfterInsert(next,_undoGroup??=new());
                return;
            }
        }
        if(Queue.Count!=0)return;
        if(SettingsRuntime.ShowArrangeNotifications)
        {
            string cn=$"放入后自动整理：已整理 {_applied} 个容器。";
            string en=_applied==1?"Auto-arranged 1 container.":$"Auto-arranged {_applied} containers.";
            if(_restricted>0)
                ArrangeFeedback.NoticeRestricted(_applied>0?cn:"放入后自动整理：布局未变。",
                    _applied>0?en:"Auto-arrange: layout unchanged.",
                    _applied>0?$"Автосортировка: обработано контейнеров — {_applied}.":"Автосортировка: раскладка не изменилась.",_restricted);
            else if(_applied>0)ArrangeFeedback.Notice(cn,en);
        }
        _applied=_restricted=0;_undoGroup=null;
    }
}

[HarmonyPatch(typeof(SlotMarker),nameof(SlotMarker.TryAcceptOnce))]
internal static class PostInsertNativeAccept
{
    [HarmonyPrepare]
    private static bool Prepare()=>StartupCompatibility.Prepare(CompatFeature.AfterInsert,typeof(PostInsertNativeAccept));
    [HarmonyCleanup]
    private static Exception? Cleanup(Exception? __exception,System.Reflection.MethodBase? __originalMethod)
        =>StartupCompatibility.Cleanup(CompatFeature.AfterInsert,__exception,__originalMethod);

    private static void Prefix(SlotMarker __instance,out PostInsertArrange.Acceptance? __state)
    {
        __state=null;
        try{__state=PostInsertArrange.BeforeAccept(__instance);}
        catch(Exception ex){InputRecovery.PatchFault("post-insert-observe",ex);}
    }
    private static void Postfix(SlotMarker __instance,int __result,PostInsertArrange.Acceptance? __state)
    {
        try{PostInsertArrange.AfterAccept(__instance,__result,__state);}
        catch(Exception ex){InputRecovery.PatchFault("post-insert-accepted",ex);}
    }
}

[HarmonyPatch(typeof(ItemMouseDragHandler),"EndDrag")]
internal static class PostInsertSingleGesture
{
    [HarmonyPrepare]
    private static bool Prepare()=>StartupCompatibility.Prepare(CompatFeature.AfterInsert,typeof(PostInsertSingleGesture));
    [HarmonyCleanup]
    private static Exception? Cleanup(Exception? __exception,System.Reflection.MethodBase? __originalMethod)
        =>StartupCompatibility.Cleanup(CompatFeature.AfterInsert,__exception,__originalMethod);

    private static void Prefix(GameItem? ___currentItem,bool __runOriginal,out PostInsertArrange.Gesture? __state)
    {
        __state=null;
        try{if(__runOriginal)__state=PostInsertArrange.Begin(___currentItem);}
        catch(Exception ex){InputRecovery.PatchFault("post-insert-single",ex);}
    }
    private static void Finalizer(PostInsertArrange.Gesture? __state,Exception? __exception)
        =>PostInsertGestureFinish.Run(__state,__exception);
}

[HarmonyPatch(typeof(ItemMultiSelectHandler),"EndGroupDrag")]
internal static class PostInsertGroupGesture
{
    [HarmonyPrepare]
    private static bool Prepare()=>StartupCompatibility.Prepare(CompatFeature.AfterInsert,typeof(PostInsertGroupGesture));
    [HarmonyCleanup]
    private static Exception? Cleanup(Exception? __exception,System.Reflection.MethodBase? __originalMethod)
        =>StartupCompatibility.Cleanup(CompatFeature.AfterInsert,__exception,__originalMethod);

    private static void Prefix(IEnumerable ___selectedItems,bool __runOriginal,out PostInsertArrange.Gesture? __state)
    {
        __state=null;
        try
        {
            if(__runOriginal)__state=PostInsertArrange.BeginGroup(___selectedItems);
            if(GroupPlacementGuard.GroupHandedOff)PostInsertArrange.RoomMakingClaimed();
        }
        catch(Exception ex){InputRecovery.PatchFault("post-insert-group",ex);}
    }
    private static void Finalizer(PostInsertArrange.Gesture? __state,Exception? __exception)
        =>PostInsertGestureFinish.Run(__state,__exception);
}

[HarmonyPatch]
internal static class PostInsertQuickGesture
{
    [HarmonyPrepare]
    private static bool Prepare()=>StartupCompatibility.Prepare(CompatFeature.AfterInsert,typeof(PostInsertQuickGesture));
    [HarmonyCleanup]
    private static Exception? Cleanup(Exception? __exception,System.Reflection.MethodBase? __originalMethod)
        =>StartupCompatibility.Cleanup(CompatFeature.AfterInsert,__exception,__originalMethod);

    private static IEnumerable<MethodBase> TargetMethods()
    {
        yield return AccessTools.Method(typeof(ItemQuickTransferHandler),"OnEventRelease",new[]{typeof(ISet<KeyCode>)});
        yield return AccessTools.Method(typeof(ItemQuickTransferAltHandler),"OnEventRelease",new[]{typeof(ISet<KeyCode>)});
        yield return AccessTools.Method(typeof(ItemQuickTransferAltHandler1),"OnEventRelease",new[]{typeof(ISet<KeyCode>)});
    }
    private static void Prefix(GameItem? ___currentItem,bool ___isQuickTransfer,bool __runOriginal,out PostInsertArrange.Gesture? __state)
    {
        __state=null;
        try{if(__runOriginal&&___isQuickTransfer&&___currentItem!=null&&SmartArrangeMod.Lifecycle.Enabled)__state=PostInsertArrange.Begin(___currentItem);}
        catch(Exception ex){InputRecovery.PatchFault("post-insert-quick",ex);}
    }
    private static void Finalizer(PostInsertArrange.Gesture? __state,Exception? __exception)
        =>PostInsertGestureFinish.Run(__state,__exception);
}

internal static class PostInsertGestureFinish
{
    internal static void Run(PostInsertArrange.Gesture? state,Exception? nativeFailure)
    {
        try{PostInsertArrange.Finish(state,nativeFailure==null);}
        catch(Exception ex){InputRecovery.PatchFault("post-insert-gesture",ex);}
    }
}
