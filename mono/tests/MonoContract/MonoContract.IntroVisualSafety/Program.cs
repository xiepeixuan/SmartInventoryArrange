using SmartInventoryArrange;
using UnityEngine;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;

int checks=0;void Check(bool value,string label){checks++;if(!value)throw new Exception(label);}
SmartArrangeMonoMod? mod=null;
void Fresh(string locale="zh-Hans",int w=1920,int h=1080)
{
    mod?.OnDisable();
    foreach(var f in typeof(OrientationIntro).GetFields(BindingFlags.Static|BindingFlags.NonPublic).Where(f=>!f.IsLiteral))
        f.SetValue(null,f.FieldType==typeof(bool)?false:f.FieldType==typeof(double)?(f.Name=="_lastNow"?-1d:0d):f.FieldType==typeof(int)?(f.Name=="_blockedPointerFrame"?-1:0):f.FieldType==typeof(Rect)?default(Rect):throw new Exception(f.Name));
    ModHelper.Configs.Clear();ModHelper.Data.Clear();ModHelper.DataRoot=null;ModHelper.BeforeWrite=null;ModHelper.BeforeRead=null;ModHelper.BeforeExists=null;
    ModHelper.Data[MonoDiagnostics.ModId+"/"+SettingsRuntime.AutoInsertMigrationFile]="completed";
    ModHelper.GetConfig(MonoDiagnostics.ModId).Saved["ExperimentalDefaultOrientation"]="False";
    Application.isFocused=true;Screen.width=w;Screen.height=h;Input.Frame();WindowsHandler.current=new();ItemMouseDragHandler.current=null;
    GameLanguage.Reset();LocHelper.Code=locale;mod=new();mod.Init(new());mod.OnEnable();GameLanguage.Refresh();
    GUI.enabled=true;GUI.color=GUI.contentColor=Color.white;GUI.depth=0;
}
void Offer()=>OrientationIntro.ArrangementFinished(false,ArrangeOutcome.Applied);
JsonElement[] Draw()
{
    GUI.Operations.Clear();GUI.Texts.Clear();SmartInsertStatusGui.Draw();
    return JsonDocument.Parse(JsonSerializer.Serialize(GUI.Operations)).RootElement.EnumerateArray().Select(x=>x.Clone()).ToArray();
}
float P(JsonElement x,string key)=>x.GetProperty("r").GetProperty(key).GetSingle();
float C(JsonElement x,string key)=>x.GetProperty("color").GetProperty(key).GetSingle();
JsonElement[] Bars(JsonElement[] rows)=>rows.Where(x=>x.GetProperty("kind").GetString()=="fill"&&P(x,"height")==2).ToArray();
void FrameCheck(JsonElement[] rows)
{
    Check(rows[0].GetProperty("kind").GetString()=="fill"&&Math.Abs(C(rows[0],"r")-.30f)<.001f&&Math.Abs(C(rows[0],"g")-.40f)<.001f,"same outer frame");
    Check(rows[1].GetProperty("kind").GetString()=="fill"&&Math.Abs(C(rows[1],"r")-.09f)<.001f&&Math.Abs(C(rows[1],"b")-.13f)<.001f,"same inner background");
}
string output=args.Length>0?args[0]:".";Directory.CreateDirectory(output);int layouts=0;
foreach(var locale in new[]{"zh-Hans","en","ru"})foreach(var screen in new[]{(1920,1080),(1280,720),(800,600),(480,360),(320,240)})
{
    Fresh(locale,screen.Item1,screen.Item2);Offer();string plain=OrientationIntro.TryGetText(100);var rows=Draw();FrameCheck(rows);
    var text=rows.Where(x=>x.GetProperty("kind").GetString()=="text").ToArray();
    string heading=locale=="zh-Hans"?"你知道吗：":locale=="ru"?"Знаете ли вы?":"Did you know?";
    var title=text.Single(x=>x.GetProperty("text").GetString()==heading);
    Check(Math.Abs(C(title,"r")-242/255f)<.001f&&Math.Abs(C(title,"g")-179/255f)<.001f,"warm title color in actual GUI.Label "+locale);
    Check(rows.Any(x=>x.GetProperty("kind").GetString()=="fill"&&Math.Abs(C(x,"r")-69/255f)<.001f&&Math.Abs(C(x,"g")-51/255f)<.001f),"warm badge background");
    var action=text.Single(x=>x.GetProperty("text").GetString()!.Contains("<color=#8AD5EB>"));
    Check(action.GetProperty("rich").GetBoolean(),"actual Unity style enables rich text");
    string name=locale=="zh-Hans"?"物品不旋转，保持原版方向":locale=="ru"?"Не вращать предметы: исходная ориентация":"Do not rotate items; keep vanilla orientation";
    Check(action.GetProperty("text").GetString()!.Contains("<color=#8AD5EB>"+name+"</color>"),"localized setting highlighted, not plain tags "+locale);
    string combined=string.Concat(text.Where(x=>x.GetProperty("text").GetString()!="×").Select(x=>x.GetProperty("text").GetString()));
    Check(Regex.Replace(combined,"<[^>]*>|\\s", "")==Regex.Replace(plain,"\\s", ""),"approved words preserved in full "+locale);
    var keycap=rows.Single(x=>x.GetProperty("kind").GetString()=="fill"&&Math.Abs(C(x,"r")-86/255f)<.001f&&Math.Abs(C(x,"g")-99/255f)<.001f);
    Check(P(keycap,"x")>=P(action,"x")&&P(keycap,"x")+P(keycap,"width")<=P(action,"x")+P(action,"width"),"keycap inside actual action line");
    Check(P(keycap,"y")>=P(action,"y")&&P(keycap,"y")+P(keycap,"height")<=P(action,"y")+P(action,"height"),"keycap aligns with first text line");
    var panel=SmartInsertStatusGui.LastBounds;
    foreach(var row in rows)
    {
        Check(P(row,"x")>=panel.x&&P(row,"y")>=panel.y&&P(row,"x")+P(row,"width")<=panel.x+panel.width+.01f&&P(row,"y")+P(row,"height")<=panel.y+panel.height+.01f,"all draw bounds inside panel "+locale+screen);
        if(row.GetProperty("kind").GetString()!="text"||!row.GetProperty("wrap").GetBoolean())continue;
        var style=new GUIStyle{fontSize=row.GetProperty("size").GetInt32(),richText=true,wordWrap=true,padding=new RectOffset(0,0,0,0)};
        Check(style.CalcHeight(new GUIContent(row.GetProperty("text").GetString()!),P(row,"width"))<=P(row,"height")+.01f,"rich text not clipped "+locale+screen);
    }
    Check(panel.width<=Screen.width-20&&panel.height<=Screen.height-20,"small-screen complete layout");
    var bars=Bars(rows);Check(bars.Length==2&&P(bars[0],"width")==P(bars[1],"width"),"time bar starts full");
    Check(Math.Abs(C(bars[1],"b")-232/255f)<.001f&&P(bars[1],"y")==panel.y+panel.height-3,"accent bar at bottom inside original frame");
    File.WriteAllText(Path.Combine(output,$"visual-{locale}-{screen.Item1}x{screen.Item2}.json"),JsonSerializer.Serialize(GUI.Operations));layouts++;
}

