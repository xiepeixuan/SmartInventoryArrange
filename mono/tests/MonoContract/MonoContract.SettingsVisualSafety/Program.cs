using SmartInventoryArrange;
using UnityEngine;
using System.Reflection;
using System.Text.Json;
using Newtonsoft.Json.Linq;
using static SmartInventoryArrange.SettingsVisualStyle;

var mod=new SmartArrangeMonoMod();mod.Init(new());mod.OnEnable();var gui=SettingsRuntime.Gui!;
int checks=0;
Directory.CreateDirectory(args[0]);
var metrics=JObject.Parse(File.ReadAllText(args[1]));
void Check(bool v,string n){checks++;if(!v)throw new Exception(n);}
object? Field(string name)=>typeof(UnifiedSettingsGui).GetField(name,BindingFlags.Instance|BindingFlags.Static|BindingFlags.NonPublic)!.GetValue(gui);
Rect View(string name)
{
 var r=((Dictionary<string,Rect>)Field("_view")!)[name];var p=UnifiedSettingsGui.Panel();float s=p.width/F6Width;
 return new(p.x+r.x*s,p.y+(r.y-UnifiedSettingsGui.MainScroll)*s,r.width*s,r.height*s);
}
Rect Raw(SettingsAction a)=>UnifiedSettingsGui.Bounds(a);
Rect Hit(SettingsAction a)=>UnifiedSettingsGui.HitBounds(a);
Rect OpRect(JToken o)=>new((float)o["r"]!["x"]!,(float)o["r"]!["y"]!,(float)o["r"]!["width"]!,(float)o["r"]!["height"]!);
bool Inside(Rect a,Rect b)=>a.x>=b.x-.15f&&a.y>=b.y-.15f&&a.x+a.width<=b.x+b.width+.15f&&a.y+a.height<=b.y+b.height+.15f;
bool Intersect(Rect a,Rect b)=>Math.Min(a.x+a.width,b.x+b.width)-Math.Max(a.x,b.x)>.15f&&Math.Min(a.y+a.height,b.y+b.height)-Math.Max(a.y,b.y)>.15f;
bool Close(float a,float b)=>Math.Abs(a-b)<.15f;
bool ColorIs(JToken? actual,Color color)=>actual!=null&&new[]{"r","g","b"}.Select(k=>(float)actual[k]!).Zip(new[]{color.r,color.g,color.b}).All(p=>Math.Abs(p.First-p.Second)<.002f);
JArray Ops()=>JArray.Parse(JsonSerializer.Serialize(GUI.Operations));
IEnumerable<JToken> Labels(JArray ops)=>ops.Where(o=>(string?)o["kind"]=="text");
bool FillAt(Rect r,Color c)=>Ops().Any(o=>(string?)o["kind"]=="fill"&&Close(OpRect(o).x,r.x)&&Close(OpRect(o).y,r.y)&&ColorIs(o["color"],c));
string Snapshot()=>JsonSerializer.Serialize(SettingsRuntime.Config!.Saved.ToArray());
int Saves()=>SettingsRuntime.Config!.Saves;
void Hover(Rect r)=>Input.mousePosition=new(r.x+r.width/2,Screen.height-r.y-r.height/2);
void Click(Rect r){Hover(r);Input.Frame();Input.MouseDown=true;gui.Update();Input.Frame();Input.MouseUp=true;gui.Update();Input.Frame();}
void Wheel(float ticks)
{
 Hover(UnifiedSettingsGui.Panel());Input.Frame();Input.mouseScrollDelta=new(0,ticks);gui.Update();Input.mouseScrollDelta=new(0,0);Input.Frame();
}
void Draw(string? name=null)
{
 Event.current=new(){type=EventType.Repaint};GUI.Texts.Clear();GUI.Operations.Clear();gui.Draw();
 if(gui.Model.IsOpen&&!gui.FixedPage)Check(GUI.Texts.Count>=30,"whole main layout paints: "+string.Join(" | ",MelonLoader.MelonLogger.Lines.TakeLast(4)));
 Check(Labels(Ops()).All(o=>(int)o["size"]!>=10),"every painted font is at least 10 physical pixels");
 if(name!=null)File.WriteAllText(Path.Combine(args[0],name+".json"),JsonSerializer.Serialize(GUI.Operations));
}
void ClickMain(SettingsAction action)
{
 Draw();
 for(int i=0;i<120&&Hit(action).height<=0&&Raw(action).height>0;i++)
 {
    var p=UnifiedSettingsGui.Panel();Wheel(Raw(action).y<p.y+(p.width/F6Width)*F6TitleHeight?1:-1);Draw();
 }
 Check(Hit(action).width>0,"visible hit target "+action);
 Click(Hit(action));Draw();
}
float Measure(string lang,string text,int size,bool bold)
{
 var native=metrics[lang]![bold?"bold":"regular"];
 if(native!=null)
    return text.Sum(c=>native[c.ToString()] is {} glyph?(float)glyph*size:c>='\u2e80'?size:size*.55f);
 int meter=Math.Min(18,size);var widths=metrics[lang]![meter.ToString()]!;
 return text.Sum(c=>widths[c.ToString()] is {} glyph?(float)glyph*size/meter:c>='\u2e80'?size:size*.55f);
}
void Language(string lang)
{LocHelper.Code=lang;GameLanguage.Refresh();GUIStyle.MeasureStyledText=(t,n,bold)=>Measure(lang,t,n,bold);}
static float CanvasFactor(int height)=>height switch{720=>1.335f,1080=>2f,1440=>2.67f,2160=>4f,_=>0f};
void Canvas(bool native){RenderHandler.current=native?new(){windowUICanvas=new(){scaleFactor=CanvasFactor(Screen.height)}}:null;Time.frameCount++;}
Rect VisibleLabel(JToken o)
{
 var r=OpRect(o);if(o["clip"] is not JObject clip)return r;
 float x=Math.Max(r.x,(float)clip["x"]!),y=Math.Max(r.y,(float)clip["y"]!);
 float right=Math.Min(r.x+r.width,(float)clip["x"]!+(float)clip["width"]!),
       bottom=Math.Min(r.y+r.height,(float)clip["y"]!+(float)clip["height"]!);
 return right>x&&bottom>y?new Rect(x,y,right-x,bottom-y):default;
}

