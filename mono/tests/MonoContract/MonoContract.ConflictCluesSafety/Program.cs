using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Il2Cpp;
using MelonLoader;
using SiaConflictFixture;
using SmartInventoryArrange;
using UnityEngine;

internal static class AllocationGate
{
    [MethodImpl(MethodImplOptions.InternalCall)] internal static extern long Start();
    [MethodImpl(MethodImplOptions.InternalCall)] internal static extern long Stop();
}
public static class Program { public static int Run()=>ConflictCluesChecks.Run(); }

public static class ConflictCluesChecks
{
    private static int _checks;
    private static void Check(bool condition,string message)
    { _checks++;if(!condition)throw new InvalidOperationException(message); }

    public static int Run()
    {
        if(Environment.GetEnvironmentVariable("SIA_FRUIT_QUALITY")=="1")return FruitAndExpansionChecks.Run();
        var mod=new SmartArrangeMonoMod();
        var own=new Harmony("sia.fixture.observer");
        var foreign=new Harmony("foreign.fixture.mapped");
        var peers=new Harmony("foreign.fixture.reference-only");
        var tab=AccessTools.DeclaredMethod(typeof(MachineryTabs),nameof(MachineryTabs.Select));
        var getTab=AccessTools.DeclaredMethod(typeof(MachineryTabs),nameof(MachineryTabs.GetTabInventory),new[]{typeof(int)});
        var sort=AccessTools.DeclaredMethod(typeof(InventorySortHelper),nameof(InventorySortHelper.Sort));
        var accept=AccessTools.DeclaredMethod(typeof(SlotMarker),nameof(SlotMarker.TryAcceptOnce));
        var grid=new GameGridInventory(8,5);
        var tabs=new MachineryTabs();
        tabs.Tabs.Add(grid);tabs.Tabs.Add(new GameGridInventory(8,5));
        try
        {
            NativeIdentity.Initialize();
            WindowsHandler.current=new();
            mod.Init(new());mod.OnEnable();
            Application.version=StartupCompatibility.TestedGameVersion;
            Event.current=new(){type=EventType.Repaint};
            var gui=SettingsRuntime.Gui!;
            var guardOpen=SettingsRuntime.Gui!.Model;
            Check(RuntimeConflictEvidence.Snapshot.Length==0,"fresh session starts quiet");
            long bare=Allocated();
            own.CreateClassProcessor(typeof(RuntimeConflictWatch)).Patch();
            foreach(var type in new[]{typeof(PageRouteNativeSlot),typeof(NativeInsertUndoCapture),typeof(ContextSortOpenPatch),
                typeof(ContextTriggerPatch),typeof(NativeArrangeUndoCapture)})
                own.CreateClassProcessor(type).Patch();
            Check(Harmony.GetPatchInfo(tab)?.Prefixes.Any(x=>x.owner==own.Id)==true,"tab selects are observed via Harmony");
            foreach(var target in new[]{sort,accept,AccessTools.DeclaredMethod(typeof(GameItem),nameof(GameItem.TryFindOneValidInventorySlot)),
                AccessTools.DeclaredMethod(typeof(ItemContextHandler),"TriggerButton"),AccessTools.DeclaredMethod(typeof(ItemContextHandler),"TryOpenSortMenu")})
                Check(Harmony.GetPatchInfo(target)?.Prefixes.Any(x=>x.owner==own.Id&&x.PatchMethod.Name=="ObserveSkip")==true,
                      "per-invocation observer actually bound: "+target.Name);
            long warm=Allocated();
            AllocationGate.Start();var probe=new byte[131072];probe[51]=12;GC.KeepAlive(probe);
            long controlDelta=AllocationGate.Stop();

            Check(controlDelta>=131072,"allocation counter detects a known allocation: "+controlDelta);
            Check(warm==bare,"normal tab/frame path has no extra steady-state allocation: "+bare+" → "+warm);
            Console.WriteLine($"CONFLICT_ALLOCATION PASS calls=200000 baselineBytes={bare} observedBytes={warm} positiveControlBytes={controlDelta}");

            for(int i=0;i<3;i++)tabs.Select(i%2);
            SortErrorRecord.External("fixture-my-only-exception",new InvalidOperationException("no stack frame"));
            Check(!StartupCompatibility.HasDiagnostics&&ClueLogs()==0,"no signal from ordinary input, startup or SIA-only error");
            guardOpen.IsOpen=true;GUI.Texts.Clear();gui.Draw();
            Check(!GUI.Texts.Contains("Compatibility")&&!UnifiedSettingsGui.ActionEnabled(SettingsAction.CopyDiagnostics),"F6 has no empty compatibility block");
            gui.Close();

            var loaded=new LoadedMod{Assembly=typeof(ForeignPatch).Assembly,WorkshopId=4711002345UL,
                Manifest=new(){ID="fixture.stock.tabs",Name="Fixture Warehouse Tabs"}};
            ModLoader.LoadedMods.Add(loaded);

            // A higher-priority bool prefix that lets the original run and a
            // shared postfix do not produce evidence.
            foreign.Patch(sort,prefix:new HarmonyMethod(typeof(ForeignPatch),nameof(ForeignPatch.Allow)){priority=Priority.First});
            peers.Patch(tab,postfix:new HarmonyMethod(typeof(ForeignPatch),nameof(ForeignPatch.SharedOnly)));
            tabs.Select(1);
            Check(tabs.selected==1&&!StartupCompatibility.HasDiagnostics,"mere sharing stays silent");
            ArrangeUndo.NativeSorting=true;
            Check(!InventorySortHelper.Sort(grid,true,false)&&RuntimeConflictEvidence.Snapshot.Length==0,
                "our own intentional skip is not attributed to a foreign allow-prefix");
            ArrangeUndo.NativeSorting=false;

            // This foreign prefix runs before SIA even though its numeric
            // priority is lower. Tests use the real Harmony dependency sorter.
            foreign.Patch(sort,prefix:new HarmonyMethod(typeof(ForeignPatch),nameof(ForeignPatch.Skip)){
                priority=Priority.Normal-1,before=new[]{own.Id}});
            Check(!InventorySortHelper.Sort(grid,true,false),"foreign skip remains in charge");
            var gateClue=RuntimeConflictEvidence.Snapshot.Single();
            Check(gateClue.Kind==ConflictEvidenceKind.SkippedOriginal&&gateClue.Owner==foreign.Id&&
                  gateClue.Operation.Contains("InventorySortHelper.Sort")&&gateClue.ModId==loaded.Manifest.ID&&
                  gateClue.WorkshopId==loaded.WorkshopId&&gateClue.AssemblyName=="SiaConflictFixture.Foreign"&&
                  gateClue.Prefixes.Contains("ForeignPatch.Allow")&&gateClue.Prefixes.Contains("ForeignPatch.Skip"),
                  "actual order (including HarmonyBefore), owner, assembly and loaded Workshop ID");

            foreign.Patch(tab,prefix:new HarmonyMethod(typeof(ForeignPatch),nameof(ForeignPatch.Skip)){priority=Priority.First});
            tabs.Select(0);tabs.Select(0);
            Check(tabs.selected==1&&RuntimeConflictEvidence.Snapshot.Count(c=>c.Operation.StartsWith("Il2Cpp.MachineryTabs.Select"))==1,
                "a skipped tab selection is detected only once; no replacement selection");
            Check(ClueLogs()==2,"each skipped operation emits one diagnostic");
            for(int i=0;i<100;i++)tabs.Select(0);
            AllocationGate.Start();
            for(int i=0;i<100000;i++)tabs.Select(0);
            long repeatedSkip=AllocationGate.Stop();
            Check(repeatedSkip==0,"observed original skip reuses the session deduplication record: "+repeatedSkip);
            Console.WriteLine($"CONFLICT_ALLOC_REPEATED_SKIP PASS calls=100000 bytes={repeatedSkip}");

            // Skipping later than our own guard is not an earlier takeover.
            foreign.Patch(accept,prefix:new HarmonyMethod(typeof(ForeignPatch),nameof(ForeignPatch.Skip)){
                priority=Priority.Normal-1,after=new[]{own.Id}});
            var slot=new SlotMarker();
            Check(slot.TryAcceptOnce()==0&&RuntimeConflictEvidence.Snapshot.Length==2,"later prefix not attributed as an earlier one");
            foreign.Unpatch(accept,HarmonyPatchType.Prefix,foreign.Id);
            foreign.Patch(accept,prefix:new HarmonyMethod(typeof(ForeignPatch),nameof(ForeignPatch.Skip)){priority=Priority.First});
            Check(slot.TryAcceptOnce()==0&&RuntimeConflictEvidence.Snapshot.Any(c=>c.Operation.Contains("SlotMarker.TryAcceptOnce")),"earlier accept prefix shows cue, no mutation");

            // GetSortedPatchMethods can invoke factories. The diagnostic must
            // not invoke a foreign factory (Harmony itself invokes it to patch).
            foreign.Patch(getTab,prefix:new HarmonyMethod(typeof(ForeignPatch),nameof(ForeignPatch.Factory)){priority=Priority.First});
            int factoryCalls=ForeignPatch.FactoryCalls;
            Check(tabs.GetTabInventory(0)==null&&ForeignPatch.FactoryCalls==factoryCalls,"evidence inspection never executes a prefix factory");
            Check(RuntimeConflictEvidence.Snapshot.Length==3,"factory-only unknown ordering is not attributed");

            var find=AccessTools.DeclaredMethod(typeof(InventorySortHelper),nameof(InventorySortHelper.CanSort));
            foreign.Patch(find,prefix:new HarmonyMethod(typeof(ForeignPatch),nameof(ForeignPatch.Throw)){priority=Priority.First});
            for(int i=0;i<2;i++)RecordError("fixture-sort-validation");
            var errorClues=RuntimeConflictEvidence.Snapshot.Where(c=>c.Kind==ConflictEvidenceKind.ExceptionFrame).ToArray();
            Check(errorClues.Length==1&&errorClues[0].ModId==loaded.Manifest.ID&&errorClues[0].Frame.Contains("ForeignPatch.Throw")&&
                  errorClues[0].ExceptionType=="InvalidOperationException","thrown foreign prefix name taken from a real external stack frame");
            Check(StartupCompatibility.Diagnostics.Count==0&&StartupCompatibility.Available(CompatFeature.Scheduling)&&
                  StartupCompatibility.Available(CompatFeature.ContentRouting),"runtime evidence never disables a feature");
            ModLoader.LoadedMods.Remove(loaded);
            RecordError("fixture-unmapped");
            Check(RuntimeConflictEvidence.Snapshot.Any(c=>c.Operation=="fixture-unmapped"&&c.AssemblyName=="SiaConflictFixture.Foreign"&&
                  c.ModId.Length==0&&c.WorkshopId==0&&c.Summary.En.Contains("SiaConflictFixture.Foreign")),
                  "unmapped assembly shown without inventing a mod name or workshop id");

            foreach(var (language,heading,prefix,reference) in new[]{
                ("zh-Hans","兼容性","可能相关的模组","仅供参考"),
                ("en","Compatibility","Possibly related mod","for reference only"),
                ("ru","Совместимость","Возможно связанный мод","только для справки")})
            {
                LocHelper.Code=language;GameLanguage.Refresh();guardOpen.IsOpen=true;
                GUI.Texts.Clear();gui.Draw();
                Check(GUI.Texts.Contains(heading)&&GUI.Texts.Any(t=>t.Contains(prefix)&&t.Contains("Fixture Warehouse Tabs"))&&
                    GUI.Texts.All(t=>!t.Contains(peers.Id)&&!t.Contains(reference)),language+" visible evidence but only copy shared-target notes");
                gui.Activate(SettingsAction.CopyDiagnostics);
                string text=GUIUtility.systemCopyBuffer;
                Check(text.Contains(prefix)&&text.Contains("workshopId=4711002345")&&text.Contains("SiaConflictFixture.Foreign")&&
                    text.Contains("ExceptionFrame")&&text.Contains("fixture-sort-validation")&&text.Contains("prefixOwner="+foreign.Id)&&
                    text.Contains(reference)&&text.Contains(peers.Id)&&text.Contains(StartupCompatibility.TestedGameVersion),language+" copy includes exact evidence");
                gui.Close();
            }
            Check(ClueLogs()==5,"two repeated errors and tab drops did not emit duplicate clues");
            Console.WriteLine($"CONFLICT_CLUES PASS checks={_checks} evidence={RuntimeConflictEvidence.Snapshot.Length} languages=3 disable=False UnityGameLaunched=False");
            return 0;
        }
        catch(Exception ex){Console.WriteLine(ex);foreach(var line in MelonLogger.Lines.TakeLast(15))Console.WriteLine(line);return 1;}
        finally
        {
            ArrangeUndo.NativeSorting=false;
            mod.OnDisable();own.UnpatchAll(own.Id);foreign.UnpatchAll(foreign.Id);peers.UnpatchAll(peers.Id);
        }

        int ClueLogs()=>MelonLogger.Lines.Count(x=>x.StartsWith("SIA_COMPAT_CLUE",StringComparison.Ordinal));
        long Allocated()
        {
            for(int n=0;n<2000;n++){tabs.Select(n&1);tabs.GetTabInventory(n&1);}
            AllocationGate.Start();
            for(int n=0;n<100000;n++){tabs.Select(n&1);tabs.GetTabInventory(n&1);}
            return AllocationGate.Stop();
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        void RecordError(string stage)
        {
            try{InventorySortHelper.CanSort(grid);}
            catch(Exception ex){SortErrorRecord.External(stage,ex,true);}
        }
    }
}
