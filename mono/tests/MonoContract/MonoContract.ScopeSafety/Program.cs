using Il2Cpp;
using MelonLoader;
using SmartInventoryArrange;
using UnityEngine;
using UnityEngine.EventSystems;

int checks=0;var names=new List<string>();
void Check(bool v,string name){checks++;names.Add(name);if(!v)throw new Exception(name);}
var mod=new SmartArrangeMonoMod();mod.Init(new());mod.OnEnable();var config=ModHelper.GetConfig("smart_inventory_arrange");var gui=SettingsRuntime.Gui!;
Check(SettingsRuntime.ShortcutScope==ArrangeShortcutScope.AllOpen,"missing old preference preserves all-open behavior");
Check(!SettingsRuntime.ArrangeHotkeyEnabled&&!gui.Model.Arrange.Bound,"old enable/key defaults unchanged");
mod.OnDisable();config.Saved["ArrangeHotkeyEnabled"]="True";config.Saved["ArrangeOpenContainersHotkey"]="Ctrl+R";config.Saved.Remove("ArrangeShortcutScope");config.Entries.Clear();mod.Init(new());mod.OnEnable();gui=SettingsRuntime.Gui!;
Check(SettingsRuntime.ShortcutScope==ArrangeShortcutScope.AllOpen&&SettingsRuntime.ArrangeHotkeyEnabled&&gui.Model.Arrange==new SettingsHotkey(KeyCode.R,true),"existing enabled shortcut migrates unchanged when scope is absent");
SettingsRuntime.SetNotifications(true);
SettingsRuntime.SetBatch(false);
((ConfigEntry<string>)config.Entries["ArrangeShortcutScope"]).Value="BadValue";
Check(SettingsRuntime.ShortcutScope==ArrangeShortcutScope.AllOpen,"unknown preference falls back to all-open");
SettingsRuntime.SetScope(ArrangeShortcutScope.AllOpen);Check(config.Saved["ArrangeShortcutScope"]=="AllOpen","stable serialized default");
void Click(SettingsAction action)
{
 var r=UnifiedSettingsGui.Bounds(action);Input.mousePosition=new(r.x+r.width/2,Screen.height-r.y-r.height/2);
 Input.Frame();Input.MouseDown=true;gui.Update();Input.Frame();Input.MouseUp=true;gui.Update();
}
SettingsRuntime.SetBatch(true);gui.Model.IsOpen=true;Click(SettingsAction.ScopeMouse);
Check(SettingsRuntime.ShortcutScope==ArrangeShortcutScope.UnderMouse&&config.Saved["ArrangeShortcutScope"]=="UnderMouse","single-choice pointer action saves UnderMouse");
GUI.Texts.Clear();GUI.Operations.Clear();gui.Draw();Check(GUI.Texts.Contains("Container under cursor")&&GUI.Texts.Contains("All open containers")&&GUI.Operations.Count(o=>o.GetType().GetProperty("circle")?.GetValue(o) is true)==10,"four circular radios with exactly two selected dots");
Click(SettingsAction.ScopeAll);Check(SettingsRuntime.ShortcutScope==ArrangeShortcutScope.AllOpen,"selecting other option deselects mouse");
Click(SettingsAction.ScopeMouse);Click(SettingsAction.ScopeMouse);Check(SettingsRuntime.ShortcutScope==ArrangeShortcutScope.UnderMouse,"click selected radio does not deselect both");gui.Close();

