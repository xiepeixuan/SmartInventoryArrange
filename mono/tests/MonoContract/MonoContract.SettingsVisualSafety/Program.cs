using SmartInventoryArrange;
using UnityEngine;
using System.Reflection;
using System.Text.Json;
using Newtonsoft.Json.Linq;
using static SmartInventoryArrange.SettingsVisualStyle;
var mod=new SmartArrangeMonoMod();mod.Init(new());mod.OnEnable();var gui=SettingsRuntime.Gui!;int checks=0;
Directory.CreateDirectory(args[0]);var metrics=JsonSerializer.Deserialize<Dictionary<string,Dictionary<string,Dictionary<string,float>>>>(File.ReadAllText(args[1]))!;
void Check(bool v,string n){checks++;if(!v)throw new Exception(n);}
float scale=1;
object? Field(string name)=>typeof(UnifiedSettingsGui).GetField(name,BindingFlags.Instance|BindingFlags.Static|BindingFlags.NonPublic)!.GetValue(gui);
Rect View(string name){var r=((Dictionary<string,Rect>)Field("_view")!)[name];return new(UnifiedSettingsGui.Panel().x+r.x*scale,UnifiedSettingsGui.Panel().y+(r.y-UnifiedSettingsGui.MainScroll)*scale,r.width*scale,r.height*scale);}

