using Il2Cpp;
using MelonLoader;
using SmartInventoryArrange;
using SmartInventoryArrange.Core;
using UnityEngine;
using UnityEngine.EventSystems;
using System.Reflection;
using System.Text.RegularExpressions;

int checks=0;var labels=new List<string>();var blocks=new List<string>();
void Check(bool v,string s){checks++;labels.Add(s);if(!v)throw new Exception(s);}
var mod=new SmartArrangeMonoMod();mod.Init(new());mod.OnEnable();
int initialWrites=ModHelper.DataWrites,initialReads=ModHelper.DataReads;var config=ModHelper.GetConfig("smart_inventory_arrange");var gui=SettingsRuntime.Gui!;
void Click(SettingsAction action){var r=UnifiedSettingsGui.Bounds(action);Input.mousePosition=new(r.x+r.width/2,Screen.height-r.y-r.height/2);Input.Frame();Input.MouseDown=true;gui.Update();Input.Frame();Input.MouseUp=true;gui.Update();}
Check(!SettingsRuntime.ShowArrangeNotifications,"old/missing config defaults to all notifications off");
gui.Model.IsOpen=true;
Check(!SettingsRuntime.ShowArrangeNotifications,"notifications initially disabled");
foreach(var size in new[]{(1280,720),(480,360)})
{
    Screen.width=size.Item1;Screen.height=size.Item2;var r=UnifiedSettingsGui.Bounds(SettingsAction.Notifications);var p=UnifiedSettingsGui.Panel();
    Check(r.x>=p.x&&r.y>=p.y&&r.x+r.width<=p.x+p.width&&r.y+r.height<=p.y+p.height,"toggle inside scaled panel "+size);
    foreach(var action in Enum.GetValues<SettingsAction>().Where(a=>a!=SettingsAction.Notifications&&a!=SettingsAction.None))
    {var q=UnifiedSettingsGui.Bounds(action);Check(!(r.x<q.x+q.width&&q.x<r.x+r.width&&r.y<q.y+q.height&&q.y<r.y+r.height),"new control does not overlap "+action+" "+size);}
}
Screen.width=1280;Screen.height=720;
foreach(var lang in new[]{SystemLanguage.English,SystemLanguage.Chinese})
{Application.systemLanguage=lang;GUI.Texts.Clear();gui.Draw();Check(GUI.Texts.Any(x=>x.Contains(lang==SystemLanguage.Chinese?"整理时显示提示":"Show arrange prompts")),"localized notification control "+lang);}
foreach(var outcome in Enum.GetValues<ArrangeOutcome>().Where(x=>x!=ArrangeOutcome.Running))
{var n=ArrangeFeedback.Begin();ArrangeFeedback.Finish(n,outcome);Check(ArrangeFeedback.ToastText(true)==""&&ArrangeFeedback.ToastText(false)=="","hidden terminal outcome "+outcome);}
ArrangeFeedback.Begin();Check(ArrangeFeedback.ToastText(false)=="","running is also hidden when disabled");
Click(SettingsAction.Notifications);var visible=ArrangeFeedback.Begin();ArrangeFeedback.Finish(visible,ArrangeOutcome.Failed);
Check(ArrangeFeedback.ToastText(false).Contains("SIA_SORT_ERROR"),"visible failure points to unique search token");
mod.OnDisable();config.Entries.Clear();mod.Init(new());mod.OnEnable();gui=SettingsRuntime.Gui!;
Check(ModHelper.DataWrites==initialWrites&&ModHelper.DataReads==initialReads+1,"reload only reads completed settings migration marker");initialReads=ModHelper.DataReads;
Check(SettingsRuntime.ShowArrangeNotifications,"toggle persists across new native config entries");
gui.Model.IsOpen=true;Click(SettingsAction.Defaults);Check(!SettingsRuntime.ShowArrangeNotifications&&config.Saved["ShowArrangeNotifications"]=="False","reset restores default-off notifications");gui.Close();

