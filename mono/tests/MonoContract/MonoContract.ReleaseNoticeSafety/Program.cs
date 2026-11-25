using SmartInventoryArrange;
using UnityEngine;

int checks=0;
void Check(bool yes,string name){checks++;if(!yes)throw new Exception(name);}
var mod=new SmartArrangeMonoMod();mod.Init(new());mod.OnEnable();LocHelper.Code="zh-Hans";GameLanguage.Refresh();
string dataKey=MonoDiagnostics.ModId+"/"+ReleaseNotice.MarkerFile;
var config=ModHelper.GetConfig(MonoDiagnostics.ModId);
string Draw(){GUI.Texts.Clear();GUI.Operations.Clear();SmartInsertStatusGui.Draw();return string.Join("\n",GUI.Texts);}
double ReleaseNoticeNow()=>SmartInsertFeedback.Now;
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
    if(args[0]=="write"){Check(!Marked(),"fresh marker");Check(Draw().Contains("跨页归类（默认关闭）"),"displays");Check(!Marked(),"not written on first paint");Input.Frame();ReleaseNotice.Update(ReleaseNoticeNow()+5.1);Check(Marked(),"written after five visible seconds");}
    else{Check(Marked(),"read marker in new process");Check(Draw()=="","no repeat");}
    Console.WriteLine($"RELEASE_NOTICE_DISK PASS mode={args[0]} checks={checks}");return;
}
SortErrorRecord.External("version-contract",new Exception("test record"));
var record=MelonLoader.MelonLogger.Lines.Last(x=>x.Contains("stage=version-contract"));
var expectedVersion=typeof(SortErrorRecord).Assembly.GetName().Version!;
Check(record.Split('\n').Any(l=>l.TrimEnd() == "version=81.2.3-rc.4")&&expectedVersion.Major==81,"error records use actual informational assembly version");
Check(SettingsRuntime.ShowReleaseNotices,"default on");
ModHelper.Data[MonoDiagnostics.ModId+"/release-notice-alt-placement-v1.txt"]="seen";
ModHelper.Data[MonoDiagnostics.ModId+"/release-notice-compact-31764-v1.txt"]="seen";
ModHelper.Data[MonoDiagnostics.ModId+"/release-notice-page-routing-31768-v1.txt"]="seen";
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
Check(ReleaseNotice.TryGetText(SmartInsertFeedback.Now).Contains("新实验功能：跨页归类（默认关闭）")&&!Marked(),"keep-in-place arms the release notice independently of onboarding display priority");


Input.mousePosition=new(0,0);ReleaseNotice.Painted(new Rect(10,10,400,150),new Rect(380,12,20,20));Input.Frame();ReleaseNotice.Update(ReleaseNoticeNow()+5.1);Check(Marked(),"manual preserve marker after paint");ReleaseNotice.Cancel();
SmartArrangeMod.Run(inv);MelonLoader.MelonCoroutines.Drain();
SettingsIntro.Preempt();OrientationIntro.Preempt();
Check(ReleaseNotice.TryGetText(SmartInsertFeedback.Now)==""&&Marked(),"switching to smart mode cannot replay the same release notice");
ReleaseNotice.Initialize();ModHelper.Data.Remove(dataKey);ReleaseNotice.GameLoaded();ArrangeFeedback.ResetTransient();

