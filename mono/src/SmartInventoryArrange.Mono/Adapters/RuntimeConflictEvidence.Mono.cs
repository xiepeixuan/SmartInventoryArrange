using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using HarmonyLib;
using UnityEngine;

namespace SmartInventoryArrange;

internal enum ConflictEvidenceKind { SkippedOriginal, ExceptionFrame }

internal sealed record ConflictClue(ConflictEvidenceKind Kind,string Operation,string Owner,string AssemblyName,
    string ModId,ulong WorkshopId,string Prefixes,string Frame,string ExceptionType,string Peers,CompatText Summary);

// Only observed skips and actual exception frames enter this process-local log.
// Never store a game object, change a patch, or schedule a repeating inspection.
internal static partial class RuntimeConflictEvidence
{
    private const int MaxClues=64;
    private static readonly Assembly Ours=typeof(RuntimeConflictEvidence).Assembly;
    private static readonly object Sync=new();
    private static readonly HashSet<MethodBase> Inspected=new();
    private static ConflictClue[] _snapshot=Array.Empty<ConflictClue>();
    internal static ConflictClue[] Snapshot=>Volatile.Read(ref _snapshot);

    internal static void Skipped(MethodBase original,Type probe)
    {
        if(!SmartArrangeMod.Lifecycle.Enabled||Snapshot.Length==MaxClues)return;
        try
        {
            lock(Sync)
            {
                if(!Inspected.Add(original))return;
                InspectPrefixes(original,probe);
            }
        }
        catch{/* Unresolved patch metadata is not proof of a conflict. */}
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void InspectPrefixes(MethodBase original,Type probe)
    {
        if(Harmony.GetPatchInfo(original) is not {} info)return;
        var prefixes=info.Prefixes.ToArray();
        // The public sorter honors priority, index, and before/after. It can
        // also invoke patch factories: do not call it for a factory or an
        // ambiguous re-registration of the same method under multiple owners.
        var byMethod=new Dictionary<MethodInfo,Patch>();
        foreach(var patch in prefixes)
        {
            var method=patch.PatchMethod;
            var returns=method.ReturnType;
            if(returns==typeof(MethodInfo)||returns.FullName=="System.Reflection.Emit.DynamicMethod"||
               !byMethod.TryAdd(method,patch))return;
        }
        var order=PatchProcessor.GetSortedPatchMethods(original,prefixes);
        int boundary=order.FindIndex(m=>m.DeclaringType==probe&&(m.Name=="Prefix"||m.Name=="ObserveSkip"));
        if(boundary<=0)return;
        string operation=Member(original);
        var activity=OperationName(original.DeclaringType?.Name,original.Name);
        string own=byMethod[order[boundary]].owner;
        var peers=string.Join(", ",info.Owners.Where(v=>v!=own).Select(Clean).OrderBy(v=>v,StringComparer.Ordinal));
        var candidates=new Dictionary<(string Owner,Assembly Assembly),(string Name,List<string> Prefixes)>();
        for(int i=0;i<boundary;i++)
        {
            var method=order[i];
            var patch=byMethod[method];
            var origin=method.Module.Assembly;
            if(method.ReturnType!=typeof(bool)||patch.owner==own||!External(origin,out var assembly))continue;
            var key=(Clean(patch.owner),origin);
            if(!candidates.TryGetValue(key,out var candidate))candidates.Add(key,candidate=(assembly,new()));
            candidate.Prefixes.Add($"priority={patch.priority} {Member(method)}");
        }
        foreach(var pair in candidates)
        {
            var (owner,assembly)=pair.Key;
            var (name,prefixesForOwner)=pair.Value;
            var mod=Provider(assembly,name);
            Add(new(ConflictEvidenceKind.SkippedOriginal,operation,owner,name,mod.Id,mod.Workshop,
                string.Join(" | ",prefixesForOwner),"","",peers,Summary(mod.Name,activity,true)));
        }
    }

    internal static void ScanError(string stage,Exception primary,Exception? rollback,Exception? recovery)
    {
        if(Snapshot.Length==MaxClues)return;
        try
        {
            string operation=Clean(stage);
            lock(Sync)
            {
                Scan(primary);
                if(rollback!=null&&!ReferenceEquals(rollback,primary))Scan(rollback);
                if(recovery!=null&&!ReferenceEquals(recovery,primary)&&!ReferenceEquals(recovery,rollback))Scan(recovery);
            }
            void Scan(Exception error)
            {
                if(Snapshot.Length==MaxClues)return;
                var trace=new StackTrace(error,false);
                for(int i=0;i<trace.FrameCount;i++)
                {
                    var method=trace.GetFrame(i)?.GetMethod();
                    if(method==null||!External(method.Module.Assembly,out var assembly))continue;
                    if(Known(ConflictEvidenceKind.ExceptionFrame,operation,"",assembly))continue;
                    var mod=Provider(method.Module.Assembly,assembly);
                    Add(new(ConflictEvidenceKind.ExceptionFrame,operation,"",assembly,mod.Id,mod.Workshop,"",Member(method),
                        Clean(error.GetType().Name),"",Summary(mod.Name,new(operation,operation,operation),false)));
                }
                if(error is AggregateException aggregate)
                {
                    foreach(var inner in aggregate.InnerExceptions)Scan(inner);
                }
                else if(error.InnerException is {} inner)Scan(inner);
            }
        }
        catch{/* The original error still goes to SortErrorRecord. */}
    }

    private static bool Known(ConflictEvidenceKind kind,string operation,string owner,string assembly)
    {
        foreach(var clue in _snapshot)
            if(clue.Kind==kind&&clue.Operation==operation&&clue.Owner==owner&&clue.AssemblyName==assembly)return true;
        return false;
    }

    private static void Add(ConflictClue clue)
    {
        var prior=_snapshot;
        if(prior.Length==MaxClues||Known(clue.Kind,clue.Operation,clue.Owner,clue.AssemblyName))return;
        var next=new ConflictClue[prior.Length+1];
        Array.Copy(prior,next,prior.Length);next[prior.Length]=clue;
        Volatile.Write(ref _snapshot,next);
        MonoLog.Warning($"SIA_COMPAT_CLUE kind={clue.Kind}; operation={clue.Operation}; owner={clue.Owner}; assembly={clue.AssemblyName}; modId={clue.ModId}; workshopId={clue.WorkshopId}; prefixes={clue.Prefixes}; frame={clue.Frame}; exception={clue.ExceptionType}; possible relation only");
    }

    private static bool External(Assembly assembly,out string name)
    {
        name="";
        if(assembly==Ours||assembly==typeof(ModLoader).Assembly||assembly==typeof(Harmony).Assembly||assembly.IsDynamic)return false;
        string raw=assembly.GetName().Name??"";
        if(raw.Length==0||raw is "mscorlib" or "netstandard" or "System" or "0Harmony" or "Newtonsoft.Json"||
           raw.StartsWith("System.",StringComparison.Ordinal)||raw.StartsWith("Unity",StringComparison.Ordinal)||
           raw.StartsWith("MonoMod.",StringComparison.Ordinal))return false;
        try{if(GameAssemblyName(raw))return false;}catch{/* Best-effort lookup on other game versions. */}
        name=Clean(raw);
        return name.Length!=0;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static bool GameAssemblyName(string name)=>ModLoader.IsGameAssemblyName(name);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (string Name,string Id,ulong Workshop) Provider(Assembly asm,string fallback)
    {
        try
        {
            NativeIdentity.AssertMainThread();
            var mods=ModLoader.Mods;
            LoadedMod? match=null;
            foreach(var mod in mods)if(mod?.Assembly==asm){match=mod;break;}
            if(match==null&&ModLoader.ModIdOfAssembly(asm) is {Length:>0} id)
                foreach(var mod in mods)if(mod?.Manifest?.ID==id){match=mod;break;}
            if(match?.Manifest is {} manifest)
            {
                string title=Clean(manifest.Name);
                return (title.Length==0?fallback:title,Clean(manifest.ID),match.WorkshopId);
            }
        }
        catch{/* Assembly name alone is sufficient evidence; never guess a Workshop ID. */}
        return (fallback,"",0);
    }

    private static string Member(MethodBase method)
        =>Clean((method.DeclaringType?.FullName??"")+"."+method.Name+"("+
                string.Join(",",method.GetParameters().Select(p=>p.ParameterType.Name))+")");

    private static string Clean(string? value)
    {
        if(string.IsNullOrWhiteSpace(value))return "";
        value=value.Replace('\r',' ').Replace('\n',' ').Replace('\t',' ').Trim();
        return value.Length>160?value.Substring(0,159)+"…":value;
    }

    private static CompatText OperationName(string? declaring,string method)=>declaring switch
    {
        nameof(ItemMouseDragHandler)=>new("结束单件拖放","ending a single-item drop","завершение перетаскивания предмета"),
        nameof(ItemMultiSelectHandler)=>new("结束批量拖放","ending a group drop","завершение группового перетаскивания"),
        nameof(SlotMarker)=>new("接收物品","accepting an item","приём предмета"),
        nameof(ItemContextHandler)=>new("整理菜单","sort menu","меню сортировки"),
        nameof(InventorySortHelper) when method!=nameof(InventorySortHelper.Sort)=>new("检查当前页能否整理","checking whether the tab can be sorted","проверка доступности сортировки вкладки"),
        nameof(InventorySortHelper)=>new("整理物品","sorting items","сортировка предметов"),
        nameof(MachineryTabs) when method=="Select"=>new("切换标签页","switching tabs","переключение вкладок"),
        nameof(MachineryTabs)=>new("查找标签页","resolving a tab","поиск вкладки"),
        _=>new("查找放入格","finding a destination slot","поиск места для предмета")
    };

    private static CompatText Summary(string name,CompatText activity,bool skipped)=>skipped
        ?new($"可能相关的模组：{name}（{activity.Zh}：原版调用被前缀跳过）",
            $"Possibly related mod: {name} ({activity.En}: a prefix skipped the original)",
            $"Возможно связанный мод: {name} ({activity.Ru}: префикс пропустил исходный вызов)")
        :new($"可能相关的模组：{name}（在 {activity.Zh} 的异常栈中）",
            $"Possibly related mod: {name} (in the exception stack for {activity.En})",
            $"Возможно связанный мод: {name} (в стеке ошибки: {activity.Ru})");
}

// Passive, optional probes where SIA does not itself return false. The probes
// for the other five targets share their own prefix's per-invocation state.
[HarmonyPatch]
internal static class RuntimeConflictWatch
{
    private static IEnumerable<MethodBase> TargetMethods()
    {
        // Each lookup is confined to an explicit, verified game type.
        var targets=new[]
        {
            AccessTools.DeclaredMethod(typeof(ItemMouseDragHandler),"EndDrag",new[]{typeof(bool)}),
            AccessTools.DeclaredMethod(typeof(ItemMultiSelectHandler),"EndGroupDrag",Type.EmptyTypes),
            AccessTools.DeclaredMethod(typeof(GameGridInventory),"TryFindOneValidInventorySlot",new[]{typeof(GameItem)}),
            AccessTools.DeclaredMethod(typeof(GameGridInventory),"TryFindOneValidInventorySlot",new[]{typeof(GameItem),typeof(bool)}),
            AccessTools.DeclaredMethod(typeof(MachineryPanelRow),"TryFindOneValidInventorySlot",new[]{typeof(GameItem)}),
            AccessTools.DeclaredMethod(typeof(ItemContextHandler),"OnEventPress",new[]{typeof(ISet<KeyCode>)}),
            AccessTools.DeclaredMethod(typeof(ItemContextHandler),"OnEventInit",Type.EmptyTypes),
            AccessTools.DeclaredMethod(typeof(InventorySortHelper),"MaySort",new[]{typeof(GameGridInventory)}),
            AccessTools.DeclaredMethod(typeof(InventorySortHelper),"CanSort",new[]{typeof(GameGridInventory)}),
            AccessTools.DeclaredMethod(typeof(MachineryTabs),"Select",new[]{typeof(int),typeof(bool)}),
            AccessTools.DeclaredMethod(typeof(MachineryTabs),"GetTabInventory",new[]{typeof(int)}),
            AccessTools.DeclaredMethod(typeof(MachineryTabs),"FindDropInventoryAt",new[]{typeof(Vector2),typeof(TreeNodeRender),typeof(PixelElement)})
        };
        foreach(var member in targets)if(member!=null)yield return member;
    }

    [HarmonyCleanup]
    private static Exception? Cleanup(Exception? __exception)=>null;

    [HarmonyPriority(Priority.Last)]
    private static void Prefix(MethodBase __originalMethod,bool __runOriginal)
    {
        if(!__runOriginal)RuntimeConflictEvidence.Skipped(__originalMethod,typeof(RuntimeConflictWatch));
    }
}
