using Il2Cpp;
using SmartInventoryArrange;
using UnityEngine;
using System.Reflection;
using System.Text.Json;
int checks=0;
void Check(bool condition,string name){checks++;if(!condition)throw new Exception(name);}
var mod=new SmartArrangeMonoMod();mod.Init(new());mod.OnEnable();
var gui=SettingsRuntime.Gui!;var config=SettingsRuntime.Config!;
var output=Path.GetFullPath(args.FirstOrDefault()??".");Directory.CreateDirectory(output);
void Frame(params KeyCode[] keys){Input.Frame(keys);Input.mouseScrollDelta=new(0,0);Input.inputString="";gui.Update();}
void Draw(string? file=null){GUI.Operations.Clear();GUI.Texts.Clear();gui.Draw();if(file!=null)File.WriteAllText(Path.Combine(output,file+".json"),JsonSerializer.Serialize(GUI.Operations));}
void Click(string key)
{
    Draw();var hits=(List<(string Key,Rect Rect,Action Click)>)typeof(UnifiedSettingsGui).GetField("_ruleHits",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(gui)!;
    var r=hits.Single(h=>h.Key==key).Rect;
    Input.Frame();Input.mousePosition=new(r.x+r.width/2,Screen.height-r.y-r.height/2);Input.MouseDown=true;gui.Update();
    Input.Frame();Input.MouseUp=true;gui.Update();
}
Check(FixedRules.Items.Count==325,"metadata resource available without invoking factories");
Check(!FixedRules.Customized,"default configuration not customized");
int extra=FixedRules.Items.Values.Count(i=>i.Window&&!i.Types.Contains("STORAGE")&&!i.Types.Contains("MACHINE"));
Check(extra==26,"26 legacy non-category window items seeded");
foreach(var item in FixedRules.Items.Values.ToArray())
{
    bool before=item.Legacy;
    Check(FixedRules.Effective(item)==(before||item.SystemProtected),"default membership exact: "+item.Id);
    var native=new GameItem{identifier=item.Id,Name=item.Name,itemTypes=item.Types.ToList(),contentWindow=item.Window?new PixelWindow():null};
    Check(FixedRules.Preserve(native,item.Window)==before||item.SystemProtected,"native default predicate exact: "+item.Id);
}
var changedNative=new GameItem{identifier="toolbox",Name="Toolbox",itemTypes=new(){"STORAGE"},contentWindow=new PixelWindow()};
Check(FixedRules.Preserve(changedNative,true),"default compatibility uses current game window, not historical metadata");
for(int bits=0;bits<64;bits++)
{
    var native=new GameItem{identifier="parity_"+bits,Name="Parity",itemTypes=new(),contentWindow=(bits&8)!=0?new PixelWindow():null,Pinned=(bits&16)!=0,Removable=(bits&32)==0};
    if((bits&1)!=0)native.itemTypes.Add("STORAGE");if((bits&2)!=0)native.itemTypes.Add("MACHINE");if((bits&4)!=0)native.itemTypes.Add("ENERGY_CELL");
    var inventory=new GameGridInventory(4,4);inventory.Add(native);
    bool legacy=native.contentWindow!=null||native.itemTypes.Contains("ENERGY_CELL");
    Check(InventoryTransaction.Capture(inventory,true).MovableCount==(!native.Pinned&&native.Removable&&!legacy?1:0),"capture default parity flags="+bits);
    Check(InventoryTransaction.Capture(inventory,false).MovableCount==(!native.Pinned&&native.Removable?1:0),"smart capture unchanged flags="+bits);
    if(native.Pinned||!native.Removable){FixedRules.Overrides[native.identifier]=false;Check(InventoryTransaction.Capture(inventory,true).MovableCount==0,"native locks always win "+bits);FixedRules.Overrides.Remove(native.identifier);}
}
FixedRules.Reset();
Check(!FixedRules.Customized,"observing default items does not change customization status");
// Real legacy wire state, categories unchanged; follow-type must not become a seed.
FixedRules.Load("{\"version\":1,\"categories\":[\"FOOD\"],\"overrides\":{\"water_tablet_container\":\"FollowType\",\"a\":\"AlwaysFixed\",\"b\":\"AllowMove\"}}");
Check(FixedRules.Categories.SetEquals(new[]{"FOOD"}),"legacy category selection preserved");
Check(FixedRules.Overrides["a"]&&!FixedRules.Overrides["b"]&&!FixedRules.Overrides.ContainsKey("water_tablet_container"),"legacy tri-state migration");
FixedRules.Initialize(config);FixedRules.Reset();
var water=FixedRules.Items["water_tablet_container"];
FixedRules.SetItem(water,false);Check(!FixedRules.Overrides.ContainsKey(water.Id),"same-as-category removes override");
FixedRules.ToggleCategory("HOUSEHOLD_GOOD");FixedRules.SetItem(water,false);
Check(FixedRules.Overrides.TryGetValue(water.Id,out bool waterValue)&&!waterValue,"opposite category stores movable");
FixedRules.ToggleCategory("HOUSEHOLD_GOOD");Check(FixedRules.Overrides.ContainsKey(water.Id),"category edit does not delete explicit state");
FixedRules.Initialize(config);Check(FixedRules.Overrides.TryGetValue(water.Id,out waterValue)&&!waterValue,"configuration roundtrip");
FixedRules.Reset();
Frame(KeyCode.F6);Frame();
Check(gui.Model.IsOpen,"window open");
Check(UnifiedSettingsGui.ActionEnabled(SettingsAction.ModeSmart)&&UnifiedSettingsGui.ActionEnabled(SettingsAction.ModePreserve)&&UnifiedSettingsGui.ActionEnabled(SettingsAction.FixedRulesLink),"mode and sole link enabled with master off");
gui.Activate(SettingsAction.ModePreserve);Check(SettingsRuntime.ShortcutPreserve,"master-off mode selection works");
Screen.width=1920;Screen.height=1800;Draw("main-zh-unset");
LocHelper.Code="zh-Hans";GameLanguage.Reset();GameLanguage.Refresh();Draw("main-zh");
gui.Activate(SettingsAction.FixedRulesLink);Draw("fixed-zh");
Check(gui.FixedPage,"link opens same-window page");
var panel=UnifiedSettingsGui.Panel();var page=(Rect)typeof(UnifiedSettingsGui).GetField("_rulePanel",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(gui)!;
Check(panel.x==page.x&&panel.y==page.y&&panel.width==page.width,"page position and width unchanged");
gui.Search="净水药片";Check(gui.RuleRows().Any(i=>i.Id==water.Id),"item-name search");
gui.Search="储藏";Check(gui.RuleRows().All(i=>i.Types.Contains("STORAGE")||FixedRules.Name(i).Contains("储藏")),"category-name search");
gui.Search="";Check(gui.RuleRows().All(i=>FixedRules.Effective(i)!=FixedRules.ByCategory(i)),"empty search only discrepancies");
gui.Search="净水药片";Click("move:"+water.Id);gui.Search="";Check(gui.RuleRows().Any(i=>i.Id==water.Id),"changed row pinned during page session");
Frame(KeyCode.Escape);Check(!gui.FixedPage&&gui.Model.IsOpen,"Esc returns main without closing");Frame();
gui.OpenFixedPage();Check(!gui.RuleRows().Any(i=>i.Id==water.Id),"same-as-category row disappears after page leave");
Draw();Click("add");Draw("category-picker-zh");
GUI.NextCommittedText="食物";Event.current=new(){type=EventType.KeyDown};gui.Draw();Event.current=new(){type=EventType.Repaint};Click("type:FOOD");Check(FixedRules.Categories.Contains("FOOD"),"add real native category");
Click("cat:FOOD");Draw();Check(GUI.Texts.Any(s=>s.Contains("食物")),"unchecked added chip retained until leave");
gui.LeaveFixedPage();gui.OpenFixedPage();Draw();Check(!GUI.Texts.Any(s=>s=="□ 食物"),"unchecked added chip removed on leave");
gui.Search="";FixedRules.SetItem(water,true);Draw();
Click("reset");Check(GUI.Texts.All(s=>s!="确定恢复？"),"reset confirmation requires next repaint");Draw();Check(GUI.Texts.Contains("确定恢复？"),"inline reset confirmation");Click("no");Check(FixedRules.Customized==false,"cancel reset retains current defaults");
FixedRules.ToggleCategory("FOOD");Click("reset");Click("yes");Check(!FixedRules.Customized,"rule-only reset restores all category and item defaults");
FixedRules.ToggleCategory("FOOD");gui.LeaveFixedPage();gui.Activate(SettingsAction.Defaults);Check(FixedRules.Categories.Contains("FOOD"),"main Reset All does not touch rule page");Frame();Frame();
FixedRules.Reset();
Screen.height=500;gui.Model.IsOpen=true;Draw();var p=UnifiedSettingsGui.Panel();
Input.Frame();Input.mousePosition=new(p.x+20,Screen.height-p.y-20);Input.mouseScrollDelta=new(0,-4);gui.Update();
float scroll=UnifiedSettingsGui.MainScroll;Check(scroll>0,"main page scrolls without shrinking font");
gui.OpenFixedPage();gui.LeaveFixedPage();Check(UnifiedSettingsGui.MainScroll==scroll,"return preserves main scroll position");
gui.OpenFixedPage();Draw();Input.Frame();Input.mouseScrollDelta=new(0,-4);gui.Update();Draw();Check(gui.RuleScroll>0,"item list wheel scrolling");
Frame(KeyCode.F6);Check(!gui.Model.IsOpen&&!gui.FixedPage,"F6 closes complete window");Frame();Frame(KeyCode.F6);Check(gui.Model.IsOpen&&!gui.FixedPage,"reopen always main");Frame();
gui.Activate(SettingsAction.OpenModify);Frame();Frame();Frame(KeyCode.Escape);Check(gui.Model.IsOpen&&gui.Model.Capture==SettingsBinding.None,"Esc cancels capture before navigation");Frame();Frame();
gui.Close();gui.Model.IsOpen=true;Screen.width=1920;Screen.height=1800;
foreach(var locale in new[]{"zh-Hans","en","ru"})
{
    LocHelper.Code=locale;GameLanguage.Reset();GameLanguage.Refresh();Draw("main-"+locale);gui.OpenFixedPage();Draw("fixed-"+locale);gui.LeaveFixedPage();
}
mod.OnDisable();
Console.WriteLine($"FIXED_RULES checks={checks}/{checks} migration=True defaultParity=325/325 navigation=True input=True search=True scrolling=True reset=True locales=3 syntheticOnly=True exit=0");
