using System.Collections;
using System.Text;
using HarmonyLib;
using UnityEngine;

namespace SmartInventoryArrange;

// Geometry only. Never retains InventoryTransaction, search frontier or saved
// game state. State at the moment of undo is validated, never rewound in time.
internal sealed class UndoInventory
{
    internal sealed record Entry(GameItem Item, string Identifier, int UniqueId, int Count,
        bool Anchored, string Types, GridShape Shape, string Geometry);
    internal GameGridInventory Inventory {get;}
    internal Entry[] Before {get;}
    internal Entry[] After {get;}
    private readonly string _container;
    private readonly Dictionary<GameItem,Entry> _before,_after;
    internal int Count=>After.Length;
    private UndoInventory(GameGridInventory inventory, Entry[] before, Entry[] after, string container)
    {Inventory=inventory;Before=before;After=after;_container=container;_before=before.ToDictionary(e=>e.Item);_after=after.ToDictionary(e=>e.Item);}

    internal static string Geometry(GridShape shape)
    {
        var b=new StringBuilder().Append(shape.minX).Append(',').Append(shape.minY).Append(',')
            .Append(shape.orientation).Append(',').Append(shape.flipped).Append(',')
            .Append(shape.width).Append(',').Append(shape.height).Append(':');
        for(int y=0;y<shape.globalHeight;y++)for(int x=0;x<shape.globalWidth;x++)
            b.Append((int)shape.Get(shape.minX+x,shape.minY+y)).Append(',');
        return b.ToString();
    }
    private static string Types(GameItem item)=>string.Join("\u001f",(item.itemTypes??new()).OrderBy(x=>x,StringComparer.Ordinal));
    internal static Entry[] Capture(GameGridInventory inventory)
    {
        NativeIdentity.AssertMainThread();
        return inventory.childItems.Select(item=>{
            if(item==null||item.modifiedShape==null)throw new InvalidOperationException("Undo snapshot: missing item/shape.");
            return new Entry(item,item.identifier,item.uniqueId,item.unitCount,NativeRules.IsAnchored(item),Types(item),item.modifiedShape.Clone(),Geometry(item.modifiedShape));
        }).ToArray();
    }
    internal static UndoInventory? Finish(GameGridInventory inventory,Entry[] before)
    {
        var after=Capture(inventory);
        var map=after.ToDictionary(e=>e.Item);
        if(before.Length!=after.Length||before.Any(a=>!map.ContainsKey(a.Item)))
            throw new InvalidOperationException("Undo snapshot membership changed during arrangement.");
        if(before.Any(a=>{var b=map[a.Item];return a.Identifier!=b.Identifier||a.UniqueId!=b.UniqueId||a.Count!=b.Count||a.Anchored!=b.Anchored||a.Types!=b.Types;}))
            throw new InvalidOperationException("Undo snapshot identity/count/lock/type changed during arrangement.");
        if(before.All(a=>map[a.Item].Geometry==a.Geometry))return null;
        return new(inventory,before,after,Geometry(inventory.inventoryShape));
    }
    internal static UndoInventory? FromTransaction(GameGridInventory inventory,IReadOnlyList<(GameItem item,GridShape shape)> originals)
    {
        // The transaction already captured these original native masks. Read
        // identity/count from the now-verified post-commit native items only.
        var before=originals.Select(o=>new Entry(o.item,o.item.identifier,o.item.uniqueId,o.item.unitCount,
            NativeRules.IsAnchored(o.item),Types(o.item),o.shape,Geometry(o.shape))).ToArray();
        return Finish(inventory,before);
    }
    internal sealed class Refused(GameItem item,string identifier,string change) : InvalidOperationException
    {
        internal void Report()
        {
            string displayName=identifier;
            try{if(item.GetDisplayName(false) is {Length:>0} name)displayName=name;}
            catch(Exception){/* A removed item may no longer have a readable display name. */}
            MonoLog.Warning($"SIA_UNDO_REFUSED item={identifier.Replace('\r',' ').Replace('\n',' ')} change={change}");
            ArrangeFeedback.UndoRejected($"无法撤销：整理后「{displayName}」有变化，为避免打乱物品，已取消这次撤销。",
                $"Cannot undo: “{displayName}” changed after sorting. Undo was cancelled to avoid disturbing items.",
                $"Отмена невозможна: предмет «{displayName}» изменился после сортировки. Отмена прервана, чтобы не нарушить расположение предметов.");
        }
    }
    internal void AssertCurrent()
    {
        if(Geometry(Inventory.inventoryShape)!=_container)
            throw new InvalidOperationException("Undo rejected: container geometry changed.");
        var members=new HashSet<GameItem>(Inventory.childItems);
        foreach(var e in After)
        {
            if(!members.Remove(e.Item)||!ReferenceEquals(e.Item.parentInventory,Inventory)||e.Item.uniqueId!=e.UniqueId)
                throw new Refused(e.Item,e.Identifier,"membership");
            if(e.Item.modifiedShape==null||Geometry(e.Item.modifiedShape)!=e.Geometry)
                throw new Refused(e.Item,e.Identifier,"pose");
            if(e.Item.unitCount!=e.Count)throw new Refused(e.Item,e.Identifier,"count");
            if(NativeRules.IsAnchored(e.Item)!=e.Anchored)throw new Refused(e.Item,e.Identifier,"lock");
            if(e.Item.identifier!=e.Identifier||Types(e.Item)!=e.Types)throw new Refused(e.Item,e.Identifier,"type");
        }
        if(members.Count!=0)
        {
            var extra=Inventory.childItems.First(members.Contains);
            if(extra==null)throw new InvalidOperationException("Undo rejected: unidentified inventory member.");
            throw new Refused(extra,extra.identifier,"membership");
        }
        if(!InventorySortHelper.CanSort(Inventory))throw new InvalidOperationException("Undo rejected: native inventory eligibility changed.");
    }
    internal IEnumerable<int> Precheck()
    {
        AssertCurrent();
        var moving=Before.Where(b=>_after[b.Item].Geometry!=b.Geometry).ToArray();
        var ignored=moving.Select(x=>x.Item).ToList();
        foreach(var e in moving)
        {
            if(RepackProtection.Holds(e.Item)||ExpandedStorageHost.Is(e.Item)||NativeRules.IsAnchored(e.Item)||!e.Item.MayRemove()||e.Item.MaxNumRemove()<e.Item.unitCount||
                !Inventory.CheckShapePlacement(e.Item,e.Shape,ignored))
                throw new InvalidOperationException("Undo rejected by native target/movement validation: "+e.Identifier);
            yield return 0;
        }
    }
    internal void Stage(bool undo)
    {
        foreach(var e in undo?Before:After)
        {
            var other=(undo?_after:_before)[e.Item];
            if(e.Geometry!=other.Geometry)e.Item.modifiedShape=e.Shape.Clone();
        }
    }
    internal void CheckSlots()
    {
        foreach(var e in After)
            if(!ExpandedStorageHost.Is(e.Item)&&!Inventory.CheckInventorySlotStillValid(e.Item,e.Item.modifiedShape,e.Item.state))
                throw new InvalidOperationException("Undo native slot/state validation rejected "+e.Identifier);
    }
    internal void Refresh(){Inventory.Validate();Inventory.ForceRecomputeDynamicBackground();}
    internal void AssertResult(bool undone)
    {
        if(Geometry(Inventory.inventoryShape)!=_container||Inventory.childItems.Count!=After.Length)
            throw new InvalidOperationException("Undo verification: container changed.");
        var members=new HashSet<GameItem>(Inventory.childItems);
        foreach(var e in undone?Before:After)
            if(!members.Remove(e.Item)||!ReferenceEquals(e.Item.parentInventory,Inventory)||
                e.Item.identifier!=e.Identifier||e.Item.uniqueId!=e.UniqueId||e.Item.unitCount!=e.Count||
                Geometry(e.Item.modifiedShape)!=e.Geometry||NativeRules.IsAnchored(e.Item)!=e.Anchored||Types(e.Item)!=e.Types)
                throw new InvalidOperationException("Undo verification: item changed: "+e.Identifier);
    }
}

