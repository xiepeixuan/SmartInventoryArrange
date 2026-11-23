using SmartInventoryArrange;
using UnityEngine;

int checks=0;
void Check(bool yes,string name){checks++;if(!yes)throw new Exception(name);}
var mod=new SmartArrangeMonoMod();mod.Init(new());mod.OnEnable();LocHelper.Code="zh-Hans";GameLanguage.Refresh();
string dataKey=MonoDiagnostics.ModId+"/"+ReleaseNotice.MarkerFile;
var config=ModHelper.GetConfig(MonoDiagnostics.ModId);
string Draw(){GUI.Texts.Clear();GUI.Operations.Clear();SmartInsertStatusGui.Draw();return string.Join("\n",GUI.Texts);}
bool Marked()=>ModHelper.ModDataFileExists(MonoDiagnostics.ModId,ReleaseNotice.MarkerFile);
void Reset()
{
    ReleaseNotice.Initialize();ModHelper.Data.Remove(dataKey);
    Application.isFocused=true;Input.Frame();SettingsRuntime.Gui!.Close();SettingsRuntime.SetReleaseNotices(true);
    SettingsRuntime.SetNotifications(false);ArrangeFeedback.ResetTransient();ModHook.Load();
    LocHelper.Code="zh-Hans";GameLanguage.Refresh();ReleaseNotice.ManualArrangementFinished(ArrangeOutcome.Applied);
}
if(args.Length==2)
{
    ModHelper.DataRoot=Path.GetFullPath(args[1]);SettingsRuntime.SetReleaseNotices(true);ModHook.Load();
    ReleaseNotice.ManualArrangementFinished(ArrangeOutcome.Applied);
    if(args[0]=="write"){Check(!Marked(),"fresh marker");Check(Draw().Contains("放入仓库时按内容选页"),"displays");Check(Marked(),"written");}
    else{Check(Marked(),"read marker in new process");Check(Draw()=="","no repeat");}
    Console.WriteLine($"RELEASE_NOTICE_DISK PASS mode={args[0]} checks={checks}");return;
}
Check(SettingsRuntime.ShowReleaseNotices,"default on");
ModHelper.Data[MonoDiagnostics.ModId+"/release-notice-alt-placement-v1.txt"]="seen";
ModHelper.Data[MonoDiagnostics.ModId+"/release-notice-compact-31764-v1.txt"]="seen";
SettingsRuntime.SetReleaseNotices(true);Check(Draw()==""&&!Marked(),"old announcement marker does not consume the new announcement");
SettingsRuntime.SetReleaseNotices(false);ModHook.Load();Check(Draw()==""&&!Marked(),"opt-out ignores current notice");
SettingsRuntime.Gui!.Activate(SettingsAction.ReleaseNotices);Check(SettingsRuntime.ShowReleaseNotices&&config.Saved["ShowReleaseNotices"]=="True","checkbox saves opt-in");
Check(Draw()==""&&!Marked(),"opening and enabling do not announce");
foreach(var outcome in new[]{ArrangeOutcome.Failed,ArrangeOutcome.Cancelled,ArrangeOutcome.Empty,ArrangeOutcome.NoCandidate})ReleaseNotice.ManualArrangementFinished(outcome);
Check(Draw()==""&&!Marked(),"unsuccessful work does not arm");
var inv=new GameGridInventory(9,6);
inv.Add(new GameItem{identifier="fruit",Name="fruit",uniqueId=88,modifiedShape=GridShape.Rect(1,1,7,5)});
SmartArrangeMod.Run(inv,preserveContainers:true);MelonLoader.MelonCoroutines.Drain();
SettingsIntro.Preempt();OrientationIntro.Preempt();
Check(ArrangeFeedback.CurrentNotice!.Outcome is ArrangeOutcome.Applied or ArrangeOutcome.Unchanged,"real manual keep-in-place controller succeeds");
Check(ReleaseNotice.TryGetText(SmartInsertFeedback.Now).Contains("新功能：放入仓库时按内容选页。")&&Marked(),"keep-in-place arms the release notice independently of onboarding display priority");
ReleaseNotice.Preempt();
SmartArrangeMod.Run(inv);MelonLoader.MelonCoroutines.Drain();
SettingsIntro.Preempt();OrientationIntro.Preempt();
Check(ReleaseNotice.TryGetText(SmartInsertFeedback.Now)==""&&Marked(),"switching to smart mode cannot replay the same release notice");
ReleaseNotice.Initialize();ModHelper.Data.Remove(dataKey);ReleaseNotice.GameLoaded();ArrangeFeedback.ResetTransient();
SmartArrangeMod.Run(inv);MelonLoader.MelonCoroutines.Drain();
Check(ArrangeFeedback.CurrentNotice!.Outcome is ArrangeOutcome.Applied or ArrangeOutcome.Unchanged,"real manual smart controller succeeds");
SettingsRuntime.Gui.Model.IsOpen=true;Check(Draw()==""&&!Marked(),"wait while settings open");SettingsRuntime.Gui.Close();
Application.isFocused=false;Check(Draw()==""&&!Marked(),"background does not consume");Application.isFocused=true;
SettingsRuntime.SetNotifications(true);var normal=ArrangeFeedback.Begin();ArrangeFeedback.Finish(normal,ArrangeOutcome.Applied);
Check(!Draw().Contains("放入仓库时按内容选页")&&!Marked(),"regular notices win");SettingsRuntime.SetNotifications(false);
SettingsIntro.ArrangementFinished(ArrangeOutcome.Applied);
Check(Draw().Contains("你知道吗")&&!Marked(),"onboarding wins");
SettingsIntro.Preempt();
var drawn=Draw();
Check(drawn.Contains("新功能：放入仓库时按内容选页。")&&drawn.Contains("优先放进已有同种物品的页")&&drawn.Contains("不会挪动已有物品")&&drawn.Contains("可在 F6 → 自动功能 中开启或关闭。")&&drawn.Contains("×"),"uses shared toast independent of arrange switch");
var rect=SmartInsertStatusGui.LastBounds;
Check(rect.width==570&&rect.y==24&&Marked(),"shared frame and marker before paint");
Input.Frame();ReleaseNotice.Update(SmartInsertFeedback.Now+4);
Check(ReleaseNotice.RemainingFraction is >.45f and <.55f,"foreground progress");
Application.isFocused=false;ReleaseNotice.FocusChanged();ReleaseNotice.Update(SmartInsertFeedback.Now+30);
Check(Draw()==""&&ReleaseNotice.RemainingFraction>.45f,"focus pauses");
Application.isFocused=true;ReleaseNotice.FocusChanged();ReleaseNotice.Update(SmartInsertFeedback.Now);
Check(Draw().Contains("新功能：放入仓库时按内容选页。"),"focus resumes same notice");
ReleaseNotice.Update(SmartInsertFeedback.Now+9);
Check(Draw()=="","expires and does not replay");
SettingsRuntime.SetReleaseNotices(false);SettingsRuntime.SetReleaseNotices(true);Check(Draw()=="","toggle does not replay");
UnityEngine.SceneManagement.SceneManager.Change();Check(Draw()=="","scene reset hides");ModHook.Load();Check(Draw()=="","new save does not replay");
SettingsRuntime.Gui.Activate(SettingsAction.Defaults);Check(SettingsRuntime.ShowReleaseNotices,"restore defaults on");
SettingsRuntime.SetReleaseNotices(true);Check(Draw()==""&&Marked(),"defaults keep seen state");

