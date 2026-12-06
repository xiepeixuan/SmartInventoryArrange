using SmartInventoryArrange;
using UnityEngine;
using System.Text.Json;
using Newtonsoft.Json.Linq;
var mod=new SmartArrangeMonoMod();mod.Init(new());mod.OnEnable();var gui=SettingsRuntime.Gui!;int checks=0;
Directory.CreateDirectory(args[0]);Screen.width=1920;Screen.height=2200;
void Check(bool v,string n){checks++;if(!v)throw new Exception(n);}
void Draw(string? name=null){Event.current=new(){type=EventType.Repaint};GUI.Texts.Clear();GUI.Operations.Clear();gui.Draw();if(name!=null)File.WriteAllText(Path.Combine(args[0],name+".json"),JsonSerializer.Serialize(GUI.Operations));}
void ClickRect(Rect r){Input.Frame();Input.mousePosition=new(r.x+r.width/2,Screen.height-r.y-r.height/2);Input.MouseDown=true;gui.Update();Input.Frame();Input.MouseUp=true;gui.Update();}
float ColorOf(string text)=>JArray.Parse(JsonSerializer.Serialize(GUI.Operations)).Where(o=>(string?)o["kind"]=="text"&&(string?)o["text"]==text).Select(o=>(float)o["color"]!["r"]!).First();
foreach(string locale in new[]{"zh-Hans","en","ru"})
{
 LocHelper.Code=locale;GameLanguage.Refresh();Time.frameCount++;gui.Model.IsOpen=true;
 foreach(string state in new[]{"default","partial","master-off","no-containers"})
 {
  PostInsertScopes.Reset();SettingsRuntime.SetArrangeAfterInsert(true);
  if(state is "partial" or "master-off")
  {PostInsertScopes.Set("counter",false);PostInsertScopes.Set("machine",false);PostInsertScopes.Set("crate",false);PostInsertScopes.Set("showcase",true);PostInsertScopes.SetWait(true);}
  if(state=="no-containers"){foreach(var d in PostInsertScopes.Definitions.Where(d=>d.Container))PostInsertScopes.Set(d.Key,false);PostInsertScopes.SetWait(true);}
  if(state=="master-off")SettingsRuntime.SetArrangeAfterInsert(false);
  Draw();
  Check(UnifiedSettingsGui.ActionEnabled(SettingsAction.AfterInsertWait)==(state is "default" or "partial"),"wait enabled condition "+locale+" "+state);
  if(state=="master-off")
  {
   int saves=SettingsRuntime.Config!.Saves;
   Check(UnifiedSettingsGui.Bounds(SettingsAction.AfterScopeToggle).width==0&&UnifiedSettingsGui.Bounds(SettingsAction.AfterInsertWait).width==0,"summary and wait hidden "+locale);
   Check(PostInsertScopes.Definitions.All(d=>UnifiedSettingsGui.AfterScopeBounds(d.Key).width==0&& !GUI.Texts.Contains(d.Name())),"range targets and labels hidden "+locale);
   ClickRect(UnifiedSettingsGui.AfterScopeBounds("machine-bay"));
   Check(SettingsRuntime.Config.Saves==saves&&PostInsertScopes.WaitForClose,"hidden controls preserve saved choices "+locale);
   Draw("main-"+locale+"-"+state);
   continue;
  }
  if(UnifiedSettingsGui.AfterScopeBounds("inventory").width>0)
  {ClickRect(UnifiedSettingsGui.Bounds(SettingsAction.AfterScopeToggle));Draw();}
  Check(PostInsertScopes.Definitions.All(d=>UnifiedSettingsGui.AfterScopeBounds(d.Key).width==0),"no tag hits before expanding "+locale);
  string summary=GUI.Texts.Single(t=>t.StartsWith(locale=="zh-Hans"?"整理范围：":locale=="en"?"Arrange in: ":"Зоны сортировки: "));
  int n=PostInsertScopes.Definitions.Count(d=>PostInsertScopes.Enabled(d.Key));
  Check(summary.Contains(n.ToString(System.Globalization.CultureInfo.InvariantCulture)),"summary matches enabled scope count "+locale);
  var excluded=PostInsertScopes.Definitions.Where(d=>!PostInsertScopes.Enabled(d.Key)).ToArray();
  var (from,separator,delimiter,tail)=locale=="zh-Hans"?("（","等 ","、","除外）"):
    locale=="en"?(" (except ","; ",", ",")"):(" (кроме: "," и др.",", ",")");
  if(excluded.Length>0)
  {
   int begin=summary.IndexOf(from,StringComparison.Ordinal)+from.Length;
   int shortEnd=summary.IndexOf(separator,begin,StringComparison.Ordinal);
   int end=shortEnd>=0?shortEnd:summary.IndexOf(tail,begin,StringComparison.Ordinal);
   var listed=summary[begin..end].Split(delimiter);
   Check(listed.Length is >=1 and <=3&&listed.SequenceEqual(excluded.Take(listed.Length).Select(d=>d.Name())),
       "summary shows an ordered prefix of at most three exclusions "+locale);
   if(listed.Length<excluded.Length)
    Check(shortEnd>=0&&summary[shortEnd..].Contains(excluded.Length.ToString(System.Globalization.CultureInfo.InvariantCulture)),"summary condenses omitted exclusions "+locale);
  }
  Draw("main-"+locale+"-"+state+"-collapsed");
  int saveCount=SettingsRuntime.Config!.Saves;
  ClickRect(UnifiedSettingsGui.Bounds(SettingsAction.AfterScopeToggle));
  Draw("main-"+locale+"-"+state);
  Check(SettingsRuntime.Config.Saves==saveCount,"opening the list never writes settings "+locale);
  Check(PostInsertScopes.Definitions.All(d=>!string.IsNullOrWhiteSpace(d.Name())&&GUI.Texts.Contains(d.Name())),"fifteen localized labels visible "+locale+" "+state);
  if(state=="no-containers")Check(ColorOf(PostInsertScopes.WaitCaption)<.5,"wait drawn gray "+locale);
  Check(PostInsertScopes.Definitions.All(d=>ColorOf(d.Name())>.8),"available tags always use normal text color "+locale);
  Check(GUI.Texts.Contains(locale=="zh-Hans"?"机器区":locale=="en"?"Machine Bay":"Хранилище для устройств"),"native bay label "+locale);
  var rows=PostInsertScopes.Definitions.Select(d=>(d.Key,d.Container,Rect:UnifiedSettingsGui.AfterScopeBounds(d.Key))).ToArray();
  var panel=UnifiedSettingsGui.Panel();
  Check(rows.All(x=>x.Rect.x>=panel.x-.1&&x.Rect.x+x.Rect.width<=panel.x+panel.width+.1),"tags fit inside both horizontal edges");
  foreach(bool container in new[]{false,true})
  {
   var group=rows.Where(x=>x.Container==container).ToArray();float first=group[0].Rect.x;
   foreach(var line in group.GroupBy(x=>x.Rect.y))Check(Math.Abs(line.First().Rect.x-first)<.1,"wrapped rows left aligned "+locale);
  }
  for(int i=0;i<rows.Length;i++)for(int j=i+1;j<rows.Length;j++)
  {var a=rows[i].Rect;var b=rows[j].Rect;Check(a.x+a.width<=b.x||b.x+b.width<=a.x||a.y+a.height<=b.y||b.y+b.height<=a.y,"tag rectangles never overlap");}
  bool previous=PostInsertScopes.Enabled("machine-bay");ClickRect(UnifiedSettingsGui.AfterScopeBounds("machine-bay"));
  Check(PostInsertScopes.Enabled("machine-bay")==!previous,"real pointer toggle changes only its scope "+state);
  Draw();Check(rows.All(x=>{var a=UnifiedSettingsGui.AfterScopeBounds(x.Key);return a.x==x.Rect.x&&a.y==x.Rect.y&&a.width==x.Rect.width;}),"labels never move on toggle");
  saveCount=SettingsRuntime.Config.Saves;
  ClickRect(UnifiedSettingsGui.Bounds(SettingsAction.AfterScopeToggle));Draw();
  Check(UnifiedSettingsGui.AfterScopeBounds("inventory").width==0&&SettingsRuntime.Config.Saves==saveCount,"collapsing restores the summary without saving "+locale);
 }
}
Screen.width=850;Screen.height=1280;
Draw();ClickRect(UnifiedSettingsGui.Bounds(SettingsAction.AfterScopeToggle));
var oracle=(JObject)typeof(NativeNameFixture).GetField("Oracle",System.Reflection.BindingFlags.Static|System.Reflection.BindingFlags.NonPublic)!.GetValue(null)!;
var calls=(JObject)oracle["Calls"]!;
foreach(var (locale,expected) in new[]{("zh-Hans","机器区"),("en","Machine bays"),("ru","Отсеки для машин")})
{
 LocHelper.Code=locale;GameLanguage.Refresh();
 string query=(locale=="zh-Hans"?"zh":locale)+"|Item|item_machine_bay_name|[]";
 JToken value=calls[query]!.DeepClone();Check(calls.Remove(query),"simulate missing native item entry");
 Draw();Check(GUI.Texts.Contains(expected),"fallback-width label fits "+locale);
 var bay=UnifiedSettingsGui.AfterScopeBounds("machine-bay");var panel=UnifiedSettingsGui.Panel();
 Check(bay.x>=panel.x-.1&&bay.x+bay.width<=panel.x+panel.width+.1,"fallback tag remains in panel "+locale);
 calls[query]=value;
}
// Reset leaves the master off and does not re-run the legacy migration.
gui.Activate(SettingsAction.Defaults);Check(!SettingsRuntime.ArrangeAfterInsert&&!PostInsertScopes.WaitForClose&&!PostInsertScopes.Enabled("showcase")&&PostInsertScopes.Definitions.Where(d=>d.DefaultOn).All(d=>PostInsertScopes.Enabled(d.Key)),"main reset uses new defaults");
SettingsRuntime.Initialize(SettingsRuntime.Config!);Check(!PostInsertScopes.Enabled("showcase")&&PostInsertScopes.Enabled("backpack"),"reset persists without migration rerun");
mod.OnDisable();Console.WriteLine($"POST_INSERT_RANGES_UI PASS checks={checks}/{checks} languages=3 states=4 labels=15 wrappedAligned=True pointer=True disabled=True exit=0");
