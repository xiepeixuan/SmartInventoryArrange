using System.Reflection;
using HarmonyLib;
using Il2Cpp;
using MelonLoader;
using SmartInventoryArrange;
using SmartInventoryArrange.Core;
using UnityEngine;

public static class UndoSafetyChecks
{
    public static int Run()
    {
        try
        {
            int checks=0;void Check(bool yes,string label){checks++;if(!yes)throw new Exception(label);}
            var mod=new SmartArrangeMonoMod();mod.Init(new());mod.OnEnable();
            var harmony=new Harmony("codex.sia.unified-undo.contract");
            foreach(var type in new[]{typeof(NativeArrangeUndoCapture),typeof(UnifiedMayUndoPatch),typeof(UnifiedCanUndoPatch),typeof(UnifiedUndoPatch),typeof(ContextTriggerPatch)})harmony.CreateClassProcessor(type).Patch();
            int serial=0;
            GameGridInventory Inventory(int count=3)
            {
                var inv=new GameGridInventory(16,10);
                for(int k=0;k<count;k++)inv.Add(new GameItem{identifier="test",uniqueId=++serial,itemTypes=new(){"MATERIAL"},modifiedShape=GridShape.Rect(1,1,5+k,5)});
                return inv;
            }
            string Pose(GameGridInventory inv)=>string.Join("|",inv.childItems.Select(i=>i.uniqueId+":"+UndoInventory.Geometry(i.modifiedShape)));
            void Commit(GameGridInventory inv,int y=0,ArrangeUndo.Group? group=null,bool preserve=false)
            {
                var tx=InventoryTransaction.Capture(inv,preserve);
                int n=0;
                var candidate=tx.OriginalPlacements.Select(p=>p with{X=n++,Y=y}).ToArray();
                Check(Native34Solver.ValidateLayout(tx.Problem,candidate),"manual candidate uses unchanged hard validator");
                tx.Apply(candidate);ArrangeUndo.Remember(tx.CreateUndo(),group);
            }
            void Undo(GameGridInventory inv)
            {Check(InventorySortHelper.MayUndo(inv)&&InventorySortHelper.CanUndo(inv),"native undo capability routes journal");Check(InventorySortHelper.Undo(inv),"undo accepted");MelonCoroutines.Drain();Check(!ArrangeUndo.Running,"undo ownership released");}
            void Reset(){ArrangeUndo.Clear();OpenInventoryBatch.Clear();InventorySortHelper.SortCallback=null;NativeSmartMenu.Restore();MelonLogger.Lines.Clear();}
            try
            {
                // Native and mod sort producers alternate. No old native snapshot
                // reappears after the single-step record has been consumed.
                foreach(bool nativeFirst in new[]{false,true})
                {
                    Reset();var inv=Inventory();string initial=Pose(inv);
                    if(nativeFirst)Check(InventorySortHelper.Sort(inv,true,false),"native first sort succeeds");else Commit(inv);
                    string intermediate=Pose(inv);
                    if(nativeFirst)Commit(inv,2);else
                    {InventorySortHelper.SortCallback=i=>{int x=0;foreach(var item in i.childItems)item.modifiedShape=new GridShapeBuilder(item.modifiedShape).SetPosition(x++,2).Build();};Check(InventorySortHelper.Sort(inv,true,false),"native later sort succeeds");}
                    Undo(inv);Check(Pose(inv)==intermediate&&Pose(inv)!=initial,"undo restores most recent producer, not two operations ago");
                    Check(!InventorySortHelper.CanUndo(inv)&&!InventorySortHelper.Undo(inv),"single-step consumed; no stale vanilla fallback");
                }
                Reset();var nativeOnly=Inventory();string nativeBefore=Pose(nativeOnly);Check(InventorySortHelper.Sort(nativeOnly,true,false),"native sort monitored");Undo(nativeOnly);Check(Pose(nativeOnly)==nativeBefore,"native layout restored through same validated transaction");

                // Actual unchanged SmartArrangeMod.Run integration, both modes.
                foreach(bool preserve in new[]{false,true})
                {
                    Reset();var inv=Inventory();if(preserve){inv.childItems[0].identifier="powerblock";}
                    string original=Pose(inv);SmartArrangeMod.Run(inv,preserve);MelonCoroutines.Drain();
                    Check(!SmartArrangeMod.Busy&&Pose(inv)!=original,"actual mod controller applies and releases busy");
                    Undo(inv);Check(Pose(inv)==original,"actual mod controller publishes undo only on success");
                }

                Reset();SettingsRuntime.SetBatch(true);SettingsRuntime.SetScope(ArrangeShortcutScope.AllOpen);WindowsHandler.current=new();
                var batchA=Inventory();var batchB=Inventory();var batchEmpty=new GameGridInventory();
                string batchOriginalA=Pose(batchA),batchOriginalB=Pose(batchB);
                foreach(var inv in new[]{batchA,batchB,batchEmpty})WindowsHandler.current.visibleWindows.Add(new PixelWindow{Visible=true,childElement=inv});
                OpenInventoryBatch.Start();
                while(OpenInventoryBatch.PendingCount>0){OpenInventoryBatch.Tick();MelonCoroutines.Drain();}
                Check(Pose(batchA)!=batchOriginalA&&Pose(batchB)!=batchOriginalB,"real all-open queue arranges both targets");
                Undo(batchB);Check(Pose(batchA)==batchOriginalA&&Pose(batchB)==batchOriginalB,"real queue stores a single undo group, empty target excluded");
                WindowsHandler.current=new();SettingsRuntime.SetBatch(false);

                Reset();var first=Inventory();var second=Inventory();string f=Pose(first),s=Pose(second);var batch=new ArrangeUndo.Group();
                Commit(first,0,batch);Commit(second,1,batch);Undo(first);
                Check(Pose(first)==f&&Pose(second)==s,"right-click one member restores whole recorded batch");
                Check(!InventorySortHelper.CanUndo(second),"batch consumed on every member");

                Reset();first=Inventory();second=Inventory();f=Pose(first);s=Pose(second);batch=new();Commit(first,0,batch);Commit(second,1,batch);
                string sortedFirst=Pose(first),sortedSecond=Pose(second);second.childItems[0].modifiedShape=new GridShapeBuilder(second.childItems[0].modifiedShape).SetPosition(12,8).Build();string movedSecond=Pose(second);
                Check(ArrangeUndo.StartLatest(),"stale batch accepted for prevalidation");MelonCoroutines.Drain();
                Check(Pose(first)==sortedFirst&&Pose(second)==movedSecond,"one stale member blocks entire batch without partial restore");
                Check(MelonLogger.Lines.Any(l=>l.Contains("SIA_SORT_ERROR BEGIN")&&l.Contains("source=undo")&&l.Contains("rollback=not-attempted")),"undo rejects with full searchable error block");

                // Slot refusal after staging triggers recovery of ALL containers.
                Reset();first=Inventory();second=Inventory();batch=new();Commit(first,0,batch);Commit(second,1,batch);f=Pose(first);s=Pose(second);second.RejectSlot=true;
                Check(ArrangeUndo.StartLatest(),"batch rollback test started");MelonCoroutines.Drain();
                Check(Pose(first)==f&&Pose(second)==s,"staged failure restores every pre-undo layout");
                Check(MelonLogger.Lines.Any(l=>l.Contains("rollback=restored-verified")),"recovery status written in error block");

                // Per-container latest record and global latest do not create a
                // multi-level undo stack. Overlap invalidates the whole old group.
                Reset();first=Inventory();second=Inventory();batch=new();Commit(first,0,batch);Commit(second,1,batch);f=Pose(first);s=Pose(second);
                InventorySortHelper.SortCallback=i=>{int x=0;foreach(var item in i.childItems)item.modifiedShape=new GridShapeBuilder(item.modifiedShape).SetPosition(x++,3).Build();};
                Check(InventorySortHelper.Sort(first,true,false),"native supersedes one member");
                Check(!InventorySortHelper.CanUndo(second),"old grouped operation cannot partially reappear");Undo(first);
                Check(Pose(first)==f&&Pose(second)==s&&!ArrangeUndo.StartLatest(),"latest undo does not also undo old batch");

                // No-op/failed attempts do not overwrite a valid record.
                Reset();var noOp=Inventory();f=Pose(noOp);Commit(noOp);var beforeNoOp=UndoInventory.Capture(noOp);
                ArrangeUndo.Remember(UndoInventory.Finish(noOp,beforeNoOp));
                InventorySortHelper.SortCallback=_=>{};Check(InventorySortHelper.Sort(noOp,true,false),"native no-change attempt");Undo(noOp);Check(Pose(noOp)==f,"no-change attempt leaves last effective record");

                foreach(string mutation in new[]{"count","removed","added","pose","rotation","flip","shape","pinned","removeLocked","types","container","eligibility"})
                {
                    Reset();var inv=Inventory();Commit(inv);var item=inv.childItems[0];
                    switch(mutation)
                    {
                        case "count":item.unitCount++;break;
                        case "removed":inv.childItems.Remove(item);break;
                        case "added":inv.Add(new GameItem{identifier="new",uniqueId=++serial,modifiedShape=GridShape.Rect(1,1,14,8)});break;
                        case "pose":item.modifiedShape.minX++;break;
                        case "rotation":item.modifiedShape.orientation=1;break;
                        case "flip":item.modifiedShape.flipped=true;break;
                        case "shape":item.modifiedShape.BaseWidth=2;break;
                        case "pinned":item.Pinned=true;break;
                        case "removeLocked":item.Removable=false;break;
                        case "types":item.itemTypes.Add("CHANGED");break;
                        case "container":inv.inventoryShape.Disabled.Add((15,9));break;
                        case "eligibility":inv.CanSort=false;break;
                    }
                    f=Pose(inv);Check(ArrangeUndo.StartLatest(),"start guard case "+mutation);MelonCoroutines.Drain();
                    Check(Pose(inv)==f&&!InventorySortHelper.CanUndo(inv),"stale "+mutation+" cannot restore or resurrect native undo");
                }

                // Progressing item state is not rewound to sort-time values.
                foreach(string stateKey in new[]{"CONTAINER_TEMP_TAG","power_source_item_energy","DURABILITY_TAG"})
                {
                    Reset();var inv=Inventory();var item=inv.childItems[0];item.state.dict[stateKey]=new(){identifier=stateKey,valueInt=100,valueDouble=300};f=Pose(inv);Commit(inv);
                    item.state.dict[stateKey].valueInt=55;item.state.dict[stateKey].valueDouble=325;
                    Undo(inv);Check(Pose(inv)==f&&item.state.dict[stateKey].valueInt==55&&item.state.dict[stateKey].valueDouble==325,"current state retained "+stateKey);
                }
                Reset();var callback=Inventory();Commit(callback);f=Pose(callback);callback.childItems[0].state.dict["charge"]=new(){identifier="charge",valueInt=10};
                callback.OnSlotCheck=()=>{callback.OnSlotCheck=null;callback.childItems[0].state.dict["charge"].valueInt=9;};
                Check(ArrangeUndo.StartLatest(),"callback state-drift test starts");MelonCoroutines.Drain();
                Check(Pose(callback)==f&&callback.childItems[0].state.dict["charge"].valueInt==9,"undo rollback never writes stale state even if native callback mutates it");
                Check(MelonLogger.Lines.Any(l=>l.Contains("rollback=failed")&&l.Contains("native callback state differs")),"state-divergent recovery is reported, not falsely called fully restored");
                // Preserve exact native padded origin, flip and current state.
                Reset();var sparse=new GameGridInventory(10,8);var fish=new GameItem{identifier="fish",uniqueId=++serial,modifiedShape=new(){BaseWidth=3,BaseHeight=2,DefaultCells=new[]{(0,1),(1,1),(2,1)},minX=4,minY=3,flipped=true}};sparse.Add(fish);f=Pose(sparse);
                Commit(sparse);Undo(sparse);Check(Pose(sparse)==f,"transparent-edge native shape restored exactly");

                // Right-click native-disabled menus still expose the same undo.
                foreach(bool disabled in new[]{false,true})foreach(bool preserveMenu in new[]{false,true})foreach(bool onTop in new[]{false,true})
                {
                    Reset();var inv=Inventory();f=Pose(inv);Commit(inv);EmporiumOption.Disabled=disabled;SettingsRuntime.SetPreserve(preserveMenu);SettingsRuntime.SetMenuTop(onTop);
                    var owner=new ItemContextHandler{currentInventory=inv};NativeSmartMenu.Open(owner);var grid=(GridPixelElement)owner.sortWindow.childElement!;
                    Check(grid.Children.Values.Count(v=>ReferenceEquals(v,owner.buttonSortUndo))==1,"one undo row in every option combination");
                    if(disabled)Check(!grid.Children.Values.Contains(owner.buttonSortBigStart),"disabled menu hides native sorter, not undo");
                    owner.TriggerButton(owner.buttonSortUndo);MelonCoroutines.Drain();Check(Pose(inv)==f,"same native undo row dispatches mod undo");
                }
                Reset();EmporiumOption.Disabled=false;SettingsRuntime.SetPreserve(true);SettingsRuntime.SetMenuTop(false);

                // New persisted binding and F6 controls obey existing capture and
                // focus rules; it never borrows the arrangement scope on undo.
                var gui=SettingsRuntime.Gui!;var config=ModHelper.GetConfig("smart_inventory_arrange");
                Check(!gui.Model.Undo.Bound&&config.Entries.ContainsKey("UndoArrangeHotkey"),"new undo key defaults unbound");
                Check(!UnifiedSettingsGui.ActionEnabled(SettingsAction.UndoModify),"master switch disables new child row");
                SettingsRuntime.SetBatch(true);gui.Model.TrySet(SettingsBinding.Arrange,new(KeyCode.A),out _);
                Check(!gui.Model.TrySet(SettingsBinding.Undo,new(KeyCode.F6),out _)&&!gui.Model.TrySet(SettingsBinding.Undo,new(KeyCode.A),out _),"undo conflicts rejected with both existing keys");
                Check(gui.Model.TrySet(SettingsBinding.Undo,new(KeyCode.R,true),out _),"undo accepts modifier combination");
                Check(!gui.Model.TrySet(SettingsBinding.Open,new(KeyCode.R,true),out _)&&!gui.Model.TrySet(SettingsBinding.Arrange,new(KeyCode.R,true),out _),"existing keys also reject undo conflict");
                first=Inventory();second=Inventory();f=Pose(first);s=Pose(second);batch=new();Commit(first,0,batch);Commit(second,1,batch);
                SettingsRuntime.SetScope(ArrangeShortcutScope.UnderMouse);gui.Close();Input.Frame(KeyCode.LeftControl,KeyCode.R);gui.Update();MelonCoroutines.Drain();
                Check(Pose(first)==f&&Pose(second)==s,"undo hotkey uses recorded batch even after scope setting changes");
                gui.Model.IsOpen=true;gui.Activate(SettingsAction.UndoModify);Input.Frame();gui.Update();Input.Frame(KeyCode.LeftControl,KeyCode.B);gui.Update();
                Check(config.Saved["UndoArrangeHotkey"]=="Ctrl+B","new binding persisted via existing config");
                Input.Frame();gui.Update();gui.Activate(SettingsAction.UndoClear);Check(!gui.Model.Undo.Bound&&config.Saved["UndoArrangeHotkey"]=="None","clear persists unbound");
                foreach(var locale in new[]{"zh-Hans","en","ru"})
                {
                    LocHelper.Code=locale;GameLanguage.Reset();GameLanguage.Refresh();GUI.Texts.Clear();GUI.Operations.Clear();gui.Draw();
                    Check(GUI.Texts.Contains(locale=="zh-Hans"?"撤销整理快捷键":locale=="ru"?"Клавиша отмены":"Undo arrange hotkey"),"undo row localized "+locale);
                    string output=Path.GetDirectoryName(Environment.GetEnvironmentVariable("SIA_MONO_TEST_OUTPUT"))!;
                    File.WriteAllText(Path.Combine(output,"undo-draw-"+locale+".json"),Newtonsoft.Json.JsonConvert.SerializeObject(GUI.Operations));
                }
                gui.Activate(SettingsAction.Defaults);Check(!gui.Model.Undo.Bound&&!SettingsRuntime.ArrangeHotkeyEnabled,"reset keeps previous defaults, new undo unbound");gui.Close();

                // Native and mod mutations are blocked while undo owns commit.
                Reset();var busy=Inventory();Commit(busy);Check(ArrangeUndo.StartLatest(),"ownership acquired");
                Check(!InventorySortHelper.Sort(busy,true,false),"native sorter blocked during undo");SmartArrangeMod.Run(busy);Check(!SmartArrangeMod.Busy,"mod sorter blocked during undo");MelonCoroutines.Drain();
                Reset();var reentrant=Inventory();InventorySortHelper.SortCallback=inv=>{SmartArrangeMod.Run(inv);Check(!SmartArrangeMod.Busy&&!ArrangeUndo.StartLatest(),"native callback cannot start concurrent mod action");throw new InvalidOperationException("injected native sorter failure");};
                bool threw=false;try{InventorySortHelper.Sort(reentrant,true,false);}catch(InvalidOperationException){threw=true;}
                Check(threw&&!ArrangeUndo.NativeSorting,"native exception releases native sort owner");

                Reset();var scene=Inventory();Commit(scene);SettingsRuntime.SceneChanged();Check(!InventorySortHelper.CanUndo(scene)&&!ArrangeUndo.StartLatest(),"scene/read-load clears journal and stale native history");
                for(int k=0;k<20;k++){var inv=Inventory(1);Commit(inv);}
                Check(ArrangeUndo.RetainedItems<=16,"retention bounded to 16 groups without retaining entire transactions");
                var performance=new List<object>();
                foreach(int count in new[]{35,300,600})
                {
                    var inv=new GameGridInventory(40,20);
                    for(int k=0;k<count;k++)inv.Add(new GameItem{identifier="perf",uniqueId=++serial,itemTypes=new(){"MATERIAL"},modifiedShape=GridShape.Rect(1,1,k%40,k/40)});
                    var poses=UndoInventory.Capture(inv);
                    inv.childItems[0].modifiedShape.minY=19;
                    for(int warm=0;warm<8;warm++)_ = UndoInventory.Finish(inv,poses);
                    var samples=new List<double>();
                    for(int k=0;k<25;k++){var watch=System.Diagnostics.Stopwatch.StartNew();_ = UndoInventory.Finish(inv,poses);watch.Stop();samples.Add(watch.Elapsed.TotalMilliseconds);}
                    samples.Sort();
                    var retained=UndoInventory.Finish(inv,poses)!;
                    // Mono's GC.GetTotalMemory delta includes unrelated collection
                    // and can be negative. Count retained payload instead of
                    // presenting that noisy heap delta as actual snapshot bytes.
                    long maskCells=retained.Before.Concat(retained.After).Sum(e=>(long)e.Shape.width*e.Shape.height);
                    long textBytes=retained.Before.Concat(retained.After).Sum(e=>2L*(e.Geometry.Length+e.Types.Length));
                    performance.Add(new{items=count,grid="40x20",medianSnapshotMs=samples[12],p95SnapshotMs=samples[23],retainedMaskCells=maskCells,geometryAndTypeUtf16Bytes=textBytes,retainedFullGameStates=0,heapBytesNotMeasured=true,syntheticOnly=true,gameFpsMeasured=false});
                }
                File.WriteAllText(Path.Combine(Path.GetDirectoryName(Environment.GetEnvironmentVariable("SIA_MONO_TEST_OUTPUT"))!,"undo-performance.json"),Newtonsoft.Json.JsonConvert.SerializeObject(performance));
                mod.OnDisable();Check(ArrangeUndo.RetainedItems==0,"disable drops all retained snapshots");
                Console.WriteLine($"UNDO_SAFETY checks={checks}/{checks} nativeAndModOrdering=True batchAtomic=True staleRejected=True stateNotRewound=True nativeSlots=True rollback=True hotkeyThreeLanguages=True retentionBounded=True realHarmonyDoubles=True UnityGameLaunched=False exit=0");
                return 0;
            }
            finally{InventorySortHelper.SortCallback=null;harmony.UnpatchAll(harmony.Id);mod.OnDisable();}
        }
        catch(Exception ex){Console.WriteLine(ex);return 1;}
    }
}
