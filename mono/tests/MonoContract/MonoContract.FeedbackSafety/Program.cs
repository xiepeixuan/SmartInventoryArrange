using Il2Cpp;
using MelonLoader;
using SmartInventoryArrange;
using UnityEngine;
using System.Reflection;
int checks=0;var labels=new List<string>();
void Check(bool v,string name){checks++;labels.Add(name);if(!v)throw new Exception(name);}
void Click(UnifiedSettingsGui gui,SettingsAction action)
{
    var r=UnifiedSettingsGui.Bounds(action);Input.mousePosition=new(r.x+r.width/2,Screen.height-r.y-r.height/2);
    Input.Frame();Input.MouseDown=true;gui.Update();Input.Frame();Input.MouseUp=true;gui.Update();
}
var mod=new SmartArrangeMonoMod();mod.Init(new());mod.OnEnable();var gui=SettingsRuntime.Gui!;var config=ModHelper.GetConfig("smart_inventory_arrange");SettingsRuntime.SetNotifications(true);
Check(!SettingsRuntime.MenuOnTop,"menu default preserves historical order");
foreach(var lang in new[]{SystemLanguage.English,SystemLanguage.Chinese,SystemLanguage.ChineseTraditional})
foreach(bool disabled in new[]{false,true})foreach(bool preserve in new[]{false,true})foreach(bool top in new[]{false,true})
{
    Application.systemLanguage=lang;EmporiumOption.Disabled=disabled;SettingsRuntime.SetPreserve(preserve);SettingsRuntime.SetMenuTop(top);
    var owner=new ItemContextHandler();var old=owner.sortWindow.childElement;var height=owner.sortWindow.heightPixels;
    var native=new[]{owner.buttonSortBigStart,owner.buttonSortSmallStart,owner.buttonSortBigEnd,owner.buttonSortSmallEnd,owner.buttonSortUndo};
    NativeSmartMenu.Open(owner);var grid=(GridPixelElement)owner.sortWindow.childElement!;int add=preserve?2:1,offset=top?0:disabled?1:5;
    Check(grid.gridHeight==(disabled?1:5)+add&&grid.Children.Count==grid.gridHeight,"menu all 8 combinations exact rows");
    Check(ReferenceEquals(grid.GetElement(0,offset),NativeSmartMenu.Button),"smart at requested top/bottom");
    Check(preserve?ReferenceEquals(grid.GetElement(0,offset+1),NativeSmartMenu.PreserveButton):NativeSmartMenu.PreserveButton==null,"preserve adjacent after smart");
    for(int n=0;n<5;n++)Check(disabled?grid.Children.Values.Contains(native[n])==(n==4):ReferenceEquals(grid.GetElement(0,n+(top?add:0)),native[n]),"native sort references hidden but undo retained; normal order retained");
    NativeSmartMenu.Restore();Check(ReferenceEquals(owner.sortWindow.childElement,old)&&((GridPixelElement)old!).Children.Count==5&&owner.sortWindow.heightPixels==height,"restore original five native rows and size");
}
EmporiumOption.Disabled=false;SettingsRuntime.SetPreserve(true);SettingsRuntime.SetMenuTop(false);
var active=new ItemContextHandler();ItemContextHandler.current=active;NativeSmartMenu.Open(active);
gui.Model.IsOpen=true;Click(gui,SettingsAction.MenuTop);
Check(SettingsRuntime.MenuOnTop&&config.Saved["ArrangeMenuOnTop"]=="True","UI top toggle persists");
Check(ReferenceEquals(((GridPixelElement)active.sortWindow.childElement!).GetElement(0,0),NativeSmartMenu.Button),"open menu rebuilt immediately");
Click(gui,SettingsAction.MenuTop);Check(ReferenceEquals(((GridPixelElement)active.sortWindow.childElement!).GetElement(0,5),NativeSmartMenu.Button),"toggle back restores bottom without duplicate rows");
GUI.Texts.Clear();gui.Draw();
Check(!Enum.GetNames<SettingsAction>().Any(n=>n.Contains("Diagnostic")||n=="SettingsTab"),"no diagnostic/settings tabs or copy actions in enum");
Check(!GUI.Texts.Any(t=>t.Contains("诊断")||t.Contains("Diagnostics")||t.Contains("Copy diagnostics")),"window only draws settings without diagnostic entry");
var removed=new[]{"Summary","CopySummary","get_LoadedVersion","Stage"};
Check(!typeof(ArrangeFeedback).GetMethods(BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic).Any(m=>removed.Contains(m.Name)),"diagnostic methods actually removed");
Check(typeof(ArrangeNotice).GetFields(BindingFlags.Instance|BindingFlags.NonPublic).Select(f=>f.Name).OrderBy(n=>n).SequenceEqual(new[]{"Id","DisplayOrder","Started","BatchIndex","BatchTotal","CanContinue","Outcome"}.OrderBy(n=>n)),"toast state keeps only outcome, ordering and delay metadata");
gui.Close();
NativeSmartMenu.Restore();ItemContextHandler.current=null;

