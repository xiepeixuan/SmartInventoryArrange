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
string Snapshot()=>string.Join("|",SettingsRuntime.Config!.Saved.OrderBy(x=>x.Key).Select(x=>x.Key+"="+x.Value));
bool SameColor(Color a,Color b)=>Math.Abs(a.r-b.r)<.002&&Math.Abs(a.g-b.g)<.002&&Math.Abs(a.b-b.b)<.002;
JArray Ops()=>JArray.Parse(JsonSerializer.Serialize(GUI.Operations));
bool FillAt(Rect r,Color color)=>Ops().Any(o=>(string?)o["kind"]=="fill"&&Math.Abs((float)o["r"]!["x"]!-r.x)<.1&&Math.Abs((float)o["r"]!["y"]!-r.y)<.1&&Math.Abs((float)o["color"]!["r"]!-color.r)<.002);
foreach(string lang in new[]{"zh-Hans","en","ru"})foreach(float targetScale in new[]{1f,.8f})
{
 gui.Close();Input.mouseScrollDelta=new(0,0);scale=targetScale;Screen.width=scale==1?1920:476;Screen.height=scale==1?2000:1000;LocHelper.Code=lang;GameLanguage.Refresh();Time.frameCount++;
 GUIStyle.MeasureText=(text,size)=>text.Sum(c=>metrics[lang][size.ToString()].TryGetValue(c.ToString(),out var width)?width:size*.55f);
 gui.Model.IsOpen=true;SettingsRuntime.SetBatch(true);SettingsRuntime.SetAutoInsert(true);SettingsRuntime.SetArrangeAfterInsert(true);PostInsertScopes.Reset();
 gui.Model.TrySet(SettingsBinding.Arrange,new(KeyCode.Z,false,false,false),out _);gui.Model.TrySet(SettingsBinding.Undo,new(KeyCode.Z,true,false,false),out _);
 string tag=lang+"-"+(scale==1?"1":"08");Input.mousePosition=new(0,0);Draw();Draw("main-"+tag+"-normal");
 Check(Math.Abs(UnifiedSettingsGui.Panel().width/570-scale)<.001,"scale exact");
 var rows=PostInsertScopes.Definitions.Select(d=>(d.Container,R:UnifiedSettingsGui.AfterScopeBounds(d.Key))).ToArray();
 foreach(var group in rows.GroupBy(x=>x.Container))foreach(var row in group.GroupBy(x=>x.R.y))Check(Math.Abs(row.First().R.x-group.First().R.x)<.1,"scope wrap alignment");
 foreach(var row in rows)Check(Math.Abs(row.R.height-24*scale)<.1,"scope height24");
 var smart=UnifiedSettingsGui.Bounds(SettingsAction.ModePreserve);Hover(smart);Draw("main-"+tag+"-hover");Check(FillAt(smart,Accent),"card hover accent");
 Hover(UnifiedSettingsGui.Bounds(SettingsAction.OpenModify));Draw("links-"+tag+"-hover");Check(Ops().Any(o=>(string?)o["kind"]=="text"&&(string?)o["text"]==GameLanguage.Text("修改","Change")&&Math.Abs((float)o["color"]!["r"]!-TextColor.r)<.002),"action link hover text");
 SettingsRuntime.SetBatch(false);SettingsRuntime.SetAutoInsert(false);SettingsRuntime.SetArrangeAfterInsert(false);string before=Snapshot();Input.mousePosition=new(0,0);Draw("main-"+tag+"-disabled");Check(before==Snapshot(),"draw never changes settings");
 Check(!UnifiedSettingsGui.ActionEnabled(SettingsAction.AfterInsertWait)&&!UnifiedSettingsGui.ActionEnabled(SettingsAction.ArrangeModify),"disabled inputs unchanged");
 var selected=PostInsertScopes.Enabled("inventory");Click(UnifiedSettingsGui.AfterScopeBounds("inventory"));Check(PostInsertScopes.Enabled("inventory")==selected&&before==Snapshot(),"disabled tag cannot change selection");
 var keyRect=View("arrange-key");Check(FillAt(keyRect,Disabled),"disabled key border");
 foreach(var d in PostInsertScopes.Definitions)Check(FillAt(UnifiedSettingsGui.AfterScopeBounds(d.Key),Disabled),"disabled tag border");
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
 Screen.height=700;Input.Frame();Draw();var panel=UnifiedSettingsGui.Panel();Input.mousePosition=new(panel.x+panel.width/2,Screen.height-panel.y-panel.height/2);Input.mouseScrollDelta=new(0,-20);gui.Update();Input.mouseScrollDelta=new(0,0);Input.Frame();Draw("main-scroll-"+tag+"-normal");
 Check(UnifiedSettingsGui.MainScroll>0,"short viewport scrolls main page");
 Check(Ops().Any(o=>(string?)o["kind"]=="fill"&&Math.Abs((float)o["r"]!["width"]!-4)<.1&&(float)o["r"]!["height"]!>20&&Math.Abs((float)o["color"]!["r"]!-TrackColor.r)<.002),"main scrollbar4 actual pixels");
 float savedScroll=UnifiedSettingsGui.MainScroll;foreach(var i in FixedRules.Items.Values.Where(i=>i.MetadataKnown&&!i.SystemProtected).Take(40).ToArray())FixedRules.SetItem(i,true);
 gui.OpenFixedPage();Input.mousePosition=new(0,0);Draw("fixed-scroll-"+tag+"-normal");
 Check(Ops().Any(o=>(string?)o["kind"]=="fill"&&Math.Abs((float)o["r"]!["width"]!-4)<.1&&(float)o["r"]!["height"]!>20&&Math.Abs((float)o["color"]!["r"]!-TrackColor.r)<.002),"list scrollbar4 actual pixels");
 gui.LeaveFixedPage();Check(UnifiedSettingsGui.MainScroll==savedScroll,"return retains main scroll");FixedRules.Reset();

}
foreach(string lang in new[]{"zh-Hans","en","ru"})foreach(int w in new[]{1280,476})
{
 string caption=lang=="zh-Hans"?"关着的容器也腾位":lang=="en"?"Also closed containers and other tabs":"Также закрытые контейнеры и другие вкладки";
 string hint=lang=="zh-Hans"?"拖到容器图标或其他标签上放不下时，也会腾位。":lang=="en"?"Also makes room when items are dropped on a container icon or another tab.":"Освобождает место и при перетаскивании на значок контейнера или другую вкладку.";
 gui.Close();Screen.width=w;Screen.height=720;scale=w==1280?1f:.8f;
 LocHelper.Code=lang;GameLanguage.Refresh();Time.frameCount++;
 float GlyphWidth(string text,int size)=>text.Sum(c=>metrics[lang][size.ToString()].TryGetValue(c.ToString(),out var glyph)?glyph:size*.55f);
 GUIStyle.MeasureText=GlyphWidth;
 gui.Model.IsOpen=true;SettingsRuntime.SetAutoInsert(false);SettingsRuntime.SetIncludeHiddenPages(false);
 Draw();
 var panel=UnifiedSettingsGui.Panel();
 Check(Math.Abs(panel.width/Width-scale)<.001,"1280x720 & 0.8 scale");
 var original=UnifiedSettingsGui.Bounds(SettingsAction.AutoInsertHidden);
 Input.mousePosition=new(panel.x+panel.width/2,Screen.height-panel.y-panel.height/2);
 Input.mouseScrollDelta=new(0,(panel.y+100-original.y)/MainWheelStep/scale);
 gui.Update();Input.mouseScrollDelta=new(0,0);Input.Frame();Draw();
 Rect box=View("insert-hidden-hint"),child=UnifiedSettingsGui.Bounds(SettingsAction.AutoInsertHidden);
 var routeControl=UnifiedSettingsGui.Bounds(SettingsAction.ContentRouting);
 Rect routeHint=View("page-route-hint");

 Rect parent=View("insert-hint"),after=UnifiedSettingsGui.Bounds(SettingsAction.AfterInsert);
 bool Within(Rect r,Rect region)=>r.x>=region.x-.11f&&r.y>=region.y-.11f&&r.x+r.width<=region.x+region.width+.11f&&r.y+r.height<=region.y+region.height+.11f;
 Rect OpRect(JToken o)=>new((float)o["r"]!["x"]!,(float)o["r"]!["y"]!,(float)o["r"]!["width"]!,(float)o["r"]!["height"]!);
 string key=lang+"-"+(w==1280?"1280x720":"0.8");
 void Inspect(bool enabled)
 {
    Draw("hidden-"+key+(enabled?"-on":"-disabled"));
    var labels=Ops().Where(o=>(string?)o["kind"]=="text").ToArray();
    var name=labels.Single(o=>(string?)o["text"]==caption);
    var lines=labels.Where(o=>Within(OpRect(o),box)).OrderBy(o=>OpRect(o).y).ToArray();
    string Strip(string x)=>string.Concat(x.Where(c=>!char.IsWhiteSpace(c)));
    Check(Strip(string.Concat(lines.Select(o=>(string?)o["text"])))==Strip(hint),"full localized explanation "+key);
    Check(Within(box,panel)&&Within(OpRect(name),child)&&Within(child,panel),"no clipping of child or hint "+key);
    Check(lines.Append(name).All(o=>GlyphWidth((string)o["text"]!,(int)o["size"]!)<=OpRect(o).width+.11f),"font fits inside real layout rectangle "+key);
    Check(parent.y+parent.height<=child.y+.1f&&child.y+child.height<=box.y+.1f&&box.y+box.height<=after.y+.1f,"no overlapping controls "+key);
    Check(lines.All(o=>!"，。；：！？、.,;:!?".Contains(((string)o["text"]!)[0])),"no dangling punctuation "+key);
    Check(UnifiedSettingsGui.ActionEnabled(SettingsAction.AutoInsertHidden)==enabled,"child enabled follows parent "+key);
 }
 Inspect(false);
 var routeTexts=Ops().Where(o=>(string?)o["kind"]=="text").ToArray();
 var routeCaption=routeTexts.Single(o=>(string?)o["text"]==SettingsRuntime.ContentRoutingCaption);
 var routeLines=routeTexts.Where(o=>Within(OpRect(o),routeHint)).OrderBy(o=>OpRect(o).y).ToArray();
 string Clean(string x)=>string.Concat(x.Where(c=>!char.IsWhiteSpace(c)));
 Check(Clean(string.Concat(routeLines.Select(o=>(string?)o["text"])))==Clean(SettingsRuntime.ContentRoutingHint),"full page-routing hint "+key);
 Check(Within(OpRect(routeCaption),routeControl)&&Within(routeControl,panel)&&Within(routeHint,panel),"page-routing option visible "+key);
 Check(routeLines.Append(routeCaption).All(o=>GlyphWidth((string)o["text"]!,(int)o["size"]!)<=OpRect(o).width+.11f),"page-routing text fits "+key);
 Check(box.y+box.height<=routeControl.y+.1f&&routeControl.y+routeControl.height<=routeHint.y+.1f&&routeHint.y+routeHint.height<=after.y+.1f,"page-routing no overlap "+key);
 Check(!SettingsRuntime.RouteByContents&&UnifiedSettingsGui.ActionEnabled(SettingsAction.ContentRouting),"default off, independent of make-room "+key);
 Click(routeControl);Check(SettingsRuntime.RouteByContents&&SettingsRuntime.Config!.Saved["StoragePageRoutingByContents"]=="True","routing override persists "+key);
 Draw("page-routing-"+key+"-on");
 var nameControl=UnifiedSettingsGui.Bounds(SettingsAction.ReferenceTabNames);Rect nameHint=View("page-name-hint");
 var nameTexts=Ops().Where(o=>(string?)o["kind"]=="text").ToArray();
 var nameCaption=nameTexts.Single(o=>(string?)o["text"]==SettingsRuntime.ReferenceTabNamesCaption);
 var nameLines=nameTexts.Where(o=>Within(OpRect(o),nameHint)).OrderBy(o=>OpRect(o).y).ToArray();
 Check(!SettingsRuntime.ReferenceTabNames&&UnifiedSettingsGui.ActionEnabled(SettingsAction.ReferenceTabNames),"name routing defaults off when parent enabled "+key);
 Check(Clean(string.Concat(nameLines.Select(o=>(string?)o["text"])))==Clean(SettingsRuntime.ReferenceTabNamesHint),"full persistent name-routing description "+key);
 Check(Within(OpRect(nameCaption),nameControl)&&Within(nameControl,panel)&&Within(nameHint,panel),"name-routing controls visible "+key);
 Check(nameLines.Append(nameCaption).All(o=>GlyphWidth((string)o["text"]!,(int)o["size"]!)<=OpRect(o).width+.11f),"name-routing glyphs fit "+key);
 Check(routeHint.y+routeHint.height<=nameControl.y+.1f&&nameControl.y+nameControl.height<=nameHint.y+.1f&&nameHint.y+nameHint.height<=after.y+.1f,"name routing no overlap "+key);
 var batchControl=UnifiedSettingsGui.Bounds(SettingsAction.BatchPageRoom);Rect batchHint=View("page-batch-hint");
 var batchCaption=nameTexts.Single(o=>(string?)o["text"]==SettingsRuntime.BatchPageRoomCaption);
 var batchLines=nameTexts.Where(o=>Within(OpRect(o),batchHint)).OrderBy(o=>OpRect(o).y).ToArray();
 Check(!SettingsRuntime.BatchPageRoom&&UnifiedSettingsGui.ActionEnabled(SettingsAction.BatchPageRoom),"experimental default off "+key);
 Check(Within(OpRect(batchCaption),batchControl)&&Within(batchHint,panel)&&batchLines.Append(batchCaption)
    .All(o=>GlyphWidth((string)o["text"]!,(int)o["size"]!)<=OpRect(o).width+.11f),"experimental child fits "+key);
 Check(Clean(string.Concat(batchLines.Select(o=>(string?)o["text"])))==Clean(SettingsRuntime.BatchPageRoomHint),"localized experimental help "+key);
 Check(nameHint.y+nameHint.height<=batchControl.y+.1f&&batchControl.y+batchControl.height<=batchHint.y+.1f&&batchHint.y+batchHint.height<=after.y+.1f,"experimental child does not overlap adjacent controls "+key);
 Click(batchControl);Check(SettingsRuntime.BatchPageRoom&&SettingsRuntime.Config!.Saved["StoragePageRoutingBatchRoomOptIn"]=="True","experimental opt-in persists "+key);
 Click(nameControl);Check(SettingsRuntime.ReferenceTabNames&&SettingsRuntime.Config!.Saved["StoragePageRoutingTabNames"]=="True","name choice persisted "+key);
 SettingsRuntime.SetRouteByContents(false);Draw("tab-names-"+key+"-disabled");
 Click(batchControl);Check(!UnifiedSettingsGui.ActionEnabled(SettingsAction.BatchPageRoom)&&SettingsRuntime.BatchPageRoom,"disabled experimental child retains choice "+key);
 Click(nameControl);Check(!UnifiedSettingsGui.ActionEnabled(SettingsAction.ReferenceTabNames)&&SettingsRuntime.ReferenceTabNames,"disabled child retains saved choice "+key);
 SettingsRuntime.SetRouteByContents(true);Draw();
 Click(child);Check(!SettingsRuntime.IncludeHiddenPages,"disabled hit does not update configuration "+key);
 SettingsRuntime.SetAutoInsert(true);Inspect(true);
 Click(child);Check(SettingsRuntime.IncludeHiddenPages,"actual mouse click opts in "+key);
 Check(SettingsRuntime.Config!.Saved["SmartInsertHiddenPagesOptIn"]=="True","explicit opt-in persisted "+key);
 gui.Activate(SettingsAction.Defaults);
 Check(!SettingsRuntime.IncludeHiddenPages&&!SettingsRuntime.AutoInsert&&!SettingsRuntime.RouteByContents&&!SettingsRuntime.ReferenceTabNames&&!SettingsRuntime.BatchPageRoom,"restore defaults leaves auto settings unchecked "+key);
}
GUIStyle.MeasureText=null;mod.OnDisable();Console.WriteLine($"SETTINGS_VISUAL PASS checks={checks}/{checks} languages=3 scales=1,0.8 minFont=10 hiddenLocales=3 hiddenViewport=1280x720 hiddenScale=0.8 configUnchanged=True hover=True disabled=True controls=True exit=0");