internal static class ArrangeUndo
{
    private static readonly System.Reflection.FieldInfo? NativeStore=AccessTools.Field(typeof(InventorySortHelper),"undoSnapshots");
    // Retire only the superseded vanilla history, so disabling this mod cannot
    // reveal a native snapshot from two arrangements ago.
    private static void ForgetNative(GameGridInventory inventory)
    {
        if(NativeStore?.GetValue(null) is not Dictionary<GameGridInventory,List<(GameItem item,GridShape shape)>> store)
            throw new InvalidOperationException("Native undo store type changed.");
        store.Remove(inventory);
    }
    internal sealed class Group
    {
        internal readonly List<UndoInventory> Inventories=new();
        internal InsertUndo? Insertion;
        internal bool Valid=true;
        internal int Count=>Insertion?.Count??Inventories.Sum(x=>x.Count);
        internal bool Contains(GameGridInventory inventory)=>Insertion!=null?Insertion.Inventories.Contains(inventory):Inventories.Any(i=>ReferenceEquals(i.Inventory,inventory));
    }
    private static Group? _latest;
    private static long _epoch;
    internal static long Epoch=>_epoch;
    internal static bool Running {get;private set;}
    internal static bool NativeSorting;
    internal static int RetainedItems=>_latest?.Count??0;
    internal static bool BlocksNewSort=>Running||NativeSorting||OpenInventoryBatch.PendingCount>0;
    internal static void Clear()
    {
        _epoch++;ForgetLatest();
    }
    private static void Remove(Group group)
    {
        group.Valid=false;
        if(ReferenceEquals(_latest,group))_latest=null;
        group.Inventories.Clear();group.Insertion=null;
    }
    internal static void ForgetLatest(){if(_latest is {} g)Remove(g);}
    internal static void Remember(UndoInventory? snapshot,Group? batch=null)
    {
        if(snapshot==null)return;
        ForgetNative(snapshot.Inventory);
        if(!StartupCompatibility.Available(CompatFeature.Undo))return;
        var g=batch??new Group();
        if(!g.Valid)return;
        if(!ReferenceEquals(_latest,g))ForgetLatest();
        g.Inventories.Add(snapshot);_latest=g;
        if(g.Count>8192)Remove(g);
    }
    internal static void RememberRoutedArrangement(UndoInventory? snapshot,Group batch,InsertUndo insertion)
    {
        if(snapshot==null)return;
        if(ReferenceEquals(_latest?.Insertion,insertion)&&insertion.FollowRoutedArrangement(snapshot))return;
        // A receipt from an older drop must not overwrite a newer drop's undo.
        if(_latest?.Insertion!=null&&!ReferenceEquals(_latest.Insertion,insertion))return;
        Remember(snapshot,batch);
    }
    internal static void RememberInsertion(InsertUndo insertion,bool throwOnFailure=false)
    {
        if(insertion.SuppressPublication)return;
        try
        {
            if(!StartupCompatibility.Available(CompatFeature.Undo))throw new InvalidOperationException("Undo compatibility is unavailable.");
            foreach(var inventory in insertion.Inventories)ForgetNative(inventory);
            if(ReferenceEquals(_latest?.Insertion,insertion))return;
            ForgetLatest();_latest=new Group{Insertion=insertion};
        }
        catch(Exception ex){if(throwOnFailure)throw;ForgetLatest();SortErrorRecord.External("smart-insert-undo-publish",ex);}
    }
    internal static void Discard(GameGridInventory inventory)
    {if(_latest?.Contains(inventory)==true)ForgetLatest();ForgetNative(inventory);}
    internal static bool Route(GameGridInventory inventory,out bool available)
    {
        available=GameWork.Running&&_latest?.Contains(inventory)==true&&CanStart(_latest);
        // The native tracker already observes successful vanilla sorts. Do
        // not expose an older native snapshot as a second undo record.
        return SmartArrangeMod.Lifecycle.Enabled&&StartupCompatibility.Available(CompatFeature.Undo);
    }
    private static bool CanStart(Group? g)=>g?.Valid==true&&g.Count>0&&g.Insertion?.Invalid!=true&&!BlocksNewSort&&!SmartArrangeMod.Busy&&SmartInsertController.PendingCount==0;
    internal static bool StartLatest()
    {
        if(!StartupCompatibility.Use(CompatFeature.Undo)){CompatibilityMessages.Show(CompatFeature.Undo);return false;}
        return StartGroup(_latest);
    }
    internal static bool Start(GameGridInventory inventory)
        =>_latest?.Contains(inventory)==true&&StartGroup(_latest);
    private static bool StartGroup(Group? group)
    {
        NativeIdentity.AssertMainThread();
        if(!StartupCompatibility.Available(CompatFeature.Undo)||!SmartArrangeMod.Lifecycle.Enabled||group==null||!CanStart(group))return false;
        PostInsertArrange.PrioritizePlayer();
        Running=true;long epoch=_epoch;
        try{return GameWork.StartCoroutine(Execute(group,epoch),()=>Running=false);}
        catch(Exception ex){Running=false;SortErrorRecord.External("undo-start",ex);return false;}
    }
    private static IEnumerator Execute(Group group,long epoch)
    {
        if(group.Insertion is {} insertion)
        {
            try{insertion.Execute(()=>epoch==_epoch&&group.Valid&&SmartArrangeMod.Lifecycle.Enabled);}
            finally{Running=false;}
            yield break;
        }
        bool staged=false;string rollback="not-attempted";Exception? recovery=null;
        // Freeze the group: lifecycle cleanup can release its retained records.
        var inventories=group.Inventories.ToArray();
        try
        {
            var budget=new CaptureFrameBudget();
            using var steps=Checks().GetEnumerator();bool done=false;
            while(!done)
            {
                Exception? failure=null;
                try
                {
                    if(epoch!=_epoch||!group.Valid||!SmartArrangeMod.Lifecycle.Enabled)throw new OperationCanceledException("Undo lifecycle changed.");
                    if(budget.BeginFrame(Time.unscaledDeltaTime*1000d,ItemMouseDragHandler.current?.IsDraggingItem??false,Input.mouseScrollDelta.y!=0))
                    {do{done=!steps.MoveNext();}while(!done&&budget.CanContinue());budget.EndFrame();}
                }
                catch(Exception ex){failure=ex;}
                if(failure!=null){Report(failure);yield break;}
                if(!done)yield return null;
            }
            // Fresh atomic geometry + state boundary after all sliced prechecks.
            Dictionary<GameItem,CapturedNativeState>? states=null;
            try
            {
                if(epoch!=_epoch||!group.Valid||!SmartArrangeMod.Lifecycle.Enabled)throw new OperationCanceledException("Undo lifecycle changed.");
                foreach(var i in inventories)i.AssertCurrent();
                states=inventories.SelectMany(i=>i.After).ToDictionary(e=>e.Item,e=>InstanceOrderNative.CaptureRaw(e.Item));
                staged=true;
                foreach(var i in inventories)i.Stage(true);
                foreach(var i in inventories)i.CheckSlots();
                foreach(var i in inventories)i.Refresh();
                foreach(var i in inventories)i.AssertResult(true);
                foreach(var pair in states)if(!pair.Value.SameValues(InstanceOrderNative.CaptureRaw(pair.Key)))
                    throw new InvalidOperationException("Undo callbacks changed item state: "+pair.Key.identifier);
                SmartArrangeMod.Invalidate();
                Remove(group);
                ArrangeFeedback.Notice("已撤销上一次整理。","Last arrangement undone.");
                MonoLog.Msg($"Smart arrange undo: restoredInventories={inventories.Length}, searchNotRun=True, stateRewound=False.");
            }
            catch(Exception ex)
            {
                if(staged)
                {
                    try
                    {
                        foreach(var i in inventories)i.Stage(false);foreach(var i in inventories)i.Refresh();foreach(var i in inventories)i.AssertResult(false);
                        if(states!=null&&states.Any(pair=>!pair.Value.SameValues(InstanceOrderNative.CaptureRaw(pair.Key))))
                            throw new InvalidOperationException("Undo recovery restored layout but native callback state differs; no saved item state was written.");
                        rollback="restored-verified";
                    }
                    catch(Exception r){rollback="failed";recovery=r;}
                }
                Report(ex);
            }
            IEnumerable<int> Checks(){foreach(var i in inventories)foreach(var step in i.Precheck())yield return step;}
            void Report(Exception ex)
            {
                // Discard the entire stale group; never resurrect the native undo
                // snapshot which predates this mod operation.
                Remove(group);
                if(!staged&&ex is UndoInventory.Refused refused){refused.Report();return;}
                var error=new InvalidOperationException("Undo rejected/failed; rollback="+rollback,ex);
                new SortErrorRecord(source:"undo"){Stage="undo"}.Write(error,recovery:recovery);
                ArrangeFeedback.Notice("本次撤销未完成，请查看日志。","Undo did not complete; see the log.");
            }
        }
        finally{Running=false;}
    }
}