GameGridInventory Inventory(){var i=new GameGridInventory();i.Add(new GameItem{identifier="secret_item",Name="private inventory name",modifiedShape=GridShape.Rect(1,2,8,5)});return i;}
var inventory=Inventory();SmartArrangeMod.Run(inventory);var report=ArrangeFeedback.CurrentNotice!;
Check(report.Outcome==ArrangeOutcome.Running&&ArrangeFeedback.ToastText(false).Contains("Arranging"),"run publishes live working status");
SmartArrangeMod.Run(inventory);Check(ReferenceEquals(report,ArrangeFeedback.CurrentNotice),"busy rejection does not overwrite active toast");
MelonCoroutines.Drain();Check(ArrangeFeedback.CurrentNotice!.Outcome==ArrangeOutcome.Applied&&inventory.Validations==1,"successful real controller completes report");
Check(ArrangeFeedback.ToastText(false)=="Arrangement applied","completion replaces temporary busy notice");
SmartArrangeMod.Run(inventory);MelonCoroutines.Drain();Check(ArrangeFeedback.CurrentNotice!.Outcome==ArrangeOutcome.Unchanged&&inventory.Validations==1,"same-layout controller result correctly reported without extra commit");
typeof(ArrangeFeedback).GetField("_until",BindingFlags.Static|BindingFlags.NonPublic)!.SetValue(null,0L);
Check(ArrangeFeedback.ToastText(false)=="","toast expires without diagnostic history");
var empty=new GameGridInventory();SmartArrangeMod.Run(empty);MelonCoroutines.Drain();Check(ArrangeFeedback.CurrentNotice!.Outcome==ArrangeOutcome.Empty&&!SmartArrangeMod.Busy,"empty is not reported as failure");
var blocked=Inventory();blocked.CanSort=false;SmartArrangeMod.Run(blocked);MelonCoroutines.Drain();Check(ArrangeFeedback.CurrentNotice!.Outcome==ArrangeOutcome.NotSortable,"native not-sortable rejection distinguished");
inventory=Inventory();SmartArrangeMod.Run(inventory);MelonCoroutines.Jobs.Single().MoveNext();inventory.childItems[0].modifiedShape.minX=7;MelonCoroutines.Drain();
Check(ArrangeFeedback.CurrentNotice!.Outcome==ArrangeOutcome.InventoryChanged&&inventory.Validations==0,"state/geometry change cancels with explicit stage");
inventory=Inventory();SmartArrangeMod.Run(inventory,false,()=>true,2,5);MelonCoroutines.Jobs.Single().MoveNext();
Check(ArrangeFeedback.ToastText(false).StartsWith("Container 2/5"),"batch working status includes target index");
SmartArrangeMod.Lifecycle.Invalidate();MelonCoroutines.Drain();Check(ArrangeFeedback.CurrentNotice!.Outcome==ArrangeOutcome.Cancelled,"stale lifecycle cancelled not failed");
inventory=Inventory();inventory.RejectSlot=true;SmartArrangeMod.Run(inventory);MelonCoroutines.Drain();
Check(ArrangeFeedback.CurrentNotice!.Outcome==ArrangeOutcome.Failed&&inventory.childItems[0].modifiedShape.minX==8,"commit rejection is failure with layout restored");
inventory=Inventory();inventory.OnShapeCheck=()=>throw new IOException(string.Join((char)92, "D:", "private", "save.json secret_item"));SmartArrangeMod.Run(inventory);MelonCoroutines.Drain();
Check(ArrangeFeedback.CurrentNotice!.Outcome==ArrangeOutcome.Failed&&!ArrangeFeedback.ToastText(false).Contains("private")&&!ArrangeFeedback.ToastText(false).Contains("save.json"),"exception details remain in log, not toast");
foreach(var outcome in Enum.GetValues<ArrangeOutcome>())
{
    var r=ArrangeFeedback.Begin();r.CanContinue=true;ArrangeFeedback.Finish(r,outcome);
    Check(ArrangeFeedback.OutcomeText(r,true).Length>0&&ArrangeFeedback.OutcomeText(r,false).Length>0,"localized outcome "+outcome);
}
var unchanged=ArrangeFeedback.Begin();unchanged.CanContinue=true;ArrangeFeedback.Finish(unchanged,ArrangeOutcome.Unchanged);
Check(ArrangeFeedback.ToastText(true).Contains("可继续搜索")&&!ArrangeFeedback.ToastText(true).Contains("最优"),"unchanged never claims optimal");
var stale=ArrangeFeedback.Begin();ArrangeFeedback.ResetTransient();var fresh=ArrangeFeedback.Begin();ArrangeFeedback.Finish(stale,ArrangeOutcome.Applied);
Check(ArrangeFeedback.CurrentNotice==fresh&&fresh.Outcome==ArrangeOutcome.Running,"old completion cannot overwrite newer report");
ArrangeFeedback.ResetTransient();GUI.Draws=0;ArrangeFeedback.Draw();Check(GUI.Draws==0,"scene reset removes active overlay");
var current=ArrangeFeedback.Begin();ArrangeFeedback.Finish(current,ArrangeOutcome.Applied);gui.Close();GUI.Draws=0;ArrangeFeedback.Draw();Check(GUI.Draws==3,"unified toast draws border, background and label only");
Check(GUI.depth==0&&GUI.enabled,"toast restores GUI state");gui.Model.IsOpen=true;GUI.Draws=0;ArrangeFeedback.Draw();Check(GUI.Draws==0,"settings suppresses overlay overlap");gui.Close();

