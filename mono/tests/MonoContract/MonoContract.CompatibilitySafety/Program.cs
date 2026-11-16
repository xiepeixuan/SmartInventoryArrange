using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using Il2Cpp;
using MelonLoader;
using SmartInventoryArrange;
using UnityEngine;
using SmartInventoryArrange.Core;

public static class CompatibilityChecks
{
    private static int _checks;
    private static readonly MethodInfo Split=AccessTools.Method(typeof(GameItem),nameof(GameItem.GetSplitItem));
    private static readonly MethodInfo Factory=AccessTools.Method(typeof(DirectoryMaster),nameof(DirectoryMaster.Item),new[]{typeof(string),typeof(bool)});
    private static void Check(bool value,string why){_checks++;if(!value)throw new InvalidOperationException(why);}
    public static GameItem ForeignCreate(string id,bool owned)=>DirectoryMaster.Item(id,owned);
    public static IEnumerable<CodeInstruction> Replace(IEnumerable<CodeInstruction> input)
    {
        foreach(var i in input)
        {
            var q=new CodeInstruction(i);
            if(q.Calls(Factory))q.operand=AccessTools.Method(typeof(CompatibilityChecks),nameof(ForeignCreate));
            yield return q;
        }
    }
    public static IEnumerable<CodeInstruction> Duplicate(IEnumerable<CodeInstruction> input)
    {
        yield return new(OpCodes.Ldstr,"test-extra");yield return new(OpCodes.Ldc_I4_1);
        yield return new(OpCodes.Call,Factory);yield return new(OpCodes.Pop);
        foreach(var i in input)yield return i;
    }
    public static void Harmless(){}
    public static void FailsToPatch(int ___missing_fixture_field){}
    [HarmonyPatch]
    private static class FaultyOptional
    {
        private static MethodBase TargetMethod()=>throw new MissingMethodException("injected optional target missing");
        private static void Prefix(){}
        [HarmonyCleanup]
        private static Exception? Cleanup(Exception? __exception,MethodBase? __originalMethod)
            =>StartupCompatibility.Cleanup(CompatFeature.AfterInsert,__exception,__originalMethod);
    }
    [HarmonyPatch(typeof(GameItem),nameof(GameItem.GetSplitItem))]
    private static class FaultyBinding
    {
        private static void Prefix(int ___missing_fixture_field){}
        [HarmonyCleanup]
        private static Exception? Cleanup(Exception? __exception,MethodBase? __originalMethod)
            =>StartupCompatibility.Cleanup(CompatFeature.AfterInsert,__exception,__originalMethod);
    }
    public static int Run()
    {
        var own=new Harmony("sia.compat.test.own");
        var foreign=new Harmony("sia.compat.test.foreign");
        var mod=new SmartArrangeMonoMod();
        string mode=Environment.GetEnvironmentVariable("SIA_MONO_TEST_INPUTS")??"normal";
        try
        {
            // Preflight can run before a loader has installed patches or after it.
            if(mode is "split-before" or "split-before-default" or "split-two")
                foreign.Patch(Split,transpiler:new HarmonyMethod(AccessTools.Method(typeof(CompatibilityChecks),mode=="split-two"?nameof(Duplicate):nameof(Replace))){priority=mode.EndsWith("-default",StringComparison.Ordinal)?Priority.Normal:Priority.First});
            foreach(var type in StartupCompatibility.PatchTypes)own.CreateClassProcessor(type).Patch();
            mod.Init(new());mod.OnEnable();
            SettingsRuntime.SetAutoInsert(true);SettingsRuntime.SetArrangeAfterInsert(true);SettingsRuntime.SetFixedPlacement(true);
            if(mode is "split-after" or "split-after-default")
                foreign.Patch(Split,transpiler:new HarmonyMethod(AccessTools.Method(typeof(CompatibilityChecks),nameof(Replace))){priority=mode.EndsWith("-default",StringComparison.Ordinal)?Priority.Normal:Priority.First});
            if(mode=="shared-target")
                foreign.Patch(Split,prefix:new HarmonyMethod(AccessTools.Method(typeof(CompatibilityChecks),nameof(Harmless))));
            if(mode=="cleanup")own.CreateClassProcessor(typeof(FaultyOptional)).Patch();
            if(mode=="binding")
            {
                own.CreateClassProcessor(typeof(FaultyBinding)).Patch();
                Check(Harmony.GetPatchInfo(Split)?.Prefixes.All(p=>p.PatchMethod.DeclaringType!=typeof(FaultyBinding))==true,"failed field binding not retained by Harmony");
                foreign.Patch(Split,prefix:new HarmonyMethod(AccessTools.Method(typeof(CompatibilityChecks),nameof(Harmless))));
                Check(Harmony.GetPatchInfo(Split)?.Owners.Contains(foreign.Id)==true,"later unrelated patch still registers");
            }
            if(mode=="undo-disabled")StartupCompatibility.Disable(CompatFeature.Undo,"injected native undo-hook incompatibility",AccessTools.Method(typeof(InventorySortHelper),"Undo"));
            if(mode=="drag-disabled")StartupCompatibility.Disable(CompatFeature.DragLifetime,"injected drag-hook incompatibility");
            if(mode=="alt-disabled")StartupCompatibility.Disable(CompatFeature.AltPlacement,"injected Alt-hook incompatibility");
            if(mode=="menu-disabled")StartupCompatibility.Disable(CompatFeature.Menu,"injected menu-hook incompatibility");
            if(mode=="settings-disabled")StartupCompatibility.Disable(CompatFeature.SettingsInput,"injected pointer guard incompatibility");
            if(mode=="disabled-menu")
            {
                var getter=AccessTools.PropertyGetter(typeof(EmporiumOption),nameof(EmporiumOption.SortMenuDisabled));
                var code=DisabledSortRightClickPatch.Transpiler(new[]{new CodeInstruction(OpCodes.Nop)}).ToArray();
                Check(code.Length==1&&code[0].opcode==OpCodes.Nop,"mismatch returns original IL");
                Check(!StartupCompatibility.Available(CompatFeature.DisabledMenu)&&StartupCompatibility.Available(CompatFeature.Menu),"only disabled-native-menu bridge disabled");
            }
            if(mode is "split-queued" or "split-pending")
            {
                var source=new GameGridInventory(4,4);var target=new GameGridInventory(4,2);
                var incoming=new GameItem{identifier="box",Name="box",uniqueId=1000,itemTypes=new(){"MATERIAL"},modifiedShape=GridShape.Rect(2,2)};source.Add(incoming);
                for(int y=0;y<2;y++)target.Add(new GameItem{identifier="bar",Name="bar",uniqueId=1001+y,itemTypes=new(){"MATERIAL"},modifiedShape=GridShape.Rect(2,1,1,y)});
                WindowsHandler.current=new(){visibleWindows={new PixelWindow{Visible=true,childElement=source},new PixelWindow{Visible=true,childElement=target}}};
                string before=string.Join("|",source.childItems.Concat(target.childItems).Select(i=>i.uniqueId+":"+UndoInventory.Geometry(i.modifiedShape)));
                bool injected=false;
                void Inject()
                {
                    injected=true;
                    foreign.Patch(Split,transpiler:new HarmonyMethod(AccessTools.Method(typeof(CompatibilityChecks),nameof(Replace))));
                }
                ItemMouseDragHandler.current=new(){currentItem=incoming,lastInventory=target,currentRemove=1,IsDraggingItem=true};ItemMouseDragHandler.current.EndDrag();
                Check(SmartInsertController.PendingCount==1,"real failed drop queued before conflict");
                if(mode=="split-queued")Inject();
                else MelonLogger.BeforeMsg=line=>
                {if(!injected&&line.StartsWith("Smart arrange snapshot guard passed: stage=insert-capture-complete,",StringComparison.Ordinal))Inject();};
                SmartInsertController.Tick();MelonCoroutines.Drain();MelonLogger.BeforeMsg=null;ItemMouseDragHandler.current=null;
                string after=string.Join("|",source.childItems.Concat(target.childItems).Select(i=>i.uniqueId+":"+UndoInventory.Geometry(i.modifiedShape)));
                Check(injected&&!SettingsRuntime.AutoInsert,"queued/in-flight compatibility change detected");
                Check(ReferenceEquals(incoming.parentInventory,source)&&source.childItems.Count==1&&target.childItems.Count==2&&before==after,"cancelled request conserves exact membership and geometry");
                Check(!SmartInsertController.Busy&&SmartInsertController.PendingCount==0,"cancelled request releases queue and worker");
            }
            if(mode is "core-missing" or "core-store-missing")
            {
                Check(!StartupCompatibility.Available(CompatFeature.Scheduling),"missing essential game API detected");
                Check(!SettingsRuntime.AutoInsert&&!SettingsRuntime.FixedPlacement&&!SettingsRuntime.ArrangeAfterInsert,"dependent mutations disabled");
                var untouched=new GameGridInventory(3,2);
                var item=new GameItem{identifier="one",Name="one",uniqueId=100,modifiedShape=GridShape.Rect(1,1,2,1)};untouched.Add(item);
                string pose=UndoInventory.Geometry(item.modifiedShape);
                SmartArrangeMod.Run(untouched);
                Check(!SmartArrangeMod.Busy&&UndoInventory.Geometry(item.modifiedShape)==pose,"missing essential API rejects before mutation");
                var failed=GameWork.Run(_=>1);
                Check(failed.IsFaulted&&failed.Exception?.InnerException is InvalidOperationException,"worker fails clearly without JIT resolving missing native entry");
                string expected=mode=="core-missing"?"ModHelper.StartCoroutine":"undoSnapshots";
                Check(MelonLogger.Lines.Any(s=>s.Contains("SIA_COMPAT_DISABLED")&&s.Contains(expected)),"explicit essential API reason logged");
                foreach(var line in MelonLogger.Lines.Where(s=>s.Contains("SIA_COMPAT_DISABLED")))Console.WriteLine(line);
                Console.WriteLine($"CORE_MISSING PASS mode={mode} checks={_checks} mutation=False crash=False API_doubles=True");return 0;
            }
#if SIA_LEGACY_DRAG
            Check(!SettingsRuntime.FixedPlacement,"legacy EndDrag disables Alt");
            Check(SettingsRuntime.AutoInsert&&SettingsRuntime.ArrangeAfterInsert,"legacy still observes supported drag hooks");
#else
            Check(SettingsRuntime.FixedPlacement==!(mode is "undo-disabled" or "drag-disabled" or "alt-disabled"),"Alt effective availability follows only its dependencies");
#endif
            if(mode.StartsWith("split-",StringComparison.Ordinal))
            {
                Check(!SettingsRuntime.AutoInsert,"room-making disabled");
                Check(SettingsRuntime.ArrangeAfterInsert,"after-insert unaffected");
                var state=SettingsRuntime.Config!.Entries["ExperimentalSmartInsert"] as ConfigEntry<bool>;
                Check(state!.Value,"saved auto-insert opt-in not erased");
                var stack=new GameItem{identifier="stack",unitCount=5,modifiedShape=GridShape.Rect(1,1)};
                var split=stack.GetSplitItem(2);
                Check(stack.unitCount==3&&split.unitCount==2,"native splitting remains usable outside owned operations");
            }
            else if(mode is "cleanup" or "binding")
            {
                Check(!SettingsRuntime.ArrangeAfterInsert&&SettingsRuntime.AutoInsert,"optional registration failure isolated");
            }
            else if(mode=="undo-disabled")Check(!SettingsRuntime.AutoInsert&&!SettingsRuntime.ArrangeAfterInsert,"undo dependent transactions are disabled");
            else if(mode=="drag-disabled")Check(!SettingsRuntime.AutoInsert&&SettingsRuntime.ArrangeAfterInsert,"only drag dependent transactions are disabled");
            else Check(SettingsRuntime.AutoInsert&&SettingsRuntime.ArrangeAfterInsert,"unrelated optional features unaffected");
            if(mode=="menu-disabled")Check(!StartupCompatibility.Available(CompatFeature.DisabledMenu)&&StartupCompatibility.Available(CompatFeature.SettingsInput),"menu-only dependency isolation");
            if(mode=="settings-disabled")Check(StartupCompatibility.Available(CompatFeature.Menu),"pointer guard failure does not disable arrangement menu");
            var logCount=MelonLogger.Lines.Count(s=>s.Contains("SIA_COMPAT_DISABLED"));
            if(mode is "normal" or "shared-target")Check(logCount==0,"normal/shared target is silent, no false conflicts");
            StartupCompatibility.Start();StartupCompatibility.Start();
            Check(MelonLogger.Lines.Count(s=>s.Contains("SIA_COMPAT_DISABLED"))==logCount,"startup and reason logs deduplicated");
            // Ordinary smart arrangement is exercised through the real entry,
            // detached solver and coroutine commit, not just its pure solver.
            var grid=new GameGridInventory(5,3);
            for(int k=0;k<3;k++)grid.Add(new GameItem{identifier="same",Name="same",uniqueId=100+k,itemTypes=new(){"MATERIAL"},modifiedShape=GridShape.Rect(1,1,4-k,2)});
            EmporiumEntry.Instance=new(){invElement=grid};
            WindowsHandler.current=new(){visibleWindows={new PixelWindow{Visible=true,childElement=grid}}};
            if(mode=="undo-disabled")
            {
                InventorySortHelper.SortCallback=_=>{};
                Check(InventorySortHelper.Sort(grid,true,false)&&InventorySortHelper.MayUndo(grid),"native snapshot exists before mod sort");
                InventorySortHelper.SortCallback=null;
            }
            if(mode=="settings-disabled")
            {
                var gui=SettingsRuntime.Gui!;
                Input.Frame(KeyCode.F6);gui.Update();Check(!gui.Model.IsOpen,"unsafe settings window cannot open");
                SettingsRuntime.SetBatch(true);SettingsRuntime.SetScope(ArrangeShortcutScope.AllOpen);
                Check(gui.Model.TrySet(SettingsBinding.Arrange,new(KeyCode.Z),out _)&&gui.Model.TrySet(SettingsBinding.Undo,new(KeyCode.R,true),out _),"existing bindings configured");
                Input.Frame();gui.Update();Input.Frame(KeyCode.Z);gui.Update();
                Check(OpenInventoryBatch.PendingCount==1,"arrange shortcut survives settings input incompatibility");
                OpenInventoryBatch.Tick();MelonCoroutines.Drain();
            }
            else {SmartArrangeMod.Run(grid);MelonCoroutines.Drain();}
            Check(!SmartArrangeMod.Busy&&MelonLogger.Lines.Any(s=>s.Contains("Smart arrange success:")),"ordinary smart arrangement completes");
            Check(grid.childItems.Count==3&&grid.childItems.All(i=>ReferenceEquals(i.parentInventory,grid)),"membership conserved");
            if(mode=="undo-disabled")
            {
                Check(!ArrangeUndo.StartLatest(),"unsafe mod undo stays disabled");
                Check(!InventorySortHelper.MayUndo(grid),"superseded native history is not exposed");
            }
            else
            {
                if(mode=="settings-disabled")
                {
                    Input.Frame();SettingsRuntime.Gui!.Update();Input.Frame(KeyCode.LeftControl,KeyCode.R);SettingsRuntime.Gui!.Update();
                    Check(ArrangeUndo.Running,"undo shortcut survives settings input incompatibility");
                }
                else Check(ArrangeUndo.StartLatest(),"manual arrange undo still available");
                MelonCoroutines.Drain();
                Check(grid.childItems.Select(i=>i.modifiedShape.minY).All(y=>y==2),"undo exact");
            }
            foreach(var line in MelonLogger.Lines.Where(s=>s.Contains("SIA_COMPAT_DISABLED")))Console.WriteLine(line);
            Console.WriteLine($"COMPAT PASS mode={mode} checks={_checks} ordinaryArrange=True undo={mode!="undo-disabled"} API_doubles=True");
            return 0;
        }
        catch(Exception ex){Console.WriteLine(ex);foreach(var line in MelonLogger.Lines.TakeLast(12))Console.WriteLine(line);return 1;}
        finally{MelonLogger.BeforeMsg=null;mod.OnDisable();own.UnpatchAll(own.Id);foreign.UnpatchAll(foreign.Id);}
    }
}