var childActions=new[]{SettingsAction.ArrangeModify,SettingsAction.ScopeMouse,SettingsAction.UndoModify,SettingsAction.AutoInsertHidden,
 SettingsAction.ReferenceTabNames,SettingsAction.BatchPageRoom,SettingsAction.AfterScopeToggle,SettingsAction.AfterInsertWait};
foreach(string lang in new[]{"zh-Hans","en","ru"})
foreach(var screen in new[]{(1280,720),(1920,1080),(2560,1440),(3840,2160),(487,720)})
foreach(bool native in new[]{false,true})
{
 string id=$"{lang}-{screen.Item1}x{screen.Item2}-{(native?"native":"fallback")}";
 gui.Close();Screen.width=screen.Item1;Screen.height=screen.Item2;Canvas(native);Language(lang);gui.Activate(SettingsAction.Defaults);gui.Model.IsOpen=true;
 bool standard720p=screen==(1280,720);
 Input.mousePosition=new(0,0);
 float unscaledDefault=0;
 if(standard720p)
 {
     // Independently measure the actual default state at 1x with forced standard spacing.
     Screen.height=1080;Canvas(native);Draw();
     unscaledDefault=UnifiedSettingsGui.LayoutHeight;
     gui.Close();gui.Model.IsOpen=true;Screen.height=screen.Item2;Canvas(native);
 }
 Draw("main-"+id+"-default");
 var p=UnifiedSettingsGui.Panel();float scale=p.width/F6Width;
 float baseScale=native?CanvasFactor(Screen.height)/2f:Screen.height/1080f;
 float expected=Math.Min(Math.Clamp(baseScale,1f,2),(Screen.width-2*ScreenMargin)/F6Width);
 Check(Math.Abs(scale-expected)<.0001,"expected native-relative or fallback scale with width exception "+id);
 float visible=Screen.height-2*ScreenMargin;
 bool compact=standard720p&&unscaledDefault>visible;
 float rowHeight=compact?22:26,childHeight=compact?20:24,sectionGap=compact?10:15,
       sectionBelow=compact?6:8,laneGap=compact?4:6;
 float excess=Math.Max(0,UnifiedSettingsGui.LayoutHeight*scale-p.height);
 if(standard720p)
 {
    Check(UnifiedSettingsGui.MainScale>=1f,"1280x720 never scales below 1x "+id);
    Check(compact||excess<=.15f,"default fits whenever its 1x standard spacing fits "+id);
    var standardExcess=Math.Max(0,unscaledDefault-visible);
    Check(!compact||excess<standardExcess,"compact spacing helps without shrinking font size "+id);
    Console.WriteLine(FormattableString.Invariant($"RC4_DEFAULT {id} scale={scale:0.000} spacing={(compact?"compact":"standard")} standard={unscaledDefault:0.00} content={UnifiedSettingsGui.LayoutHeight*scale:0.00} visible={visible:0.00} excess={excess:0.00}"));
 }
 else Check(excess<=.15f,"default content fits without scroll at unchanged or width-only resolutions "+id);
 Check(Close(Raw(SettingsAction.DefaultOrientation).height,rowHeight*scale)&&Raw(SettingsAction.ModeSmart).height>=52*scale-.15f,
    "selected row height and unchanged card minimum "+id);
 Check(Close(Raw(SettingsAction.MenuTop).height,childHeight*scale),"child row height matches selected spacing "+id);
 float Bottom(Rect r)=>r.y+r.height;
 void CheckSpacing()
 {
    Check(Close(Raw(SettingsAction.ModeSmart).y-Bottom(View("sort-tab")),sectionBelow*scale)&&
          Close(View("paths").y-Bottom(View("insert-tab")),sectionBelow*scale)&&
          Close(View("open-label").y-Bottom(View("window-tab")),sectionBelow*scale),"tab-to-first-row spacing "+id);
    Check(Close(View("insert-tab").y-Math.Max(Bottom(Raw(SettingsAction.MenuTop)),Bottom(View(SettingsAction.MenuTop+"-hint"))),sectionGap*scale)&&
          Close(View("window-tab").y-Math.Max(Bottom(Raw(SettingsAction.FixedPlacement)),Bottom(View(SettingsAction.FixedPlacement+"-hint"))),sectionGap*scale),
         "group spacing is applied after measured descriptions "+id);
    Check(Close(View("path-icon-label").y-Bottom(View("path-open-label")),laneGap*scale),"path lane gap "+id);
 }
 CheckSpacing();
 Check(childActions.All(a=>Raw(a).width==0&&Hit(a).width==0),"parents off: children have no paint or hit bounds "+id);
 Check(View("arrange-key").width>0&&!gui.Model.Arrange.Bound,"master row still shows the actual unbound key "+id);
 Check(Raw(SettingsAction.TopClose).y<Raw(SettingsAction.ModeSmart).y,"header close above body "+id);
 Check(Close(Raw(SettingsAction.ModeSmart).y,Raw(SettingsAction.ModePreserve).y)&&Raw(SettingsAction.ModeSmart).x+Raw(SettingsAction.ModeSmart).width<Raw(SettingsAction.ModePreserve).x,"side-by-side modes "+id);
 Check(!UnifiedSettingsGui.ActionEnabled(SettingsAction.AutoInsertStatus),"prompt is truly unavailable "+id);

 void CheckLabels(string state)
 {
    var labels=Labels(Ops()).Select(o=>(Text:(string)o["text"]!,Size:(int)o["size"]!,
        Bold:(bool?)o["bold"]==true,R:OpRect(o),Visible:VisibleLabel(o))).ToArray();
    var panel=UnifiedSettingsGui.Panel();
    foreach(var l in labels)
    {
        Check(l.R.x>=panel.x-.15f&&l.R.x+l.R.width<=panel.x+panel.width+.15f,"horizontal panel bounds "+id+" "+l.Text);
        Check(Measure(lang,l.Text,l.Size,l.Bold)<=l.R.width+.15f,"no clipped text "+state+" "+id+" "+l.Text+" "+Measure(lang,l.Text,l.Size,l.Bold)+">"+l.R.width);
        Check(!"。；、，！？.,;!?".Contains(l.Text.FirstOrDefault()),"no dangling punctuation "+l.Text);
    }
    for(int i=0;i<labels.Length;i++)for(int j=i+1;j<labels.Length;j++)
        if(Intersect(labels[i].Visible,labels[j].Visible))Check(false,"overlap "+state+" "+id+" "+labels[i].Text+" / "+labels[j].Text);
    Check(true,"no overlapping text "+state+" "+id);
 }
 void CheckPath(params bool[] enabled)
 {
    var chipIds=new[]{"path-open-step0","path-open-step1","path-icon-step0","path-icon-step1","path-icon-step2"};
    for(int i=0;i<chipIds.Length;i++)
    {
        var chip=View(chipIds[i]);var ops=Ops();
        var labels=Labels(ops).Where(x=>Inside(OpRect(x),chip)).ToArray();
        Check(labels.Length==1&&ColorIs(labels[0]["color"],enabled[i]?F6Bright:F6Inactive),"path state "+id+" "+chipIds[i]);
        Check(Close(OpRect(labels[0]).x-chip.x,7*scale),"path chip has scaled left/right padding "+id);
        Check(!Enum.GetValues<SettingsAction>().Any(a=>Intersect(Hit(a),chip)),"no actionable path geometry "+id);
    }
    Check(Close(View("path-open-step0").y,View("path-open-step1").y)&&View("path-open-step0").y<View("path-icon-step0").y&&
        Close(View("path-icon-step0").y,View("path-icon-step2").y),"two independently laid out path rows "+id);
 }
 void Typeface(string view,int baseSize,bool bold)
 {
    var r=View(view);
    var caption=Labels(Ops()).Single(o=>Inside(OpRect(o),r));
    Check(((bool?)caption["bold"]==true)==bold&&(int)caption["size"]! == F6FontPixels(baseSize,scale),
       "scaled type role "+view+" "+id);
 }
 var headerLabel=Labels(Ops()).Single(o=>(string)o["text"]! == GameLanguage.Text("智能仓库排列设置","Smart Inventory Arrange Settings"));
 Check((bool?)headerLabel["bold"]==false&&(int)headerLabel["size"]! == F6FontPixels(26,scale),"normal 26px title at reference scale "+id);
 Typeface("sort-tab",17,false);Typeface("smart-name",14,true);Typeface("menu-heading",13,true);
 Typeface(SettingsAction.DefaultOrientation+"-caption",14,true);
 Check(View("path-open-label").height>=F6PathRow*scale-.15f,"path lanes still measure wrapped text "+id);
 Check(Close(View("paths").x-p.x,22*scale),"22px scaled inner inset "+id);
 CheckLabels("default");CheckPath(false,false,false,false,false);
 var before=Snapshot();int saves=Saves();
 Click(View("path-icon-step0"));Draw();
 Check(Snapshot()==before&&Saves()==saves&&UnifiedSettingsGui.MainScroll==0,"path click cannot navigate, save, or toggle "+id);

 // Cover effective state, not the retained value of a hidden child.
 SettingsRuntime.SetIncludeHiddenPages(true);Draw();CheckPath(false,false,false,false,false);
 SettingsRuntime.SetAutoInsert(true);SettingsRuntime.SetIncludeHiddenPages(false);
 SettingsRuntime.SetRouteByContents(true);SettingsRuntime.SetArrangeAfterInsert(true);
 gui.Close();gui.Model.IsOpen=true;Draw();
 CheckPath(true,true,true,false,true);
 SettingsRuntime.SetIncludeHiddenPages(true);SettingsRuntime.SetReferenceTabNames(true);SettingsRuntime.SetBatchPageRoom(true);
 SettingsRuntime.SetBatch(true);SettingsRuntime.SetFixedPlacement(true);PostInsertScopes.SetWait(true);
 gui.Model.TrySet(SettingsBinding.Arrange,new(KeyCode.Z),out _);gui.Model.TrySet(SettingsBinding.Undo,new(KeyCode.Z,true),out _);
 Draw("main-"+id+"-all-enabled");
 CheckPath(true,true,true,true,true);CheckLabels("all enabled");
 if(Screen.height>=1080)
    Check(UnifiedSettingsGui.LayoutHeight*scale<=UnifiedSettingsGui.Panel().height+.15f,"all-enabled visible without scroll "+id);
 Typeface(SettingsAction.AutoInsertHidden+"-caption",13,true);
 Check(Close(Raw(SettingsAction.AutoInsertHidden).height,childHeight*scale)&&
       Close(Raw(SettingsAction.DefaultOrientation).height,rowHeight*scale),"saved settings do not switch the default-driven spacing "+id);
 CheckSpacing();
 Check(childActions.All(a=>Raw(a).width>0),"parents on: children present "+id);
 Check(Raw(SettingsAction.ArrangeClear).width==0&&Raw(SettingsAction.UndoClear).width==0,"clear is only shown while rebinding "+id);
 ClickMain(SettingsAction.ArrangeModify);
 Check(gui.Model.Capture==SettingsBinding.Arrange&&Raw(SettingsAction.ArrangeClear).width>0,"change reveals the existing clear action "+id);
 Input.Frame(KeyCode.Escape);gui.Update();Input.Frame();Draw();
 Check(gui.Model.Arrange==new SettingsHotkey(KeyCode.Z)&&Raw(SettingsAction.ArrangeClear).width==0,"Esc preserves prior binding and hides clear "+id);
 var disabledLabel=Labels(Ops()).Single(o=>Inside(OpRect(o),View(SettingsAction.AutoInsertHidden+"-caption")));
 Check(ColorIs(disabledLabel["color"],F6Text),"enabled child uses normal contrast "+id);
 string tag=lang=="zh-Hans"?"实验":lang=="en"?"Experimental":"Эксперимент";
 Check(GUI.Texts.Count(s=>s==tag)==1&&FillAt(View("experiment"),F6Amber),"only amber cross-page badge "+id);
 foreach(var a in new[]{SettingsAction.DefaultOrientation,SettingsAction.PreserveEnabled,SettingsAction.MenuTop,SettingsAction.AutoInsert,
     SettingsAction.AutoInsertHidden,SettingsAction.ContentRouting,SettingsAction.ReferenceTabNames,SettingsAction.BatchPageRoom,
     SettingsAction.AfterInsert,SettingsAction.AfterInsertWait,SettingsAction.FixedPlacement})
 {
    var help=View(a+"-hint");var row=Raw(a);
    Check(Close(help.y,row.y)||help.y>=row.y+row.height-.15f,"one inline or next-line description "+a+" "+id);
    var lines=Labels(Ops()).Where(o=>Inside(OpRect(o),help)).ToArray();
    Check(lines.Length>0&&lines.All(o=>(bool?)o["bold"]==false&&(int)o["size"]! == F6FontPixels(12,scale)),
       "normal-size description on each measured line "+a+" "+id);
    Check(lines.Length==1||help.height>=lines.Length*16*scale-.15f,"wrapped help grows the layout "+a+" "+id);
 }
 var summary=View("ScopeSummary");var edit=Raw(SettingsAction.AfterScopeToggle);
 Check(Close(edit.y,summary.y)&&Close(edit.x-summary.x-summary.width,F6InlineGap*scale),"edit is adjacent to the current scope summary "+id);
 Check(UnifiedSettingsGui.AfterScopeBounds("inventory").width==0,"scope starts folded "+id);
 before=Snapshot();saves=Saves();
 ClickMain(SettingsAction.AfterScopeToggle);
 Check(PostInsertScopes.Definitions.All(d=>UnifiedSettingsGui.AfterScopeBounds(d.Key).width>0),"expanded scope exposes all tags "+id);
 Check(Snapshot()==before&&Saves()==saves,"expand cannot write config "+id);
 CheckLabels("scope expanded");Draw("main-"+id+"-expanded");
 gui.Close();gui.Model.IsOpen=true;Draw();
 Check(UnifiedSettingsGui.AfterScopeBounds("inventory").width>0,"fold state only persists during this session "+id);
 ClickMain(SettingsAction.AfterScopeToggle);
 Check(UnifiedSettingsGui.AfterScopeBounds("inventory").width==0&&Snapshot()==before&&Saves()==saves,"collapse hides tags without writing "+id);
 foreach(var d in PostInsertScopes.Definitions.Where(d=>d.Container))PostInsertScopes.Set(d.Key,false);
 Draw();CheckLabels("many exclusions");
 Check(Raw(SettingsAction.AfterInsertWait).width>0&&Hit(SettingsAction.AfterInsertWait).width==0,"wait remains visible but unavailable without containers "+id);
 var wait=Labels(Ops()).Single(o=>Inside(OpRect(o),View(SettingsAction.AfterInsertWait+"-caption")));
 Check(ColorIs(wait["color"],F6Inactive),"unavailable wait gray "+id);
 SettingsRuntime.SetAutoInsert(false);SettingsRuntime.SetRouteByContents(false);SettingsRuntime.SetArrangeAfterInsert(false);SettingsRuntime.SetBatch(false);Draw();
 Check(childActions.All(a=>Hit(a).width==0)&&SettingsRuntime.IncludeHiddenPages&&SettingsRuntime.ReferenceTabNames&&SettingsRuntime.BatchPageRoom&&PostInsertScopes.WaitForClose&&gui.Model.Undo.Bound,"hiding preserves saved choices and keys "+id);
 CheckPath(false,false,false,false,false);

 // The pinned title and the visible hit viewport remain correct while scrolling.
 Screen.height=360;Draw();var topClose=Raw(SettingsAction.TopClose);
 Wheel(-30);Draw("main-"+id+"-short-scrolled");
 Check(UnifiedSettingsGui.MainScroll>0&&topClose.Equals(Raw(SettingsAction.TopClose)),"title close remains pinned on scroll "+id);
 Check(Enum.GetValues<SettingsAction>().Select(Hit).Where(r=>r.width>0).All(r=>Inside(r,UnifiedSettingsGui.Panel())),"all clickable pixels stay in the panel "+id);
 before=Snapshot();saves=Saves();Click(Hit(SettingsAction.TopClose));
 Check(!gui.Model.IsOpen&&Snapshot()==before&&Saves()==saves,"title close is the existing close action "+id);
}