SmartArrangeMod.Run(inv);MelonLoader.MelonCoroutines.Drain();
Check(ArrangeFeedback.CurrentNotice!.Outcome is ArrangeOutcome.Applied or ArrangeOutcome.Unchanged,"real manual smart controller succeeds");
SettingsRuntime.SetNotifications(false);SettingsRuntime.Gui.Model.IsOpen=true;Check(Draw()==""&&!Marked(),"wait while settings open");SettingsRuntime.Gui.Close();
Application.isFocused=false;Check(Draw()==""&&!Marked(),"background does not consume");Application.isFocused=true;
SettingsRuntime.SetNotifications(true);var normal=ArrangeFeedback.Begin();ArrangeFeedback.Finish(normal,ArrangeOutcome.Applied);
Check(!Draw().Contains("跨页归类（默认关闭）")&&!Marked(),"regular notices win");SettingsRuntime.SetNotifications(false);
SettingsIntro.ArrangementFinished(ArrangeOutcome.Applied);
Check(Draw().Contains("你知道吗")&&!Marked(),"onboarding wins");
SettingsIntro.Preempt();
var drawn=Draw();
Check(drawn.Contains("新实验功能：跨页归类（默认关闭）")&&drawn.Contains("每次最多挪 3 件，可以撤销")&&drawn.Contains("功能还在实验中")&&drawn.Contains("「放入仓库时按内容选页」下开启")&&drawn.Contains("×"),"uses shared toast independent of arrange switch");
var rect=SmartInsertStatusGui.LastBounds;
Check(rect.width==570&&rect.y==24&&!Marked(),"shared frame without early marker");
Input.Frame();ReleaseNotice.Update(SmartInsertFeedback.Now+4);
Check(ReleaseNotice.RemainingFraction is >.6f and <.9f,"foreground progress");
Application.isFocused=false;ReleaseNotice.FocusChanged();ReleaseNotice.Update(SmartInsertFeedback.Now+30);
Check(Draw()==""&&ReleaseNotice.RemainingFraction>.6f,"focus pauses");
Application.isFocused=true;ReleaseNotice.FocusChanged();ReleaseNotice.Update(SmartInsertFeedback.Now);
Check(Draw().Contains("新实验功能：跨页归类（默认关闭）"),"focus resumes same notice");
ReleaseNotice.Update(SmartInsertFeedback.Now+6);Draw();Input.Frame();ReleaseNotice.Update(SmartInsertFeedback.Now+35);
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
Check(ReleaseNotice.BlocksPointer&&Marked()&&Draw()=="","close release prevents click-through and never replays");
Reset();ModHelper.BeforeWrite=(path,_)=>{if(path==ReleaseNotice.MarkerFile)throw new IOException("probe");};
Check(Draw().Contains("跨页归类")&&!Marked(),"marker failure is not a premature dismissal");Input.Frame();ReleaseNotice.Update(ReleaseNoticeNow()+6);Check(!Marked(),"failed marker remains unread");ModHelper.BeforeWrite=null;
foreach(var (locale,label,hint,heading) in new[]{
    ("zh-Hans","有新功能时显示提示","每条只显示一次","新实验功能：跨页归类（默认关闭）"),
    ("en","Show new-feature notices","Each appears only once","New experiment: Sort across tabs"),
    ("ru","Подсказки о новых возможностях","Каждая — только один раз","Новая функция: распределение между вкладками")})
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
foreach(var language in new[]{"zh-Hans","en","ru"})
{
    Reset();LocHelper.Code=language;GameLanguage.Refresh();Input.mousePosition=new(0,0);
    var t=500d;
    var localized=ReleaseNotice.TryGetText(t);
    int letters=language=="zh-Hans"?localized.Count(c=>c>=0x3400&&c<=0x9fff):localized.Count(char.IsLetter);
    double duration=Math.Max(12,letters/(language=="zh-Hans"?8d:15d));
    Check(duration>12&&ReleaseNotice.DisplaySeconds(new string('A',35),false)==12,"minimum and localized duration "+language);
    Draw();Input.Frame();ReleaseNotice.Update(t+2);
    var before=ReleaseNotice.RemainingFraction;
    Check(Math.Abs(before-(1-2/duration))<0.0001&&!Marked(),"localized elapsed fraction "+language);
    var panel=SmartInsertStatusGui.LastBounds;
    Input.mousePosition=new(panel.x+25,Screen.height-panel.y-35);
    Draw();Input.Frame();ReleaseNotice.Update(t+6);
    Check(ReleaseNotice.RemainingFraction==before&&Marked()&&!ReleaseNotice.BlocksPointer,"panel hover freezes timer; visible threshold counts; no click interception "+language);
    var group=new ItemMultiSelectHandler{IsGroupDragging=true};ItemMultiSelectHandler.current=group;
    Input.Frame();ReleaseNotice.Update(t+200);
    Check(Draw()==""&&ReleaseNotice.RemainingFraction==before,"group drag suspends "+language);
    group.IsGroupDragging=false;
    Input.Frame();ReleaseNotice.Update(t+201);Input.mousePosition=new(0,0);
    Check(Draw()!="","resumes after drag "+language);
    Input.Frame();ReleaseNotice.Update(t+202);
    Check(Math.Abs(ReleaseNotice.RemainingFraction-(before-1/duration))<0.0001,"continues same timer "+language);
    SettingsRuntime.SetArrangeAfterInsert(true);
    var grid=new GameGridInventory(3,3);
    PostInsertArrange.RoutedReceipt(grid,SmartArrangeMod.Lifecycle.Generation);
    Input.Frame();ReleaseNotice.Update(t+203);
    Check(PostInsertArrange.PendingCount>0&&Draw()==""&&Math.Abs(ReleaseNotice.RemainingFraction-(before-1/duration))<0.0001,"waits for queued post-insert "+language);
    PostInsertArrange.Clear();SettingsRuntime.SetArrangeAfterInsert(false);
    Input.Frame();ReleaseNotice.Update(t+204);
    Check(Draw()!="","resumes after queued post-insert "+language);
    ReleaseNotice.Cancel();SettingsRuntime.SetReleaseNotices(false);SettingsRuntime.Gui!.Model.IsOpen=true;
    SettingsRuntime.Gui.Activate(SettingsAction.ReplayReleaseNotice);
    Check(!SettingsRuntime.Gui.Model.IsOpen&&Draw()!=""&&Marked()&&!SettingsRuntime.ShowReleaseNotices,"F6 replay despite seen/opt-out "+language);
    ItemMultiSelectHandler.current=null;
}
var grades=new[]{Fruit("be_lychee_fruit","a",null),Fruit("be_lychee_fruit","b",-1),Fruit("be_lychee_fruit","c",1),Fruit("be_lychee_fruit","d",2)};
Check(grades.OrderBy(x=>x,Comparer<InstanceOrderInfo>.Create(InstanceOrder.Compare)).Select(x=>x.StableId).SequenceEqual(new[]{"d","c","b","a"}),"brewing fruit descending and missing last");
foreach(var id in new[]{"wine_berry","be_lychee_seed","be_pulp_lychee_fruit","other_fruit"})
{
    var low=Fruit(id,"a",-1);var high=Fruit(id,"b",2);
    Check(low.BrewingFruitQuality==null&&high.BrewingFruitQuality==null&&InstanceOrder.Compare(low,high)<0,"non-target retains original stable order "+id);
}
mod.OnDisable();
const string parentKey="StoragePageRoutingByContents", childKey="StoragePageRoutingTabNames", crossKey="StoragePageRoutingCrossPageOptIn";
string migration=MonoDiagnostics.ModId+"/"+SettingsRuntime.TabNamesOptInMigrationFile;
foreach(bool? previousChild in new bool?[]{null,false,true})
foreach(bool? previousParent in new bool?[]{null,false,true})
{
    ModHelper.Configs.Clear();ModHelper.Data.Clear();
    var profile=ModHelper.GetConfig(MonoDiagnostics.ModId);
    if(previousChild is bool child)profile.Saved[childKey]=child.ToString();
    if(previousParent is bool parent)profile.Saved[parentKey]=parent.ToString();
    profile.Saved["ShowReleaseNotices"]="False";
    mod.Init(new());mod.OnEnable();
    Check(!SettingsRuntime.ReferenceTabNames&&((ConfigEntry<bool>)profile.Entries[childKey]).Default==false,"first use tab names off");
    Check(!SettingsRuntime.BatchPageRoom&&((ConfigEntry<bool>)profile.Entries[crossKey]).Default==false,"new and existing published profiles default the cross-tab experiment off");
    Check(SettingsRuntime.RouteByContents==(previousParent??false)&&!SettingsRuntime.ShowReleaseNotices,"parent and release opt-out unchanged");
    Check(ModHelper.Data[migration]=="completed"&&(previousChild!=true||profile.Saved[childKey]=="False"),"migration recorded after reset");
    int writes=ModHelper.DataWrites;
    SettingsRuntime.SetReferenceTabNames(true);
    mod.OnDisable();profile.Entries.Clear();mod.Init(new());mod.OnEnable();
    Check(SettingsRuntime.ReferenceTabNames&&ModHelper.DataWrites==writes,"manual opt-in survives restart");
    Check(SettingsRuntime.RouteByContents==(previousParent??false),"parent still unchanged");
    SettingsRuntime.Gui!.Activate(SettingsAction.Defaults);
    Check(!SettingsRuntime.ReferenceTabNames&&!SettingsRuntime.RouteByContents,"restore defaults keeps tab names off");
    mod.OnDisable();
}
foreach(bool saveFailure in new[]{false,true})
{
    ModHelper.Configs.Clear();ModHelper.Data.Clear();
    var profile=ModHelper.GetConfig(MonoDiagnostics.ModId);
    profile.Saved[childKey]="True";profile.Saved[parentKey]="True";
    profile.FailSave=saveFailure;
    ModHelper.BeforeWrite=saveFailure?null:(path,_)=>{if(path==SettingsRuntime.TabNamesOptInMigrationFile)throw new IOException("migration marker");};
    new SmartArrangeMonoMod().Init(new());
    Check(!SettingsRuntime.ReferenceTabNames&&SettingsRuntime.RouteByContents&&!ModHelper.Data.ContainsKey(migration),"failed migration does not keep old default");
    profile.FailSave=false;ModHelper.BeforeWrite=null;profile.Entries.Clear();
    new SmartArrangeMonoMod().Init(new());
    Check(!SettingsRuntime.ReferenceTabNames&&SettingsRuntime.RouteByContents&&profile.Saved[childKey]=="False"&&ModHelper.Data[migration]=="completed","migration retries");
}
Console.WriteLine($"RELEASE_NOTICE PASS checks={checks}/{checks} noNetwork=True UnityGameLaunched=False");