void Draw(string? name=null)
{
 Event.current=new(){type=EventType.Repaint};GUI.Texts.Clear();GUI.Operations.Clear();gui.Draw();
 var ops=JArray.Parse(JsonSerializer.Serialize(GUI.Operations));Check(ops.Where(o=>(string?)o["kind"]=="text").All(o=>(int)o["size"]!>=10),"all text >=10");
 if(name!=null)File.WriteAllText(Path.Combine(args[0],name+".json"),JsonSerializer.Serialize(GUI.Operations));
}
void Hover(Rect r){Input.mousePosition=new(r.x+r.width/2,Screen.height-r.y-r.height/2);}
void Click(Rect r){Hover(r);Input.Frame();Input.MouseDown=true;gui.Update();Input.Frame();Input.MouseUp=true;gui.Update();Input.Frame();}
List<(string Key,Rect Rect,Action Click)> Hits()=>(List<(string,Rect,Action)>)Field("_ruleHits")!;
Rect Hit(string key)=>Hits().Single(x=>x.Key==key).Rect;
int Saves()=>SettingsRuntime.Config!.Saves;
string Snapshot()=>string.Join("|",SettingsRuntime.Config!.Saved.OrderBy(x=>x.Key).Select(x=>x.Key+"="+x.Value));
bool SameColor(Color a,Color b)=>Math.Abs(a.r-b.r)<.002&&Math.Abs(a.g-b.g)<.002&&Math.Abs(a.b-b.b)<.002;
JArray Ops()=>JArray.Parse(JsonSerializer.Serialize(GUI.Operations));
bool FillAt(Rect r,Color color)=>Ops().Any(o=>(string?)o["kind"]=="fill"&&Math.Abs((float)o["r"]!["x"]!-r.x)<.1&&Math.Abs((float)o["r"]!["y"]!-r.y)<.1&&Math.Abs((float)o["color"]!["r"]!-color.r)<.002);
foreach(string lang in new[]{"zh-Hans","en","ru"})foreach(float targetScale in new[]{1f,.8f})
{
 gui.Close();Input.mouseScrollDelta=new(0,0);scale=targetScale;Screen.width=scale==1?1920:476;Screen.height=scale==1?2000:1000;LocHelper.Code=lang;GameLanguage.Refresh();Time.frameCount++;
 GUIStyle.MeasureText=(text,size)=>text.Sum(c=>metrics[lang][size.ToString()].TryGetValue(c.ToString(),out var width)?width:c>='\u2e80'?size:size*.55f);
 gui.Model.IsOpen=true;SettingsRuntime.SetBatch(true);SettingsRuntime.SetAutoInsert(true);SettingsRuntime.SetArrangeAfterInsert(true);PostInsertScopes.Reset();
 gui.Model.TrySet(SettingsBinding.Arrange,new(KeyCode.Z,false,false,false),out _);gui.Model.TrySet(SettingsBinding.Undo,new(KeyCode.Z,true,false,false),out _);

 string tag=lang+"-"+(scale==1?"1":"08");Input.mousePosition=new(0,0);Draw();
 if(UnifiedSettingsGui.AfterScopeBounds("inventory").width==0)Click(UnifiedSettingsGui.Bounds(SettingsAction.AfterScopeToggle));
 Draw("main-"+tag+"-normal");
 Check(Math.Abs(UnifiedSettingsGui.Panel().width/570-scale)<.001,"scale exact");
 var rows=PostInsertScopes.Definitions.Select(d=>(d.Container,R:UnifiedSettingsGui.AfterScopeBounds(d.Key))).ToArray();
 foreach(var group in rows.GroupBy(x=>x.Container))foreach(var row in group.GroupBy(x=>x.R.y))Check(Math.Abs(row.First().R.x-group.First().R.x)<.1,"scope wrap alignment");
 foreach(var row in rows)Check(Math.Abs(row.R.height-24*scale)<.1,"scope height24");
 var smart=UnifiedSettingsGui.Bounds(SettingsAction.ModePreserve);Hover(smart);Draw("main-"+tag+"-hover");Check(FillAt(smart,Accent),"card hover accent");
 Hover(UnifiedSettingsGui.Bounds(SettingsAction.OpenModify));Draw("links-"+tag+"-hover");Check(Ops().Any(o=>(string?)o["kind"]=="text"&&(string?)o["text"]==GameLanguage.Text("修改","Change")&&Math.Abs((float)o["color"]!["r"]!-TextColor.r)<.002),"action link hover text");
 SettingsRuntime.SetBatch(false);SettingsRuntime.SetAutoInsert(false);SettingsRuntime.SetArrangeAfterInsert(false);string before=Snapshot();Input.mousePosition=new(0,0);Draw("main-"+tag+"-disabled");Check(before==Snapshot(),"draw never changes settings");
 Check(!UnifiedSettingsGui.ActionEnabled(SettingsAction.AfterInsertWait)&&!UnifiedSettingsGui.ActionEnabled(SettingsAction.ArrangeModify),"disabled inputs unchanged");
 var selected=PostInsertScopes.Enabled("inventory");Click(UnifiedSettingsGui.AfterScopeBounds("inventory"));Check(PostInsertScopes.Enabled("inventory")==selected&&before==Snapshot(),"disabled tag cannot change selection");
 Check(!((Dictionary<string,Rect>)Field("_view")!).ContainsKey("arrange-key"),"shortcut children are not drawn");
 foreach(var d in PostInsertScopes.Definitions)Check(UnifiedSettingsGui.AfterScopeBounds(d.Key).width==0,"hidden scope has no pointer target");
 Check(UnifiedSettingsGui.Bounds(SettingsAction.AfterInsertWait).width==0,"hidden wait has no pointer target");
 Check(!SameColor(ChildColor,Muted),"child and auxiliary distinct");
 SettingsRuntime.SetBatch(true);SettingsRuntime.SetArrangeAfterInsert(true);Draw();var binding=gui.Model.Arrange;
 Click(UnifiedSettingsGui.Bounds(SettingsAction.ArrangeModify));Check(gui.Model.Capture==SettingsBinding.Arrange,"change enters capture");Input.Frame(KeyCode.Escape);gui.Update();Input.Frame();gui.Update();Input.Frame(KeyCode.Escape);gui.Update();Input.Frame();Check(gui.Model.Arrange==binding,"capture escape keeps binding");
 gui.Model.IsOpen=true;FixedRules.Reset();var cage=FixedRules.Items["animal_cage"];FixedRules.SetItem(cage,false);Draw();bool preserve=SettingsRuntime.ShortcutPreserve;Click(UnifiedSettingsGui.Bounds(SettingsAction.FixedRulesLink));Check(gui.FixedPage&&SettingsRuntime.ShortcutPreserve==preserve,"entry button opens page without changing mode");Input.mousePosition=new(0,0);Draw("fixed-"+tag+"-normal");
 Check(gui.RuleRows().Any(x=>x.Id==cage.Id),"explicit rule retained");
 var cat=Hit("cat:ENERGY_CELL");Check(Math.Abs(cat.height-24*scale)<.1,"category height24");
 var move=Hit("move:"+cage.Id);var remove=Hit("remove:"+cage.Id);Check(FillAt(move,Edge),"selected movable is gray, not accent");Hover(move);Draw("switches-"+tag+"-hover");Check(FillAt(move,Accent),"movable hover border accent");Check(Math.Abs(remove.x-(move.x+move.width)-8*scale)<.1,"switch remove gap8");
 Hover(remove);Draw("fixed-"+tag+"-hover");Check(FillAt(remove,RemoveHover),"remove hover fill");Check(Ops().Any(o=>(string?)o["kind"]=="fill"&&Math.Abs((float)o["color"]!["r"]!-RowHover.r)<.002&&Math.Abs((float)o["color"]!["g"]!-RowHover.g)<.002),"row hover fill");
 before=Snapshot();cage.MetadataKnown=false;Input.mousePosition=new(0,0);Draw("fixed-"+tag+"-disabled");Check(before==Snapshot(),"disabled draw preserves rules");Check(!Hits().Any(h=>h.Key=="fix:"+cage.Id),"unknown item remains noneditable");cage.MetadataKnown=true;
 Draw();Click(Hit("move:"+cage.Id));Check(FixedRules.Overrides.ContainsKey(cage.Id)&&!FixedRules.Overrides[cage.Id],"toggle retains explicit rule");Draw();Click(Hit("remove:"+cage.Id));Check(!FixedRules.Overrides.ContainsKey(cage.Id),"remove same behavior");
 gui.Search=lang=="zh-Hans"?"笼":lang=="en"?"cage":"клет";Draw();Check(gui.RuleRows().Any(i=>i.Id=="animal_cage"),"native localized search");gui.Search="";
 Draw();Click(Hit("add"));Draw("picker-"+tag+"-normal");Check(Hits().Any(h=>h.Key=="type-close"),"category overlay");Click(Hit("type-close"));Draw();Click(Hit("reset"));Draw("confirm-"+tag+"-normal");Check(Hits().Any(h=>h.Key=="yes")&&Hits().Any(h=>h.Key=="no"),"inline reset confirmation");Click(Hit("no"));
 Draw();Click(Hit("back"));Check(!gui.FixedPage,"return same page");
 // Real small viewport and long list exercise both 4-physical-pixel scrollbars.
 Screen.height=530;Input.Frame();Draw();var panel=UnifiedSettingsGui.Panel();Input.mousePosition=new(panel.x+panel.width/2,Screen.height-panel.y-panel.height/2);Input.mouseScrollDelta=new(0,-20);gui.Update();Input.mouseScrollDelta=new(0,0);Input.Frame();Draw("main-scroll-"+tag+"-normal");
 Check(UnifiedSettingsGui.MainScroll>0,"short viewport scrolls main page");
 Check(Ops().Any(o=>(string?)o["kind"]=="fill"&&Math.Abs((float)o["r"]!["width"]!-4)<.1&&(float)o["r"]!["height"]!>20&&Math.Abs((float)o["color"]!["r"]!-TrackColor.r)<.002),"main scrollbar4 actual pixels");
 float savedScroll=UnifiedSettingsGui.MainScroll;foreach(var i in FixedRules.Items.Values.Where(i=>i.MetadataKnown&&!i.SystemProtected).Take(40).ToArray())FixedRules.SetItem(i,true);
 gui.OpenFixedPage();Input.mousePosition=new(0,0);Draw("fixed-scroll-"+tag+"-normal");
 Check(Ops().Any(o=>(string?)o["kind"]=="fill"&&Math.Abs((float)o["r"]!["width"]!-4)<.1&&(float)o["r"]!["height"]!>20&&Math.Abs((float)o["color"]!["r"]!-TrackColor.r)<.002),"list scrollbar4 actual pixels");
 gui.LeaveFixedPage();Check(UnifiedSettingsGui.MainScroll==savedScroll,"return retains main scroll");FixedRules.Reset();

}
Rect ActionRect(SettingsAction action)=>UnifiedSettingsGui.Bounds(action);
bool Within(Rect r,Rect region)=>r.x>=region.x-.2f&&r.y>=region.y-.2f&&r.x+r.width<=region.x+region.width+.2f&&r.y+r.height<=region.y+region.height+.2f;
Rect OpRect(JToken o)=>new((float)o["r"]!["x"]!,(float)o["r"]!["y"]!,(float)o["r"]!["width"]!,(float)o["r"]!["height"]!);
var allFlows=new[]{(SettingsAction.FlowRoute,SettingsAction.ContentRouting),(SettingsAction.FlowRoom,SettingsAction.AutoInsert),(SettingsAction.FlowArrange,SettingsAction.AfterInsert)};
var allChildren=new[]{SettingsAction.AutoInsertHidden,SettingsAction.ReferenceTabNames,SettingsAction.BatchPageRoom,SettingsAction.AfterScopeToggle,SettingsAction.AfterInsertWait,SettingsAction.ArrangeModify,SettingsAction.UndoModify,SettingsAction.ScopeMouse};
foreach(string lang in new[]{"zh-Hans","en","ru"})foreach(var (w,h) in new[]{(1920,1080),(1280,720),(476,720)})
{
 gui.Close();Screen.width=w;Screen.height=h;scale=w==476?.8f:1f;string tag=$"{lang}-{w}x{h}";
 LocHelper.Code=lang;GameLanguage.Refresh();Time.frameCount++;
 float GlyphWidth(string text,int size)=>text.Sum(c=>metrics[lang][size.ToString()].TryGetValue(c.ToString(),out var glyph)?glyph:c>='\u2e80'?size:size*.55f);
 GUIStyle.MeasureText=GlyphWidth;
 gui.Activate(SettingsAction.Defaults);gui.Model.IsOpen=true;Input.mousePosition=new(0,0);
 Draw("main-"+tag+"-default");var frame=UnifiedSettingsGui.Panel();
 if(w!=476)Check(UnifiedSettingsGui.LayoutHeight*scale<=frame.height+.1f,"whole default page fits "+tag);
 Check(frame.y>=SettingsVisualStyle.ScreenMargin-.1&&frame.y+frame.height<=h-SettingsVisualStyle.ScreenMargin+.1,"panel stays on screen "+tag);
 Check(allChildren.All(a=>ActionRect(a).width==0),"off-state children have no hit targets "+tag);
 Check(allFlows.All(pair=>UnifiedSettingsGui.ActionEnabled(pair.Item1)),"off flow steps can open their settings "+tag);
 Check(Math.Abs(frame.width/Width-scale)<.001,"expected scale "+tag);

 void CheckLabels(string state)
 {
    var labelRows=Ops().Where(o=>(string?)o["kind"]=="text").Select(o=>(Text:(string)o["text"]!,Size:(int)o["size"]!,R:OpRect(o))).ToArray();
    var panel=UnifiedSettingsGui.Panel();
    foreach(var row in labelRows)
    {
        Check(row.R.x>=panel.x-.12f&&row.R.x+row.R.width<=panel.x+panel.width+.12f,"label is inside horizontal bounds: "+state+" "+tag+" "+row.Text);
        Check(GlyphWidth(row.Text,row.Size)<=row.R.width+.12f,"no clipping: "+state+" "+tag+" "+row.Text+" ("+GlyphWidth(row.Text,row.Size)+">"+row.R.width+")");
        Check(!"。；、，！？.,;!?".Contains(row.Text.FirstOrDefault()),"no dangling punctuation: "+tag+" "+row.Text);
    }
    for(int i=0;i<labelRows.Length;i++)for(int j=i+1;j<labelRows.Length;j++)
    {
        var a=labelRows[i].R;var b=labelRows[j].R;
        if(a.x+a.width<=b.x+.125f||b.x+b.width<=a.x+.125f||a.y+a.height<=b.y+.125f||b.y+b.height<=a.y+.125f)continue;
        Check(false,"text rectangles overlap: "+state+" "+tag+" "+labelRows[i].Text+" / "+labelRows[j].Text);
    }
    Check(true,"distinct text rectangles "+state+" "+tag);
 }
 CheckLabels("default");
 string saved=Snapshot();int saves=Saves();
 Click(View("flow-drop"));Draw();
 Check(UnifiedSettingsGui.MainScroll==0&&Saves()==saves&&Snapshot()==saved,"native drop segment cannot be clicked "+tag);
 var promptActions=new[]{SettingsAction.Notifications,SettingsAction.AutoInsertStatus,SettingsAction.ReleaseNotices,SettingsAction.ReplayReleaseNotice};
 Check(promptActions.Select(a=>ActionRect(a).y).Distinct().Count()==1,"single-line prompts "+tag);
 Check(!UnifiedSettingsGui.ActionEnabled(SettingsAction.AutoInsertStatus),"make-room prompt genuinely unavailable "+tag);

 // Exercise a scrollable view even when everything fits at the standard resolutions.
 Screen.height=520;
 SettingsRuntime.SetAutoInsert(true);SettingsRuntime.SetIncludeHiddenPages(true);
 SettingsRuntime.SetRouteByContents(true);SettingsRuntime.SetReferenceTabNames(true);SettingsRuntime.SetBatchPageRoom(true);
 SettingsRuntime.SetArrangeAfterInsert(true);PostInsertScopes.SetWait(true);SettingsRuntime.SetBatch(true);
 foreach(var (flow,option) in allFlows)
 {
    gui.Close();gui.Model.IsOpen=true;Draw();saved=Snapshot();saves=Saves();
    Check(Within(ActionRect(flow),UnifiedSettingsGui.Panel()),"clickable flow hit begins visible "+flow+" "+tag);
    Click(ActionRect(flow));Draw();
    Check(UnifiedSettingsGui.MainScroll>0&&Within(ActionRect(option),UnifiedSettingsGui.Panel()),"flow scrolls to correct option "+flow+" "+tag);
    Check(FillAt(ActionRect(option),Accent),"flow destination is highlighted "+flow+" "+tag);
    Check(Saves()==saves&&Snapshot()==saved,"flow navigation cannot save or change a setting "+flow+" "+tag);
 }
 gui.Close();Screen.height=1080;gui.Model.IsOpen=true;Draw();
 if(UnifiedSettingsGui.AfterScopeBounds("inventory").width!=0){Click(ActionRect(SettingsAction.AfterScopeToggle));Draw();}
 CheckLabels("parents enabled");
 Check(allChildren.All(a=>ActionRect(a).width>0),"enabled parents expose their children "+tag);
 var badgeLabel=lang=="zh-Hans"?"实验":lang=="en"?"Experimental":"Эксперимент";
 Check(GUI.Texts.Count(s=>s==badgeLabel)==1&&Within(View("experiment"),ActionRect(SettingsAction.BatchPageRoom)),"only cross-tab sorting has its own experiment badge "+tag);
 Check(GUI.Texts.Contains(SettingsRuntime.HiddenInsertCaption)&&GUI.Texts.Contains(SettingsRuntime.ReferenceTabNamesCaption),"original setting titles preserved "+tag);
 Check(!GUI.Texts.Contains(SettingsRuntime.BatchPageRoomCaption),"experiment suffix moved into badge "+tag);
 foreach(var option in new[]{SettingsAction.DefaultOrientation,SettingsAction.AutoInsert,SettingsAction.AutoInsertHidden,SettingsAction.ContentRouting,SettingsAction.ReferenceTabNames,SettingsAction.BatchPageRoom,SettingsAction.AfterInsert,SettingsAction.FixedPlacement})
 {
    var r=View(option+"-hint");var rect=ActionRect(option);
    Check(r.y==rect.y||r.y>=rect.y+rect.height-.1f,"explanation inline or next row "+option+" "+tag);
    Check(Ops().Count(o=>(string?)o["kind"]=="text"&&Within(OpRect(o),r))==1,"only one complete explanation line "+option+" "+tag);
 }
 Check(UnifiedSettingsGui.AfterScopeBounds("inventory").width==0,"scope has no hit while collapsed "+tag);
 saved=Snapshot();saves=Saves();
 Click(ActionRect(SettingsAction.AfterScopeToggle));Draw("main-"+tag+"-expanded");
 Check(!View("after-places").Equals(default(Rect))&&PostInsertScopes.Definitions.All(d=>UnifiedSettingsGui.AfterScopeBounds(d.Key).width>0),"all tags have targets after expansion "+tag);
 CheckLabels("scope expanded");
 Check(Saves()==saves&&Snapshot()==saved,"expanding is view-only "+tag);
 gui.Close();gui.Model.IsOpen=true;Draw();
 Check(UnifiedSettingsGui.AfterScopeBounds("inventory").width>0,"open state persists within this session "+tag);
 Click(ActionRect(SettingsAction.AfterScopeToggle));Draw();
 Check(Saves()==saves&&Snapshot()==saved&&UnifiedSettingsGui.AfterScopeBounds("inventory").width==0,"collapsing is view-only "+tag);

 Check(Ops().Count(o=>(string?)o["text"]=="→")==3,"flow arrows share a single row "+tag);
 var insertOrder=new[]{SettingsAction.AutoInsert,SettingsAction.AutoInsertHidden,SettingsAction.ContentRouting,SettingsAction.ReferenceTabNames,
     SettingsAction.BatchPageRoom,SettingsAction.AfterInsert,SettingsAction.AfterScopeToggle,SettingsAction.AfterInsertWait,SettingsAction.FixedPlacement};
 Check(insertOrder.Zip(insertOrder.Skip(1),(a,b)=>ActionRect(a).y<ActionRect(b).y).All(x=>x),"insertion card retains option order "+tag);
 Check(UnifiedSettingsGui.ActionEnabled(SettingsAction.AfterInsertWait),"wait can be changed if a container is enabled "+tag);
 foreach(var d in PostInsertScopes.Definitions.Where(d=>d.Container))PostInsertScopes.Set(d.Key,false);
 Draw();CheckLabels("many exclusions");Check(ActionRect(SettingsAction.AfterInsertWait).width>0&&!UnifiedSettingsGui.ActionEnabled(SettingsAction.AfterInsertWait),"wait genuinely disabled without containers "+tag);
 saved=Snapshot();saves=Saves();
 Click(ActionRect(SettingsAction.AfterInsertWait));Draw();
 Check(PostInsertScopes.WaitForClose&&Saves()==saves&&Snapshot()==saved,"disabled wait click preserves selection "+tag);
 var undo=gui.Model.Undo;
 SettingsRuntime.SetAutoInsert(false);SettingsRuntime.SetRouteByContents(false);SettingsRuntime.SetArrangeAfterInsert(false);SettingsRuntime.SetBatch(false);Draw();
 Check(allChildren.All(a=>ActionRect(a).width==0),"turning parents off hides all children "+tag);
 Check(SettingsRuntime.ReferenceTabNames&&SettingsRuntime.BatchPageRoom&&SettingsRuntime.IncludeHiddenPages&&PostInsertScopes.WaitForClose&&gui.Model.Undo==undo,"hidden selections retained "+tag);
 saved=Snapshot();saves=Saves();
 Click(ActionRect(SettingsAction.ReplayReleaseNotice));
 Check(!gui.Model.IsOpen&&Saves()==saves&&Snapshot()==saved,"existing replay action reachable without changing settings "+tag);
}
StartupCompatibility.Disable(CompatFeature.ContentRouting,"offline unavailable for visual checks");
gui.Close();gui.Model.IsOpen=true;Screen.height=1080;Draw();
Check(!UnifiedSettingsGui.ActionEnabled(SettingsAction.FlowRoute)&&UnifiedSettingsGui.ActionEnabled(SettingsAction.FlowRoom),"unavailable route step is noninteractive");
Check(FillAt(ActionRect(SettingsAction.FlowRoute),Disabled),"unavailable flow link is visibly different");
var blockedSnapshot=Snapshot();int blockedSaves=Saves();Click(ActionRect(SettingsAction.FlowRoute));Draw();
Check(blockedSnapshot==Snapshot()&&blockedSaves==Saves()&&UnifiedSettingsGui.MainScroll==0,"unavailable route step does not trigger any interaction");
GUIStyle.MeasureText=null;mod.OnDisable();
Console.WriteLine($"SETTINGS_VISUAL PASS checks={checks}/{checks} languages=3 viewports=1920x1080,1280x720,0.8 flow=True scopeFold=True hidden=True overlaps=0 minFont=10 exit=0");