// Exercise the low-height threshold on both sides without mutating any settings.
gui.Close();Language("ru");Screen.width=1280;Screen.height=1080;Canvas(false);
gui.Activate(SettingsAction.Defaults);gui.Model.IsOpen=true;Draw();
int threshold=(int)Math.Ceiling(UnifiedSettingsGui.LayoutHeight+2*ScreenMargin);
var thresholdProfile=Snapshot();int thresholdSaves=Saves();
Screen.height=threshold;Canvas(false);Draw();
Check(Close(Raw(SettingsAction.DefaultOrientation).height,26),"exact default-height fit keeps standard spacing");
Screen.height=threshold-1;Canvas(false);Draw();
Check(Close(Raw(SettingsAction.DefaultOrientation).height,22),"one pixel below exact default-height fit enables compact spacing");
Check(Snapshot()==thresholdProfile&&Saves()==thresholdSaves,"height-driven spacing never writes settings");

foreach(var (w,h,applied) in new[]{(604,720,1f),(603,720,1f),(487,720,1f),(800,1440,1.335f),(799,1440,1.335f),
                                   (1188,2160,2f),(1187,2160,2f),(3840,2160,2f)})
{
 Screen.width=w;Screen.height=h;Canvas(true);Draw();
 float want=Math.Min(F6Width*applied,w-2*ScreenMargin);
 Check(Close(UnifiedSettingsGui.Panel().width,want),"width safeguard remains independent of height "+w+"x"+h);
}
Check(F6FontPixels(12,.6f)==10&&FontSize(SettingsTextRole.Auxiliary,.6f,false)==10,
      "small effects of the width limit still observe the 10px font floor");

