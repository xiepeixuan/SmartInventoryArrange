using SmartInventoryArrange;
using UnityEngine;
using System.Reflection;
using System.Text.Json;

int checks=0;void Check(bool value,string label){checks++;if(!value)throw new Exception(label);}
string dataKey=MonoDiagnostics.ModId+"/"+OrientationIntro.MarkerFile;
SmartArrangeMonoMod? mod=null;
void Fresh(bool enabled=false,bool keepData=false,string? disk=null)
{
    mod?.OnDisable();
    foreach(var f in typeof(OrientationIntro).GetFields(BindingFlags.Static|BindingFlags.NonPublic).Where(f=>!f.IsLiteral))
    {
        object value=f.FieldType==typeof(bool)?false:f.FieldType==typeof(double)?(f.Name=="_lastNow"?-1d:0d):f.FieldType==typeof(int)?(f.Name=="_blockedPointerFrame"?-1:0):f.FieldType==typeof(Rect)?default(Rect):throw new Exception(f.Name);
        f.SetValue(null,value);
    }
    ModHelper.Configs.Clear();if(!keepData)ModHelper.Data.Clear();
    ModHelper.BeforeWrite=null;ModHelper.BeforeRead=null;ModHelper.BeforeExists=null;ModHelper.DataRoot=disk;
    if(disk==null)ModHelper.Data[MonoDiagnostics.ModId+"/"+SettingsRuntime.AutoInsertMigrationFile]="completed";
    var config=ModHelper.GetConfig(MonoDiagnostics.ModId);config.Saved["ExperimentalDefaultOrientation"]=enabled.ToString();
    Application.isFocused=true;Screen.width=1920;Screen.height=1080;Input.Frame();WindowsHandler.current=new();ItemMouseDragHandler.current=null;
    GameLanguage.Reset();LocHelper.Code="zh-Hans";
    mod=new();mod.Init(new());mod.OnEnable();GameLanguage.Refresh();
}
void Offer()=>OrientationIntro.ArrangementFinished(false,ArrangeOutcome.Applied);
void Painted()=>OrientationIntro.Painted(new(900,24,22,22));
string Text(double now)=>OrientationIntro.TryGetText(now);
void Step(double now){Input.Frame();OrientationIntro.Update(now);}
void Draw(){GUI.Operations.Clear();GUI.Texts.Clear();SmartInsertStatusGui.Draw();}
bool Marked()=>ModHelper.ModDataFileExists(MonoDiagnostics.ModId,OrientationIntro.MarkerFile);

if(args.Length>1&&args[0].StartsWith("--persist-",StringComparison.Ordinal))
{
    string disk=Path.GetFullPath(args[1]);Fresh(disk:disk);
    if(args[0]=="--persist-write")
    {
        Check(!Marked(),"new process has no intro marker");Offer();Check(Text(100).StartsWith("你知道吗："),"first process displays intro");Check(Marked(),"marker physically persisted");
        Console.WriteLine($"INTRO_PERSIST_WRITE PASS checks={checks} marker={OrientationIntro.MarkerFile} actualFiles=True exit=0");return;
    }
    Check(Marked(),"second process sees disk marker");
    SettingsRuntime.SetDefaultOrientation(true);SettingsRuntime.SetDefaultOrientation(false);SettingsRuntime.Gui!.Activate(SettingsAction.Defaults);
    SettingsRuntime.SceneChanged();Offer();Check(Text(100)=="","fresh process never repeats after new-to-vertical/defaults/scene");
    mod!.OnDisable();mod.OnEnable();Offer();Check(Text(200)=="","disable and reenable never repeats");
    Console.WriteLine($"INTRO_PERSIST_READ PASS checks={checks} newProcess=True switchedBack=True defaults=True scene=True reenable=True repeated=False exit=0");return;
}