// The vanilla sorter itself is unchanged. Observe its successful geometry
// change and let the same validated undo journal coordinate both producers.
[HarmonyPatch(typeof(InventorySortHelper),nameof(InventorySortHelper.Sort))]
internal static class NativeArrangeUndoCapture
{
    [HarmonyPrepare]
    private static bool Prepare()=>StartupCompatibility.Prepare(CompatFeature.Undo,typeof(NativeArrangeUndoCapture));
    [HarmonyCleanup]
    private static Exception? Cleanup(Exception? __exception,System.Reflection.MethodBase? __originalMethod)
        =>StartupCompatibility.Cleanup(CompatFeature.Undo,__exception,__originalMethod);

    private readonly record struct CaptureState(bool Entered,UndoInventory.Entry[]? Before,long Epoch);

    [HarmonyPrefix, HarmonyPriority(Priority.Last)]
    private static void ObserveSkip(System.Reflection.MethodBase __originalMethod,bool __runOriginal,CaptureState __state)
    {
        if(!__runOriginal&&!__state.Entered)RuntimeConflictEvidence.Skipped(__originalMethod,typeof(NativeArrangeUndoCapture));
    }
    private static bool Prefix(GameGridInventory inventory,ref bool __result,out CaptureState __state)
    {
        __state=new(true,null,0);
        if(!GameWork.Running||!StartupCompatibility.Available(CompatFeature.Undo))return true;
        if(ArrangeUndo.BlocksNewSort||SmartArrangeMod.Busy){__result=false;return false;}
        PostInsertArrange.PrioritizePlayer(inventory);
        ArrangeUndo.NativeSorting=true;
        long epoch=ArrangeUndo.Epoch;
        try{__state=new(true,UndoInventory.Capture(inventory),epoch);}
        catch(Exception ex){ArrangeUndo.NativeSorting=false;SortErrorRecord.External("native-undo-capture",ex);__result=false;return false;}
        return true;
    }
    private static void Postfix(GameGridInventory inventory,bool __result,CaptureState __state)
    {
        if(!__result||__state.Before is not {} before)return;
        try
        {
            if(!GameWork.Running||__state.Epoch!=ArrangeUndo.Epoch){ArrangeUndo.Discard(inventory);return;}
            ArrangeUndo.Remember(UndoInventory.Finish(inventory,before));
        }
        catch(Exception ex){ArrangeUndo.Discard(inventory);SortErrorRecord.External("native-undo-record",ex);}
    }
    private static Exception? Finalizer(GameGridInventory inventory,CaptureState __state,Exception? __exception)
    {
        if(__state.Before!=null)
        {
            ArrangeUndo.NativeSorting=false;
            // The previous record remains after an aborted sort. If native
            // code partially changed it, its existing precheck rejects undo.
        }
        return __exception;
    }
}
[HarmonyPatch(typeof(InventorySortHelper),nameof(InventorySortHelper.MayUndo))]
internal static class UnifiedMayUndoPatch
{
    [HarmonyPrepare]
    private static bool Prepare()=>StartupCompatibility.Prepare(CompatFeature.Undo,typeof(UnifiedMayUndoPatch));
    [HarmonyCleanup]
    private static Exception? Cleanup(Exception? __exception,System.Reflection.MethodBase? __originalMethod)
        =>StartupCompatibility.Cleanup(CompatFeature.Undo,__exception,__originalMethod);