Fresh();SettingsRuntime.Gui!.Model.TrySet(SettingsBinding.Open,new SettingsHotkey(KeyCode.F8,Ctrl:true),out _);Offer();OrientationIntro.TryGetText(100);var rebound=Draw();
Check(GUI.Texts.Any(t=>t.Contains("Ctrl+F8"))&&!GUI.Texts.Any(t=>t.Contains("F6")),"actual rebound hotkey displayed");
float reboundWidth=rebound.Single(x=>x.GetProperty("kind").GetString()=="fill"&&Math.Abs(C(x,"r")-86/255f)<.001f).GetProperty("r").GetProperty("width").GetSingle();
Check(reboundWidth>50,"keycap grows with rebound combo");

Fresh();Offer();OrientationIntro.TryGetText(100);var full=Draw();float fullWidth=P(Bars(full)[1],"width");
Input.Frame();OrientationIntro.Update(104);var half=Draw();Check(Math.Abs(OrientationIntro.RemainingFraction-.5f)<.001f&&Math.Abs(P(Bars(half)[1],"width")-fullWidth/2)<.01f,"four foreground seconds halves existing eight-second bar");
File.WriteAllText(Path.Combine(output,"visual-half.json"),JsonSerializer.Serialize(GUI.Operations));
Application.isFocused=false;OrientationIntro.FocusChanged(false);Input.Frame();OrientationIntro.Update(9000);Check(Draw().Length==0,"no background drawing");
Application.isFocused=true;OrientationIntro.FocusChanged(true);Input.Frame();OrientationIntro.Update(10000);var resumed=Draw();
Check(Math.Abs(P(Bars(resumed)[1],"width")-fullWidth/2)<.01f,"background time leaves bar unchanged");
Input.Frame();OrientationIntro.Update(10003);var near=Draw();Check(Math.Abs(P(Bars(near)[1],"width")-fullWidth/8)<.01f,"bar shrinks continuously without countdown numbers");
Input.Frame();OrientationIntro.Update(10004);Check(Draw().Length==0&&OrientationIntro.RemainingFraction==0,"bar and tip expire together at eight seconds");Offer();Check(Draw().Length==0,"styling never re-arms consumed tip");

Fresh();ModHelper.Data[MonoDiagnostics.ModId+"/"+OrientationIntro.MarkerFile]="seen";OrientationIntro.Initialize();
SettingsRuntime.SetNotifications(true);var notice=ArrangeFeedback.Begin();ArrangeFeedback.Finish(notice,ArrangeOutcome.Applied);
var normal=Draw();FrameCheck(normal);Check(normal.Length==3&&Bars(normal).Length==0,"ordinary notice remains two fills and one plain label, no timer/badge");
Check(!normal.Last().GetProperty("rich").GetBoolean(),"ordinary notice style untouched");

Fresh();Offer();GUI.enabled=false;GUI.depth=42;GUI.color=new(.1f,.2f,.3f,.4f);GUI.contentColor=new(.2f,.3f,.4f,.5f);var savedColor=GUI.color;var savedContent=GUI.contentColor;
Draw();Check(!GUI.enabled&&GUI.depth==42&&GUI.color==savedColor&&GUI.contentColor==savedContent,"all shared GUI state restored");
mod!.OnDisable();Console.WriteLine($"INTRO_VISUAL PASS checks={checks}/{checks} actualUnityDrawCalls=True warmBadge=True richSetting=True reboundKeycap=True foregroundBar8s=True backgroundPaused=True ordinaryUnchanged=True localizedLayouts={layouts} UnityGameLaunched=False exit=0");