Fresh();Check(!SettingsRuntime.ShowArrangeNotifications&&!SettingsRuntime.DefaultOrientation&&!SettingsRuntime.AutoInsert,"existing defaults unchanged");
Check(!Marked()&&Text(0)=="","does not show on game start or container opening");
foreach(var outcome in new[]{ArrangeOutcome.Failed,ArrangeOutcome.Cancelled,ArrangeOutcome.NoCandidate,ArrangeOutcome.Empty,ArrangeOutcome.NotSortable,ArrangeOutcome.InventoryChanged})
{OrientationIntro.ArrangementFinished(false,outcome);Check(Text(0)==""&&!Marked(),"non-success does not consume/display "+outcome);}
Offer();Check(!Marked(),"queuing is not showing");
SettingsRuntime.Gui!.Model.IsOpen=true;Check(Text(0)==""&&!Marked(),"settings window delays unshown intro");SettingsRuntime.Gui.Close();
Application.isFocused=false;Check(Text(0)==""&&!Marked(),"background does not consume");Application.isFocused=true;
ItemMouseDragHandler.current=new(){IsDraggingItem=true};Check(Text(0)==""&&!Marked(),"dragging does not consume");ItemMouseDragHandler.current=null;
var running=ArrangeFeedback.Begin();SettingsRuntime.SetNotifications(true);ArrangeFeedback.Finish(running,ArrangeOutcome.Applied);Draw();
Check(!Marked()&&GUI.Texts.Any(t=>t.Contains("已完成")),"normal result has priority and does not consume intro");
SettingsRuntime.SetNotifications(false);Draw();
var expected="你知道吗：除枪械外，所有物品（比如肉块、针剂）都可以按原版方向摆放，不会被转成竖放。这次更新还大幅优化了这种排列方式的效果。按 F6 打开设置，勾选\"物品不旋转，保持原版方向\"即可开启。这条提示只出现一次。这个功能还在完善中，欢迎试用并留言反馈，谢谢！";
Check(string.Concat(GUI.Texts.Where(t=>t!="×").Select(t=>System.Text.RegularExpressions.Regex.Replace(t,"<[^>]*>|\\s", "")))==System.Text.RegularExpressions.Regex.Replace(expected,"\\s", ""),"full exact approved Chinese copy");Check(Marked(),"marker saved before first paint");
Check(!SettingsRuntime.DefaultOrientation&&!SettingsRuntime.ShowArrangeNotifications,"tip changes no option");
var paints=JsonDocument.Parse(JsonSerializer.Serialize(GUI.Operations));
var fills=paints.RootElement.EnumerateArray().Where(x=>x.GetProperty("kind").GetString()=="fill").ToArray();
Check(fills.Length>=2&&Math.Abs(fills[0].GetProperty("color").GetProperty("r").GetSingle()-.30f)<.001f&&Math.Abs(fills[1].GetProperty("color").GetProperty("r").GetSingle()-.09f)<.001f,"reuses exact normal-notice frame colors");
Check(GUI.Texts.Contains("×")&&SmartInsertStatusGui.LastBounds.width==570&&SmartInsertStatusGui.LastBounds.y==24,"same top location and close target");
SettingsRuntime.SetDefaultOrientation(true);SettingsRuntime.SetDefaultOrientation(false);Offer();Check(Text(1)=="","switching new then vertical never re-arms");
SettingsRuntime.Gui!.Activate(SettingsAction.Defaults);SettingsRuntime.SceneChanged();mod!.OnDisable();mod.OnEnable();Offer();Check(Text(2)=="","reset/scene/re-enable never re-arms");
Fresh(keepData:true);Offer();Check(Text(3)=="","new static state reloads persistent acknowledgement");

Fresh(enabled:true);Check(Marked(),"already enabled player permanently acknowledged without showing");SettingsRuntime.SetDefaultOrientation(false);Offer();Check(Text(0)=="","already enabled then vertical remains suppressed");
Fresh();ModHelper.Data[dataKey]="";OrientationIntro.Initialize();Offer();Check(Text(0)=="","even incomplete existing marker fails closed");
Fresh();ModHelper.BeforeWrite=(path,text)=>{if(path==OrientationIntro.MarkerFile)throw new IOException("write failed");};Offer();Check(Text(0)==""&&!Marked(),"write failure does not show unrecorded tip");
int writes=ModHelper.DataWrites;for(int i=0;i<100;i++){Offer();Step(i);Check(Text(i)=="","failed persistence remains suppressed");}Check(ModHelper.DataWrites==writes,"write failure not retried every frame");
Fresh();ModHelper.BeforeRead=path=>{if(path==OrientationIntro.MarkerFile)throw new IOException("readback failed");};Offer();Check(Text(0)==""&&Marked(),"readback failure suppresses and leaves consumed marker");
Fresh(keepData:true);Offer();Check(Text(0)=="","confirmed or partial marker never re-displays after restart");
Fresh();ModHelper.BeforeExists=path=>{if(path==OrientationIntro.MarkerFile)throw new IOException("read failed");};OrientationIntro.Initialize();Offer();Check(Text(0)=="","marker read failure fails closed");ModHelper.BeforeExists=null;

Fresh();Offer();Check(Text(100).Length>0,"clock starts with first show");Painted();Step(101);Painted();Step(102);Check(Text(102).Length>0,"two seconds not expired");
Application.isFocused=false;OrientationIntro.FocusChanged(false);Step(9000);Application.isFocused=true;OrientationIntro.FocusChanged(true);Step(10000);Check(Text(10000).Length>0,"background pause does not expire or fast-forward");
for(int i=1;i<=5;i++){Painted();Step(10000+i);Check(Text(10000+i).Length>0,"visible foreground duration "+i);}
Painted();Step(10006);Check(Text(10006)=="","expires after exactly eight painted foreground seconds");Offer();Check(Text(20000)=="","expiry never re-arms");
Fresh();Offer();Text(0);Step(0);for(int i=1;i<=30;i++)Step(i);Check(Text(30).Length>0,"unpainted time is not display time");
for(int i=1;i<=8;i++){Painted();Step(30+i);}Check(Text(40)=="","real clock independent from game pause delta");
Fresh();Offer();Text(0);Painted();SettingsRuntime.SetNotifications(true);var notice=ArrangeFeedback.Begin();ArrangeFeedback.Finish(notice,ArrangeOutcome.Applied);Draw();
SettingsRuntime.SetNotifications(false);Offer();Check(Text(1)=="","new ordinary result preempts permanently, without using its order slot");