GameGridInventory Inventory(){var i=new GameGridInventory();i.Add(new GameItem{identifier="probe",Name="ordinary",modifiedShape=GridShape.Rect(1,2,8,5)});return i;}
(PixelWindow,TreeNodeRender) Window(GameGridInventory i,string name="normal")
{var root=new PixelElement();root.children.Add(i);var w=new PixelWindow{Visible=true,childElement=root,titleString=name};WindowsHandler.current!.visibleWindows.Add(w);return(w,new TreeNodeRender{window=w});}
void Clear(){OpenInventoryBatch.Clear();WindowsHandler.current=new();EventSystem.current=new();EmporiumEntry.Instance=null;}
void Drain(){while(OpenInventoryBatch.PendingCount>0){OpenInventoryBatch.Tick();MelonCoroutines.Drain();}}
void Run(GameGridInventory i){SmartArrangeMod.Run(i);MelonCoroutines.Drain();}
void Aim(GameGridInventory i,TreeNodeRender parent){var go=new GameObject();var n=go.AddComponent<TreeNodeRender>();n.element=i;n.parent=parent;EventSystem.current!.Hits=new(){new RaycastResult{gameObject=go}};}
SettingsRuntime.SetBatch(true);Clear();var showcase=Inventory();var ordinary=Inventory();var (ws,ns)=Window(showcase,"ordinary name");Window(ordinary,"展示柜 Showcase");
EmporiumEntry.Instance=new(){showcaseElement=showcase};
Check(OpenInventories.Snapshot().Count==2,"shared visible-window discovery still includes showcase");
Check(BatchInventoryPolicy.IsShowcase(showcase)&&!BatchInventoryPolicy.IsShowcase(ordinary),"exact native reference, not localized title");
OpenInventoryBatch.Start();Check(OpenInventoryBatch.PendingCount==1,"all-open excludes showcase before counting/queue");Drain();
Check(showcase.Validations==0&&ordinary.Validations==1,"all-open leaves showcase layout untouched");
Clear();showcase=Inventory();Window(showcase);EmporiumEntry.Instance=new(){showcaseElement=showcase};OpenInventoryBatch.Start();Check(OpenInventoryBatch.PendingCount==0,"showcase-only all-open is no target");
Clear();ordinary=Inventory();Window(ordinary);EmporiumEntry.Instance=new(){showcaseElement=Inventory()};OpenInventoryBatch.Start();Check(OpenInventoryBatch.PendingCount==1,"unopened showcase excluded without scanning its contents");EmporiumEntry.Instance!.showcaseElement=ordinary;OpenInventoryBatch.Tick();Check(ordinary.Validations==0,"rechecked showcase binding before dispatch");
Clear();ordinary=Inventory();Window(ordinary);EmporiumEntry.Instance=new();OpenInventoryBatch.Start();OpenInventoryBatch.Tick();MelonCoroutines.Jobs.Single().MoveNext();EmporiumEntry.Instance.showcaseElement=ordinary;MelonCoroutines.Drain();Check(ordinary.Validations==0&&ArrangeFeedback.CurrentNotice!.Outcome==ArrangeOutcome.Cancelled,"rechecked showcase binding before commit");
Clear();showcase=Inventory();(ws,ns)=Window(showcase);EmporiumEntry.Instance=new(){showcaseElement=showcase};Aim(showcase,ns);SettingsRuntime.SetScope(ArrangeShortcutScope.UnderMouse);OpenInventoryBatch.Start();Check(OpenInventoryBatch.PendingCount==1,"under-mouse deliberately includes showcase");Drain();Check(showcase.Validations==1,"under-mouse showcase still applies");
showcase=Inventory();EmporiumEntry.Instance.showcaseElement=showcase;var owner=new ItemContextHandler{currentInventory=showcase};Input.Frame();NativeSmartMenu.Open(owner);
typeof(ContextTriggerPatch).GetMethod("Prefix",BindingFlags.Static|BindingFlags.NonPublic)!.Invoke(null,new object[]{owner,NativeSmartMenu.Button!,false});MelonCoroutines.Drain();Check(showcase.Validations==1,"actual context menu smart callback may arrange showcase");NativeSmartMenu.Restore();
Clear();ordinary=Inventory();Window(ordinary);OpenInventoryBatch.Clear();SettingsRuntime.SetScope(ArrangeShortcutScope.AllOpen);OpenInventoryBatch.Start();Drain();Check(ordinary.Validations==1,"null native entry does not exclude normal grids");