// The title may borrow the game's loaded source font, or keep its regular fallback.
Screen.width=1920;Screen.height=1080;Language("zh-Hans");gui.Model.IsOpen=true;
var baseFace=new Font();GUI.skin.label.font=baseFace;FontLoader.Instance=null;Draw();
var face=(GUIStyle)Field("_mainTitle")!;
Check(ReferenceEquals(face.font,baseFace)&&face.fontStyle==FontStyle.Normal,"no loaded font keeps regular skin fallback");
var cnFace=new Font();var enFace=new Font();FontLoader.Instance=new(){simplifiedChineseFont=new(){sourceFontFile=cnFace},notoSans=new(){sourceFontFile=enFace}};
Draw();Check(ReferenceEquals(face.font,cnFace),"borrows native Chinese source font");
Language("ru");Draw();Check(ReferenceEquals(face.font,enFace),"borrows native Noto Sans source for Russian");
FontLoader.Instance=new(){notoSans=new(){sourceFontFile=new Font{Covers=_=>false}}};Draw();
Check(ReferenceEquals(face.font,baseFace)&&face.fontStyle==FontStyle.Normal,"source missing glyphs keeps regular fallback");
FontLoader.Instance=new(){notoSans=new(){sourceFontFile=enFace,faceInfo=new(){styleName="Bold"}}};Draw();
Check(ReferenceEquals(face.font,baseFace)&&face.fontStyle==FontStyle.Normal,"bold-only title font is not borrowed");
FontLoader.Instance=null;

