using System.Reflection;
using HarmonyLib;
using Newtonsoft.Json;
using SmartInventoryArrange;

// Actual game MethodBase + actual game Harmony + actual candidate DLL, in an
// isolated Mono domain. We patch/unpatch methods but NEVER invoke Unity UI/input.
public static class NativeMenuPatchChecks
{
    public static int Run()
    {
        var h=new Harmony("codex.sia.native-menu-offline-check");
        MethodBase? press=null,open=null;
        var undoMethods=new List<MethodBase>();
        try
        {
            var assembly=typeof(SmartArrangeMonoMod).Assembly;
            string loaded=assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion;
            if(!loaded.StartsWith("3.17.33-mono.1",StringComparison.Ordinal))throw new Exception("Loaded product version mismatch: "+loaded);
            var feedback=assembly.GetType("SmartInventoryArrange.ArrangeFeedback",true)!;
            if(feedback.GetMethod("Summary",BindingFlags.Static|BindingFlags.NonPublic)!=null||feedback.GetMethod("CopySummary",BindingFlags.Static|BindingFlags.NonPublic)!=null)throw new Exception("Removed diagnostics remain in production DLL");
            var gate=assembly.GetType("SmartInventoryArrange.DisabledSortRightClickPatch",true)!;
            var prefix=assembly.GetType("SmartInventoryArrange.ContextSortOpenPatch",true)!;
            press=AccessTools.Method(typeof(ItemContextHandler),"OnEventPress");
            open=AccessTools.Method(typeof(ItemContextHandler),"TryOpenSortMenu");
            var read=typeof(PatchProcessor).GetMethods().Single(m=>m.Name=="GetOriginalInstructions"&&m.GetParameters().Length==2&&m.GetParameters()[1].ParameterType.IsByRef);
            var original=((IEnumerable<CodeInstruction>)read.Invoke(null,new object?[]{press,null})!).ToList();
            var changed=((IEnumerable<CodeInstruction>)gate.GetMethod("Transpiler",BindingFlags.NonPublic|BindingFlags.Static)!.Invoke(null,new object[]{original})!).ToList();
            var getter=AccessTools.PropertyGetter(typeof(EmporiumOption),"SortMenuDisabled");
            var getterBefore=getter.GetMethodBody()!.GetILAsByteArray()!;
            if(original.Count!=changed.Count)throw new Exception("Instruction count changed");
            var differences=new List<int>();var labels=typeof(CodeInstruction).GetField("labels")!;
            for(int i=0;i<original.Count;i++)
            {
                if(original[i].opcode!=changed[i].opcode)throw new Exception("Native opcode changed at "+i);
                if(!Equals(original[i].operand,changed[i].operand))differences.Add(i);
                var before=((System.Collections.IEnumerable)labels.GetValue(original[i])!).Cast<object>();
                var after=((System.Collections.IEnumerable)labels.GetValue(changed[i])!).Cast<object>();
                if(!before.SequenceEqual(after)||!original[i].blocks.SequenceEqual(changed[i].blocks))throw new Exception("Native branch/exception metadata changed");
            }
            if(differences.Count!=1||!original[differences[0]].Calls(getter))throw new Exception("Not the one exact disabled-option call");
            var calls=changed.Where(i=>i.operand is MethodBase).Select(i=>(MethodBase)i.operand).Select(m=>m.DeclaringType!.Name+"."+m.Name).ToArray();
            foreach(var required in new[]{"ItemSelectHandler.get_IsEquipped","ItemPinHelper.get_BlocksClicks","ItemMouseDragHandler.get_IsDraggingItem","GeneralHelper.IsDisplayOnly","ItemContextHandler.TryOpenSortMenu"})
                if(!calls.Contains(required))throw new Exception("Native guard removed: "+required);
            h.CreateClassProcessor(gate).Patch();h.CreateClassProcessor(prefix).Patch();
            if(!Harmony.GetPatchInfo(press).Transpilers.Any(p=>p.owner==h.Id)||!Harmony.GetPatchInfo(open).Prefixes.Any(p=>p.owner==h.Id))throw new Exception("Actual native patch not registered");
            h.Unpatch(press,HarmonyPatchType.All,h.Id);h.Unpatch(open,HarmonyPatchType.All,h.Id);
            if((Harmony.GetPatchInfo(press)?.Owners.Contains(h.Id)??false)||(Harmony.GetPatchInfo(open)?.Owners.Contains(h.Id)??false))throw new Exception("Native patch not restored");
            if(!getterBefore.SequenceEqual(getter.GetMethodBody()!.GetILAsByteArray()!))throw new Exception("Global getter was changed");
            foreach(var pair in new[]{("NativeArrangeUndoCapture","Sort"),("UnifiedMayUndoPatch","MayUndo"),("UnifiedCanUndoPatch","CanUndo"),("UnifiedUndoPatch","Undo")})
            {
                var target=AccessTools.Method(typeof(InventorySortHelper),pair.Item2);
                var patch=assembly.GetType("SmartInventoryArrange."+pair.Item1,true)!;
                h.CreateClassProcessor(patch).Patch();undoMethods.Add(target);
                if(!Harmony.GetPatchInfo(target).Prefixes.Any(p=>p.owner==h.Id))throw new Exception("Undo patch target failed: "+pair.Item2);
            }
            foreach(var target in undoMethods)h.Unpatch(target,HarmonyPatchType.All,h.Id);
            foreach(var target in undoMethods)if(Harmony.GetPatchInfo(target)?.Owners.Contains(h.Id)??false)throw new Exception("Undo patch not restored");
            var store=AccessTools.Field(typeof(InventorySortHelper),"undoSnapshots");
            if(store?.FieldType!=typeof(Dictionary<GameGridInventory,List<(GameItem,GridShape)>>))throw new Exception("Native undo snapshot store type changed");
            Console.WriteLine("NATIVE_UNDO_PATCH PASS methods=4/4 actualGameHarmony=True nativeStoreTypeVerified=True patchedAndUnpatched=True UnityUiInvoked=False exit=0");
            var result=new{actualGameMethods=true,actualGameHarmony=true,actualMono=true,instructions=original.Count,changedOperands=1,branchLabelsPreserved=true,nativeGuardsPreserved=true,patchApplied=true,unpatched=true,globalGetterUnchanged=true,UnityGameLaunched=false,UnityUiInvoked=false};
            File.WriteAllText(Environment.GetEnvironmentVariable("SIA_MONO_TEST_OUTPUT")!,JsonConvert.SerializeObject(result));
            Console.WriteLine($"NATIVE_MENU_PATCH PASS instructions={original.Count} changedOperands=1 actualGameHarmony=True patchApplied=True unpatched=True UnityUiInvoked=False exit=0");
            return 0;
        }
        catch(Exception ex){Console.WriteLine(ex);return 1;}
        finally
        {
            if(press!=null)h.Unpatch(press,HarmonyPatchType.All,h.Id);
            if(open!=null)h.Unpatch(open,HarmonyPatchType.All,h.Id);
            foreach(var target in undoMethods)h.Unpatch(target,HarmonyPatchType.All,h.Id);
        }
    }
}
