using System.Collections;
using System.Threading;
using System.Threading.Tasks;
using HarmonyLib;
using SmartInventoryArrange.Core;
using UnityEngine;

namespace SmartInventoryArrange;

internal static partial class FixedPlacementController
{
    internal sealed record Request(GameGridInventory Source,GameGridInventory Inventory,GameItem Item,GridShape Target,string OriginalGeometry,long Generation,long Epoch,bool VanillaOrientation,bool Preserve,int Amount,HashSet<GameItem> Pressed);
    private static long _epoch;
    private static bool _running;
    private static Task? _worker;
    private static CancellationTokenSource? _requestCancellation;
    internal static bool Busy=>_running||_worker is {IsCompleted:false};
    internal static bool Enabled=>SettingsRuntime.FixedPlacement&&SmartArrangeMod.Lifecycle.Enabled;
    internal static void Cancel(){Interlocked.Increment(ref _epoch);_requestCancellation?.Cancel();}

    internal static bool EligibleItem(GameItem item)=>!ExpandedStorageHost.Is(item)&&item.unitCount>0&&item.MayRemove()&&item.MaxNumRemove()>=item.unitCount&&!NativeRules.IsAnchored(item);

    internal static Request Capture(GameGridInventory inventory,GameItem item,GridShape target,int amount,HashSet<GameItem> pressed)
        =>new((item.parentInventory as GameGridInventory??throw new OperationCanceledException()),inventory,item,target.Clone(),UndoInventory.Geometry(item.modifiedShape),SmartArrangeMod.Lifecycle.Generation,
            Volatile.Read(ref _epoch),SettingsRuntime.DefaultOrientation,SettingsRuntime.ShortcutPreserve,amount,pressed);

    private static bool Eligible(Request r)=>Enabled&&SmartArrangeMod.Lifecycle.IsCurrent(r.Generation)&&r.Epoch==Volatile.Read(ref _epoch)&&
        SettingsRuntime.DefaultOrientation==r.VanillaOrientation&&Application.isFocused&&SettingsRuntime.Gui?.Model.IsOpen!=true&&
        SettingsRuntime.ShortcutPreserve==r.Preserve&&r.Item.unitCount==r.Amount&&ReferenceEquals(r.Item.parentInventory,r.Source)&&
        UndoInventory.Geometry(r.Item.modifiedShape)==r.OriginalGeometry&&Supported(r.Source)&&Supported(r.Inventory)&&
        GeneralHelper.MayPlayerInsertInto(r.Inventory)&&r.Inventory.MayHaveValidInventorySlot(r.Item)&&EligibleItem(r.Item);

    internal static void Start(Request r)
    {
        if(SmartArrangeMod.Busy||ArrangeUndo.Running||ArrangeUndo.NativeSorting||OpenInventoryBatch.PendingCount>0)
        {
            ArrangeFeedback.PlacementNotice("已有整理任务在执行，物品留在原处。","An arrangement is already running; items stayed in place.");
            return;
        }
        if(_worker?.IsFaulted==true)_=_worker.Exception;
        _worker=null;
        if(!Eligible(r)||r.Pressed.Any(i=>!EligibleItem(i))||WouldNest(r.Item,r.Inventory))
        {NoLayout();return;}
        PostInsertArrange.PrioritizePlayer(r.Inventory);
        if(!ReferenceEquals(r.Source,r.Inventory))PostInsertArrange.PrioritizePlayer(r.Source);
        _requestCancellation=new();
        _running=true;
        try{GameWork.StartCoroutine(Execute(r,_requestCancellation.Token));}
        catch(Exception ex){_requestCancellation=null;_running=false;Failed(ex);}
    }

    private static IEnumerator Execute(Request r,CancellationToken requestToken)
    {
        if(!ReferenceEquals(r.Source,r.Inventory))
        {
            using var cross=ExecuteCross(r,requestToken);
            while(cross.MoveNext())yield return null;
            yield break;
        }
        InventoryTransaction? tx=null;
        InventoryTransaction.FixedPlacementTarget? target=null;
        var budget=new CaptureFrameBudget();
        using var steps=InventoryTransaction.CaptureSteps(r.Inventory,r.Preserve,completed=>tx=completed,altPressed:r.Pressed).GetEnumerator();
        try
        {
            bool done=false;
            while(!done)
            {
                Exception? failure=null;
                try
                {
                    if(!Eligible(r))throw new OperationCanceledException();
                    if(budget.BeginFrame(Time.unscaledDeltaTime*1000d,false,Input.mouseScrollDelta.y!=0))
                    {
                        try{do{done=!steps.MoveNext();}while(!done&&steps.Current!=1&&budget.CanContinue());}
                        finally{budget.EndFrame();}
                    }
                }
                catch(Exception ex){failure=ex;}
                if(failure!=null){Failed(failure);yield break;}
                if(!done)yield return null;
            }
            Task<FixedPlacementPlan?>? task=null;
            Exception? preparationFailure=null;
            try
            {
                target=tx!.PrepareFixedPlacement(r.Item,r.Target);
                if(target!=null)
                {
                    var search=target.Search;
                    task=GameWork.Run(token=>
                    {
                        using var linked=CancellationTokenSource.CreateLinkedTokenSource(token,requestToken);
                        return tx.PlanFixedPlacement(search,linked.Token);
                    });
                    _worker=task;
                }
            }
            catch(Exception ex){preparationFailure=ex;}
            if(preparationFailure!=null){Failed(preparationFailure);yield break;}
            if(task==null){NoLayout();yield break;}
            while(!task.IsCompleted)yield return null;
            try
            {
                var plan=task.GetAwaiter().GetResult();
                if(!Eligible(r))throw new OperationCanceledException();
                if(plan==null){NoLayout();yield break;}
                tx!.ApplyFixedPlacement(target!,plan);
                try
                {
                    var undo=tx.CreateAltPlacementUndo();
                    if(undo.Count==0||undo.Count>8192)throw new InvalidOperationException("Exact placement exceeds the undo retention limit.");
                    ArrangeUndo.RememberInsertion(undo,throwOnFailure:true);
                }
                catch
                {
                    tx.RestoreCapturedSnapshot();
                    throw;
                }
                ArrangeFeedback.Notice("已按指定位置摆放。","Placed at the requested position.");
            }
            catch(Exception ex){Failed(ex,tx);}
        }
        finally
        {
            _requestCancellation=null;_running=false;
            if(_worker?.IsCompleted==true){if(_worker.IsFaulted)_=_worker.Exception;_worker=null;}
        }
    }