GameGridInventory Inventory(bool empty=false){var i=new GameGridInventory();if(!empty)i.Add(new GameItem{identifier="x",Name="x",modifiedShape=GridShape.Rect(1,2,8,5)});return i;}
(PixelWindow,TreeNodeRender) Window(GameInventory inventory)
{
 var root=new PixelElement();root.children.Add(inventory);var w=new PixelWindow{Visible=true,childElement=root};WindowsHandler.current!.visibleWindows.Add(w);
 return (w,new TreeNodeRender{window=w});
}
GameObject Hit(object? element,TreeNodeRender parent)
{var go=new GameObject();var node=go.AddComponent<TreeNodeRender>();node.element=element;node.parent=parent;return go;}
void Aim(params GameObject[] objects){EventSystem.current??=new();EventSystem.current.Hits=objects.Select(g=>new RaycastResult{gameObject=g}).ToList();}
void Clear(){OpenInventoryBatch.Clear();WindowsHandler.current=new();EventSystem.current=new();}
Clear();var a=Inventory();var b=Inventory();var (wa,na)=Window(a);var (wb,nb)=Window(b);var ah=Hit(a,na);var bh=Hit(b,nb);
Input.mousePosition=new(123,456);Aim(ah);
Check(ReferenceEquals(HoveredInventory.Capture()?.Inventory,a),"grid background selects exact hovered inventory");
ItemMouseDragHandler.current=new(){IsDraggingItem=true};Check(HoveredInventory.Capture()==null,"dragging an item does not select source inventory");ItemMouseDragHandler.current=null;
Check(EventSystem.current!.LastPosition==new Vector2(123,456),"raycast uses screen coordinates without IMGUI Y inversion");
var itemHit=Hit(a.childItems[0],na);Aim(itemHit);Check(ReferenceEquals(HoveredInventory.Capture()?.Inventory,a),"hovered item resolves its containing inventory");
var text=new GameObject{parent=itemHit};Aim(text);Check(ReferenceEquals(HoveredInventory.Capture()?.Inventory,a),"child text graphic resolves nearest render node");
Aim(bh,ah);Check(ReferenceEquals(HoveredInventory.Capture()?.Inventory,b),"frontmost hit wins between overlapping windows");
Aim(new GameObject(),ah);Check(HoveredInventory.Capture()==null,"unrelated overlay blocks selection behind it");
Aim(Hit(null,nb),ah);Check(HoveredInventory.Capture()==null,"window title/chrome never falls through to underlying grid");
var slot=new GameSlotInventory();var (ws,ns)=Window(slot);Aim(Hit(slot,ns),ah);Check(HoveredInventory.Capture()==null,"non-grid inventory never falls back to lower grid");
var absent=Inventory();Aim(Hit(absent,na));Check(HoveredInventory.Capture()==null,"render node alone is not visible-window membership proof");
Aim(ah);wa.Visible=false;Check(HoveredInventory.Capture()==null,"hidden window rejected");wa.Visible=true;
a.CanSort=false;Check(HoveredInventory.Capture()==null,"native sorting eligibility rejected");a.CanSort=true;
a.handler.gameObject.SetActive(false);Check(HoveredInventory.Capture()==null,"inactive inventory rejected");a.handler.gameObject.SetActive(true);
var cycle=new GameObject();var cycleNode=cycle.AddComponent<TreeNodeRender>();cycleNode.parent=cycleNode;Aim(cycle,ah);Check(HoveredInventory.Capture()==null,"render parent cycle terminates without selecting lower hit");
var duplicateWindow=new PixelWindow{Visible=true,childElement=wa.childElement};WindowsHandler.current!.visibleWindows.Add(duplicateWindow);Aim(Hit(a,new TreeNodeRender{window=duplicateWindow}));
Check(ReferenceEquals(HoveredInventory.Capture()?.Window,duplicateWindow),"same inventory in two windows resolves exact hit window");
EventSystem.current=null;Check(HoveredInventory.Capture()==null,"missing event system handled");EventSystem.current=new();Check(HoveredInventory.Capture()==null,"no raycast hits handled");

