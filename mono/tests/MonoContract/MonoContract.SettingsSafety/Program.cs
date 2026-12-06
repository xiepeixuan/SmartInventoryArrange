using Il2Cpp;
using MelonLoader;
using SmartInventoryArrange;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using System.Reflection;

int checks=0;var labels=new List<string>();
void Check(bool value,string label){checks++;labels.Add(label);if(!value)throw new Exception(label);}
void Frame(UnifiedSettingsGui gui,params KeyCode[] keys){Input.Frame(keys);gui.Update();}
void Mouse(UnifiedSettingsGui gui,SettingsAction action,bool down,bool up,bool outside=false)
{
    if(down&&!outside){gui.Draw();for(int k=0;k<100;k++){var b=UnifiedSettingsGui.Bounds(action);var panel=UnifiedSettingsGui.Panel();if(b.y>=panel.y&&b.y+b.height<=panel.y+panel.height)break;Input.Frame();Input.mousePosition=new(panel.x+panel.width/2,Screen.height-panel.y-panel.height/2);Input.mouseScrollDelta=new(0,b.y<panel.y?1:-1);gui.Update();Input.mouseScrollDelta=new(0,0);}}
    Input.Frame();var r=UnifiedSettingsGui.Bounds(action);Input.mousePosition=outside?new(0,0):new(r.x+r.width/2,Screen.height-r.y-r.height/2);
    Input.MouseDown=down;Input.MouseUp=up;gui.Update();
}
void Click(UnifiedSettingsGui gui,SettingsAction action){Mouse(gui,action,true,false);Mouse(gui,action,false,true);}

foreach(var text in new[]{"F6","Ctrl+F8","Alt+A","Shift+B","Ctrl+Alt+Shift+R","none"," None ",""})Check(SettingsHotkey.TryParse(text,out _),"parse "+text);
foreach(var text in new[]{"Ctrl","Ctrl+Ctrl+F6","Ctrl++F6","A+B","Escape","Mouse0","JoystickButton0","LeftShift","AltGr","999999"})Check(!SettingsHotkey.TryParse(text,out _),"reject "+text);
var model=new SettingsHotkeys();Check(model.Open==new SettingsHotkey(KeyCode.F6)&&!model.Arrange.Bound,"defaults F6/unbound");
Check(!model.TrySet(SettingsBinding.Open,SettingsHotkey.None,out _),"mandatory settings shortcut");
Check(!model.TrySet(SettingsBinding.Arrange,new(KeyCode.F6),out _),"reject duplicate settings key");
Check(model.TrySet(SettingsBinding.Arrange,new(KeyCode.F6,true),out _),"different modifiers allowed");
Check(!model.TrySet(SettingsBinding.Open,new(KeyCode.F6,true),out _),"symmetric conflict rejection");
foreach(var k in new[]{KeyCode.Escape,KeyCode.LeftControl,KeyCode.Mouse0,(KeyCode)9999})Check(!model.TrySet(SettingsBinding.Arrange,new(k),out _),"reject invalid direct binding "+k);

