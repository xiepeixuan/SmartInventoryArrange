using SmartInventoryArrange;
using UnityEngine;
using System.Text.Json;
using System.Reflection;

int checks=0;
void Check(bool value,string label){checks++;if(!value)throw new Exception(label);}
bool Near(float a,float b)=>Math.Abs(a-b)<.02f;
bool Same(Rect a,Rect b)=>Near(a.x,b.x)&&Near(a.y,b.y)&&Near(a.width,b.width)&&Near(a.height,b.height);
var mod=new SmartArrangeMonoMod();mod.Init(new());mod.OnEnable();
var config=ModHelper.GetConfig(MonoDiagnostics.ModId);var gui=SettingsRuntime.Gui!;
Check(SettingsRuntime.PreserveMenuEnabled,"menu already defaults on");
Check(!SettingsRuntime.AutoInsert&&!SettingsRuntime.DefaultOrientation&&!SettingsRuntime.ShowArrangeNotifications,"unrelated opt-ins remain off");
SettingsRuntime.SetBatch(true);
var modeLabels=new[]{"保留容器和机器排列","Keep Containers & Machines","Сохранять контейнеры и машины"};
var menuLabels=new[]{"显示“保留容器和机器排列”","Show “Keep Containers & Machines”","Показывать «Сохранять контейнеры и машины»"};
var hints=new[]{
    "选\"保留容器和机器排列\"时，有储物窗口的容器、机器、充能器、电池和能量阵列保持原位，其他物品绕开它们整理。",
    "With \"Keep Containers & Machines\" selected, containers with storage windows, machines, chargers, batteries and energy arrays stay in place; other items are arranged around them.",
    "При выборе «Сохранять контейнеры и машины» контейнеры с окном хранения, машины, зарядные устройства, батареи и энергетические массивы остаются на месте; остальные предметы сортируются вокруг них."
};
var openLabels=new[]{"打开本窗口的按键","Open this window","Клавиша открытия окна"};
var promptLabels=new[]{"整理时显示提示","Show arrange prompts","Показывать подсказки при сортировке"};
string dir=args.Length>0?args[0]:".";Directory.CreateDirectory(dir);
List<TextDraw> Draw(string filename)
{
    GUI.Operations.Clear();GUI.Texts.Clear();gui.Draw();
    string json=JsonSerializer.Serialize(GUI.Operations);File.WriteAllText(Path.Combine(dir,filename+".json"),json);
    using var data=JsonDocument.Parse(json);
    return data.RootElement.EnumerateArray().Where(x=>x.GetProperty("kind").GetString()=="text").Select(x=>
    {var r=x.GetProperty("r");return new TextDraw(x.GetProperty("text").GetString()!,new(r.GetProperty("x").GetSingle(),r.GetProperty("y").GetSingle(),r.GetProperty("width").GetSingle(),r.GetProperty("height").GetSingle()),x.GetProperty("size").GetInt32(),x.GetProperty("wrap").GetBoolean());}).ToList();
}
void Click(SettingsAction action)
{
    var r=UnifiedSettingsGui.Bounds(action);
    Input.Frame();Input.mousePosition=new(r.x+r.width/2,Screen.height-r.y-r.height/2);Input.MouseDown=true;gui.Update();
    Input.Frame();Input.mousePosition=new(r.x+r.width/2,Screen.height-r.y-r.height/2);Input.MouseUp=true;gui.Update();
}
void CheckLayout(List<TextDraw> text,string hint,int language,bool preserve)
{
    var panel=UnifiedSettingsGui.Panel();float sy=panel.height/UnifiedSettingsGui.LayoutHeight;
    Check(panel.x>=9.9f&&panel.y>=9.9f&&panel.x+panel.width<=Screen.width-9.9f&&panel.y+panel.height<=Screen.height-9.9f,"panel in viewport");
    var controls=Enum.GetValues<SettingsAction>().Where(a=>a!=SettingsAction.None).Select(UnifiedSettingsGui.Bounds).ToArray();
    Check(controls.All(r=>r.x>=panel.x&&r.y>=panel.y&&r.x+r.width<=panel.x+panel.width+.02f&&r.y+r.height<=panel.y+panel.height+.02f),"all hit rectangles stay in panel");
    Check(!controls.SelectMany((a,i)=>controls.Skip(i+1).Select(b=>a.x<b.x+b.width&&b.x<a.x+a.width&&a.y<b.y+b.height&&b.y<a.y+a.height)).Any(x=>x),"no overlapping mouse targets");
    Check(text.Count(x=>x.Text==hint)==1,"hint always visible in both modes");
    Check(text.Any(x=>x.Text==modeLabels[language])&&text.Any(x=>x.Text==menuLabels[language]),"consistent names in all languages");
    var open=text.Single(x=>x.Text==openLabels[language]);var normal=text.Single(x=>x.Text==promptLabels[language]);
    Check(open.Size==normal.Size&&!open.Wrap,"window key uses main option font");
    foreach(var t in text.Where(t=>t.Wrap))
    {
        var style=new GUIStyle{fontSize=t.Size,wordWrap=true};
        Check(style.CalcHeight(new GUIContent(t.Text),t.Rect.width)<=t.Rect.height+.01,"full measured hint fits");
        Check(t.Rect.y+t.Rect.height<=UnifiedSettingsGui.Bounds(SettingsAction.AutoInsertStatus).y+.01,"hint above status");
        var owner=t.Text==hint?SettingsAction.ModePreserve:t.Text.Contains("Firearms")||t.Text.Contains("枪械")||t.Text.Contains("Огнестрельное")?SettingsAction.DefaultOrientation:SettingsAction.AutoInsert;
        var r=UnifiedSettingsGui.Bounds(owner);
        Check(Near((t.Rect.y-r.y-r.height)/sy,4),"uniform four-unit help gap");
    }
    var mode=UnifiedSettingsGui.Bounds(SettingsAction.ModePreserve);var scope=UnifiedSettingsGui.Bounds(SettingsAction.ScopeMouse);
    {
        var help=text.Single(x=>x.Text==hint);Check(help.Rect.y>mode.y+mode.height&&help.Rect.y+help.Rect.height<scope.y,"mode hint before scope");
    }
    var menu=UnifiedSettingsGui.Bounds(SettingsAction.PreserveEnabled);var key=UnifiedSettingsGui.Bounds(SettingsAction.OpenModify);
    Check(!text.Any(t=>t.Wrap&&t.Rect.y>menu.y&&t.Rect.y<key.y),"no menu-section gray hint");
    var footer=text.Single(t=>t.Text==GameLanguage.Text("修改后自动保存","Changes are saved automatically"));
    Check(Near((panel.y+panel.height-footer.Rect.y-footer.Rect.height)/sy,12),"twelve-unit footer bottom inset");
    Check(text.Single(t=>t.Text==modeLabels[language]).Rect.y==mode.y,"draw and pointer share mode bounds");
    Check(((GUIStyle)typeof(UnifiedSettingsGui).GetField("_hint",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(gui)!).alignment==TextAnchor.UpperLeft,"help top aligned");
}
var locales=new[]{"zh-Hans","en","ru"};int pairs=0;
for(int n=0;n<locales.Length;n++)foreach(var screen in new[]{(1920,1080),(1280,720),(800,600),(480,360)})
{
    gui.Close();Screen.width=screen.Item1;Screen.height=screen.Item2;LocHelper.Code=locales[n];GameLanguage.Reset();GameLanguage.Refresh();
    SettingsRuntime.SetShortcutPreserve(false);SettingsRuntime.SetPreserve(true);gui.Model.IsOpen=true;
    string id=$"draw-{locales[n]}-{screen.Item1}x{screen.Item2}";
    var smart=Draw(id+"-smart");CheckLayout(smart,hints[n],n,false);
    var panel=UnifiedSettingsGui.Panel();var row=UnifiedSettingsGui.Bounds(SettingsAction.ModePreserve);var key=UnifiedSettingsGui.Bounds(SettingsAction.ArrangeModify);
    Click(SettingsAction.ModePreserve);
    var keep=Draw(id+"-preserve");CheckLayout(keep,hints[n],n,true);
    var expanded=UnifiedSettingsGui.Panel();
    Check(Near(panel.x,expanded.x)&&Near(panel.y,expanded.y),"window top anchor stable on expand");
    Check(Same(row,UnifiedSettingsGui.Bounds(SettingsAction.ModePreserve))&&Same(key,UnifiedSettingsGui.Bounds(SettingsAction.ArrangeModify)),"mode and key controls never move");
    Check(Same(panel,expanded),"both modes keep identical panel geometry");
    Check(config.Saved["ArrangeShortcutMode"]=="Preserve","actual click saves preserve");
    Click(SettingsAction.PreserveEnabled);Check(!SettingsRuntime.PreserveMenuEnabled,"menu visibility toggles independently");
    Check(Draw(id+"-menu-hidden").Any(t=>t.Text==hints[n]),"hidden menu does not hide selected-mode help");
    Click(SettingsAction.ModeSmart);var collapsed=Draw(id+"-collapsed");
    Check(collapsed.Any(t=>t.Text==hints[n])&&Same(panel,UnifiedSettingsGui.Panel()),"smart mode retains help and exact panel geometry");
    Click(SettingsAction.PreserveEnabled);Check(Draw(id+"-menu-enabled-smart").Any(t=>t.Text==hints[n]),"help remains visible independently of menu setting");
    Click(SettingsAction.ScopeAll);Check(SettingsRuntime.ShortcutScope==ArrangeShortcutScope.AllOpen,"scope clickable after collapse");
    Click(SettingsAction.ScopeMouse);Check(SettingsRuntime.ShortcutScope==ArrangeShortcutScope.UnderMouse,"scope second click correct");
    var owner=new Il2Cpp.ItemContextHandler();NativeSmartMenu.Open(owner);
    Check(NativeSmartMenu.PreserveButton!.Text==modeLabels[n],"right-click mode name matches F6");NativeSmartMenu.Restore();
    Check(config.Labels["PreserveContainersMenuEnabled"]()==menuLabels[n]&&config.Labels["ShowArrangeNotifications"]()==promptLabels[n],"native config labels consistent");
    pairs++;
}
SettingsRuntime.SetShortcutPreserve(true);SettingsRuntime.SetBatch(false);
Check(Draw("draw-disabled-preserve").Any(t=>t.Text==hints[2]),"selection retained when shortcut disabled");
Click(SettingsAction.ModeSmart);Check(SettingsRuntime.ShortcutPreserve,"disabled mode row remains noninteractive");
gui.Activate(SettingsAction.Defaults);
Check(SettingsRuntime.PreserveMenuEnabled&&!SettingsRuntime.AutoInsert&&!SettingsRuntime.DefaultOrientation&&!SettingsRuntime.ShowArrangeNotifications&&!SettingsRuntime.ShortcutPreserve,"Reset All defaults unchanged");
SettingsRuntime.SetPreserve(false);gui.Close();mod.OnDisable();config.Entries.Clear();mod.Init(new());mod.OnEnable();gui=SettingsRuntime.Gui!;
Check(!SettingsRuntime.PreserveMenuEnabled,"saved hidden menu not forcibly enabled");
Check(gui.Model.Open==SettingsHotkey.DefaultOpen,"default F6 retained");mod.OnDisable();
Console.WriteLine($"CONTEXTUAL_SETTINGS PASS checks={checks}/{checks} locales=3 screens=4 pairs={pairs} alwaysHint=True stableLayout=True stableAnchor=True inputBounds=True menuIndependent=True defaultsPreserved=True linkedProduction=True UnityGameLaunched=False exit=0");

sealed record TextDraw(string Text,Rect Rect,int Size,bool Wrap);
