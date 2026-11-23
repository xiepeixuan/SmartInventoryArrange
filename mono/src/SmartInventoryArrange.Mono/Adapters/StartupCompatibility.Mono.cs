using System.Reflection;
using System.Collections;
using System.Threading;
using HarmonyLib;

namespace SmartInventoryArrange;

internal enum CompatFeature { Scheduling, Undo, MakeRoom, AfterInsert, AltPlacement, Menu, DisabledMenu, SettingsInput, DragLifetime, FacilityDrop, ContentRouting }

// No disk reads, assembly loading, writes to other mods, or per-frame scans.
// Availability is monotonic for this process: changing mod composition requires
// a restart. Shared Harmony targets alone are NOT evidence of a conflict.
internal static class StartupCompatibility
{
    private sealed record Issue(string Reason,string Target,string Owners);
    private static readonly Dictionary<CompatFeature,Issue> Issues=new();
    private static readonly HashSet<CompatFeature> Logged=new();
    private static bool _started;
    internal static bool Available(CompatFeature feature)
    {
        if(Issues.ContainsKey(feature))return false;
        return feature switch
        {
            CompatFeature.Undo=>!Issues.ContainsKey(CompatFeature.Scheduling),
            CompatFeature.MakeRoom or CompatFeature.AltPlacement=>Available(CompatFeature.Undo)&&!Issues.ContainsKey(CompatFeature.DragLifetime),
            CompatFeature.AfterInsert=>Available(CompatFeature.Undo),
            CompatFeature.FacilityDrop=>Available(CompatFeature.MakeRoom),
            CompatFeature.ContentRouting=>Available(CompatFeature.MakeRoom)&&Available(CompatFeature.FacilityDrop),
            CompatFeature.DisabledMenu=>Available(CompatFeature.Menu),
            _=>true
        };
    }
    internal static void Disable(CompatFeature feature,string reason,MethodBase? target=null)
    {
        if(Issues.ContainsKey(feature))return;
        string owners="";
        if(target!=null)
        {
            try{owners=string.Join(",",Harmony.GetPatchInfo(target)?.Owners.OrderBy(x=>x,StringComparer.Ordinal)??Enumerable.Empty<string>());}
            catch{owners="unavailable";}
        }
        Issues.Add(feature,new(reason.Replace("\r"," ").Replace("\n"," "),target==null?"unresolved":target.DeclaringType?.FullName+"."+target.Name,owners));
        Flush();
    }
    internal static void Flush()
    {
        if(MonoLog.Logger==null)return;
        foreach(var pair in Issues)
            if(Logged.Add(pair.Key))
                MonoLog.Warning($"SIA_COMPAT_DISABLED feature={pair.Key}; reason={pair.Value.Reason}; target={pair.Value.Target}; patchOwners=[{pair.Value.Owners}] (diagnostic only, not attribution); dependentFeatures={Dependents(pair.Key)}; saved settings unchanged; restart after fixing compatibility.");
    }
    private static string Dependents(CompatFeature f)=>f switch
    {
        CompatFeature.Scheduling=>"arrange,undo,room-making,after-insert,Alt",
        CompatFeature.Undo=>"undo,room-making,after-insert,Alt",
        CompatFeature.DragLifetime=>"room-making,Alt",
        CompatFeature.Menu=>"context-menu,disabled-sort-menu",
        _=>f.ToString()
    };
    internal static bool Use(CompatFeature f)
    {
        if(Available(f))return true;
        Flush();
        return false;
    }
    internal static void Start()
    {
        if(_started){Flush();return;}
        _started=true;
        try
        {
            Require(AccessTools.DeclaredMethod(typeof(ModHelper),"StartCoroutine",new[]{typeof(string),typeof(IEnumerator)}),"ModHelper.StartCoroutine");
            Require(AccessTools.DeclaredMethod(typeof(ModHelper),"RunInBackground",new[]{typeof(string),typeof(Action<CancellationToken>),typeof(Action)}),"ModHelper.RunInBackground");
            Require(AccessTools.DeclaredMethod(typeof(InventorySortHelper),"IsAnchored",new[]{typeof(GameItem)}),"InventorySortHelper.IsAnchored");
            // A successful mod sort must retire superseded native undo history.
            // An unknown native store is a core API mismatch, not an optional
            // Undo-hook conflict: do not leave an unsafe older native snapshot.
            if(AccessTools.Field(typeof(InventorySortHelper),"undoSnapshots")?.FieldType!=typeof(Dictionary<GameGridInventory,List<(GameItem item,GridShape shape)>>))
                throw new MissingFieldException("InventorySortHelper.undoSnapshots (required for retiring native history)");
        }
        catch(Exception ex){Disable(CompatFeature.Scheduling,"Required game API unavailable or changed: "+ex.GetBaseException().GetType().Name+": "+ex.GetBaseException().Message);}
        foreach(var type in PatchTypes)Prepare(TypeFeature(type),type);
        Flush();
    }
    internal static readonly Type[] PatchTypes={
        typeof(SmartInsertSplitBegin),typeof(SmartInsertSplitCreated),typeof(SmartInsertSingleDrop),typeof(SmartInsertGroupDrop),
        typeof(NativeInsertUndoCapture),typeof(SmartInsertDragStart),typeof(FixedPlacementDrop),
        typeof(PostInsertNativeAccept),typeof(PostInsertSingleGesture),typeof(PostInsertGroupGesture),typeof(PostInsertQuickGesture),
        typeof(NativeArrangeUndoCapture),typeof(UnifiedMayUndoPatch),typeof(UnifiedCanUndoPatch),typeof(UnifiedUndoPatch),
        typeof(ContextInitPatch),typeof(ContextTriggerPatch),typeof(ContextSortOpenPatch),typeof(DisabledSortRightClickPatch),
        typeof(SettingsPointerGuard),typeof(SettingsEscapeGuard),typeof(FacilityDropPreview),
        typeof(PageRouteSingleDrop),typeof(PageRouteGroupDrop),typeof(PageRouteNativeSlot)
    };
    internal static CompatFeature TypeFeature(Type patch)=>patch.Name switch
    {
        nameof(SmartInsertDragStart)=>CompatFeature.DragLifetime,
        nameof(FacilityDropPreview)=>CompatFeature.FacilityDrop,
        nameof(PageRouteSingleDrop) or nameof(PageRouteGroupDrop) or nameof(PageRouteNativeSlot)=>CompatFeature.ContentRouting,
        nameof(FixedPlacementDrop)=>CompatFeature.AltPlacement,
        nameof(DisabledSortRightClickPatch)=>CompatFeature.DisabledMenu,
        nameof(ContextInitPatch) or nameof(ContextTriggerPatch) or nameof(ContextSortOpenPatch)=>CompatFeature.Menu,
        nameof(SettingsPointerGuard) or nameof(SettingsEscapeGuard)=>CompatFeature.SettingsInput,
        nameof(NativeArrangeUndoCapture) or nameof(UnifiedMayUndoPatch) or nameof(UnifiedCanUndoPatch) or nameof(UnifiedUndoPatch)=>CompatFeature.Undo,
        nameof(PostInsertNativeAccept) or nameof(PostInsertSingleGesture) or nameof(PostInsertGroupGesture) or nameof(PostInsertQuickGesture)=>CompatFeature.AfterInsert,
        _=>CompatFeature.MakeRoom
    };
    private static MethodInfo Require(MethodInfo? method,string name)=>method??throw new MissingMethodException(name);
    private static MethodInfo Need<T>(string name,params Type[] args)
        =>AccessTools.DeclaredMethod(typeof(T),name,args)??throw new MissingMethodException(typeof(T).FullName,name+"("+string.Join(",",args.Select(t=>t.Name))+")");
    private static MethodInfo Unique<T>(string name)
    {
        var methods=typeof(T).GetMethods(BindingFlags.Instance|BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic).Where(m=>m.Name==name).ToArray();
        if(methods.Length!=1)throw new MissingMethodException(typeof(T).FullName,name+"; expected one target, found "+methods.Length);
        return methods[0];
    }
    private static void Fields<T>(params string[] names)
    {
        foreach(var name in names)
            if(AccessTools.Field(typeof(T),name)==null)throw new MissingFieldException(typeof(T).FullName,name);
    }
    internal static bool Prepare(CompatFeature feature,Type patch)
    {
        if(!Available(feature))return false;
        try
        {
            switch(patch.Name)
            {
                case nameof(SmartInsertSplitBegin):case nameof(SmartInsertSplitCreated):
                    Need<GameItem>(nameof(GameItem.GetSplitItem),typeof(int));
                    Require(AccessTools.DeclaredMethod(typeof(DirectoryMaster),nameof(DirectoryMaster.Item),new[]{typeof(string),typeof(bool)}),"DirectoryMaster.Item");break;
                case nameof(FixedPlacementDrop):
                    Need<ItemMouseDragHandler>("EndDrag",typeof(bool));
                    Fields<ItemMouseDragHandler>("currentItem","currentRemove","lastInventory","lastItem","lastSlot");break;
                case nameof(SmartInsertSingleDrop):case nameof(PostInsertSingleGesture):
                    Unique<ItemMouseDragHandler>("EndDrag");
                    Fields<ItemMouseDragHandler>("currentItem","currentRemove","lastInventory","lastItem","lastSlot");break;
                case nameof(SmartInsertGroupDrop):case nameof(PostInsertGroupGesture):
                    Need<ItemMultiSelectHandler>("EndGroupDrag");
                    Need<ItemMultiSelectHandler>("IsPreciseModifierHeld");
                    Fields<ItemMultiSelectHandler>("selectedItems");break;
                case nameof(SmartInsertDragStart):
                    Need<ItemMouseDragHandler>("StartDrag");Need<ItemMultiSelectHandler>("StartGroupDrag");break;
                case nameof(NativeInsertUndoCapture):case nameof(PostInsertNativeAccept):
                    Unique<SlotMarker>(nameof(SlotMarker.TryAcceptOnce));break;
                case nameof(PostInsertQuickGesture):
                    Need<ItemQuickTransferHandler>("OnEventRelease",typeof(ISet<UnityEngine.KeyCode>));Fields<ItemQuickTransferHandler>("currentItem","isQuickTransfer");
                    Need<ItemQuickTransferAltHandler>("OnEventRelease",typeof(ISet<UnityEngine.KeyCode>));Fields<ItemQuickTransferAltHandler>("currentItem","isQuickTransfer");
                    Need<ItemQuickTransferAltHandler1>("OnEventRelease",typeof(ISet<UnityEngine.KeyCode>));Fields<ItemQuickTransferAltHandler1>("currentItem","isQuickTransfer");
                    break;
                case nameof(NativeArrangeUndoCapture):case nameof(UnifiedMayUndoPatch):case nameof(UnifiedCanUndoPatch):case nameof(UnifiedUndoPatch):
                    string method=patch==typeof(NativeArrangeUndoCapture)?"Sort":patch==typeof(UnifiedMayUndoPatch)?"MayUndo":patch==typeof(UnifiedCanUndoPatch)?"CanUndo":"Undo";
                    Require(AccessTools.DeclaredMethod(typeof(InventorySortHelper),method),"InventorySortHelper."+method);
                    var store=AccessTools.Field(typeof(InventorySortHelper),"undoSnapshots");
                    if(store?.FieldType!=typeof(Dictionary<GameGridInventory,List<(GameItem item,GridShape shape)>>))
                        throw new MissingFieldException("InventorySortHelper.undoSnapshots (expected native dictionary)");
                    break;
                case nameof(PageRouteSingleDrop):
                    Need<ItemMouseDragHandler>("EndDrag",typeof(bool));
                    Fields<ItemMouseDragHandler>("currentItem","lastInventory","lastItem","currentRemove");break;
                case nameof(PageRouteGroupDrop):
                    Need<ItemMultiSelectHandler>("EndGroupDrag");Need<ItemMultiSelectHandler>("IsPreciseModifierHeld");
                    Fields<ItemMultiSelectHandler>("selectedItems");break;
                case nameof(PageRouteNativeSlot):
                    Need<GameItem>(nameof(GameItem.TryFindOneValidInventorySlot),typeof(GameItem));break;
                case nameof(FacilityDropPreview):
                    Require(AccessTools.DeclaredMethod(typeof(RichTextGenerator),nameof(RichTextGenerator.InsertItemInOtherItem),
                        new[]{typeof(GameItem),typeof(GameItem),typeof(bool),typeof(RichTextBuilder)}),"RichTextGenerator.InsertItemInOtherItem");break;
                case nameof(DisabledSortRightClickPatch):
                    Unique<ItemContextHandler>("OnEventPress");
                    if(AccessTools.PropertyGetter(typeof(EmporiumOption),nameof(EmporiumOption.SortMenuDisabled))==null)
                        throw new MissingMethodException("EmporiumOption.SortMenuDisabled");
                    break;
                case nameof(ContextInitPatch):case nameof(ContextTriggerPatch):case nameof(ContextSortOpenPatch):
                    Unique<ItemContextHandler>(patch==typeof(ContextInitPatch)?"OnEventInit":patch==typeof(ContextTriggerPatch)?"TriggerButton":"TryOpenSortMenu");
                    Fields<ItemContextHandler>("sortWindow","currentInventory","textColor","buttonSortSmallEnd","buttonSortUndo");
                    Fields<GridPixelElement>("_xSpacing","_ySpacing");
                    Fields<RichTextElement>("leftPadding","rightPadding","topPadding","bottomPadding");
                    MenuAccess.Validate();break;
                case nameof(SettingsEscapeGuard):Unique<WindowsHandler>(nameof(WindowsHandler.Cancel));break;
                case nameof(SettingsPointerGuard):
                    if(!typeof(TreeNodeRender).GetMethods(BindingFlags.Instance|BindingFlags.Public|BindingFlags.DeclaredOnly)
                        .Any(m=>m.Name=="OnPointerDown"))throw new MissingMethodException("TreeNodeRender.OnPointerDown");break;
            }
            return true;
        }
        catch(Exception ex){Disable(feature,patch.Name+": "+ex.GetBaseException().Message);return false;}
    }
    // Harmony calls Cleanup when registration fails, including target resolution.
    // Only this mod's own patch class is suppressed; never swallow game-method
    // exceptions or unpatch another owner's code.
    internal static Exception? Cleanup(CompatFeature feature,Exception? error,MethodBase? original)
    {
        if(error!=null)Disable(feature,"Patch registration failed: "+error.GetBaseException().GetType().Name+": "+error.GetBaseException().Message,original);
        return null;
    }
}