    private static void NoLayout()=>ArrangeFeedback.PlacementNotice("在指定位置找不到可用布局，物品留在原处。","No valid layout at the requested position; items stayed in place.");
    private static void Failed(Exception ex,InventoryTransaction? tx=null)
    {
        if(ex is OperationCanceledException)
        {
            if(SmartArrangeMod.Lifecycle.Enabled)ArrangeFeedback.PlacementNotice("摆放已取消。","Placement cancelled.");
            return;
        }
        new SortErrorRecord(source:"fixed-placement"){Stage="fixed-placement"}.Write(ex,tx);
        NoLayout();
    }
}

// EndDrag(true) skips native tab routing but not lastInventory/lastItem
// actions. Neutralize those two references only for our explicit gesture,
// then let EndDrag run its original highlights, drag state and audio cleanup.
[HarmonyPatch(typeof(ItemMouseDragHandler),"EndDrag",new[]{typeof(bool)})]
internal static class FixedPlacementDrop
{
    [HarmonyPrepare]
    private static bool Prepare()=>StartupCompatibility.Prepare(CompatFeature.AltPlacement,typeof(FixedPlacementDrop));
    [HarmonyCleanup]
    private static Exception? Cleanup(Exception? __exception,System.Reflection.MethodBase? __originalMethod)
        =>StartupCompatibility.Cleanup(CompatFeature.AltPlacement,__exception,__originalMethod);

    // Harmony invokes Prepare before resolving the declared target. Older builds
    // only expose EndDrag(); leave their native drag and other patches alone.

    private static readonly System.Reflection.FieldInfo Dragged=AccessTools.Field(typeof(ItemMouseDragHandler),"currentItem");
    [HarmonyPriority(Priority.First)]
    private static void Prefix(ItemMouseDragHandler __instance,ref bool __0,int ___currentRemove,
        ref GameInventory? ___lastInventory,ref GameItem? ___lastItem,ref SlotMarker? ___lastSlot,
        out FixedPlacementController.Request? __state)
    {
        __state=null;
        if(__0||ItemMultiSelectHandler.current?.IsGroupDragging==true||!FixedPlacementController.Enabled||(!Input.GetKey(KeyCode.LeftAlt)&&!Input.GetKey(KeyCode.RightAlt))||
           !Application.isFocused||SettingsRuntime.Gui?.Model.IsOpen==true)return;
        try
        {
            var dragged=Dragged.GetValue(__instance) as GameItemElement;
            if(dragged?.parentInventory is not GameGridInventory||___currentRemove<1)return;
            Vector2 mouse=Input.mousePosition;
            var hit=RenderHandler.RaycastElement<GameItem>(mouse,dragged.fakeBackground);
            var grid=(hit!=null&&!ReferenceEquals(hit,dragged)?hit.parentInventory:
                RenderHandler.RaycastFindParentElement<GameInventory>(mouse,dragged.fakeBackground)) as GameGridInventory;
            if(grid==null)return;
            var slot=grid.TryInventorySlot(dragged,___currentRemove,dragged.GetFakeRotatorCenteredPosition(),
                dragged.tempShape,dragged.modifiedState);
            if(slot==null||!ReferenceEquals(slot.inventory,grid)||!ReferenceEquals(slot.item,dragged)||slot.itemGridShape is not {} shape)return;
            if(grid.CheckShapePlacement(dragged,shape,new List<GameItem>{dragged}))return;
            var pressed=FixedPlacementController.Blockers(grid,dragged,shape).ToHashSet();
            if(pressed.Count==0)return;
            if(hit!=null&&pressed.Contains(hit)&&hit.identifier==dragged.identifier&&hit.MayStack(dragged)&&
                hit.GetStackSlot(dragged) is {numTransfer:>0} stack&&ReferenceEquals(stack.targetItem,hit))return;
            __state=FixedPlacementController.Capture(grid,dragged,shape,___currentRemove,pressed);
            __0=true;___lastInventory=null;___lastItem=null;___lastSlot=null;
        }
        catch(Exception ex){SortErrorRecord.External("fixed-placement-drop",ex,true);}
    }

    private static void Postfix(FixedPlacementController.Request? __state)
    {if(__state!=null)FixedPlacementController.Start(__state);}
}