var mod=new SmartArrangeMonoMod();mod.Init(new());mod.OnEnable();mod.OnEnable();
var config=ModHelper.GetConfig("smart_inventory_arrange");var gui=SettingsRuntime.Gui!;
Check(!SettingsRuntime.ArrangeHotkeyEnabled&&SettingsRuntime.PreserveMenuEnabled,"feature defaults");
Check(ModHelper.Configs.Keys.SequenceEqual(new[]{"smart_inventory_arrange"}),"config belongs only to this mod");
Check(ReferenceEquals(gui,SettingsRuntime.Gui),"enable idempotent");
Frame(gui,KeyCode.F6);Check(gui.Model.IsOpen,"F6 opens");
Frame(gui,KeyCode.LeftControl,KeyCode.F6);Check(gui.Model.IsOpen,"exact modifiers required");
Frame(gui);GUI.Draws=0;gui.Draw();gui.Draw();Check(GUI.Draws>0&&!SettingsRuntime.ArrangeHotkeyEnabled,"draw never activates controls");
Check(GUI.depth==0&&GUI.enabled,"GUI state restored");
foreach(var lang in new[]{SystemLanguage.English,SystemLanguage.Chinese}){Application.systemLanguage=lang;GUI.Texts.Clear();gui.Draw();Check(GUI.Texts.Any(x=>x.Contains(lang==SystemLanguage.English?"Smart Inventory Arrange Settings":"智能仓库排列设置")),"localized title "+lang);}
var box=UnifiedSettingsGui.Panel();float expected=Math.Clamp(Screen.height/SettingsVisualStyle.F6ReferenceHeight,SettingsVisualStyle.F6MinScale,SettingsVisualStyle.F6MaxScale);
Check(Math.Abs(box.width-SettingsVisualStyle.F6Width*expected)<.001&&box.height<=Math.Min(UnifiedSettingsGui.LayoutHeight*expected,Screen.height-20)+.01&&box.y>=10&&box.y+box.height<=Screen.height-10,"scaled panel maximum and expanded-mode space");
Screen.width=480;Screen.height=360;box=UnifiedSettingsGui.Panel();Check(box.width==460&&box.height<=340&&box.x==10&&box.y>=10&&box.y+box.height<=350,"small screen scaled panel");Screen.width=1280;Screen.height=720;
Mouse(gui,SettingsAction.BatchEnabled,true,false);Mouse(gui,SettingsAction.BatchEnabled,false,true,true);Check(!SettingsRuntime.ArrangeHotkeyEnabled,"drag outside cancels click");
Mouse(gui,SettingsAction.BatchEnabled,true,false);Screen.width=1281;Mouse(gui,SettingsAction.BatchEnabled,false,true);Check(!SettingsRuntime.ArrangeHotkeyEnabled,"resize cancels click");Screen.width=1280;
// Hidden subordinate controls have no target and cannot be activated through either pointer or direct dispatch.
foreach(var action in new[]{SettingsAction.ArrangeModify,SettingsAction.ArrangeClear,SettingsAction.UndoModify,SettingsAction.UndoClear,SettingsAction.ScopeMouse,SettingsAction.ScopeAll})
{Check(!UnifiedSettingsGui.ActionEnabled(action),"disabled child "+action);Click(gui,action);gui.Activate(action);}
Check(gui.Model.Capture==SettingsBinding.None&&!SettingsRuntime.ShortcutPreserve&&SettingsRuntime.ShortcutScope==ArrangeShortcutScope.AllOpen,"disabled children cannot mutate settings");
Click(gui,SettingsAction.OpenModify);Check(gui.Model.Capture==SettingsBinding.Open,"F6 rebinding independent of hotkey enable");Frame(gui);Frame(gui,KeyCode.Escape);Frame(gui);Frame(gui);
Check(UnifiedSettingsGui.Bounds(SettingsAction.OpenModify).width>0&&UnifiedSettingsGui.Bounds(SettingsAction.ArrangeModify).width==0,"only F6 has a hit target with arrange hotkeys off");
foreach(var action in Enum.GetValues<SettingsAction>().Where(a=>a!=SettingsAction.None))
 foreach(var other in Enum.GetValues<SettingsAction>().Where(b=>(int)b>(int)action))
 {if((action==SettingsAction.ModePreserve&&other==SettingsAction.FixedRulesLink)||(other==SettingsAction.ModePreserve&&action==SettingsAction.FixedRulesLink))continue;var a=UnifiedSettingsGui.Bounds(action);var b=UnifiedSettingsGui.Bounds(other);Check(a.x+a.width<=b.x||b.x+b.width<=a.x||a.y+a.height<=b.y||b.y+b.height<=a.y,"non-overlap "+action+" "+other);}
