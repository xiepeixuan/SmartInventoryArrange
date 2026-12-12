using System.Reflection;
using System.Collections;
using System.Threading;
using System.Runtime.CompilerServices;
using HarmonyLib;

namespace SmartInventoryArrange;

internal enum CompatFeature { Scheduling, Undo, MakeRoom, AfterInsert, AltPlacement, Menu, DisabledMenu, SettingsInput, DragLifetime, FacilityDrop, ContentRouting }

// No disk reads, assembly loading, writes to other mods, or per-frame scans.
// Availability is monotonic for this process: changing mod composition requires
// a restart. Shared Harmony targets alone are NOT evidence of a conflict.
internal static partial class StartupCompatibility
{
    private static readonly Dictionary<CompatFeature,CompatDiagnostic> Issues=new();
    private static readonly HashSet<CompatFeature> Logged=new();
    private static readonly CompatFeature[] Features=(CompatFeature[])Enum.GetValues(typeof(CompatFeature));
    private static bool _started;
    internal static IReadOnlyCollection<CompatDiagnostic> Diagnostics=>Issues.Values;
    internal static bool HasDiagnostics=>GroupPlacementGuard.Revision!=0||Issues.Count!=0||RuntimeConflictEvidence.Snapshot.Length!=0;
    private static int Bit(CompatFeature feature)=>1<<(int)feature;
    private static int Prerequisites(CompatFeature feature)=>feature switch
    {
        CompatFeature.Undo=>Bit(CompatFeature.Scheduling),
        CompatFeature.MakeRoom or CompatFeature.AltPlacement=>Bit(CompatFeature.Undo)|Bit(CompatFeature.DragLifetime)|Prerequisites(CompatFeature.Undo),
        CompatFeature.AfterInsert=>Bit(CompatFeature.Undo)|Prerequisites(CompatFeature.Undo),
        CompatFeature.FacilityDrop=>Bit(CompatFeature.MakeRoom)|Prerequisites(CompatFeature.MakeRoom),
        CompatFeature.ContentRouting=>Bit(CompatFeature.FacilityDrop)|Prerequisites(CompatFeature.FacilityDrop),
        CompatFeature.DisabledMenu=>Bit(CompatFeature.Menu),
        _=>0
    };
    private static int _disabled;
    internal static bool Available(CompatFeature feature)=>(_disabled&(Bit(feature)|Prerequisites(feature)))==0;
    internal static IEnumerable<CompatFeature> Affected(CompatFeature feature)=>Features.Where(f=>(Prerequisites(f)&Bit(feature))!=0);
    internal static CompatDiagnostic? Diagnostic(CompatFeature feature)
        =>Issues.TryGetValue(feature,out var issue)?issue:Features.Where(f=>(Prerequisites(feature)&Bit(f))!=0)
            .Select(f=>Issues.TryGetValue(f,out var root)?root:null).FirstOrDefault(x=>x!=null);

