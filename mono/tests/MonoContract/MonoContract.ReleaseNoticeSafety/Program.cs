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
    LocHelper.Code="zh-Hans";GameLanguage.Refresh();ReleaseNotice.SmartArrangementFinished(ArrangeOutcome.Applied);
}
if(args.Length==2)
{
    ModHelper.DataRoot=Path.GetFullPath(args[1]);SettingsRuntime.SetReleaseNotices(true);ModHook.Load();
    ReleaseNotice.SmartArrangementFinished(ArrangeOutcome.Applied);
    if(args[0]=="write"){Check(!Marked(),"fresh marker");Check(Draw().Contains("新功能"),"displays");Check(Marked(),"written");}
    else{Check(Marked(),"read marker in new process");Check(Draw()=="","no repeat");}
    Console.WriteLine($"RELEASE_NOTICE_DISK PASS mode={args[0]} checks={checks}");return;
}
Check(SettingsRuntime.ShowReleaseNotices,"default on");
SettingsRuntime.SetReleaseNotices(true);Check(Draw()==""&&!Marked(),"no notice before a save loads");
SettingsRuntime.SetReleaseNotices(false);ModHook.Load();Check(Draw()==""&&!Marked(),"opt-out ignores current notice");
SettingsRuntime.Gui!.Activate(SettingsAction.ReleaseNotices);Check(SettingsRuntime.ShowReleaseNotices&&config.Saved["ShowReleaseNotices"]=="True","checkbox saves opt-in");
Check(Draw()==""&&!Marked(),"opening and enabling do not announce");
foreach(var outcome in new[]{ArrangeOutcome.Failed,ArrangeOutcome.Cancelled,ArrangeOutcome.Empty,ArrangeOutcome.NoCandidate})ReleaseNotice.SmartArrangementFinished(outcome);
Check(Draw()==""&&!Marked(),"unsuccessful work does not arm");
var inv=new GameGridInventory(9,6);
inv.Add(new GameItem{identifier="fruit",Name="fruit",uniqueId=88,modifiedShape=GridShape.Rect(1,1,7,5)});
SmartArrangeMod.Run(inv,preserveContainers:true);MelonLoader.MelonCoroutines.Drain();
SettingsIntro.Preempt();OrientationIntro.Preempt();
Check(ReleaseNotice.TryGetText(SmartInsertFeedback.Now)==""&&!Marked(),"preserve mode does not trigger update notice");
SmartArrangeMod.Run(inv);MelonLoader.MelonCoroutines.Drain();
Check(ArrangeFeedback.CurrentNotice!.Outcome is ArrangeOutcome.Applied or ArrangeOutcome.Unchanged,"real manual smart controller succeeds");
SettingsRuntime.Gui.Model.IsOpen=true;Check(Draw()==""&&!Marked(),"wait while settings open");SettingsRuntime.Gui.Close();
Application.isFocused=false;Check(Draw()==""&&!Marked(),"background does not consume");Application.isFocused=true;
SettingsRuntime.SetNotifications(true);var normal=ArrangeFeedback.Begin();ArrangeFeedback.Finish(normal,ArrangeOutcome.Applied);
Check(!Draw().Contains("新功能")&&!Marked(),"regular notices win");SettingsRuntime.SetNotifications(false);
SettingsIntro.ArrangementFinished(ArrangeOutcome.Applied);
Check(Draw().Contains("你知道吗")&&!Marked(),"onboarding wins");
SettingsIntro.Preempt();
var drawn=Draw();
Check(drawn.Contains("新功能：按住 Alt 强制放置")&&drawn.Contains("按 F6 打开设置")&&drawn.Contains("×"),"uses shared toast independent of arrange switch");
var rect=SmartInsertStatusGui.LastBounds;
Check(rect.width==570&&rect.y==24&&Marked(),"shared frame and marker before paint");
Input.Frame();ReleaseNotice.Update(SmartInsertFeedback.Now+4);
Check(ReleaseNotice.RemainingFraction is >.45f and <.55f,"foreground progress");
Application.isFocused=false;ReleaseNotice.FocusChanged();ReleaseNotice.Update(SmartInsertFeedback.Now+30);
Check(Draw()==""&&ReleaseNotice.RemainingFraction>.45f,"focus pauses");
Application.isFocused=true;ReleaseNotice.FocusChanged();ReleaseNotice.Update(SmartInsertFeedback.Now);
Check(Draw().Contains("新功能：按住 Alt 强制放置"),"focus resumes same notice");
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
    ("zh-Hans","接收版本更新提示","有新功能或重大更新时，会在屏幕顶部短暂提示，每条只显示一次。","新功能：按住 Alt 强制放置"),
    ("en","Show version update notices","New features or major updates are briefly shown at the top of the screen. Each notice appears only once.","New: Hold Alt to force placement"),
    ("ru","Показывать уведомления об обновлениях","Новые функции и крупные обновления кратко показываются в верхней части экрана. Каждое уведомление появляется только один раз.","Новое: принудительное размещение с Alt")})
foreach(var screen in new[]{(1920,1080),(1280,720),(800,600),(480,360)})
{
    Reset();Screen.width=screen.Item1;Screen.height=screen.Item2;LocHelper.Code=locale;GameLanguage.Refresh();
    SettingsRuntime.Gui.Model.IsOpen=true;GUI.Texts.Clear();GUI.Operations.Clear();SettingsRuntime.Gui.Draw();
    Check(GUI.Texts.Contains(label)&&GUI.Texts.Contains(hint),"localized settings label and gray help "+locale);
    var row=UnifiedSettingsGui.Bounds(SettingsAction.ReleaseNotices);
    var ordinary=UnifiedSettingsGui.Bounds(SettingsAction.Notifications);
    var orientation=UnifiedSettingsGui.Bounds(SettingsAction.DefaultOrientation);
    Check(ordinary.y+ordinary.height<row.y&&row.y+row.height<orientation.y,"independent checkbox below arrange toggle");
    using var ops=System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(GUI.Operations));
    var op=ops.RootElement.EnumerateArray().Single(x=>x.GetProperty("kind").GetString()=="text"&&x.GetProperty("text").GetString()==hint);
    var r=op.GetProperty("r");
    var style=new GUIStyle{fontSize=op.GetProperty("size").GetInt32(),wordWrap=true};
    Check(style.CalcHeight(new GUIContent(hint),r.GetProperty("width").GetSingle())<=r.GetProperty("height").GetSingle()&&
        r.GetProperty("y").GetSingle()+r.GetProperty("height").GetSingle()<orientation.y,"hint wraps without clipping");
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