Click(gui,SettingsAction.BatchEnabled);Check(SettingsRuntime.ArrangeHotkeyEnabled,"pointer down/up toggles batch");
Check(config.Saved["ArrangeHotkeyEnabled"]=="True","toggle saved");
gui.Draw();
Check(UnifiedSettingsGui.Bounds(SettingsAction.ArrangeModify).width>0&&UnifiedSettingsGui.Bounds(SettingsAction.OpenModify).width>0,"enabled hotkeys have independent hit targets");
Click(gui,SettingsAction.ModePreserve);Check(SettingsRuntime.ShortcutPreserve&&config.Saved["ArrangeShortcutMode"]=="Preserve","preserve mode persisted");
SettingsRuntime.SetPreserve(false);Check(SettingsRuntime.ShortcutPreserve,"menu visibility does not alter shortcut mode");SettingsRuntime.SetPreserve(true);
Click(gui,SettingsAction.ModeSmart);Check(!SettingsRuntime.ShortcutPreserve,"smart mode restored");
Click(gui,SettingsAction.ArrangeModify);Click(gui,SettingsAction.BatchEnabled);Check(gui.Model.Capture==SettingsBinding.None&&!SettingsRuntime.ArrangeHotkeyEnabled,"disable cancels subordinate capture");Click(gui,SettingsAction.BatchEnabled);

Click(gui,SettingsAction.ArrangeModify);Frame(gui);Frame(gui,KeyCode.F6);Check(gui.Model.Capture==SettingsBinding.Arrange&&!gui.Model.Arrange.Bound,"conflict rejected without dispatch");
Frame(gui);Frame(gui,KeyCode.LeftControl,KeyCode.LeftAlt,KeyCode.LeftShift,KeyCode.A);
Check(gui.Model.Capture==SettingsBinding.None&&gui.Model.Arrange==new SettingsHotkey(KeyCode.A,true,true,true),"capture combined shortcut");
Check(config.Saved["ArrangeOpenContainersHotkey"]=="Ctrl+Alt+Shift+A","binding saved");
Frame(gui);Frame(gui);
Click(gui,SettingsAction.OpenModify);Frame(gui);Frame(gui,KeyCode.Escape);Check(gui.Model.Capture==SettingsBinding.None&&gui.Model.IsOpen,"escape cancels capture only");
Frame(gui);Frame(gui);Frame(gui,KeyCode.Escape);Check(!gui.Model.IsOpen&&gui.BlocksCancel,"escape closes settings and consumes cancel frame");
Frame(gui);GUI.Draws=0;gui.Draw();Check(GUI.Draws==0,"closed GUI draws nothing");
GUIUtility.keyboardControl=1;Frame(gui,KeyCode.F6);Check(!gui.Model.IsOpen,"typing blocks hotkey");GUIUtility.keyboardControl=0;
EventSystem.current=new(){currentSelectedGameObject=new()};EventSystem.current.currentSelectedGameObject.AddComponent<UnityEngine.UI.InputField>().isFocused=true;
Frame(gui,KeyCode.F6);Check(!gui.Model.IsOpen,"UGUI input blocks hotkey");EventSystem.current.currentSelectedGameObject=new();EventSystem.current.currentSelectedGameObject.AddComponent<TMPro.TMP_InputField>().isFocused=true;
Frame(gui,KeyCode.F6);Check(!gui.Model.IsOpen,"TMP input blocks hotkey");EventSystem.current=null;
Frame(gui,KeyCode.F6);Click(gui,SettingsAction.OpenModify);Frame(gui);Frame(gui,KeyCode.F8);Frame(gui);Frame(gui);
Check(gui.Model.Open==new SettingsHotkey(KeyCode.F8)&&config.Saved["OpenSettingsHotkey"]=="F8","settings key rebound and persisted");
gui.Close();Frame(gui,KeyCode.F6);Check(!gui.Model.IsOpen,"old key no longer opens");Frame(gui,KeyCode.F8);Check(gui.Model.IsOpen,"new key opens");
Click(gui,SettingsAction.ArrangeModify);Click(gui,SettingsAction.ArrangeClear);Check(!gui.Model.Arrange.Bound&&config.Saved["ArrangeOpenContainersHotkey"]=="None","clear binding saved");
Frame(gui);Frame(gui);Click(gui,SettingsAction.OpenModify);Frame(gui);config.FailSave=true;Frame(gui,KeyCode.F7);config.FailSave=false;
Check(gui.Model.Open==new SettingsHotkey(KeyCode.F7)&&MelonLogger.Lines.Any(x=>x.Contains("Settings save:")),"save failure retains session and logs failure");