    private static string Clean(string value)=>value.Replace("\r"," ").Replace("\n"," ");
    internal static void Disable(CompatFeature feature,string reason,MethodBase? target=null)
        =>Disable(feature,reason,TargetName(target),null,CompatProbeSource.Unknown,target);
    private static string TargetName(MethodBase? target)=>target?.DeclaringType is {} owner?owner.Name+"."+target.Name:target?.Name??"";
    private static void Disable(CompatFeature feature,string context,string member,Exception? error,CompatProbeSource source,MethodBase? target=null)
    {
        if(Issues.ContainsKey(feature))return;
        string owners="";
        if(target!=null)
        {
            try{owners=string.Join(", ",Harmony.GetPatchInfo(target)?.Owners.Distinct(StringComparer.Ordinal).OrderBy(x=>x,StringComparer.Ordinal)??Enumerable.Empty<string>());}
            catch{/* No trustworthy list. */}
        }
        string version=CurrentGameVersion();
        var cause=Classify(source,version);
        string detail=error==null?context:context+": "+error.Message;
        Issues.Add(feature,new(feature,cause,version,Clean(member),error?.GetType().Name??"",Clean(detail),
            target==null?"unresolved":target.DeclaringType?.FullName+"."+target.Name,owners,
            cause==CompatCause.HarmonyLibrary?KnownHarmonyProvider():null));
        _disabled|=Bit(feature);
        Flush();
    }
    internal static bool Fail(CompatFeature feature,string context,string member,Exception error,MethodBase? target=null)
    {
        // Static field initializers can wrap a verified probe's exception.
        for(Exception? part=error;part!=null;part=part.InnerException)
            if(part is CompatProbeFailure probe)
            {Disable(feature,context,probe.Member,probe.InnerException,probe.SourceOfFailure,target);return false;}
        var root=error.GetBaseException();
        Disable(feature,context,member.Length==0&&root is MissingMemberException?root.Message:member,root,CompatProbeSource.Unknown,target);
        return false;
    }
    internal static void Flush()
    {
        if(MonoLog.Logger==null)return;
        foreach(var pair in Issues)
            if(Logged.Add(pair.Key))
            {
                var d=pair.Value;
                MonoLog.Warning($"SIA_COMPAT_DISABLED feature={pair.Key}; category={d.Cause}; gameVersion={d.GameVersion}; testedGameVersion={TestedGameVersion}; member={d.Member}; exception={d.ExceptionType}; reason={d.Detail}; target={d.Target}; patchOwners=[{d.Owners}] (diagnostic only, not attribution); dependentFeatures={string.Join(",",Affected(pair.Key))}; saved settings unchanged; restart after fixing compatibility.");
            }
    }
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
        CheckScheduling(0,"ModHelper.StartCoroutine");
        CheckScheduling(1,"ModHelper.RunInBackground");
        CheckScheduling(2,"InventorySortHelper.IsAnchored");
        CheckScheduling(3,"InventorySortHelper.undoSnapshots");
        foreach(var type in PatchTypes)Prepare(TypeFeature(type),type);
        Flush();
    }
    private static void CheckScheduling(int check,string member)
    {
        if(!Available(CompatFeature.Scheduling))return;
        try{CheckSchedulingMember(check);}
        catch(Exception ex){Fail(CompatFeature.Scheduling,"Scheduling preflight",member,ex);}
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void CheckSchedulingMember(int check)
    {
        switch(check)
        {
            case 0: LookupMethod<ModHelper>("StartCoroutine",new[]{typeof(string),typeof(IEnumerator)});break;
            case 1: LookupMethod<ModHelper>("RunInBackground",new[]{typeof(string),typeof(Action<CancellationToken>),typeof(Action)});break;
            case 2: VerifySortMethod("IsAnchored",new[]{typeof(GameItem)});break;
            // A successful mod sort must retire superseded native undo history.
            case 3: VerifySortStore();break;
        }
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
    private static MethodInfo Need<T>(string name,params Type[] args)=>LookupMethod<T>(name,args);
    private static MethodInfo Unique<T>(string name)
    {
        string member=typeof(T).Name+"."+name;
        var methods=typeof(T).GetMethods(BindingFlags.Instance|BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic).Where(m=>m.Name==name).ToArray();
        if(methods.Length!=1)
            throw new CompatProbeFailure(member,CompatProbeSource.GameMetadata,new MissingMethodException($"Expected one {member} target, found {methods.Length}."));
        return methods[0];
    }
    private static void Fields<T>(params string[] names)
    {
        foreach(var name in names)LookupField<T>(name);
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
                    LookupMethod<DirectoryMaster>(nameof(DirectoryMaster.Item),new[]{typeof(string),typeof(bool)});break;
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
                    VerifySortMethod(method,null);
                    VerifySortStore();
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
                    LookupMethod<RichTextGenerator>(nameof(RichTextGenerator.InsertItemInOtherItem),new[]{typeof(GameItem),typeof(GameItem),typeof(bool),typeof(RichTextBuilder)});break;
                case nameof(DisabledSortRightClickPatch):
                    Unique<ItemContextHandler>("OnEventPress");
                    VerifyOptionGetter();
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
                        .Any(m=>m.Name=="OnPointerDown"))throw new CompatProbeFailure("TreeNodeRender.OnPointerDown",CompatProbeSource.GameMetadata,new MissingMethodException("TreeNodeRender.OnPointerDown"));break;
            }
            return true;
        }
        catch(Exception ex){return Fail(feature,"Patch preflight: "+patch.Name,patch.Name,ex);}
    }
    // Harmony calls Cleanup when registration fails, including target resolution.
    // Only this mod's own patch class is suppressed; never swallow game-method
    // exceptions or unpatch another owner's code.
    internal static Exception? Cleanup(CompatFeature feature,Exception? error,MethodBase? original)
    {
        if(error!=null)Fail(feature,"Patch registration failed",TargetName(original),error,original);
        return null;
    }
}