Clear();a=Inventory();b=Inventory();(wa,na)=Window(a);(wb,nb)=Window(b);ah=Hit(a,na);bh=Hit(b,nb);Aim(ah);
SettingsRuntime.SetBatch(true);SettingsRuntime.SetScope(ArrangeShortcutScope.UnderMouse);OpenInventoryBatch.Start();
Check(OpenInventoryBatch.PendingCount==1,"mouse mode queues only one captured target");
Aim(bh);OpenInventoryBatch.Tick();MelonCoroutines.Drain();
Check(a.Validations==1&&b.Validations==0,"moving pointer before dispatch does not retarget");
Check(ArrangeFeedback.CurrentNotice!.BatchTotal==1,"mouse request retains single-target toast");
Clear();a=Inventory();b=Inventory();(wa,na)=Window(a);Window(b);Aim(Hit(a,na));OpenInventoryBatch.Start();wa.Visible=false;OpenInventoryBatch.Tick();
Check(a.Validations==0&&b.Validations==0&&OpenInventoryBatch.PendingCount==0,"closed queued target skipped with no all-open fallback");
Clear();a=Inventory();(wa,na)=Window(a);Aim(Hit(a,na));OpenInventoryBatch.Start();OpenInventoryBatch.Tick();MelonCoroutines.Jobs.Single().MoveNext();wa.Visible=false;MelonCoroutines.Drain();
Check(a.Validations==0&&ArrangeFeedback.CurrentNotice!.Outcome==ArrangeOutcome.Cancelled,"closed in-flight mouse target rejected before commit");
Clear();a=Inventory();(wa,na)=Window(a);Aim(Hit(a,na));OpenInventoryBatch.Start();OpenInventoryBatch.Tick();MelonCoroutines.Jobs.Single().MoveNext();wa.childElement=new PixelElement();Window(a);MelonCoroutines.Drain();
Check(a.Validations==0,"rebound originating window rejected even if inventory visible elsewhere");
Clear();a=Inventory();b=Inventory();(wa,na)=Window(a);Window(b);Aim(new GameObject());OpenInventoryBatch.Start();OpenInventoryBatch.Tick();
Check(OpenInventoryBatch.PendingCount==0&&a.Validations==0&&b.Validations==0&&ArrangeFeedback.ToastText(false).Contains("under the mouse"),"no target gives explicit notice; other windows remain untouched");
SettingsRuntime.SetScope(ArrangeShortcutScope.AllOpen);int rays=EventSystem.current!.Raycasts;OpenInventoryBatch.Start();
Check(OpenInventoryBatch.PendingCount==2&&EventSystem.current.Raycasts==rays,"all-open still queues all and never raycasts");
OpenInventoryBatch.Tick();MelonCoroutines.Drain();OpenInventoryBatch.Tick();MelonCoroutines.Drain();
Check(a.Validations==1&&b.Validations==1,"all-open serial behavior preserved");
OpenInventoryBatch.Start();SettingsRuntime.SetScope(ArrangeShortcutScope.UnderMouse);Check(OpenInventoryBatch.PendingCount==0,"changing scope cancels old queued work");
Clear();a=Inventory();(wa,na)=Window(a);Aim(Hit(a,na));OpenInventoryBatch.Start();OpenInventoryBatch.Tick();MelonCoroutines.Jobs.Single().MoveNext();SettingsRuntime.SetScope(ArrangeShortcutScope.AllOpen);MelonCoroutines.Drain();
Check(a.Validations==0,"scope change invalidates in-flight request generation");
Clear();a=Inventory(true);(wa,na)=Window(a);Aim(Hit(a,na));SettingsRuntime.SetScope(ArrangeShortcutScope.UnderMouse);OpenInventoryBatch.Start();OpenInventoryBatch.Tick();
MelonCoroutines.Drain();Check(!SmartArrangeMod.Busy&&ArrangeFeedback.CurrentNotice!.Outcome==ArrangeOutcome.Empty,"empty hovered container completes with correct scope");

// Use the actual settings input dispatch, not just direct queue calls.
Clear();a=Inventory();b=Inventory();(wa,na)=Window(a);Window(b);Aim(Hit(a,na));gui.Model.TrySet(SettingsBinding.Arrange,new(KeyCode.R,true),out _);gui.Close();
Input.Frame(KeyCode.R);gui.Update();Check(OpenInventoryBatch.PendingCount==0,"exact shortcut modifiers still required");
Input.Frame(KeyCode.LeftControl,KeyCode.R);gui.Update();Check(OpenInventoryBatch.PendingCount==1,"hotkey dispatch uses selected mouse scope");
OpenInventoryBatch.Tick();MelonCoroutines.Drain();Check(a.Validations==1&&b.Validations==0,"real hotkey only sorts hovered target");
SettingsRuntime.SetScope(ArrangeShortcutScope.UnderMouse);gui.Model.IsOpen=true;Click(SettingsAction.Defaults);Check(SettingsRuntime.ShortcutScope==ArrangeShortcutScope.AllOpen&&config.Saved["ArrangeShortcutScope"]=="AllOpen","defaults restore previous all-open behavior");
SettingsRuntime.SetScope(ArrangeShortcutScope.UnderMouse);mod.OnDisable();config.Entries.Clear();mod.Init(new());mod.OnEnable();
Check(SettingsRuntime.ShortcutScope==ArrangeShortcutScope.UnderMouse&&!SettingsRuntime.ArrangeHotkeyEnabled,"scope reloads without enabling shortcut");
var inv=Inventory();SmartArrangeMod.Run(inv);MelonCoroutines.Drain();Check(inv.Validations==1,"direct/context-menu arrangement ignores shortcut scope");
mod.OnDisable();var dir=args.Length>0?args[0]:".";Directory.CreateDirectory(dir);File.WriteAllLines(Path.Combine(dir,"scope-checks.txt"),names);
Console.WriteLine($"SCOPE_SAFETY checks={checks}/{checks} defaultAll=True radioPersistence=True firstHit=True noFallback=True frozenTarget=True exactWindow=True existingBatch=True contextMenuUnchanged=True syntheticOnly=True exit=0");