var owner=new ItemContextHandler();ItemContextHandler.current=owner;NativeSmartMenu.Open(owner);
var undo=owner.buttonSortUndo;Click(gui,SettingsAction.PreserveEnabled);
var menu=(GridPixelElement)owner.sortWindow.childElement!;
Check(menu.gridHeight==6&&menu.Children.Count==6&&NativeSmartMenu.PreserveButton==null,"preserve disabled removes row");
Check(ReferenceEquals(menu.GetElement(0,4),undo)&&ReferenceEquals(menu.GetElement(0,5),NativeSmartMenu.Button),"native undo plus smart retained");
Click(gui,SettingsAction.PreserveEnabled);menu=(GridPixelElement)owner.sortWindow.childElement!;Check(menu.gridHeight==7&&NativeSmartMenu.PreserveButton!=null,"preserve reenabled restores row");
NativeSmartMenu.Restore();ItemContextHandler.current=null;

GameGridInventory Inventory(bool empty=false){var i=new GameGridInventory();if(!empty)i.Add(new GameItem{identifier="test",Name="Test",modifiedShape=GridShape.Rect(1,2,8,5)});return i;}
PixelWindow Window(params GraphNodeStorage[] nodes){var root=new PixelElement();root.children.AddRange(nodes);var w=new PixelWindow{Visible=true,childElement=root};WindowsHandler.current!.visibleWindows.Add(w);return w;}
void ClearWindows(){WindowsHandler.current=new();OpenInventoryBatch.Clear();}
gui.Close();ClearWindows();var first=Inventory();var second=Inventory();var empty=Inventory(true);var locked=Inventory();locked.CanSort=false;var inactive=Inventory();inactive.handler.gameObject.SetActive(false);
var w1=Window(first,second,empty,locked,inactive,new GameSlotInventory());Window(first);var hidden=Window(Inventory());hidden.Visible=false;
var unopened=Inventory();first.childItems[0].children.Add(unopened);var root=(PixelElement)w1.child!;root.children.Add(root);
Check(OpenInventories.Snapshot().Count==3,"all visible sortable grids incl empty; duplicates hidden unsortable slots excluded");
Check(!OpenInventories.Contains(unopened),"never descends through container items");
Window(unopened);Check(OpenInventories.Contains(unopened),"separately opened nested container included");
WindowsHandler.current=null;Check(OpenInventories.Snapshot().Count==0,"no windows host handled");