SettingsRuntime.SetBatch(true);WindowsHandler.current=new();
OpenInventoryBatch.Start();Check(ArrangeFeedback.ToastText(false).Contains("No open sortable"),"zero batch targets visible to player");
var win=new PixelWindow{Visible=true};var root=new PixelElement();var first=Inventory();var second=Inventory();root.children.Add(first);root.children.Add(second);win.childElement=root;WindowsHandler.current.visibleWindows.Add(win);
OpenInventoryBatch.Start();OpenInventoryBatch.Tick();Check(ArrangeFeedback.CurrentNotice!.BatchIndex==1&&ArrangeFeedback.CurrentNotice.BatchTotal==2,"real batch first report");MelonCoroutines.Drain();OpenInventoryBatch.Tick();MelonCoroutines.Drain();
Check(ArrangeFeedback.CurrentNotice!.BatchIndex==2&&ArrangeFeedback.CurrentNotice.Outcome==ArrangeOutcome.Applied&&first.Validations==1&&second.Validations==1,"real batch last result without skipped execution");
gui.Model.IsOpen=true;Click(gui,SettingsAction.MenuTop);Click(gui,SettingsAction.Defaults);Check(!SettingsRuntime.MenuOnTop&&config.Saved["ArrangeMenuOnTop"]=="False","reset includes top preference");
mod.OnDisable();Check(ArrangeFeedback.ToastText(false)==""&&SettingsRuntime.Gui==null,"disable clears transient overlay");
config.Entries.Clear();mod.Init(new());mod.OnEnable();Check(!SettingsRuntime.MenuOnTop,"top preference restored from saved defaults on reload");mod.OnDisable();
var dir=args.Length>0?args[0]:".";Directory.CreateDirectory(dir);File.WriteAllLines(Path.Combine(dir,"feedback-checks.txt"),labels);
Console.WriteLine($"FEEDBACK_SAFETY checks={checks}/{checks} menuCombinations=8 toast=True diagnosticsRemoved=True minimalToastState=True lifecycle=True syntheticOnly=True exit=0");