// Test native priority separately from resolutions where normalized native
// and the fallback are equal, as well as a changed scale between press/release.
gui.Close();Screen.width=2560;Screen.height=1440;Canvas(false);gui.Model.IsOpen=true;Draw();
float fallbackScale=UnifiedSettingsGui.MainScale;
RenderHandler.current=new(){windowUICanvas=new(){scaleFactor=2.4f}};Time.frameCount++;Draw();
Check(Math.Abs(UnifiedSettingsGui.MainScale-1.2f)<.0001f&&Math.Abs(fallbackScale-4f/3)<.0001f,"native Canvas.scaleFactor has priority");
var box=Hit(SettingsAction.AutoInsert);var valueBefore=SettingsRuntime.AutoInsert;
Hover(box);Input.Frame();Input.MouseDown=true;gui.Update();
RenderHandler.current.windowUICanvas.scaleFactor=2.8f;
Input.Frame();Draw();Hover(Hit(SettingsAction.AutoInsert));Input.MouseUp=true;gui.Update();Input.Frame();
Check(SettingsRuntime.AutoInsert==valueBefore,"new DPI between press and release cannot toggle the old target");
foreach(var broken in new[]{0f,float.NaN,float.PositiveInfinity})
{
 RenderHandler.current.windowUICanvas.scaleFactor=broken;Time.frameCount++;Draw();
 Check(Math.Abs(UnifiedSettingsGui.MainScale-fallbackScale)<.0001f,"unusable native factor falls back");
}
RenderHandler.current=null;Time.frameCount++;