// The shortcut dispatch selects the existing preserve path, independent from menu visibility.
ClearWindows();first=Inventory();Window(first);SettingsRuntime.SetBatch(true);SettingsRuntime.SetPreserve(false);SettingsRuntime.SetShortcutPreserve(true);
MelonLogger.Lines.Clear();OpenInventoryBatch.Start();OpenInventoryBatch.Tick();MelonCoroutines.Drain();
Check(MelonLogger.Lines.Any(s=>s.Contains("requested=preserve-containers, keepContainers=True")),"hidden menu still dispatches preserve mode");
SettingsRuntime.SetShortcutPreserve(false);MelonLogger.Lines.Clear();OpenInventoryBatch.Start();OpenInventoryBatch.Tick();MelonCoroutines.Drain();
Check(MelonLogger.Lines.Any(s=>s.Contains("requested=smart, keepContainers=False")),"smart shortcut uses original smart path");
ClearWindows();first=Inventory();Window(first);OpenInventoryBatch.Start();SettingsRuntime.SetShortcutPreserve(true);Check(OpenInventoryBatch.PendingCount==0,"mode change clears queued work");
OpenInventoryBatch.Start();OpenInventoryBatch.Tick();MelonCoroutines.Jobs.Single().MoveNext();SettingsRuntime.SetShortcutPreserve(false);MelonCoroutines.Drain();Check(first.Validations==0,"mode change invalidates in-flight work");SettingsRuntime.SetPreserve(true);
ClearWindows();first=Inventory();second=Inventory();w1=Window(first);var w2=Window(second);
SettingsRuntime.SetBatch(false);OpenInventoryBatch.Start();Check(OpenInventoryBatch.PendingCount==0,"disabled batch never queues");
SettingsRuntime.SetBatch(true);OpenInventoryBatch.Start();Check(OpenInventoryBatch.PendingCount==2,"single trigger snapshots all targets");
OpenInventoryBatch.Start();Check(OpenInventoryBatch.PendingCount==2,"duplicate trigger not queued");
OpenInventoryBatch.Tick();Check(SmartArrangeMod.Busy&&OpenInventoryBatch.PendingCount==1,"first dispatch asynchronous");
OpenInventoryBatch.Tick();Check(OpenInventoryBatch.PendingCount==1,"busy serializes targets");
MelonCoroutines.Drain();Check(first.Validations==1&&!SmartArrangeMod.Busy,"first target committed");
w2.Visible=false;OpenInventoryBatch.Tick();Check(second.Validations==0&&OpenInventoryBatch.PendingCount==0,"closed pending target skipped");
ClearWindows();first=Inventory();second=Inventory();Window(first);Window(second);OpenInventoryBatch.Start();OpenInventoryBatch.Tick();MelonCoroutines.Drain();OpenInventoryBatch.Tick();MelonCoroutines.Drain();
Check(first.Validations==1&&second.Validations==1&&!SmartArrangeMod.Busy,"all open targets execute sequentially");
ClearWindows();empty=Inventory(true);Window(empty);OpenInventoryBatch.Start();OpenInventoryBatch.Tick();MelonCoroutines.Drain();Check(!SmartArrangeMod.Busy&&empty.Validations==0,"empty inventory completes without stall");
ClearWindows();first=Inventory();w1=Window(first);OpenInventoryBatch.Start();OpenInventoryBatch.Tick();MelonCoroutines.Jobs.Single().MoveNext();w1.Visible=false;MelonCoroutines.Drain();
Check(first.Validations==0&&!SmartArrangeMod.Busy,"closing in-flight window discards result before commit");
ClearWindows();first=Inventory();Window(first);OpenInventoryBatch.Start();OpenInventoryBatch.Tick();MelonCoroutines.Jobs.Single().MoveNext();SettingsRuntime.SetBatch(false);SettingsRuntime.SetBatch(true);MelonCoroutines.Drain();
Check(first.Validations==0,"toggle off/on invalidates in-flight batch generation");
ClearWindows();first=Inventory();w1=Window(first);OpenInventoryBatch.Start();OpenInventoryBatch.Tick();MelonCoroutines.Jobs.Single().MoveNext();w1.childElement=new PixelElement();MelonCoroutines.Drain();
Check(first.Validations==0,"window root rebound discards in-flight target");
ClearWindows();first=Inventory();second=Inventory();Window(first);Window(second);gui.Model.TrySet(SettingsBinding.Arrange,new(KeyCode.R,true),out _);gui.Close();
Frame(gui,KeyCode.R);Check(OpenInventoryBatch.PendingCount==0,"wrong batch modifiers ignored");
Frame(gui,KeyCode.LeftControl,KeyCode.R);Check(OpenInventoryBatch.PendingCount==2,"input dispatch queues all open inventories");
Input.Frame();Input.Held=new(){KeyCode.LeftControl,KeyCode.R};gui.Update();Check(OpenInventoryBatch.PendingCount==2,"held key never retriggers");
OpenInventoryBatch.Clear();gui.Model.IsOpen=true;Frame(gui,KeyCode.LeftControl,KeyCode.R);Check(OpenInventoryBatch.PendingCount==0,"settings window suppresses batch dispatch");gui.Close();
ClearWindows();first=Inventory();Window(first);OpenInventoryBatch.Start();OpenInventoryBatch.Tick();MelonCoroutines.Jobs.Single().MoveNext();gui.Model.IsOpen=true;gui.Activate(SettingsAction.OpenModify);SceneManager.Change();MelonCoroutines.Drain();
Check(!gui.Model.IsOpen&&gui.Model.Capture==SettingsBinding.None&&OpenInventoryBatch.PendingCount==0&&first.Validations==0,"scene change clears capture queue and stale result");

