using Il2Cpp;
using MelonLoader;
using SmartInventoryArrange;
using UnityEngine;
using System.Reflection;

int checks=0;var labels=new List<string>();
void Check(bool v,string s){checks++;labels.Add(s);if(!v)throw new Exception(s);}
// Ordinary-notification contracts model a user who already saw the separate
// one-time introduction. First-run independence is covered by OrientationIntroSafety.
ModHelper.Data[MonoDiagnostics.ModId+"/"+OrientationIntro.MarkerFile]="seen";
ModHelper.Data[MonoDiagnostics.ModId+"/"+SettingsIntro.MarkerFile]="seen";
ModHelper.Data[MonoDiagnostics.ModId+"/"+ReleaseNotice.MarkerFile]="seen";
var mod=new SmartArrangeMonoMod();mod.Init(new());mod.OnEnable();var config=ModHelper.GetConfig("smart_inventory_arrange");var gui=SettingsRuntime.Gui!;
void Click(SettingsAction a){for(int k=0;k<100;k++){var b=UnifiedSettingsGui.Bounds(a);var panel=UnifiedSettingsGui.Panel();if(b.y>=panel.y&&b.y+b.height<=panel.y+panel.height)break;Input.Frame();Input.mousePosition=new(panel.x+panel.width/2,Screen.height-panel.y-panel.height/2);Input.mouseScrollDelta=new(0,b.y<panel.y?1:-1);gui.Update();Input.mouseScrollDelta=new(0,0);}var r=UnifiedSettingsGui.Bounds(a);Input.mousePosition=new(r.x+r.width/2,Screen.height-r.y-r.height/2);Input.Frame();Input.MouseDown=true;gui.Update();Input.Frame();Input.MouseUp=true;gui.Update();}
void NoVisual(string label)
{
    Check(ArrangeFeedback.ToastText(true)==""&&ArrangeFeedback.ToastText(false)=="",label+" no localized text");
    gui.Close();GUI.Draws=0;ArrangeFeedback.Draw();Check(GUI.Draws==0,label+" no IMGUI draw");
}
Check(!SettingsRuntime.ShowArrangeNotifications,"new preference defaults off");
Check(!config.Entries.ContainsKey("HideArrangeResultNotices"),"legacy preference is not defined or read");
foreach(bool old in new[]{false,true})
{
    mod.OnDisable();config.Saved.Remove("ShowArrangeNotifications");config.Saved["HideArrangeResultNotices"]=old.ToString();config.Entries.Clear();mod.Init(new());mod.OnEnable();gui=SettingsRuntime.Gui!;
    Check(!SettingsRuntime.ShowArrangeNotifications,"legacy hidden-result value does not turn new notifications on: "+old);
}
foreach(var outcome in Enum.GetValues<ArrangeOutcome>())
{
    var n=ArrangeFeedback.Begin(2,5);if(outcome!=ArrangeOutcome.Running)ArrangeFeedback.Finish(n,outcome);
    NoVisual("default-off "+outcome);
    Check(n.Outcome==outcome,"visual gate does not alter state "+outcome);
}
foreach(var text in new[]{"已有整理任务正在执行。","已加入 3 个容器，依次整理。","容器 2/3 已关闭或失效，已跳过。","当前没有打开且可整理的网格容器。"})
{
    ArrangeFeedback.Notice(text,"English "+text);NoVisual("default-off transient "+text);
    SettingsRuntime.SetNotifications(true);NoVisual("discarded hidden transient is not replayed "+text);SettingsRuntime.SetNotifications(false);
}

gui.Model.IsOpen=true;Click(SettingsAction.Notifications);Check(SettingsRuntime.ShowArrangeNotifications&&config.Saved["ShowArrangeNotifications"]=="True","pointer toggles positive option on and persists");
Check(config.Saved["HideArrangeResultNotices"]=="True","obsolete disk value left inert, not modified/migrated");
gui.Close();
foreach(var outcome in Enum.GetValues<ArrangeOutcome>())
{
    var n=ArrangeFeedback.Begin(2,5);if(outcome!=ArrangeOutcome.Running)ArrangeFeedback.Finish(n,outcome);
    Check(ArrangeFeedback.ToastText(false).StartsWith("Container 2/5")&&ArrangeFeedback.ToastText(true).StartsWith("容器 2/5"),"enabled outcome visible "+outcome);
    System.Threading.Thread.Sleep(160);GUI.Draws=0;ArrangeFeedback.Draw();Check(GUI.Draws==3,"enabled outcome draw-only "+outcome);
}
ArrangeFeedback.Notice("已有整理任务正在执行。","An arrangement is already running.");Check(ArrangeFeedback.ToastText(false).Contains("already running"),"enabled busy notice visible");
SettingsRuntime.SetNotifications(false);NoVisual("turning off hides already-visible message immediately");SettingsRuntime.SetNotifications(true);NoVisual("no stale busy replay after reenable");

var running=ArrangeFeedback.Begin(1,3);SettingsRuntime.SetNotifications(false);NoVisual("disable while running");
Check(ReferenceEquals(running,ArrangeFeedback.CurrentNotice)&&running.Outcome==ArrangeOutcome.Running,"disable does not cancel or replace active job");
SettingsRuntime.SetNotifications(true);Check(ArrangeFeedback.ToastText(false).Contains("Arranging"),"reenable during live job shows current progress");
SettingsRuntime.SetNotifications(false);ArrangeFeedback.Finish(running,ArrangeOutcome.Applied);NoVisual("finish while hidden");SettingsRuntime.SetNotifications(true);NoVisual("hidden final result is not replayed");