Reset();Draw();
rect=SmartInsertStatusGui.LastBounds;
Input.Frame();Input.mousePosition=new(rect.x+rect.width-17,Screen.height-rect.y-12);Input.MouseDown=true;ReleaseNotice.Update(SmartInsertFeedback.Now);
Check(ReleaseNotice.BlocksPointer,"close press prevents click-through");
Input.Frame();Input.MouseUp=true;ReleaseNotice.Update(SmartInsertFeedback.Now);
Check(ReleaseNotice.BlocksPointer&&Draw()=="","close release prevents click-through and never replays");
Reset();ModHelper.BeforeWrite=(path,_)=>{if(path==ReleaseNotice.MarkerFile)throw new IOException("probe");};
Check(Draw()==""&&!Marked(),"persistence failure does not show unrecorded notice");ModHelper.BeforeWrite=null;
foreach(var (locale,label,hint,heading) in new[]{
    ("zh-Hans","有新功能时显示提示","每条只显示一次","新功能：放入仓库时按内容选页。"),
    ("en","Show new-feature notices","Each appears only once","New: Choose storage tabs by contents."),
    ("ru","Подсказки о новых возможностях","Каждая — только один раз","Новое: выбор вкладки по содержимому.")})
foreach(var screen in new[]{(1920,1080),(1280,720),(800,600),(480,360)})
{
    Reset();Screen.width=screen.Item1;Screen.height=screen.Item2;LocHelper.Code=locale;GameLanguage.Refresh();
    SettingsRuntime.Gui.Model.IsOpen=true;GUI.Texts.Clear();GUI.Operations.Clear();SettingsRuntime.Gui.Draw();
    Check(GUI.Texts.Contains(label)&&GUI.Texts.Contains(hint),"localized settings label and gray help "+locale);
    var row=UnifiedSettingsGui.Bounds(SettingsAction.ReleaseNotices);
    var ordinary=UnifiedSettingsGui.Bounds(SettingsAction.Notifications);
    var orientation=UnifiedSettingsGui.Bounds(SettingsAction.DefaultOrientation);
    Check(orientation.y+orientation.height<ordinary.y&&ordinary.y+ordinary.height<row.y,"independent checkbox in prompts group");
    using var ops=System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(GUI.Operations));
    var op=ops.RootElement.EnumerateArray().Single(x=>x.GetProperty("kind").GetString()=="text"&&x.GetProperty("text").GetString()==hint);
    var r=op.GetProperty("r");
    var style=new GUIStyle{fontSize=op.GetProperty("size").GetInt32(),wordWrap=true};
    Check(style.CalcHeight(new GUIContent(hint),r.GetProperty("width").GetSingle())<=r.GetProperty("height").GetSingle()&&
        r.GetProperty("y").GetSingle()>=row.y&&r.GetProperty("y").GetSingle()+r.GetProperty("height").GetSingle()<=row.y+row.height,"inline hint fits prompt row");
    SettingsRuntime.Gui.Close();Check(Draw().Contains(heading)&&SmartInsertStatusGui.LastBounds.width<=Screen.width-20&&SmartInsertStatusGui.LastBounds.height<=Screen.height-20,"localized notice fits viewport");
}
SmartInventoryArrange.InstanceOrderInfo Fruit(string id,string stable,int? score)
{
    var item=new Il2Cpp.GameItem{identifier=id,Name="same",itemTypes=new(){"FOOD"}};
    if(score is int value)item.state.dict["BERRY_CONDITION_INT"]=new(){valueInt=value};
    return InstanceOrderNative.Read(item,stable);
}
var grades=new[]{Fruit("be_lychee_fruit","a",null),Fruit("be_lychee_fruit","b",-1),Fruit("be_lychee_fruit","c",1),Fruit("be_lychee_fruit","d",2)};
Check(grades.OrderBy(x=>x,Comparer<InstanceOrderInfo>.Create(InstanceOrder.Compare)).Select(x=>x.StableId).SequenceEqual(new[]{"d","c","b","a"}),"brewing fruit descending and missing last");
foreach(var id in new[]{"wine_berry","be_lychee_seed","be_pulp_lychee_fruit","other_fruit"})
{
    var low=Fruit(id,"a",-1);var high=Fruit(id,"b",2);
    Check(low.BrewingFruitQuality==null&&high.BrewingFruitQuality==null&&InstanceOrder.Compare(low,high)<0,"non-target retains original stable order "+id);
}
mod.OnDisable();
Console.WriteLine($"RELEASE_NOTICE PASS checks={checks}/{checks} noNetwork=True UnityGameLaunched=False");