string ErrorSince(int start,string phase)
{
    var found=MelonLogger.Lines.Skip(start).Where(s=>s.Contains("SIA_SORT_ERROR BEGIN")).ToArray();Check(found.Length==1,"one atomic error block for "+phase);
    string block=found[0];var begin=Regex.Match(block,@"SIA_SORT_ERROR BEGIN id=([^\r\n]+)").Groups[1].Value;
    Check(block.EndsWith("SIA_SORT_ERROR END id="+begin),"matching BEGIN/END id "+phase);
    Check(block.Contains("version=3.17.47-mono.1")&&block.Contains("PRIMARY EXCEPTION (complete):")&&block.Contains("stage="+phase),"version/phase/primary present "+phase);
    blocks.Add(block);return block;
}
int start=MelonLogger.Lines.Count;var inv=Inventory();inv.inventoryShape=null!;Run(inv);var block=ErrorSince(start,"capture");Check(block.Contains("Inventory has no grid shape")&&ArrangeFeedback.CurrentNotice!.Outcome==ArrangeOutcome.Failed&&!SmartArrangeMod.Busy,"capture failure searchable and busy released");
start=MelonLogger.Lines.Count;inv=Inventory();MelonLogger.BeforeMsg=s=>{if(s.StartsWith("Smart arrange request:")){MelonLogger.BeforeMsg=null;((GlobalArrangeController)typeof(SmartArrangeMod).GetField("Search",BindingFlags.Static|BindingFlags.NonPublic)!.GetValue(null)!).Reset();}};SmartArrangeMod.Run(inv);MelonCoroutines.Drain();
block=ErrorSince(start,"solve");Check(block.Contains("ObjectDisposedException")&&block.Contains("AggregateException")&&block.Contains("SearchSession.Advance"),"real worker fault retains aggregate, inner exception and stack");
start=MelonLogger.Lines.Count;inv=Inventory();inv.OnShapeCheck=()=>throw new InvalidOperationException("precheck-root",new IOException("nested-detail"));Run(inv);block=ErrorSince(start,"commit");Check(block.Contains("precheck-root")&&block.Contains("nested-detail")&&block.Contains("rollback=not-attempted"),"precheck primary/inner captured without invented rollback");
start=MelonLogger.Lines.Count;inv=Inventory();inv.RejectSlot=true;Run(inv);block=ErrorSince(start,"commit");Check(block.Contains("Game slot/state validation rejected")&&block.Contains("rollback=restored-verified")&&inv.childItems[0].modifiedShape.minX==8,"slot rejection verifies rollback and reports root");
start=MelonLogger.Lines.Count;inv=Inventory();inv.OnSlotCheck=()=>throw new IOException("PRIMARY_PLACEMENT");inv.OnValidate=()=>throw new InvalidOperationException("SECONDARY_ROLLBACK");Run(inv);block=ErrorSince(start,"commit");Check(block.Contains("PRIMARY_PLACEMENT")&&block.Contains("SECONDARY_ROLLBACK")&&block.Contains("ROLLBACK EXCEPTION (complete)")&&block.Contains("rollback=failed"),"rollback failure never replaces primary cause");
start=MelonLogger.Lines.Count;inv=Inventory();MelonLogger.BeforeMsg=s=>{if(s.StartsWith("Smart arrange success:")){MelonLogger.BeforeMsg=null;throw new IOException("AFTER_COMMIT");}};Run(inv);block=ErrorSince(start,"post-commit");Check(block.Contains("AFTER_COMMIT")&&block.Contains("rollback=restored-verified")&&inv.childItems[0].modifiedShape.minX==8,"post-commit failure restores and logs same request");MelonLogger.BeforeMsg=null;
start=MelonLogger.Lines.Count;inv=Inventory();SmartArrangeMod.Run(inv);MelonCoroutines.Jobs.Single().MoveNext();inv.childItems[0].modifiedShape.minX=7;MelonCoroutines.Drain();block=ErrorSince(start,"capture");Check(block.Contains("category=guard-rejection")&&ArrangeFeedback.CurrentNotice!.Outcome==ArrangeOutcome.InventoryChanged,"guard rejection is searchable but remains cancellation outcome");
start=MelonLogger.Lines.Count;inv=Inventory();SmartArrangeMod.Run(inv);SmartArrangeMod.Lifecycle.Invalidate();MelonCoroutines.Drain();Check(!MelonLogger.Lines.Skip(start).Any(s=>s.Contains("SIA_SORT_ERROR"))&&ArrangeFeedback.CurrentNotice!.Outcome==ArrangeOutcome.Cancelled,"ordinary lifecycle cancellation is not an error");
start=MelonLogger.Lines.Count;inv=Inventory();inv.CanSort=false;Run(inv);Check(!MelonLogger.Lines.Skip(start).Any(s=>s.Contains("SIA_SORT_ERROR"))&&ArrangeFeedback.CurrentNotice!.Outcome==ArrangeOutcome.NotSortable,"native unsortable is not internal error");
start=MelonLogger.Lines.Count;SettingsRuntime.SetNotifications(false);inv=Inventory();inv.RejectSlot=true;Run(inv);block=ErrorSince(start,"commit");Check(ArrangeFeedback.ToastText(false)==""&&block.Contains("validation rejected"),"hidden failure notification still records full error");SettingsRuntime.SetNotifications(true);
start=MelonLogger.Lines.Count;var full=new SortErrorRecord(){Stage="format-check"};full.Write(new Exception(new string('Z',20000),new IOException("inner-complete")));block=ErrorSince(start,"format-check");Check(block.Contains(new string('Z',20000))&&block.Contains("inner-complete"),"error exception text not truncated or replaced by summary");
start=MelonLogger.Lines.Count;inv=Inventory();inv.OnSlotCheck=()=>throw new IOException("APPLY_ROOT");inv.OnValidate=()=>{inv.childItems[0].modifiedShape.minX=9;};Run(inv);block=ErrorSince(start,"commit");Check(block.Contains("APPLY_ROOT")&&block.Contains("Rollback verification failed")&&block.Contains("rollback=failed"),"restoration pose mismatch is reported instead of claiming recovery succeeded");
start=MelonLogger.Lines.Count;SortErrorRecord.External("enumeration-window-skipped",new InvalidOperationException("TARGET_DISCOVERY"),true);block=ErrorSince(start,"enumeration-window-skipped");Check(block.Contains("category=recoverable")&&block.Contains("TARGET_DISCOVERY"),"recoverable selection error uses same full search block");
Check(blocks.Select(s=>Regex.Match(s,@"BEGIN id=([^\r\n]+)").Groups[1].Value).Distinct().Count()==blocks.Count,"request/block ids unique within run");
Check(!MonoDiagnostics.DetailedEnabled&&ModHelper.DataWrites==initialWrites&&ModHelper.DataReads==initialReads,"all failure reports use normal game logger without inventory file IO");
start=MelonLogger.Lines.Count;Run(Inventory());Check(!MelonLogger.Lines.Skip(start).Any(s=>s.Contains("SIA_SORT_ERROR")),"successful arrangement does not emit error block");
EmporiumEntry.Instance=null;mod.OnDisable();var output=args.Length>0?args[0]:".";Directory.CreateDirectory(output);File.WriteAllLines(Path.Combine(output,"update-checks.txt"),labels);File.WriteAllText(Path.Combine(output,"synthetic-error-blocks.txt"),string.Join("\n\n",blocks));
Console.WriteLine($"UPDATE_SAFETY checks={checks}/{checks} notificationsDefaultOff=True nativeShowcaseAllOpenOnly=True uniformErrorBlocks=True primaryAndRollbackRetained=True defaultZeroExportIO=True syntheticOnly=True exit=0");
