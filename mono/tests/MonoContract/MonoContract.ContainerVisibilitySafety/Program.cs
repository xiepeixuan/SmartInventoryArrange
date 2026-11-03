using SmartInventoryArrange;
using Il2Cpp;
using MelonLoader;
using UnityEngine;
using UnityEngine.EventSystems;
#if BASELINE
bool baseline=true;
#else
bool baseline=false;
#endif
int checks=0;var labels=new List<string>();void Check(bool value,string why){checks++;labels.Add(why);if(!value)throw new Exception(why);}
var mod=new SmartArrangeMonoMod();mod.Init(new());mod.OnEnable();var gui=SettingsRuntime.Gui!;
SettingsRuntime.SetBatch(true);SettingsRuntime.SetScope(ArrangeShortcutScope.AllOpen);gui.Model.TrySet(SettingsBinding.Arrange,new(KeyCode.R,true),out _);
GameGridInventory Grid(string name="item") {var grid=new GameGridInventory();grid.Add(new GameItem{identifier=name,Name=name,modifiedShape=GridShape.Rect(1,2,5,3),itemTypes=new(){"MATERIAL"}});return grid;}
void Reset(){if(SmartArrangeMod.Busy){SmartArrangeMod.Invalidate();MelonCoroutines.Drain();}OpenInventoryBatch.Clear();WindowsHandler.current=new();EventSystem.current=new();EmporiumEntry.Instance=null;ItemMouseDragHandler.current=null;GUIUtility.keyboardControl=0;gui.Close();SettingsRuntime.SetBatch(true);SettingsRuntime.SetScope(ArrangeShortcutScope.AllOpen);SettingsRuntime.SetShortcutPreserve(false);}
TreeNodeRender Render(GameGridInventory grid,TreeNodeRender parent){var node=grid.handler;node.element=grid;node.parent=parent;node.gameObject.parent=parent.gameObject;return node;}
PixelWindow Window(PixelElement content,string title="visible") {var w=new PixelWindow{Visible=true,childElement=content,titleString=title};w.handler.window=w;content.handler.element=content;content.handler.parent=w.handler;content.handler.gameObject.parent=w.handler.gameObject;WindowsHandler.current!.visibleWindows.Add(w);return w;}
void Key(){Input.Frame();gui.Update();Input.Frame(KeyCode.LeftControl,KeyCode.R);gui.Update();}
void Drain(){int limit=20;while(OpenInventoryBatch.PendingCount>0||SmartArrangeMod.Busy){OpenInventoryBatch.Tick();MelonCoroutines.Drain();if(--limit<0)throw new Exception("queue stalled");}}
GameObject Hit(object element,TreeNodeRender parent){var go=new GameObject();var node=go.AddComponent<TreeNodeRender>();node.element=element;node.parent=parent;go.parent=parent.gameObject;return go;}
void Aim(params GameObject[] hits){EventSystem.current!.Hits=hits.Select(h=>new RaycastResult{gameObject=h}).ToList();}
(PixelWindow Window,PixelElement Root,GameGridInventory Floor,GameGridInventory Backpack,GameGridInventory Hidden,GameSlotInventory Slot) Doctor()
{
 var root=new PixelElement();var floor=Grid("ground");var slot=new GameSlotInventory();root.children.Add(floor);root.children.Add(slot);
 var bag=new GameItem{identifier="backpack",Name="Backpack",itemTypes=new(){"BACKPACK"}};slot.children.Add(bag);
 var inside=Grid("uninstalled_module");inside.Owner=bag;inside.childItems[0].itemTypes=new(){"MODULE"};bag.children.Add(inside);
 var hidden=Grid("closed_bag");var nested=new GameItem{identifier="nested",Name="Nested"};inside.childItems[0].children.Add(nested);nested.children.Add(hidden);
 var w=Window(root,"地面");Render(floor,root.handler);slot.handler.element=slot;slot.handler.parent=root.handler;slot.handler.gameObject.parent=root.handler.gameObject;
 Render(inside,slot.handler); // Native inline backpack has NO visible content-window of its own.
 return(w,root,floor,inside,hidden,slot);
}
(PixelWindow Window,PixelElement Root,GameGridInventory Module,GameGridInventory Input,MachineryPanel ModulePanel,MachineryPanel InputPanel) Machine()
{
 var root=new PixelElement();var modules=Grid("installed_module");var input=Grid("ordinary_material");root.children.Add(modules);root.children.Add(input);
 var w=Window(root,"Machine");var mp=new MachineryPanel("module",modules);var ip=new MachineryPanel("input",input);
 mp.handler.parent=root.handler;mp.handler.gameObject.parent=root.handler.gameObject;ip.handler.parent=root.handler;ip.handler.gameObject.parent=root.handler.gameObject;
 Render(modules,mp.handler);Render(input,ip.handler);return(w,root,modules,input,mp,ip);
}
Reset();var doctor=Doctor();var machine=Machine();
var snapshot=OpenInventories.Snapshot();Check(snapshot.Any(t=>ReferenceEquals(t.Inventory,doctor.Floor)),"floor is discovered");
Check(snapshot.Any(t=>ReferenceEquals(t.Inventory,doctor.Backpack))!=baseline,"baseline misses / modified discovers rendered inline backpack");
Check(!snapshot.Any(t=>ReferenceEquals(t.Inventory,doctor.Hidden)),"closed nested contents never discovered");
Aim(Hit(doctor.Backpack.childItems[0],doctor.Backpack.handler));Check((HoveredInventory.Capture()==null)==baseline,"baseline mouse membership misses / modified accepts displayed backpack");
Key();Drain();Check(machine.Input.Validations==1,"ordinary machine input still arranged");
Check(machine.Module.Validations==(baseline?1:0),"baseline rearranges / modified skips machine module area");
Check(doctor.Backpack.Validations==(baseline?0:1),"baseline omits / modified arranges inline backpack via actual hotkey");
if(baseline){mod.OnDisable();Console.WriteLine($"CONTAINER_BASELINE checks={checks}/{checks} moduleAreaBugReproduced=True inlineBackpackBugReproduced=True nativeUiModel=True syntheticOnly=True exit=0");return;}
#if !BASELINE
// Same policy in both shortcut arrangement modes; names/labels do not decide roles.
foreach(bool preserve in new[]{false,true}){
 Reset();machine=Machine();machine.Window.titleString="普通背包";SettingsRuntime.SetShortcutPreserve(preserve);Key();Check(OpenInventoryBatch.PendingCount==1,"module area excluded before queue count in both modes");Drain();Check(machine.Module.Validations==0&&machine.Input.Validations==1,"module arrangement untouched; input still sorted");
}
Reset();machine=Machine();SettingsRuntime.SetScope(ArrangeShortcutScope.UnderMouse);Aim(Hit(machine.Module.childItems[0],machine.Module.handler));Key();Drain();Check(machine.Module.Validations==1,"explicit under-mouse module arrangement unchanged");
Reset();machine=Machine();SmartArrangeMod.Run(machine.Module);MelonCoroutines.Drain();Check(machine.Module.Validations==1,"direct/right-click module arrangement unchanged");
Reset();doctor=Doctor();SettingsRuntime.SetScope(ArrangeShortcutScope.UnderMouse);Aim(Hit(doctor.Backpack.childItems[0],doctor.Backpack.handler));
var captured=HoveredInventory.Capture();Check(ReferenceEquals(captured?.Inventory,doctor.Backpack)&&ReferenceEquals(captured?.Window,doctor.Window),"mouse resolves inline backpack to its actual displayed parent window");
Key();Check(OpenInventoryBatch.PendingCount==1,"mouse shortcut queues inline backpack");
Aim(Hit(doctor.Floor,doctor.Floor.handler));Drain();Check(doctor.Backpack.Validations==1&&doctor.Floor.Validations==0,"moving pointer does not retarget captured backpack");
// Render membership fast path must not rescan every display subtree at each native guard.
Reset();doctor=Doctor();Key();int scans=GameObject.DiscoveryCalls;Drain();Check(GameObject.DiscoveryCalls==scans,"execution eligibility uses exact active render ancestry without whole-window rescans");
// Hidden/closed/unregistered/rebound/disconnected targets are rejected before writing.
foreach(string change in new[]{"window-close","slot-hidden","grid-hidden","window-unregistered","root-rebound","render-detached","render-reused"}){
 Reset();doctor=Doctor();SettingsRuntime.SetScope(ArrangeShortcutScope.UnderMouse);Aim(Hit(doctor.Backpack.childItems[0],doctor.Backpack.handler));Key();OpenInventoryBatch.Tick();MelonCoroutines.Jobs.Single().MoveNext();
 switch(change){case "window-close":doctor.Window.Visible=false;break;case "slot-hidden":doctor.Slot.handler.gameObject.SetActive(false);break;case "grid-hidden":doctor.Backpack.handler.gameObject.SetActive(false);break;case "window-unregistered":WindowsHandler.current!.visibleWindows.Clear();break;case "root-rebound":doctor.Window.childElement=new PixelElement();break;case "render-detached":doctor.Backpack.handler.gameObject.parent=null;break;case "render-reused":doctor.Backpack.handler.element=Grid("replacement");break;}
 MelonCoroutines.Drain();Check(doctor.Backpack.Validations==0,"in-flight inline backpack invalidated: "+change);
}
Reset();doctor=Doctor();doctor.Slot.handler.gameObject.SetActive(false);Check(!OpenInventories.Snapshot().Any(t=>ReferenceEquals(t.Inventory,doctor.Backpack)),"inactive inline contents excluded");
Reset();doctor=Doctor();doctor.Backpack.handler.gameObject.parent=null;Check(!OpenInventories.Contains(doctor.Backpack),"logical parent chain alone cannot prove rendered backpack membership");
Reset();doctor=Doctor();Aim(new GameObject(),Hit(doctor.Backpack,doctor.Backpack.handler));SettingsRuntime.SetScope(ArrangeShortcutScope.UnderMouse);Key();Check(OpenInventoryBatch.PendingCount==0,"front overlay blocks inventory behind it");
Reset();doctor=Doctor();Aim(Hit(doctor.Window,doctor.Window.handler));SettingsRuntime.SetScope(ArrangeShortcutScope.UnderMouse);Key();Check(OpenInventoryBatch.PendingCount==0,"window chrome is not a backpack");
Reset();doctor=Doctor();Aim(Hit(doctor.Slot,doctor.Slot.handler));SettingsRuntime.SetScope(ArrangeShortcutScope.UnderMouse);Key();Check(OpenInventoryBatch.PendingCount==0,"slot icon does not select hidden child contents");
// A panel can become a module area after queueing: recheck at dispatch and before commit.
foreach(bool inflight in new[]{false,true}){
 Reset();machine=Machine();machine.Root.children.Remove(machine.Module);machine.Module.handler.gameObject.SetActive(false);Key();Check(OpenInventoryBatch.PendingCount==1,"one ordinary machine input queued");
 if(inflight){OpenInventoryBatch.Tick();MelonCoroutines.Jobs.Single().MoveNext();}
 machine.InputPanel.role="module";Drain();Check(machine.Input.Validations==0,"new module role rejected "+(inflight?"before commit":"at dispatch"));
}
Reset();machine=Machine();machine.ModulePanel.isHidden=true;Check(!OpenInventories.Snapshot().Any(t=>ReferenceEquals(t.Inventory,machine.Module)),"native panel hidden flag excludes content even before renderer updates");
// Native helper fallback for older layouts; never filter by contained module item types.
Reset();var legacyRoot=new PixelElement();var legacyModule=Grid("module");var legacyInput=Grid("input");var owner=new GameItem{identifier="legacy_machine",itemTypes=new(){"MACHINE"},ModuleGrid=legacyModule};legacyModule.Owner=owner;legacyInput.Owner=owner;legacyRoot.children.Add(legacyModule);legacyRoot.children.Add(legacyInput);var lw=Window(legacyRoot);Render(legacyModule,legacyRoot.handler);Render(legacyInput,legacyRoot.handler);
Check(BatchInventoryPolicy.IsMachineModuleArea(legacyModule)&&!BatchInventoryPolicy.IsMachineModuleArea(legacyInput),"native module identity fallback excludes only exact module grid");Key();Drain();Check(legacyModule.Validations==0&&legacyInput.Validations==1,"legacy layout module protection does not skip input");
owner.ModuleLookupThrows=true;Check(BatchInventoryPolicy.IsMachineModuleArea(legacyInput),"unknown custom machine query failure fails closed for that target");
Reset();doctor=Doctor();Check(!BatchInventoryPolicy.IsMachineModuleArea(doctor.Backpack),"uninstalled modules in a backpack do not classify its inventory as an installation area");
// Composite windows can expose several storage roots; child is not the complete list.
Reset();var first=Grid("first");var second=Grid("second");var compound=Window(new PixelElement());compound.CollectedRoots=new(){first,second};Render(first,compound.handler);Render(second,compound.handler);Check(OpenInventories.Snapshot().Count==2,"all collected storage roots are enumerated");
// Duplicate and cyclic presentation nodes cannot enqueue duplicates or loop forever.
WindowsHandler.current!.visibleWindows.Add(compound);compound.CollectedRoots.Add(first);Check(OpenInventories.Snapshot().Count==2,"duplicate windows and storage roots deduplicated");
Reset();var cycle=new PixelElement();cycle.children.Add(cycle);cycle.children.Add(Grid());Window(cycle);Check(OpenInventories.Snapshot().Count==1,"logical cycle terminates");
Reset();doctor=Doctor();var showcase=Grid("showcase");doctor.Root.children.Add(showcase);Render(showcase,doctor.Root.handler);EmporiumEntry.Instance=new(){showcaseElement=showcase};Key();Drain();Check(showcase.Validations==0&&doctor.Backpack.Validations==1,"existing showcase skip retained alongside backpack fix");
Reset();doctor=Doctor();Key();OpenInventoryBatch.Tick();MelonCoroutines.Jobs.Single().MoveNext();SettingsRuntime.SceneChanged();MelonCoroutines.Drain();Check(doctor.Floor.Validations==0&&doctor.Backpack.Validations==0&&OpenInventoryBatch.PendingCount==0,"scene change clears queue and rejects stale work");
#endif
mod.OnDisable();var output=args.Length>0?args[0]:".";Directory.CreateDirectory(output);File.WriteAllLines(Path.Combine(output,"container-visibility-checks.txt"),labels);
Console.WriteLine($"CONTAINER_VISIBILITY_SAFETY checks={checks}/{checks} nativeRoles=True batchOnly=True inlineBackpack=True exactVisibleWindow=True noClosedContents=True staleTargetsRejected=True noPerFrameScan=True algorithmUnchanged=True syntheticOnly=True exit=0");