    private static bool Prefix(GameGridInventory inventory,ref bool __result)
    {if(!GameWork.Running||inventory==null||!ArrangeUndo.Route(inventory,out var ready))return true;__result=ready;return false;}
}
[HarmonyPatch(typeof(InventorySortHelper),nameof(InventorySortHelper.CanUndo))]
internal static class UnifiedCanUndoPatch
{
    [HarmonyPrepare]
    private static bool Prepare()=>StartupCompatibility.Prepare(CompatFeature.Undo,typeof(UnifiedCanUndoPatch));
    [HarmonyCleanup]
    private static Exception? Cleanup(Exception? __exception,System.Reflection.MethodBase? __originalMethod)
        =>StartupCompatibility.Cleanup(CompatFeature.Undo,__exception,__originalMethod);

    private static bool Prefix(GameGridInventory inventory,ref bool __result)
    {if(!GameWork.Running||inventory==null||!ArrangeUndo.Route(inventory,out var ready))return true;__result=ready;return false;}
}
[HarmonyPatch(typeof(InventorySortHelper),nameof(InventorySortHelper.Undo))]
internal static class UnifiedUndoPatch
{
    [HarmonyPrepare]
    private static bool Prepare()=>StartupCompatibility.Prepare(CompatFeature.Undo,typeof(UnifiedUndoPatch));
    [HarmonyCleanup]
    private static Exception? Cleanup(Exception? __exception,System.Reflection.MethodBase? __originalMethod)
        =>StartupCompatibility.Cleanup(CompatFeature.Undo,__exception,__originalMethod);

    private static bool Prefix(GameGridInventory inventory,ref bool __result)
    {if(!GameWork.Running||!StartupCompatibility.Available(CompatFeature.Undo))return true;if(ArrangeUndo.BlocksNewSort||SmartArrangeMod.Busy){__result=false;return false;}if(inventory==null||!ArrangeUndo.Route(inventory,out var ready))return true;__result=ready&&ArrangeUndo.Start(inventory);return false;}
}
