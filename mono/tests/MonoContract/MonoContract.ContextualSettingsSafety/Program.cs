using SmartInventoryArrange;
using UnityEngine;
using System.Text.Json;
using static SmartInventoryArrange.SettingsVisualStyle;

int checks=0;
void Check(bool value,string label){checks++;if(!value)throw new Exception(label);}
bool Near(float a,float b)=>Math.Abs(a-b)<.13f;
bool Same(Rect a,Rect b)=>Near(a.x,b.x)&&Near(a.y,b.y)&&Near(a.width,b.width)&&Near(a.height,b.height);
bool Inside(Rect a,Rect b)=>a.x>=b.x-.13f&&a.y>=b.y-.13f&&a.x+a.width<=b.x+b.width+.13f&&a.y+a.height<=b.y+b.height+.13f;
bool Overlap(Rect a,Rect b)=>Math.Min(a.x+a.width,b.x+b.width)-Math.Max(a.x,b.x)>.13f&&Math.Min(a.y+a.height,b.y+b.height)-Math.Max(a.y,b.y)>.13f;
var mod=new SmartArrangeMonoMod();mod.Init(new());mod.OnEnable();
var config=ModHelper.GetConfig(MonoDiagnostics.ModId);var gui=SettingsRuntime.Gui!;
Check(SettingsRuntime.PreserveMenuEnabled&&!SettingsRuntime.AutoInsert&&!SettingsRuntime.DefaultOrientation&&!SettingsRuntime.ShowArrangeNotifications,"original defaults");
var modes=new[]{"保留原位排列","Keep-in-Place Arrange","Сортировка с сохранением мест"};
var hints=new[]{"选中的物品不动，","Leave chosen items in place.","Выбранные вещи остаются на месте."};
bool HasHint(string hint)
{
    if(GUI.Texts.Contains(hint))return true;
    // Word/character wrapping draws one label per line. Check the exact
    // copy across those labels rather than asking that it be a single label.
    string Flat(string text)=>string.Concat(text.Where(c=>!char.IsWhiteSpace(c)));
    var parts=GUI.Texts.ToArray();
    for(int start=0;start<parts.Length;start++)
    for(int count=2;count<=Math.Min(4,parts.Length-start);count++)
        if(Flat(string.Concat(parts.Skip(start).Take(count)))==Flat(hint))return true;
    return false;
}
var locales=new[]{"zh-Hans","en","ru"};
string dir=args.Length>0?args[0]:".";Directory.CreateDirectory(dir);
void Draw()
{GUI.Operations.Clear();GUI.Texts.Clear();gui.Draw();}
void Point(float x,float y)=>Input.mousePosition=new(x,Screen.height-y);
void Click(Rect r)
{
    Point(r.x+r.width/2,r.y+r.height/2);Input.Frame();Input.MouseDown=true;gui.Update();
    Input.Frame();Input.MouseUp=true;gui.Update();Input.Frame();
}
void Scroll(float ticks)
{
    var p=UnifiedSettingsGui.Panel();Point(p.x+p.width/2,p.y+p.height/2);Input.Frame();
    Input.mouseScrollDelta=new(0,ticks);gui.Update();Input.mouseScrollDelta=new(0,0);Input.Frame();Draw();
}
void ClickAction(SettingsAction action)
{
    for(int i=0;i<100&&UnifiedSettingsGui.HitBounds(action).height==0;i++)
    {
        var p=UnifiedSettingsGui.Panel();
        Scroll(UnifiedSettingsGui.Bounds(action).y<p.y+F6TitleHeight*(p.width/F6Width)?1:-1);
    }
    Check(UnifiedSettingsGui.HitBounds(action).width>0,"a visible target exists for "+action);
    Click(UnifiedSettingsGui.HitBounds(action));Draw();
}
void CheckHits()
{
    var p=UnifiedSettingsGui.Panel();
    Check(p.x>=9.9f&&p.y>=9.9f&&p.x+p.width<=Screen.width-9.9f&&p.y+p.height<=Screen.height-9.9f,"panel in viewport");
    var active=Enum.GetValues<SettingsAction>().Select(a=>(a,r:UnifiedSettingsGui.HitBounds(a))).Where(x=>x.r.width>0&&x.r.height>0).ToArray();
    Check(active.All(x=>Inside(x.r,p)),"all actual hit rectangles inside panel");
    var body=new Rect(p.x,p.y+F6TitleHeight*(p.width/F6Width),p.width,p.height-F6TitleHeight*(p.width/F6Width));
    Check(active.Where(x=>x.a!=SettingsAction.TopClose).All(x=>Inside(x.r,body)),"scrolled rows never intercept clicks in the fixed title");
    for(int i=0;i<active.Length;i++)for(int j=i+1;j<active.Length;j++)
    {
        var a=active[i];var b=active[j];
        if(a.a==SettingsAction.ModePreserve&&b.a==SettingsAction.FixedRulesLink)continue;
        Check(!Overlap(a.r,b.r),"distinct controls: "+a.a+" "+b.a);
    }
}
int pairs=0;
for(int n=0;n<locales.Length;n++)foreach(var screen in new[]{(1920,1080),(1280,720),(800,600),(480,360)})
{
    gui.Close();Screen.width=screen.Item1;Screen.height=screen.Item2;LocHelper.Code=locales[n];GameLanguage.Reset();GameLanguage.Refresh();
    SettingsRuntime.SetShortcutPreserve(false);SettingsRuntime.SetPreserve(true);SettingsRuntime.SetBatch(false);
    gui.Model.IsOpen=true;Draw();CheckHits();
    Check(UnifiedSettingsGui.Bounds(SettingsAction.ArrangeModify).width==0&&UnifiedSettingsGui.HitBounds(SettingsAction.ArrangeModify).width==0,
        "absent control is not a target at (0,0)");
    var panel=UnifiedSettingsGui.Panel();var smart=UnifiedSettingsGui.Bounds(SettingsAction.ModeSmart);
    var preserve=UnifiedSettingsGui.Bounds(SettingsAction.ModePreserve);
    Check(Near(smart.y,preserve.y)&&smart.x+smart.width<preserve.x,"two mode cards share one row");
    Check(GUI.Texts.Contains(modes[n])&&HasHint(hints[n]),"mode hint and title are visible");
    ClickAction(SettingsAction.ModePreserve);
    Check(SettingsRuntime.ShortcutPreserve&&config.Saved["ArrangeShortcutMode"]=="Preserve","mode is independent of batch hotkey");
    Check(Same(panel,UnifiedSettingsGui.Panel())&&Same(preserve,UnifiedSettingsGui.Bounds(SettingsAction.ModePreserve))&&HasHint(hints[n]),"mode changes do not move cards or help");
    ClickAction(SettingsAction.FixedRulesLink);
    Check(gui.FixedPage&&SettingsRuntime.ShortcutPreserve,"nested selection link opens the original page without selecting a mode");
    gui.LeaveFixedPage();Draw();
    ClickAction(SettingsAction.PreserveEnabled);
    Check(!SettingsRuntime.PreserveMenuEnabled&&SettingsRuntime.ShortcutPreserve&&HasHint(hints[n]),"menu neither changes mode nor removes mode help");
    ClickAction(SettingsAction.PreserveEnabled);
    ClickAction(SettingsAction.BatchEnabled);
    ClickAction(SettingsAction.ScopeMouse);
    Check(SettingsRuntime.ShortcutScope==ArrangeShortcutScope.UnderMouse,"mouse scope changes independently");
    ClickAction(SettingsAction.ScopeAll);
    Check(SettingsRuntime.ShortcutScope==ArrangeShortcutScope.AllOpen,"all-open scope retained");
    var native=new Il2Cpp.ItemContextHandler();NativeSmartMenu.Open(native);
    Check(NativeSmartMenu.PreserveButton!.Text==modes[n],"original native menu name matches F6");
    NativeSmartMenu.Restore();
    SettingsRuntime.SetAutoInsert(true);SettingsRuntime.SetRouteByContents(true);SettingsRuntime.SetArrangeAfterInsert(true);
    Scroll(-30);CheckHits();
    var header=UnifiedSettingsGui.HitBounds(SettingsAction.TopClose);Scroll(30);CheckHits();
    Check(Same(header,UnifiedSettingsGui.HitBounds(SettingsAction.TopClose)),"header remains usable during scroll");
    int before=config.Saves;
    Click(new Rect(2,2,2,2));
    Check(gui.Model.IsOpen&&config.Saves==before,"outside clicks are not assigned to clipped or absent controls");
    File.WriteAllText(Path.Combine(dir,$"draw-{locales[n]}-{screen.Item1}x{screen.Item2}.json"),JsonSerializer.Serialize(GUI.Operations));
    ClickAction(SettingsAction.TopClose);Check(!gui.Model.IsOpen,"title close operates normally");
    pairs++;
}
gui.Activate(SettingsAction.Defaults);
Check(SettingsRuntime.PreserveMenuEnabled&&!SettingsRuntime.AutoInsert&&!SettingsRuntime.DefaultOrientation&&!SettingsRuntime.ShowArrangeNotifications&&!SettingsRuntime.ShortcutPreserve,"reset unchanged");
SettingsRuntime.SetPreserve(false);gui.Close();mod.OnDisable();config.Entries.Clear();mod.Init(new());mod.OnEnable();
Check(!SettingsRuntime.PreserveMenuEnabled&&SettingsRuntime.Gui!.Model.Open==SettingsHotkey.DefaultOpen,"reload persisted native options");
mod.OnDisable();
Console.WriteLine($"CONTEXTUAL_SETTINGS_RC3 PASS checks={checks}/{checks} locales=3 screens=4 pairs={pairs} clippedHitBounds=True defaultsPreserved=True exit=0");