Fresh();Offer();Draw();var panel=SmartInsertStatusGui.LastBounds;var close=new Rect(panel.x+panel.width-28,panel.y+4,22,22);
Input.Frame();Input.mousePosition=new(close.x+close.width/2,Screen.height-close.y-close.height/2);Input.MouseDown=true;OrientationIntro.Update(SmartInsertFeedback.Now);
Check(OrientationIntro.BlocksPointer,"close press blocks click-through");
Input.Frame();Input.MouseUp=true;OrientationIntro.Update(SmartInsertFeedback.Now);Check(OrientationIntro.BlocksPointer&&Text(1)=="","close release consumed and tip ended");
Input.Frame();Check(!OrientationIntro.BlocksPointer,"no pointer capture after release frame");Offer();Check(Text(2)=="","closed introduction never reappears");

string output=args.Length>0?args[0]:".";Directory.CreateDirectory(output);int layouts=0;
foreach(var locale in new[]{"zh-Hans","en","ru"})foreach(var screen in new[]{(1920,1080),(1280,720),(800,600),(480,360),(320,240)})
{
    Fresh();LocHelper.Code=locale;GameLanguage.Refresh();Screen.width=screen.Item1;Screen.height=screen.Item2;Offer();Draw();
    var data=JsonDocument.Parse(JsonSerializer.Serialize(GUI.Operations));var rows=data.RootElement.EnumerateArray().Where(x=>x.GetProperty("kind").GetString()=="text"&&x.GetProperty("wrap").GetBoolean()).ToArray();
    Check(rows.Length==3,"complete lead, action and footer");
    Check(GUI.Texts.Contains(locale=="zh-Hans"?"你知道吗：":locale=="ru"?"Знаете ли вы?":"Did you know?"),"correct game language "+locale);
    foreach(var t in rows)
    {
        string body=t.GetProperty("text").GetString()!;var r=t.GetProperty("r");
        var style=new GUIStyle{fontSize=t.GetProperty("size").GetInt32(),wordWrap=true,richText=t.GetProperty("rich").GetBoolean(),padding=new RectOffset(0,0,0,0)};
        Check(style.CalcHeight(new GUIContent(body),r.GetProperty("width").GetSingle())<=r.GetProperty("height").GetSingle(),"entire copy fits "+locale+screen);
    }
    Check(SmartInsertStatusGui.LastBounds.width<=Screen.width-20&&SmartInsertStatusGui.LastBounds.height<=Screen.height-20,"responsive toast within screen");
    File.WriteAllText(Path.Combine(output,$"intro-{locale}-{screen.Item1}x{screen.Item2}.json"),JsonSerializer.Serialize(GUI.Operations));layouts++;
}
Fresh();SettingsRuntime.Gui!.Model.TrySet(SettingsBinding.Open,new SettingsHotkey(KeyCode.F8),out _);Offer();Check(Text(0).Contains("按 F8 打开设置"),"uses actual rebound settings key");
OrientationIntro.ResetTransient();int reads=ModHelper.DataReads,exists=ModHelper.DataExistsChecks;for(int i=0;i<1000;i++){Step(i);Text(i);}Check(ModHelper.DataReads==reads&&ModHelper.DataExistsChecks==exists,"consumed tip performs no per-frame storage I/O");

Fresh();var inventory=new GameGridInventory();inventory.Add(new GameItem{identifier="probe",Name="probe",modifiedShape=GridShape.Rect(1,2,8,5)});
SmartArrangeMod.Run(inventory);MelonLoader.MelonCoroutines.Drain();Check(ArrangeFeedback.CurrentNotice!.Outcome is ArrangeOutcome.Applied or ArrangeOutcome.Unchanged,"real controller succeeds");Check(Text(0).Length>0,"real completion hook schedules tip with ordinary notifications off");
mod!.OnDisable();Console.WriteLine($"ORIENTATION_INTRO PASS checks={checks}/{checks} lifetimeOnce=True persistedBeforePaint=True toggleBackSuppressed=True resetReloadSuppressed=True ioFailureClosed=True focusClock=True priority=True localizedLayouts={layouts} sharedFrame=True closeNoClickThrough=True actualController=True UnityGameLaunched=False exit=0");