Frame(gui,KeyCode.F7);Mouse(gui,SettingsAction.BatchEnabled,true,false);Application.isFocused=false;Frame(gui);Application.isFocused=true;Mouse(gui,SettingsAction.BatchEnabled,false,true);
Check(SettingsRuntime.ArrangeHotkeyEnabled,"focus loss clears pending click");
Frame(gui);Frame(gui);gui.Model.IsOpen=true;Click(gui,SettingsAction.Close);Check(!gui.Model.IsOpen&&gui.BlocksPointer,"close release cannot click through");
Frame(gui);Check(!gui.BlocksPointer,"pointer gate expires after release frame");
gui.Model.IsOpen=true;gui.Activate(SettingsAction.Defaults);Check(gui.Model.Open==new SettingsHotkey(KeyCode.F6)&&!gui.Model.Arrange.Bound&&!SettingsRuntime.ArrangeHotkeyEnabled&&SettingsRuntime.PreserveMenuEnabled,"restore defaults resets keys and feature flags");
Check(config.Saved["OpenSettingsHotkey"]=="F6"&&config.Saved["ArrangeHotkeyEnabled"]=="False","defaults saved");
// Experimental orientation: actual adapter + controller path, synthetic native APIs.
Check(!SettingsRuntime.DefaultOrientation,"experimental default off");
gui.Model.IsOpen=true;Click(gui,SettingsAction.DefaultOrientation);
Check(SettingsRuntime.DefaultOrientation&&config.Saved["ExperimentalDefaultOrientation"]=="True","experimental click persists");
var directionRect=UnifiedSettingsGui.Bounds(SettingsAction.DefaultOrientation);
Check(directionRect.y+directionRect.height<UnifiedSettingsGui.Bounds(SettingsAction.Defaults).y,"experimental row does not overlap footer");
var wide=new GameGridInventory(6,4);var horizontal=new GameItem{identifier="wide",Name="Wide",modifiedShape=GridShape.Rect(4,2,o:1)};wide.Add(horizontal);
SmartArrangeMod.Run(wide);MelonCoroutines.Drain();Check(horizontal.modifiedShape.orientation==0&&wide.Validations==1,"strict mode commits native zero direction");
var narrow=new GameGridInventory(2,4);var onlyRotated=new GameItem{identifier="wide",Name="Wide",modifiedShape=GridShape.Rect(4,2,o:1)};narrow.Add(onlyRotated);
var narrowShape=onlyRotated.modifiedShape.Clone();SmartArrangeMod.Run(narrow);MelonCoroutines.Drain();Check(narrow.Validations==0&&onlyRotated.modifiedShape.orientation==1&&onlyRotated.modifiedShape.minX==narrowShape.minX&&onlyRotated.modifiedShape.minY==narrowShape.minY,"no strict layout preserves original without commit");
var square=new GameGridInventory(3,3);var squareItem=new GameItem{identifier="square",Name="Square",modifiedShape=GridShape.Rect(2,2,o:2)};square.Add(squareItem);SmartArrangeMod.Run(square);MelonCoroutines.Drain();Check(squareItem.modifiedShape.orientation==0,"symmetric visual orientation restored");
SettingsRuntime.SetDefaultOrientation(false);var stale=Inventory();SmartArrangeMod.Run(stale);MelonCoroutines.Jobs.Single().MoveNext();SettingsRuntime.SetDefaultOrientation(true);MelonCoroutines.Drain();Check(stale.Validations==0&&!SmartArrangeMod.Busy,"mode switch rejects pending worker without commit");
SettingsRuntime.SetDefaultOrientation(false);SmartArrangeMod.Run(narrow);MelonCoroutines.Drain();Check(narrow.Validations==0&&onlyRotated.modifiedShape.orientation==1&&InventoryTransaction.Capture(narrow).Problem.Items.Single().Orientations.Any(o=>o.GameOrientation==1),"off restores rotation freedom");
gui.Activate(SettingsAction.Defaults);Check(!SettingsRuntime.DefaultOrientation&&config.Saved["ExperimentalDefaultOrientation"]=="False","reset restores experimental off");
gui.Activate(SettingsAction.OpenModify);mod.OnDisable();mod.OnDisable();Check(SettingsRuntime.Gui==null&&!SmartArrangeMod.Lifecycle.Enabled&&OpenInventoryBatch.PendingCount==0,"disable clears runtime idempotently");
config.Entries.Clear();mod.Init(new());mod.OnEnable();Check(SettingsRuntime.Gui!.Model.Open==new SettingsHotkey(KeyCode.F6),"reload persisted settings through fresh config entries");
SettingsRuntime.Gui.Model.IsOpen=true;SettingsRuntime.Gui.Activate(SettingsAction.ArrangeModify);ModHook.Load();Check(!SettingsRuntime.Gui.Model.IsOpen&&SettingsRuntime.Gui.Model.Capture==SettingsBinding.None,"save-load clears capture and window");mod.OnDisable();
// Recreate GUI for bilingual actual draw-command snapshots, no game UI claims.
mod.OnEnable();gui=SettingsRuntime.Gui!;
SettingsRuntime.SetShortcutPreserve(true);SettingsRuntime.SetScope(ArrangeShortcutScope.UnderMouse);SettingsRuntime.SetBatch(true);gui.Model.TrySet(SettingsBinding.Arrange,new(KeyCode.R,true),out _);gui.Activate(SettingsAction.ModePreserve);
mod.OnDisable();config.Entries.Clear();mod.Init(new());mod.OnEnable();gui=SettingsRuntime.Gui!;
Check(SettingsRuntime.ShortcutPreserve&&SettingsRuntime.ShortcutScope==ArrangeShortcutScope.UnderMouse&&SettingsRuntime.ArrangeHotkeyEnabled&&gui.Model.Arrange==new SettingsHotkey(KeyCode.R,true),"mode and existing bindings persist together on reload");
gui.Activate(SettingsAction.Defaults);Check(!SettingsRuntime.ShortcutPreserve&&SettingsRuntime.ShortcutScope==ArrangeShortcutScope.AllOpen&&!SettingsRuntime.ArrangeHotkeyEnabled&&SettingsRuntime.PreserveMenuEnabled&&!SettingsRuntime.MenuOnTop&&!SettingsRuntime.ShowArrangeNotifications&&!SettingsRuntime.DefaultOrientation,"all specified defaults restored");
gui.Model.IsOpen=true;
var preview=args.Length>0?args[0]:".";Directory.CreateDirectory(preview);
foreach(var locale in new[]{"zh-Hans","en"})foreach(var on in new[]{false,true})
{
 LocHelper.Code=locale;GameLanguage.Reset();GameLanguage.Refresh();SettingsRuntime.SetBatch(on);GUI.Operations.Clear();GUI.Texts.Clear();gui.Draw();
 Check(GUI.Texts.Contains(locale=="en"?"Window and prompts":"窗口与提示"),"localized group "+locale);
 Check(!GUI.Texts.Any(x=>x.Contains("仅影响快捷键")||x.Contains("default off")||x.Contains("无目标")),"obsolete hints absent "+locale);
 File.WriteAllText(Path.Combine(preview,$"draw-{locale}-{on}.json"),System.Text.Json.JsonSerializer.Serialize(GUI.Operations));
}
mod.OnDisable();
var output=args.Length>0?args[0]:".";Directory.CreateDirectory(output);File.WriteAllText(Path.Combine(output,"settings-checks.json"),System.Text.Json.JsonSerializer.Serialize(labels));
Console.WriteLine($"SETTINGS_SAFETY checks={checks}/{checks} hotkeys=True persistence=True drawOnly=True pointerState=True visibleWindows=True batchSerial=True staleTargetRejected=True menuToggle=True lifecycle=True syntheticOnly=True exit=0");
