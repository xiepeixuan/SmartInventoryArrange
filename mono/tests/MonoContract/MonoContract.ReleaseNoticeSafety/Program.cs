using SmartInventoryArrange;
using UnityEngine;

int checks=0;
void Check(bool yes,string name){checks++;if(!yes)throw new Exception(name);}
var mod=new SmartArrangeMonoMod();mod.Init(new());mod.OnEnable();LocHelper.Code="zh-Hans";GameLanguage.Refresh();
const string legacyMarker="release-notice-cross-tab-31773-v1.txt";
const string newHeading="设置页（F6）重新排版了。";
const string fullChinese=newHeading+"分成「整理」「放入物品时」「窗口与提示」三组，每个选项后面都有一句说明，相关选项挂在主选项下面。你原来的设置全部原样保留；整理快捷键和右键菜单移到了「整理」组。2K、4K 屏幕下窗口会跟着放大。";
string dataKey=MonoDiagnostics.ModId+"/"+ReleaseNotice.MarkerFile;
var config=ModHelper.GetConfig(MonoDiagnostics.ModId);
string Draw(){GUI.Texts.Clear();GUI.Operations.Clear();SmartInsertStatusGui.Draw();return string.Join("\n",GUI.Texts);}
double ReleaseNoticeNow()=>SmartInsertFeedback.Now;
bool Marked()=>ModHelper.ModDataFileExists(MonoDiagnostics.ModId,ReleaseNotice.MarkerFile);
void Reset()
{
    ReleaseNotice.Initialize();ModHelper.Data.Remove(dataKey);
    Application.isFocused=true;Input.TestTouches=Array.Empty<Touch>();Input.Frame();SettingsRuntime.Gui!.Close();SettingsRuntime.SetReleaseNotices(true);
    SettingsRuntime.SetNotifications(false);ArrangeFeedback.ResetTransient();ModHook.Load();
    LocHelper.Code="zh-Hans";GameLanguage.Refresh();ReleaseNotice.ManualArrangementFinished(ArrangeOutcome.Applied);
}
if((args.Length is 3 or 4)&&args[0]=="--notice-draw")
{
    NoticeDrawCapture.Run(args[1],args[2],args.Length==4?args[3]:null);
    mod.OnDisable();return;
}
if(args.Length==2)
{
    ModHelper.DataRoot=Path.GetFullPath(args[1]);SettingsRuntime.SetReleaseNotices(true);ModHook.Load();
    if(args[0]=="write")
    {
        ModHelper.WriteModDataFileText(MonoDiagnostics.ModId,legacyMarker,"previous");
        Check(!Marked(),"legacy 3.17.73 marker must not suppress the F6 note");
    }
    else if(args[0]!="read")throw new ArgumentException("Expected write or read.");
    Check(ReleaseNotice.MarkerFile=="release-notice-f6-31781-v1.txt","new marker namespace");
    Check(ModHelper.ModDataFileExists(MonoDiagnostics.ModId,legacyMarker),"legacy marker present on disk");
    ReleaseNotice.ManualArrangementFinished(ArrangeOutcome.Applied);
    if(args[0]=="write")
    {
        Check(Draw().Replace("\n","",StringComparison.Ordinal).Contains(fullChinese,StringComparison.Ordinal),"old marker present: exact new Chinese notice appears");
        Check(!Marked(),"not written on first paint");
        Input.Frame();ReleaseNotice.Update(ReleaseNoticeNow()+5.1);
        Check(Marked(),"new marker written after five visible seconds");
    }
    else
    {
        Check(Marked(),"read new marker in new process");
        Check(Draw()=="","new marker present: no repeat");
    }
    Check(ModHelper.ReadModDataFileText(MonoDiagnostics.ModId,legacyMarker)=="previous","old marker is preserved");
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
SettingsRuntime.SetReleaseNotices(false);ModHook.Load();ReleaseNotice.ManualArrangementFinished(ArrangeOutcome.Applied);Check(Draw()==""&&!Marked(),"opt-out ignores current notice");
SettingsRuntime.Gui!.Activate(SettingsAction.ReleaseNotices);Check(SettingsRuntime.ShowReleaseNotices&&config.Saved["ShowReleaseNotices"]=="True","checkbox saves opt-in");
Check(Draw()==""&&!Marked(),"opening and enabling do not announce");
foreach(var outcome in new[]{ArrangeOutcome.Failed,ArrangeOutcome.Cancelled,ArrangeOutcome.Empty,ArrangeOutcome.NoCandidate})ReleaseNotice.ManualArrangementFinished(outcome);
Check(Draw()==""&&!Marked(),"unsuccessful work does not arm");
var inv=new GameGridInventory(9,6);
inv.Add(new GameItem{identifier="fruit",Name="fruit",uniqueId=88,modifiedShape=GridShape.Rect(1,1,7,5)});
SmartArrangeMod.Run(inv,preserveContainers:true);MelonLoader.MelonCoroutines.Drain();
SettingsIntro.Preempt();OrientationIntro.Preempt();
Check(ArrangeFeedback.CurrentNotice!.Outcome is ArrangeOutcome.Applied or ArrangeOutcome.Unchanged,"real manual keep-in-place controller succeeds");
Check(ReleaseNotice.TryGetText(SmartInsertFeedback.Now).Contains(newHeading)&&!Marked(),"keep-in-place arms the release notice independently of onboarding display priority");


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
Check(!Draw().Contains(newHeading)&&!Marked(),"regular notices win");SettingsRuntime.SetNotifications(false);
SettingsIntro.ArrangementFinished(ArrangeOutcome.Applied);
Check(Draw().Contains("你知道吗")&&!Marked(),"onboarding wins");
SettingsIntro.Preempt();
var drawn=Draw();
Check(drawn.Replace("\n","",StringComparison.Ordinal).Contains(fullChinese,StringComparison.Ordinal)&&drawn.Contains("×"),"uses shared toast independent of arrange switch");
var rect=SmartInsertStatusGui.LastBounds;
Check(rect.width==570&&rect.y==24&&!Marked(),"shared frame without early marker");
Input.Frame();ReleaseNotice.Update(SmartInsertFeedback.Now+4);
Check(ReleaseNotice.RemainingFraction is >.6f and <.9f,"foreground progress");
Application.isFocused=false;ReleaseNotice.FocusChanged();ReleaseNotice.Update(SmartInsertFeedback.Now+30);
Check(Draw()==""&&ReleaseNotice.RemainingFraction>.6f,"focus pauses");
Application.isFocused=true;ReleaseNotice.FocusChanged();ReleaseNotice.Update(SmartInsertFeedback.Now);
Check(Draw().Contains(newHeading),"focus resumes same notice");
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
Check(Draw().Contains(newHeading)&&!Marked(),"marker failure is not a premature dismissal");Input.Frame();ReleaseNotice.Update(ReleaseNoticeNow()+6);Check(!Marked(),"failed marker remains unread");ModHelper.BeforeWrite=null;
foreach(var (locale,label,heading) in new[]{
    ("zh-Hans","有新功能时",newHeading),
    ("en","New features","F6 settings have a new layout."),
    ("ru","О новом","Обновили окно настроек (F6).")})
foreach(var screen in new[]{(1920,1080),(1280,720),(800,600),(480,360)})
{
    Reset();Screen.width=screen.Item1;Screen.height=screen.Item2;LocHelper.Code=locale;GameLanguage.Refresh();
    SettingsRuntime.Gui.Model.IsOpen=true;GUI.Texts.Clear();GUI.Operations.Clear();SettingsRuntime.Gui.Draw();
    Check(GUI.Texts.Contains(label),"localized notification caption "+locale);
    var row=UnifiedSettingsGui.Bounds(SettingsAction.ReleaseNotices);
    var ordinary=UnifiedSettingsGui.Bounds(SettingsAction.Notifications);
    var orientation=UnifiedSettingsGui.Bounds(SettingsAction.DefaultOrientation);
    Check(orientation.y+orientation.height<row.y&&ordinary.y==row.y&&ordinary.x+ordinary.width<=row.x,"independent checkboxes on the compact prompt row");
    using var ops=System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(GUI.Operations));
    var op=ops.RootElement.EnumerateArray().Single(x=>x.GetProperty("kind").GetString()=="text"&&x.GetProperty("text").GetString()==label);
    var r=op.GetProperty("r");
    Check(r.GetProperty("x").GetSingle()>=row.x-.1f&&r.GetProperty("x").GetSingle()+r.GetProperty("width").GetSingle()<=row.x+row.width+.1f&&
        Math.Abs(r.GetProperty("y").GetSingle()-row.y)<.1f,"localized caption stays inside its own hit area");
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
    var t=SmartInsertFeedback.Now;
    var localized=ReleaseNotice.TryGetText(t);
    int letters=language=="zh-Hans"?localized.Count(c=>c>=0x3400&&c<=0x9fff):localized.Count(char.IsLetter);
    double duration=Math.Max(12,letters/(language=="zh-Hans"?8d:15d));
    Check(ReleaseNotice.DisplaySeconds(localized,language=="zh-Hans")==duration&&
        ReleaseNotice.DisplaySeconds(new string('A',35),false)==12&&
        ReleaseNotice.DisplaySeconds(new string('A',195),false)==13&&
        ReleaseNotice.DisplaySeconds(new string('文',120),true)==15,"minimum and localized duration "+language);
    void Advance(double sec){Draw();Input.Frame();ReleaseNotice.Update(t+sec);}
    void Same(double expected,string label)=>Check(Math.Abs(ReleaseNotice.RemainingFraction-expected)<.0001,label+" "+language);
    Advance(2);
    var panel=SmartInsertStatusGui.LastBounds;
    var position=new Vector2(panel.x+25,Screen.height-panel.y-35);
    Input.mousePosition=new(position.x,position.y);
    Advance(3);Same(1-3/duration,"moving into notice does not retroactively pause");
    Advance(4);Same(1-3/duration,"recent movement pauses");
    Advance(8);Same(1-6/duration,"mouse left still inside cannot prevent countdown");
    Check(Marked()&&!ReleaseNotice.BlocksPointer,"hover does not capture");
    Input.mousePosition=new(position.x+1,position.y);Advance(9);
    Input.TestTouches=new[]{new Touch{fingerId=4,position=position,phase=TouchPhase.Stationary}};
    Advance(10);Same(1-8/duration,"actual touch cancels hover lease");
    Input.TestTouches=Array.Empty<Touch>();
    Input.mousePosition=new(position.x+2,position.y);Advance(11);Same(1-9/duration,"recent touchscreen input cannot pause");
    var remaining=ReleaseNotice.RemainingFraction;
    var group=new ItemMultiSelectHandler{IsGroupDragging=true};ItemMultiSelectHandler.current=group;
    Input.Frame();ReleaseNotice.Update(t+12);
    Check(Draw()==""&&ReleaseNotice.RemainingFraction==remaining,"group drag suspends "+language);
    group.IsGroupDragging=false;Input.Frame();ReleaseNotice.Update(t+13);Input.mousePosition=new(0,0);
    Check(Draw()!="","resumes after drag "+language);
    Input.Frame();ReleaseNotice.Update(t+14);
    Same(remaining-1/duration,"continues same timer");
    SettingsRuntime.SetArrangeAfterInsert(true);
    var grid=new GameGridInventory(3,3);
    PostInsertArrange.RoutedReceipt(grid,SmartArrangeMod.Lifecycle.Generation);
    Input.Frame();ReleaseNotice.Update(t+15);
    Check(PostInsertArrange.PendingCount>0&&Draw()==""&&Math.Abs(ReleaseNotice.RemainingFraction-(remaining-1/duration))<0.0001,"waits for queued post-insert "+language);
    PostInsertArrange.Clear();SettingsRuntime.SetArrangeAfterInsert(false);
    Input.Frame();ReleaseNotice.Update(t+16);
    Check(Draw()!="","resumes after queued post-insert "+language);

    Reset();LocHelper.Code=language;GameLanguage.Refresh();
    t=SmartInsertFeedback.Now;ReleaseNotice.TryGetText(t);
    // Close using the main body without any emulated mouse input.
    Draw();panel=SmartInsertStatusGui.LastBounds;
    position=new(panel.x+22,Screen.height-panel.y-panel.height/2);
    Input.Frame();Input.mousePosition=new(0,0);
    Input.TestTouches=new[]{new Touch{fingerId=4,position=position,phase=TouchPhase.Began}};
    Check(ReleaseNotice.BlocksPointer,"touch body press is guarded before Update");
    ReleaseNotice.Update(t+1);Check(ReleaseNotice.BlocksPointerTail&&!Marked(),"touch body press owns pointer");
    Input.Frame();Input.TestTouches=new[]{new Touch{fingerId=4,position=position,phase=TouchPhase.Ended}};
    ReleaseNotice.Update(t+1.1);
    Check(Marked()&&ReleaseNotice.BlocksPointer&&ReleaseNotice.BlocksPointerTail&&Draw()=="","touch body release closes and cannot click through "+language);
    Input.Frame();Input.TestTouches=Array.Empty<Touch>();
    Check(!ReleaseNotice.BlocksPointer,"pointer tail ends next frame "+language);

    Reset();LocHelper.Code=language;GameLanguage.Refresh();
    t=SmartInsertFeedback.Now;ReleaseNotice.TryGetText(t);Draw();panel=SmartInsertStatusGui.LastBounds;
    Input.Frame();Input.mousePosition=new(panel.x+20,Screen.height-panel.y-panel.height/2);Input.MouseDown=true;
    ReleaseNotice.Update(t+1);Draw();
    Input.Frame();Input.MouseUp=true;ReleaseNotice.Update(t+1.1);
    Check(Marked()&&ReleaseNotice.BlocksPointerTail&&Draw()=="","mouse body click closes with swallowed tail "+language);

    Reset();LocHelper.Code=language;GameLanguage.Refresh();
    t=SmartInsertFeedback.Now;ReleaseNotice.TryGetText(t);
    Draw();panel=SmartInsertStatusGui.LastBounds;
    for(int second=1;second<60;second++)
    {
        Input.mousePosition=new(panel.x+25+second%2,Screen.height-panel.y-panel.height/2);
        Advance(second);
    }
    Check(ReleaseNotice.RemainingFraction>0&&Marked(),"continuous hover can pause until the cap "+language);
    Advance(60);Check(ReleaseNotice.RemainingFraction==0&&Marked()&&Draw()=="","sixty second hard cap includes continual hover "+language);

    Reset();LocHelper.Code=language;GameLanguage.Refresh();
    t=SmartInsertFeedback.Now;ReleaseNotice.TryGetText(t);Draw();
    group.IsGroupDragging=true;Application.isFocused=false;
    ReleaseNotice.FocusChanged();Input.Frame();ReleaseNotice.Update(t+60);
    Check(ReleaseNotice.RemainingFraction==0&&Marked(),"hard cap includes hidden periods and marks read "+language);
    group.IsGroupDragging=false;Application.isFocused=true;
    ReleaseNotice.Cancel();SettingsRuntime.SetReleaseNotices(false);SettingsRuntime.Gui!.Model.IsOpen=true;
    SettingsRuntime.Gui.Activate(SettingsAction.ReplayReleaseNotice);
    Check(!SettingsRuntime.Gui.Model.IsOpen&&Draw()!=""&&Marked()&&!SettingsRuntime.ShowReleaseNotices,"F6 replay despite seen/opt-out "+language);
    ItemMultiSelectHandler.current=null;
}
var grades=new[]{Fruit("be_lychee_fruit","a",null),Fruit("be_lychee_fruit","b",-1),Fruit("be_lychee_fruit","c",1),Fruit("be_lychee_fruit","d",2)};
Check(grades.OrderBy(x=>x,Comparer<InstanceOrderInfo>.Create(InstanceOrder.Compare)).Select(x=>x.StableId).SequenceEqual(new[]{"d","c","b","a"}),"brewing fruit descending and missing last");
foreach(var id in new[]{"wine_bottle","be_lychee_seed","be_pulp_lychee_fruit","other_fruit"})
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