GameGridInventory Inventory(){var i=new GameGridInventory();i.Add(new GameItem{identifier="probe",Name="x",modifiedShape=GridShape.Rect(1,2,8,5)});return i;}
void Clear(){OpenInventoryBatch.Clear();WindowsHandler.current=new();EmporiumEntry.Instance=null;ArrangeFeedback.ResetTransient();}
PixelWindow Window(GameGridInventory i){var p=new PixelElement();p.children.Add(i);var w=new PixelWindow{Visible=true,childElement=p};WindowsHandler.current!.visibleWindows.Add(w);return w;}
SettingsRuntime.SetNotifications(false);SettingsRuntime.SetBatch(true);Clear();var a=Inventory();var b=Inventory();Window(a);Window(b);
int dataWrites=ModHelper.DataWrites;
OpenInventoryBatch.Start();Check(OpenInventoryBatch.PendingCount==2,"off still queues all real targets");NoVisual("actual queue notice suppressed");
OpenInventoryBatch.Start();NoVisual("actual pending-batch busy notice suppressed");
OpenInventoryBatch.Tick();var job=MelonCoroutines.Jobs.Single();job.MoveNext();NoVisual("actual container x/x running suppressed");
var notice=ArrangeFeedback.CurrentNotice;SmartArrangeMod.Run(Inventory());NoVisual("actual controller busy suppressed");Check(ReferenceEquals(notice,ArrangeFeedback.CurrentNotice),"busy does not replace active notice/job");
MelonCoroutines.Drain();NoVisual("actual first result suppressed");OpenInventoryBatch.Tick();MelonCoroutines.Drain();NoVisual("actual second result suppressed");Check(a.Validations==1&&b.Validations==1&&!SmartArrangeMod.Busy,"off does not stop batch serial execution");
gui.Model.IsOpen=true;GUI.Texts.Clear();gui.Draw();Check(!GUI.Texts.Any(x=>x.Contains("已加入")||x.Contains("已有整理任务")||x.Contains("Queued ")) ,"batch notification cannot leak through settings status");gui.Close();
Clear();a=Inventory();var w=Window(a);OpenInventoryBatch.Start();w.Visible=false;OpenInventoryBatch.Tick();NoVisual("actual skipped-target notice suppressed");
Clear();OpenInventoryBatch.Start();NoVisual("actual no-open-target notice suppressed");

int start=MelonLogger.Lines.Count;a=Inventory();a.RejectSlot=true;SmartArrangeMod.Run(a);MelonCoroutines.Drain();NoVisual("actual failed-sort notice suppressed");
var errors=MelonLogger.Lines.Skip(start).Where(x=>x.Contains("SIA_SORT_ERROR BEGIN")).ToArray();Check(errors.Length==1&&errors[0].Contains("validation rejected")&&errors[0].Contains("restored-verified")&&errors[0].Contains("SIA_SORT_ERROR END"),"off preserves full failure cause and rollback logging");
Check(a.childItems[0].modifiedShape.minX==8&&ArrangeFeedback.CurrentNotice!.Outcome==ArrangeOutcome.Failed,"off preserves genuine rollback and outcome");
Check(ModHelper.DataWrites==dataWrites&&!MonoDiagnostics.DetailedEnabled,"off does not enable detailed inventory exports");

SettingsRuntime.SetNotifications(true);mod.OnDisable();config.Entries.Clear();mod.Init(new());mod.OnEnable();gui=SettingsRuntime.Gui!;Check(SettingsRuntime.ShowArrangeNotifications,"explicit opt-in survives reload");
gui.Model.IsOpen=true;Click(SettingsAction.Defaults);Check(!SettingsRuntime.ShowArrangeNotifications&&config.Saved["ShowArrangeNotifications"]=="False","reset turns all notifications off");
SettingsRuntime.SetNotifications(true);SettingsRuntime.Status("QUEUE_STATUS");SettingsRuntime.SetNotifications(false);gui.Model.IsOpen=true;GUI.Texts.Clear();gui.Draw();Check(!GUI.Texts.Contains("QUEUE_STATUS"),"off clears previously shown settings batch status");
gui.Activate(SettingsAction.OpenModify);GUI.Texts.Clear();gui.Draw();Check(GUI.Texts.Any(x=>x.Contains("Press key… Esc cancels")||x.Contains("请按键… Esc 取消")),"ordinary settings/binding feedback remains functional");gui.Close();
config.FailSave=true;try{SettingsRuntime.SetNotifications(true);}catch(IOException){}config.FailSave=false;Check(SettingsRuntime.ShowArrangeNotifications,"save failure preserves session opt-in");SettingsRuntime.SetNotifications(false);
mod.OnDisable();config.Entries.Clear();mod.Init(new());mod.OnEnable();gui=SettingsRuntime.Gui!;Check(!SettingsRuntime.ShowArrangeNotifications,"explicit opt-out persists across reload");mod.OnDisable();
var dir=args.Length>0?args[0]:".";Directory.CreateDirectory(dir);File.WriteAllLines(Path.Combine(dir,"notification-checks.txt"),labels);
Console.WriteLine($"NOTIFICATIONS_SAFETY checks={checks}/{checks} defaultOff=True allStatesHidden=True transientBusyQueueSkippedHidden=True noStaleReplay=True taskStateUnchanged=True fullErrorLogs=True legacyKeyInert=True persistence=True syntheticOnly=True exit=0");
