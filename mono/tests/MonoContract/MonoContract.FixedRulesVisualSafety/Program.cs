using SmartInventoryArrange;
using UnityEngine;
using UnityEngine.Localization.Settings;
using System.Reflection;
using System.Text.Json;
using Newtonsoft.Json.Linq;
using static SmartInventoryArrange.SettingsVisualStyle;

string output=Path.GetFullPath(args[0]);
Directory.CreateDirectory(output);
var metrics=JObject.Parse(File.ReadAllText(args[1]));
bool pairedOnly=args.Contains("--paired-only");
using var typographicResource=Assembly.GetExecutingAssembly().GetManifestResourceStream("SettingsFontLineMetrics")!;
using var typographicReader=new StreamReader(typographicResource);
var lineEnvelopes=JObject.Parse(typographicReader.ReadToEnd())["heights"]!;
// A new synthetic profile for each invocation; never read a prior run's output.
string profileDir=Path.Combine(output,"profile-"+Guid.NewGuid().ToString("N"));
ModHelper.ConfigRoot=profileDir;
var mod=new SmartArrangeMonoMod();mod.Init(new());mod.OnEnable();
var gui=SettingsRuntime.Gui!;
int checks=0,draws=0;
var traces=new List<object>();

void Check(bool ok,string what){checks++;if(!ok)throw new Exception(what);}
T Field<T>(string name)=>(T)typeof(UnifiedSettingsGui).GetField(name,BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(gui)!;
List<(string Key,Rect Rect,Action Click)> Hits()=>Field<List<(string,Rect,Action)>>("_ruleHits");
Rect Hit(string key)=>Hits().Single(h=>h.Key==key).Rect;
Rect Panel()=>Field<Rect>("_rulePanel");
float Measure(string locale,string text,int px,bool bold)
{
    var byFace=metrics[locale]![bold?"bold":"regular"];
    if(byFace!=null)return text.Sum(c=>byFace[c.ToString()] is {} glyph?(float)glyph*px:c>='\u2e80'?px:px*.55f);
    int meter=Math.Min(18,px);var widths=metrics[locale]![meter.ToString()]!;
    return text.Sum(c=>widths[c.ToString()] is {} glyph?(float)glyph*px/meter:c>='\u2e80'?px:px*.55f);
}
float LineEnvelope(string locale,int px,bool bold)
    =>(float)lineEnvelopes[locale]![bold?"bold":"regular"]![px.ToString()]!;
void Locale(string language)
{
    LocHelper.Code=language;LocalizationSettings.Set(language);GameLanguage.Reset();GameLanguage.Refresh();
    GUIStyle.MeasureStyledText=(s,px,bold)=>Measure(language,s,px,bold);
    // CalcSize("Mg") in the game API is not a conservative font envelope.
    // Model the available CalcHeight result using fonts actually measured
    // for the offline renderer, without replacing horizontal metrics.
    if(!pairedOnly)GUIStyle.MeasureStyledHeight=(_,px,bold)=>LineEnvelope(language,px,bold);
}
void Viewport(int w,int h,bool native)
{
    Screen.width=w;Screen.height=h;Input.Frame();
    RenderHandler.current=native?new(){windowUICanvas=new(){scaleFactor=h switch{720=>1.335f,1080=>2f,1440=>2.67f,2160=>4f,_=>0f}}}:null;
}
void Draw(string? name=null)
{
    Event.current=new(){type=EventType.Repaint};GUI.Operations.Clear();GUI.Texts.Clear();gui.Draw();
    if(gui.FixedPage)Check(Hits().Count>0,"subpage repaints: "+string.Join(" | ",MelonLoader.MelonLogger.Lines.TakeLast(4)));
    if(name!=null)File.WriteAllText(Path.Combine(output,name+".json"),JsonSerializer.Serialize(GUI.Operations));
    draws++;
}
void Point(float x,float y)=>Input.mousePosition=new(x,Screen.height-y);
void Hover(Rect r)=>Point(r.x+r.width/2,r.y+r.height/2);
void Click(string key)
{
    var r=Hit(key);var at=new Vector2(r.x+r.width/2,r.y+r.height/2);Hover(r);
    Input.Frame();Input.MouseDown=true;gui.Update();
    Event.current=new(){type=EventType.MouseDown,mousePosition=at};gui.Draw();
    Input.Frame();Input.MouseUp=true;gui.Update();
    Event.current=new(){type=EventType.MouseUp,mousePosition=at};gui.Draw();
    Input.Frame();Draw();
}
void Commit(string text)
{
    Input.Frame();GUI.NextCommittedText=text;Event.current=new(){type=EventType.KeyDown};gui.Draw();Draw();
    Check(GUI.NextCommittedText==null,"native TextField got committed input: "+text);
}
void Escape()
{
    Input.Frame(KeyCode.Escape);gui.Update();Event.current=new(){type=EventType.KeyDown,keyCode=KeyCode.Escape};gui.Draw();
    Input.Frame();gui.Update();Draw();
}
string Profile()=>File.ReadAllText(Path.Combine(ModHelper.ConfigRoot!,"smart_inventory_arrange.json"));
int Saves()=>SettingsRuntime.Config!.Saves;
void Stop()
{
    mod.OnDisable();
    string file=Path.Combine(profileDir,"smart_inventory_arrange.json");
    File.Delete(file);
    Directory.Delete(profileDir);
}
void Trace(string action)
{
    var c=SettingsRuntime.Config!;
    traces.Add(new{action,gui.FixedPage,visible=gui.Model.IsOpen,gui.Search,c.Saves,
        shown=Field<HashSet<string>>("_shownTypes").OrderBy(t=>t,StringComparer.Ordinal).ToArray(),
        categories=FixedRules.Categories.OrderBy(t=>t,StringComparer.Ordinal).ToArray(),
        rows=gui.FixedPage?gui.RuleRows().Select(i=>new{id=i.Id,keep=FixedRules.Effective(i),perCategory=FixedRules.ByCategory(i)}).ToArray():null,
        raw=c.Saved["PreserveFixedRules"],disk=Profile()});
}
void Open(){gui.Model.IsOpen=true;gui.OpenFixedPage();Draw();}

// Use the very same clicks, search/IME events and fresh synthetic config on rc.4 and rc.5.
Locale("zh-Hans");Viewport(1920,1080,false);Open();
Check(gui.RuleRows().Count==5&&gui.RuleRows().All(FixedRules.Effective),"five retained presets at fresh defaults");Trace("default");
Click("cat:STORAGE");Check(!FixedRules.Categories.Contains("STORAGE"),"category off");Trace("category-off");
Click("cat:STORAGE");Check(FixedRules.Categories.Contains("STORAGE"),"category on");Trace("category-on");
var bag=FixedRules.Items["backpack_small"];
Click("move:"+bag.Id);Check(FixedRules.Overrides.TryGetValue(bag.Id,out bool keep)&&!keep,"explicit movable");Trace("individual-move");
Click("fix:"+bag.Id);Check(FixedRules.Overrides[bag.Id],"explicit keep");Trace("individual-keep");
Click("remove:"+bag.Id);Check(!FixedRules.Overrides.ContainsKey(bag.Id)&&FixedRules.Effective(bag)==FixedRules.ByCategory(bag)&&
    gui.RuleRows().All(i=>i.Id!=bag.Id),"RemoveItem falls back to category and disappears");Trace("remove");
Click("search");Check(Field<int>("_searchControl")!=0&&Input.imeCompositionMode==IMECompositionMode.On,"native item search has focus and IME");
Commit(FixedRules.Name(bag));Check(gui.RuleRows().Any(i=>i.Id==bag.Id)&&!Hits().Any(x=>x.Key=="remove:"+bag.Id),"native name search, no × without override");Trace("search-by-localized-name");
Commit("animal_cage");Check(gui.RuleRows().Any(i=>i.Id=="animal_cage"),"search accepts ItemId");Trace("search-by-id");
Commit(FixedRules.TypeName("STORAGE"));Check(gui.RuleRows().Any()&&gui.RuleRows().Any(i=>i.Types.Contains("STORAGE")),"search accepts category text");Trace("search-by-category");
Input.compositionString="shi";Draw();Escape();Check(gui.FixedPage,"first Esc cancels IME composition, not the page");Trace("escape-during-ime");
Input.compositionString="";Draw();Escape();Check(!gui.FixedPage&&gui.Model.IsOpen&&Input.imeCompositionMode==IMECompositionMode.Auto,"Esc returns main and releases IME");Trace("escape-after-ime");
Open();Click("add");Check(Hits().Any(x=>x.Key=="type-search"),"category picker opens");Commit(FixedRules.TypeName("FOOD"));
Click("type:FOOD");Check(FixedRules.Categories.Contains("FOOD"),"add real food category");Trace("add-category");
Click("cat:FOOD");Check(!FixedRules.Categories.Contains("FOOD")&&Hits().Any(h=>h.Key=="cat:FOOD"),"unchecked new category stays in this page session");Trace("uncheck-added-category");
Click("back");Check(!gui.FixedPage&&gui.Model.IsOpen,"back link returns to main");Trace("back");
Open();Check(!Hits().Any(h=>h.Key=="cat:FOOD"),"re-enter does not show unchecked extra category");Trace("reopen");
string before=Profile();int saveCount=Saves();Click("reset");
Check(Profile()==before&&Saves()==saveCount&&Hits().Any(x=>x.Key=="yes"),"reset asks before writing");Trace("reset-ask");
Click("no");Check(Profile()==before&&Saves()==saveCount,"cancel reset does not write");Trace("reset-no");
Click("reset");Click("yes");Check(!FixedRules.Customized&&FixedRules.Overrides.Count==5,"confirm reset restores the five presets");Trace("reset-yes");
Click("move:"+bag.Id);Trace("changed-before-reload");
var serialized=SettingsRuntime.Config!.Saved["PreserveFixedRules"];mod.OnDisable();mod=new SmartArrangeMonoMod();mod.Init(new());mod.OnEnable();
gui=SettingsRuntime.Gui!;Locale("zh-Hans");Open();
Check(!FixedRules.Overrides[bag.Id]&&SettingsRuntime.Config!.Saved["PreserveFixedRules"]==serialized,"synthetic disk reload retained exact rule payload");Trace("reload");
var state=new JsonSerializerOptions{WriteIndented=true};
File.WriteAllText(Path.Combine(output,"behavior.json"),JsonSerializer.Serialize(traces,state));
Console.WriteLine($"FIXED_BEHAVIOR PASS actions={traces.Count} checks={checks} diskProfile=True nativeIme=True");
string persisted=Path.Combine(output,"synthetic-config");Directory.CreateDirectory(persisted);
File.WriteAllText(Path.Combine(persisted,"smart_inventory_arrange.json"),Profile());
if(pairedOnly){Stop();return;}

JArray Ops()=>JArray.Parse(JsonSerializer.Serialize(GUI.Operations));
Rect RectOf(JToken o)=>new((float)o["x"]!,(float)o["y"]!,(float)o["width"]!,(float)o["height"]!);
Rect Position(JToken o)=>RectOf(o["r"]!);
bool Inside(Rect r,Rect area)=>r.x>=area.x-.12f&&r.y>=area.y-.12f&&r.x+r.width<=area.x+area.width+.12f&&r.y+r.height<=area.y+area.height+.12f;
Rect Clip(Rect a,Rect b)
{
    float x=Math.Max(a.x,b.x),end=Math.Min(a.x+a.width,b.x+b.width),y=Math.Max(a.y,b.y),bottom=Math.Min(a.y+a.height,b.y+b.height);
    return new(x,y,Math.Max(0,end-x),Math.Max(0,bottom-y));
}
bool Intersects(Rect a,Rect b){var r=Clip(a,b);return r.width>.12f&&r.height>.12f;}
bool Hue(JToken o,int rgb)
{
    var c=o["color"]!;
    return Math.Abs((float)c["r"]!-((rgb>>16)&255)/255f)<.001f&&Math.Abs((float)c["g"]!-((rgb>>8)&255)/255f)<.001f&&
        Math.Abs((float)c["b"]!-(rgb&255)/255f)<.001f;
}
IEnumerable<JToken> Texts()=>Ops().Where(o=>(string?)o["kind"]=="text"&&!string.IsNullOrEmpty((string?)o["text"]));
string Banner()=>string.Join(" ",Texts().Where(o=>Hue(o,0xd9c49a)).Select(o=>(string)o["text"]!));
int matrix=0,ownerChecks=0,bannerChecks=0;
void CheckTextInBox(JToken op,Rect box,string locale,string role,string id)
{
    string text=(string)op["text"]!;var label=Position(op);
    int px=(int)op["size"]!;bool bold=(bool)op["bold"]!;
    float needsH=LineEnvelope(locale,px,bold),needsW=Measure(locale,text,px,bold);
    float left=(bool)op["center"]!?label.x+(label.width-needsW)/2:label.x;
    float top=(bool)op["top"]!?label.y:label.y+(label.height-needsH)/2;
    var measured=new Rect(left,top,needsW,needsH);
    // Validate the unclipped font envelope against its own label and owner.
    // Scroll viewports may intentionally hide part of a correctly-sized row.
    Check(Inside(measured,label)&&Inside(measured,box),
        FormattableString.Invariant($"TEXT_FIT {role} {id}: '{text}' needs {needsW:0.00}×{needsH:0.00}px, label={label.width:0.00}×{label.height:0.00}px owner={box.width:0.00}×{box.height:0.00}px; excessH={Math.Max(0,needsH-label.height):0.00}px"));
    ownerChecks++;
}
void CheckBannerBox(string locale,string id,bool shown)
{
    var ops=Ops();
    var text=ops.Where(o=>(string?)o["kind"]=="text"&&Hue(o,0xd9c49a)).ToArray();
    var panels=ops.Where(o=>(string?)o["kind"]=="fill"&&Hue(o,0x232331)).ToArray();
    Check(shown?text.Length>0&&panels.Length==1:text.Length==0&&panels.Length==0,"banner presence "+id);
    bannerChecks++;
    if(!shown)return;
    var p=Position(panels[0]);float s=UnifiedSettingsGui.MainScale;
    var inner=new Rect(p.x+RuleF6BannerX*s,p.y+RuleF6BannerY*s,p.width-2*RuleF6BannerX*s,p.height-2*RuleF6BannerY*s);
    // In particular the bottom line must fit before the bottom padding.
    foreach(var line in text.Reverse())CheckTextInBox(line,inner,locale,"banner",id);
}
if(args.Contains("--banner-regression-only"))
{
    gui.Close();Locale("ru");Viewport(1920,1080,true);gui.Activate(SettingsAction.ModeSmart);
    if(!SettingsRuntime.PreserveMenuEnabled)gui.Activate(SettingsAction.PreserveEnabled);
    Open();Draw("ru-1080p-menu");
    try{CheckBannerBox("ru","ru-1920x1080-native menu-on",true);}
    catch(Exception ex)
    {
        Console.Error.WriteLine("BANNER_FIT FAIL "+ex.Message);
        Stop();Environment.ExitCode=1;return;
    }
    Console.WriteLine("BANNER_FIT PASS ru-1920x1080-native menu-on; measured remaining bottom line fits");
    Stop();return;
}
void CheckControlTextBoxes(string lang,string id,List<JToken> operations,(string Key,Rect Rect,Action Click)[] hits)
{
    float s=UnifiedSettingsGui.MainScale;
    var text=operations.Where(o=>(string?)o["kind"]=="text"&&!string.IsNullOrEmpty((string?)o["text"])).ToArray();
    var fills=operations.Where(o=>(string?)o["kind"]=="fill").ToArray();
    foreach(var (key,hit,_) in hits)
    {
        bool chip=key.StartsWith("cat:"),pickerChoice=key.StartsWith("type:"),
            segment=key.StartsWith("fix:")||key.StartsWith("move:"),
            add=key=="add",footer=key=="back-bottom";
        if(!(chip||pickerChoice||segment||add||footer))continue;
        var owner=hit;
        var captions=text.Where(o=>Intersects(Position(o),hit)).ToArray();
        Check(captions.Length==1,"box has its own caption "+id+" "+key);
        var label=captions[0];
        // Check the physical owner, not a box synthesized from the caption's
        // own size. For partial scroll rows restore the pre-clip owner.
        if((chip||add)&&hit.height<(Field<bool>("_ruleCompact")?RuleF6CompactChip:RuleF6Chip)*s-.12f)
        {
            var row=Field<List<(string Type,string Caption,Rect Bounds)>>("_ruleChips")
                .Single(c=>c.Type==(add?"":key.Substring("cat:".Length))).Bounds;
            var p=Panel();
            owner=new Rect(p.x+row.x*s,p.y+(row.y-Field<float>("_chipScroll"))*s,row.width*s,row.height*s);
        }
        if(segment&&hit.height<RuleF6Segment*s-.12f)
        {
            var pair=fills.Where(o=>Hue(o,0x46536d)).Select(Position)
                .Single(f=>Math.Abs(f.height-RuleF6Segment*s)<.12f&&Intersects(f,hit)&&f.width>hit.width);
            owner=new Rect(hit.x,pair.y,hit.width,pair.height);
        }
        CheckTextInBox(label,owner,lang,chip||add?"category-chip":"button",id+" "+key);
    }
    foreach(var label in text.Where(o=>Hue(o,0x8a93a6)&&(bool)o["center"]!&&
        (int)o["size"]! ==F6FontPixels(RuleF6BadgeFont,s)))
    {
        var draw=Position(label);
        var frame=fills.Select(o=>(Op:o,Rect:Position(o))).LastOrDefault(o=>Hue(o.Op,0x3b4660)&&
            Math.Abs(o.Rect.x+RuleF6BadgePad*s-draw.x)<.12f&&
            Math.Abs(o.Rect.width-2*RuleF6BadgePad*s-draw.width)<.13f&&Intersects(o.Rect,draw));
        Check(frame.Op!=null,"category text paired with badge frame "+id);
        CheckTextInBox(label,frame.Rect,lang,"category-badge",id);
    }
    foreach(var label in text.Where(o=>Hue(o,0x9fd1cc)&&(bool)o["center"]!&&((string)o["text"]!).All(char.IsDigit)))
    {
        var draw=Position(label);
        var count=fills.Where(o=>Hue(o,0x46536d)).Select(Position)
            .Single(r=>Inside(r,draw)&&Inside(draw,r));
        CheckTextInBox(label,count,lang,"count-badge",id);
    }
    foreach(var label in text.Where(o=>Hue(o,0x1b1d2b)&&
        (int)o["size"]! ==F6FontPixels(F6SectionFont,s)))
    {
        var draw=Position(label);
        var stripes=fills.Where(o=>Hue(o,0x76a8a5)).Select(Position)
            .Where(r=>Math.Abs(r.x+F6RibbonInset*s-draw.x)<.12f&&r.y>=draw.y-.12f&&
                r.y+r.height<=draw.y+draw.height+.12f).ToArray();
        Check(stripes.Length>0,"section caption paired with tab frame "+id);
        CheckTextInBox(label,new Rect(stripes[0].x,draw.y,stripes.Max(r=>r.width),
            stripes.Max(r=>r.y+r.height)-draw.y),lang,"section-tab",id);
    }
}
void CheckSurface(string lang,string id,bool picker=false)
{
    var panel=Panel();var ops=Ops();
    var hits=Hits().ToArray();
    Check(hits.All(h=>Inside(h.Rect,panel))&&hits.Select(h=>h.Key).Distinct().Count()==hits.Length,"hits are unique and within panel: "+id);
    for(int i=0;i<hits.Length;i++)for(int j=i+1;j<hits.Length;j++)
        Check(!Intersects(hits[i].Rect,hits[j].Rect),"hit collision "+id+": "+hits[i].Key+" and "+hits[j].Key);
    var topmost=new List<JToken>();
    if(picker)
    {
        var background=ops.Last(o=>(string?)o["kind"]=="fill"&&Hue(o,0x76a8a5)&&Math.Abs(Position(o).width-440*UnifiedSettingsGui.MainScale)<.2f);
        var popup=Position(background);
        Check(Inside(popup,panel)&&hits.Where(h=>h.Key!="rule-close").All(h=>Inside(h.Rect,popup)),"picker has only modal hits and full-window close: "+id);
        bool overlay=false;
        foreach(var op in ops)
        {
            if(ReferenceEquals(op,background))overlay=true;
            if(overlay||!Intersects(Position(op),popup))topmost.Add(op);
        }
    }
    else topmost.AddRange(ops);
    CheckControlTextBoxes(lang,id,topmost,hits);
    var visible=new List<(Rect Rect,string Text)>();
    foreach(var o in topmost.Where(o=>(string?)o["kind"]=="text"))
    {
        int font=(int)o["size"]!;var text=(string)o["text"]!;var r=Position(o);
        Check(font>=10,"font floor "+id);
        if(text.Length==0)continue;
        var clip=o["clip"] is JObject c?RectOf(c):panel;
        var actual=Clip(r,clip);
        if(actual.width<=0||actual.height<=0)continue;
        Check(Inside(actual,panel)&&r.x>=clip.x-.12f&&r.x+r.width<=clip.x+clip.width+.12f,"horizontal clip "+id+": "+text);
        float width=Measure(lang,text,font,(bool)o["bold"]!);
        Check(width<=r.width+.13f,"text wider than its measured rect "+id+": "+text+" "+width+" > "+r.width);
        Check(!"。；、，！？.,;!?".Contains(text[0])||(text[0]=='.'&&text.Length>1&&char.IsDigit(text[1])),"no leading end punctuation "+id+": "+text);
        visible.Add((actual,text));
    }
    for(int i=0;i<visible.Count;i++)for(int j=i+1;j<visible.Count;j++)
        Check(!Intersects(visible[i].Rect,visible[j].Rect),"text collision "+id+": "+visible[i].Text+" / "+visible[j].Text);
}
void CheckCheckboxMark(bool selected,string id)
{
    float scale=UnifiedSettingsGui.MainScale;
    var hit=Hit("cat:STORAGE");
    float size=F6Marker*scale,dot=F6MarkerDot*scale;
    var box=new Rect(hit.x+RuleF6ChipLeft*scale,hit.y+(hit.height-size)/2,size,size);
    var marks=Ops().Where(o=>(string?)o["kind"]=="fill"&&Hue(o,0x9fd1cc)&&Inside(Position(o),box)).ToArray();
    Check(marks.Length==(selected?1:0),"checkbox contains one solid square or nothing "+id);
    if(!selected)return;
    var square=Position(marks[0]);
    Check(Math.Abs(square.width-dot)<.12f&&Math.Abs(square.height-dot)<.12f&&
        Math.Abs(square.x-box.x-(box.width-dot)/2)<.12f&&Math.Abs(square.y-box.y-(box.height-dot)/2)<.12f,"same solid marker geometry as main F6 "+id);
}
void Wheel(Rect target,int ticks)
{
    Hover(target);Input.Frame();Input.mouseScrollDelta=new(0,ticks);gui.Update();Input.mouseScrollDelta=new(0,0);Input.Frame();Draw();
}
foreach(string language in new[]{"zh-Hans","en","ru"})
foreach(var (w,h) in new[]{(1280,720),(1920,1080),(2560,1440),(3840,2160)})
foreach(bool native in new[]{false,true})
{
    string id=$"{language}-{w}x{h}-{(native?"native":"height")}";
    gui.Close();Locale(language);Viewport(w,h,native);FixedRules.Reset();gui.Activate(SettingsAction.ModeSmart);
    if(!SettingsRuntime.PreserveMenuEnabled)gui.Activate(SettingsAction.PreserveEnabled);
    Open();Point(0,0);Draw("fixed-"+id+"-default");
    float s=UnifiedSettingsGui.MainScale;
    Check(Math.Abs(Panel().width-F6Width*s)<.02f&&s>=1&&s<=2,"same F6 scale "+id);
    Check(Field<bool>("_ruleCompact")== (h==720),"compact only on 720p "+id);
    Check(Hits().Count(x=>x.Key.StartsWith("remove:"))==5,"five visible overrides "+id);
    Check(Texts().Any(o=>(string?)o["text"]=="5"),"count pill "+id);
    Check(Texts().Any(o=>(string)o["text"]! ==FixedRules.Name(bag)&&(bool)o["bold"]!&&(int)o["size"]! ==F6FontPixels(14,s)),"14px bold item "+id);
    Check(Banner().Length>0,"smart + menu shows hint "+id);
    string menuHint=Banner();string original=Profile();int originalSaves=Saves();
    CheckSurface(language,id+" default");
    CheckBannerBox(language,id+" menu-on",true);
    var copy=GUI.Texts.ToArray();
    string[] shortHints=language switch{
        "zh-Hans"=>new[]{"勾选的类别整类不动","单独设置优先于类别"},
        "ru"=>new[]{"Отмеченные категории остаются на месте","Отдельные правила важнее категорий"},
        _=>new[]{"Checked categories stay in place","Individual rules override categories"},
    };
    Check(shortHints.All(copy.Contains),"no period in two section captions "+id);
    string reminder=language switch{
        "zh-Hans"=>"点 × 删掉单独设置，这件物品改回按类别处理。",
        "ru"=>"Нажмите ×, чтобы удалить отдельное правило и вернуться к правилу категории.",
        _=>"Click × to remove an individual rule and use the category rule again.",
    };
    Check(copy.Contains(reminder),"full sentence below item list keeps its punctuation "+id);
    CheckCheckboxMark(true,id);Click("cat:STORAGE");CheckCheckboxMark(false,id);Click("cat:STORAGE");
    gui.Activate(SettingsAction.PreserveEnabled);Draw("fixed-"+id+"-menu-off");
    Check(Banner().Length>0&&Banner()!=menuHint,"smart without menu has distinct hint "+id);
    CheckBannerBox(language,id+" menu-off",true);
    gui.Activate(SettingsAction.ModePreserve);Draw("fixed-"+id+"-preserve");
    CheckBannerBox(language,id+" preserve",false);
    Check(Banner()==""&&!Ops().Any(o=>(string?)o["kind"]=="fill"&&Hue(o,0xd9c49a)),"preserve hides hint "+id);
    gui.Activate(SettingsAction.ModeSmart);gui.Activate(SettingsAction.PreserveEnabled);Draw();
    // From here onwards the only writes are the deliberate setup and edit clicks.
    Check(Profile()==original&&Saves()>originalSaves,"mode/menu toggles pass through existing settings "+id);

    Click("search");Commit(" ");Draw("fixed-"+id+"-search");
    Check(gui.RuleRows().Count>20&&Hits().Any(x=>x.Key=="scrollbar"),"search result list scrolls "+id);
    CheckSurface(language,id+" search");
    var first=Hits().Where(x=>x.Key.StartsWith("fix:")).Select(x=>x.Key).ToArray();
    Wheel(Hit("scrollbar"),-7);
    Check(gui.RuleScroll>0&&!first.SequenceEqual(Hits().Where(x=>x.Key.StartsWith("fix:")).Select(x=>x.Key)),"list moved and refit its hit geometry "+id);
    CheckSurface(language,id+" list scrolled");
    Commit("");Click("add");Draw("fixed-"+id+"-picker");
    CheckSurface(language,id+" picker",true);
    Commit(FixedRules.TypeName("FOOD"));Click("type:FOOD");Check(FixedRules.Categories.Contains("FOOD"),"picker receives selection "+id);
    Click("reset");Draw("fixed-"+id+"-confirm");CheckSurface(language,id+" confirm");
    Check(Hits().Any(x=>x.Key=="yes")&&Hits().Any(x=>x.Key=="no"),"inline confirmation for both choices "+id);
    Click("no");Click("back-bottom");Check(gui.Model.IsOpen&&!gui.FixedPage,"footer returns, not close "+id);

    FixedRules.Categories.UnionWith(Enumerable.Range(0,33).Select(i=>$"Fixture category {i:00}"));
    Open();Point(0,0);Draw("fixed-"+id+"-categories");
    var chips=Field<Rect>("_chipViewport");
    var chipBefore=Hits().Where(x=>x.Key.StartsWith("cat:")).Select(x=>x.Key).ToArray();
    Check(Field<float>("_chipMax")>0,"many categories create an independent viewport "+id);
    Wheel(chips,-80);
    Check(Hits().Any(x=>x.Key=="add")&&Field<float>("_chipScroll")>0&&gui.RuleScroll==0&&
        !chipBefore.SequenceEqual(Hits().Where(x=>x.Key.StartsWith("cat:")).Select(x=>x.Key)),"category scrolling leaves list offset alone "+id);
    CheckSurface(language,id+" categories bottom");
    Click("rule-close");Check(!gui.Model.IsOpen&&!gui.FixedPage,"header closes full F6 "+id);
    matrix++;
}
var special=FixedRules.Items["water_tablet_container"];
FixedRules.Reset();Locale("en");Viewport(1920,1080,false);Open();
gui.Search=special.Id;Draw();
string categories=string.Join(" / ",special.Types.Select(FixedRules.TypeName).Distinct());
Check(string.Join(" ",Texts().Where(o=>(int)o["size"]! ==11&&Hue(o,0x8a93a6)).Select(o=>(string)o["text"]!))==categories,"all known category names still rendered");
Click("move:"+special.Id);Check(Ops().Any(o=>Hue(o,0x839b98)),"movable selection uses its distinct muted teal");
FixedRules.Items["fixture_unknown"]=new FixedRules.Item{Id="fixture_unknown",MetadataKnown=false};
gui.Search="fixture_unknown";Draw();
Check(Texts().Any(o=>(string?)o["text"]=="Category pending")&&!Hits().Any(x=>x.Key.StartsWith("fix:")||x.Key.StartsWith("remove:")),"pending metadata still not editable");
Locale("en");Viewport(2560,1440,true);Draw();gui.Search="";Draw();
var press=Hit("cat:STORAGE");bool originalCategory=FixedRules.Categories.Contains("STORAGE");Hover(press);Input.Frame();Input.MouseDown=true;gui.Update();
RenderHandler.current!.windowUICanvas!.scaleFactor=3f;Input.Frame();Draw();Hover(Hit("cat:STORAGE"));Input.MouseUp=true;gui.Update();
Check(FixedRules.Categories.Contains("STORAGE")==originalCategory,"DPI change rejects stale pointer press");
Viewport(487,720,true);Draw();
Check(Panel().width<=487-2*ScreenMargin+.05f&&Texts().All(o=>(int)o["size"]!>=10),"narrow width limit and 10px font floor");
Stop();
Console.WriteLine($"FIXED_VISUAL_RC6 PASS matrices={matrix} checks={checks} draws={draws} locales=3 viewports=4 scaleBranches=2 scans=default,search,list-scroll,category-scroll,picker,confirm banner=3 bannerCases={bannerChecks} textOwnerChecks={ownerChecks}");