var split=UnifiedSettingsGui.SplitVisualLines("开关有效。说明结束！",4,t=>t.Length,true);
Check(split.Count>1&&string.Concat(split)=="开关有效。说明结束！"&&split.All(x=>!"。！".Contains(x[0])),
   "a measured narrow Chinese description never starts with closing punctuation");
var english=UnifiedSettingsGui.SplitVisualLines("Keeps items in place, even after a drop.",14,t=>t.Length,false);
Check(english.Count>1&&string.Join(" ",english)=="Keeps items in place, even after a drop.",
   "a measured English description preserves words and punctuation");

// The choice link, search and rule controls still operate on the existing page.
Screen.width=1920;Screen.height=1080;
foreach(string lang in new[]{"zh-Hans","en","ru"})
{
 gui.Close();Language(lang);gui.Model.IsOpen=true;FixedRules.Reset();var cage=FixedRules.Items["animal_cage"];FixedRules.SetItem(cage,false);Draw();
 bool preserve=SettingsRuntime.ShortcutPreserve;
 ClickMain(SettingsAction.FixedRulesLink);
 Check(gui.FixedPage&&SettingsRuntime.ShortcutPreserve==preserve,"rule link does not select a different arrange mode "+lang);
 var rulePanel=(Rect)Field("_rulePanel")!;
 Check(Close(rulePanel.width,UnifiedSettingsGui.Panel().width),"rule page uses the same actual width as main F6");
 var hits=(List<(string Key,Rect Rect,Action Click)>)Field("_ruleHits")!;
 Rect Rule(string key)=>hits.Single(x=>x.Key==key).Rect;
 var remove=Rule("remove:"+cage.Id);Hover(remove);Draw("fixed-"+lang+"-hover");Check(FillAt(remove,RemoveHover),"existing × hover style");
 gui.Search=lang=="zh-Hans"?"笼":lang=="en"?"cage":"клет";Draw();Check(gui.RuleRows().Any(i=>i.Id=="animal_cage"),"native localized search");
 Click(Rule("remove:"+cage.Id));Draw();Check(!FixedRules.Overrides.ContainsKey(cage.Id),"existing clear-rule path still works");
 Click(Rule("back"));Draw();Check(!gui.FixedPage,"return to main page");
 ClickMain(SettingsAction.ReplayReleaseNotice);Check(!gui.Model.IsOpen,"existing replay is clickable in window group "+lang);
}
GUIStyle.MeasureStyledText=null;mod.OnDisable();
Console.WriteLine($"SETTINGS_VISUAL_RC4 PASS checks={checks}/{checks} languages=3 defaultViewports=1280x720,1920x1080,2560x1440,3840x2160 scaleBranches=2 spacingThreshold=True minFontPixels=10 paths=two-noninteractive scopeFold=True missingHits=0 nativeFontFallback=True exit=0");
