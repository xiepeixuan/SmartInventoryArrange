using SmartInventoryArrange;
using Il2Cpp;
using UnityEngine;
using Newtonsoft.Json.Linq;
using System.Reflection;
using System.Text.Json;
int checks=0;void Check(bool v,string m){checks++;if(!v)throw new Exception(m);Console.WriteLine("check="+checks+" "+m);}
Directory.CreateDirectory(args[0]);
var mod=new SmartArrangeMonoMod();mod.Init(new());mod.OnEnable();var gui=SettingsRuntime.Gui!;var config=SettingsRuntime.Config!;
Screen.width=1920;Screen.height=1080;gui.Model.IsOpen=true;
void Draw(){Event.current=new(){type=EventType.Repaint};GUI.Operations.Clear();GUI.Texts.Clear();gui.Draw();}
List<(string Key,Rect Rect,Action Click)> Hits()=> (List<(string Key,Rect Rect,Action Click)>)typeof(UnifiedSettingsGui).GetField("_ruleHits",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(gui)!;
Rect Hit(string key){var hits=Hits();if(!hits.Any(h=>h.Key==key))throw new Exception("Missing hit "+key+"; available="+string.Join(",",hits.Select(h=>h.Key)));return hits.Single(h=>h.Key==key).Rect;}
void Click(string key){Draw();var r=Hit(key);Input.mousePosition=new(r.x+r.width/2,Screen.height-r.y-r.height/2,0);Input.Frame();Input.MouseDown=true;gui.Update();Input.Frame();Input.MouseUp=true;gui.Update();}
void Reload(){FixedRules.Initialize(config);gui.LeaveFixedPage();gui.OpenFixedPage();}
var bag=FixedRules.Items["backpack_large"];
Check(FixedRules.Overrides.Count==5,"unchanged five defaults");
FixedRules.SetItem(bag,false);Check(FixedRules.Overrides.TryGetValue(bag.Id,out bool bv)&&!bv,"matching category remains explicit false");
gui.OpenFixedPage();Check(gui.RuleRows().Any(i=>i.Id==bag.Id),"matching category visible");
Reload();Check(FixedRules.Overrides.TryGetValue(bag.Id,out bv)&&!bv&&gui.RuleRows().Any(i=>i.Id==bag.Id),"matching entry survives close and reload");
Click("fix:"+bag.Id);Click("move:"+bag.Id);Check(gui.RuleRows().Any(i=>i.Id==bag.Id),"toggle never removes row");
int count=gui.RuleRows().Count;Click("remove:"+bag.Id);Draw();
Check(!FixedRules.Overrides.ContainsKey(bag.Id)&&gui.RuleRows().Count==count-1,"remove immediately updates rule and count");
Check(!FixedRules.Effective(bag),"removed item follows category");
FixedRules.Observe(new GameItem{identifier=bag.Id,Name="Large Backpack"});Reload();
Check(!FixedRules.Overrides.ContainsKey(bag.Id),"removed preset never reseeds on observation or load");
var machine=FixedRules.Items["fridge"];Check(machine.Types.Contains("MACHINE"),"catalogue true native machine category");
FixedRules.SetItem(machine,true);Reload();Check(gui.RuleRows().Any(i=>i.Id==machine.Id),"explicit true matching category visible after reload");
FixedRules.ToggleCategory("MACHINE");Check(FixedRules.Overrides[machine.Id]&&FixedRules.Effective(machine),"category change retains explicit true");
FixedRules.ToggleCategory("MACHINE");Click("remove:"+machine.Id);Check(!FixedRules.Overrides.ContainsKey(machine.Id)&&FixedRules.Effective(machine),"remove follows selected category true");
gui.Search="fridge";Draw();Check(gui.RuleRows().Any(i=>i.Id==machine.Id)&&!Hits().Any(h=>h.Key=="remove:"+machine.Id),"search unconfigured row no remove button");
Click("move:"+machine.Id);Draw();Check(Hits().Any(h=>h.Key=="remove:"+machine.Id),"search explicit row has remove button");
Click("remove:"+machine.Id);Draw();Check(gui.RuleRows().All(i=>i.Id!=machine.Id),"search removal immediately hides row for current query");
gui.Search="";gui.Search="fridge";Draw();Check(gui.RuleRows().Any(i=>i.Id==machine.Id)&&!Hits().Any(h=>h.Key=="remove:"+machine.Id),"new search can find category-following item again");
// Unknown metadata may be removed but never guessed or edited as if known.
var unknown=new FixedRules.Item{Id="fixture_unseen",MetadataKnown=false};FixedRules.Items[unknown.Id]=unknown;FixedRules.Overrides[unknown.Id]=true;
gui.Search=unknown.Id;Draw();Check(Hits().Any(h=>h.Key=="remove:"+unknown.Id)&&!Hits().Any(h=>h.Key=="fix:"+unknown.Id),"unknown metadata can remove saved override without inventing types");
Click("remove:"+unknown.Id);Check(!FixedRules.Overrides.ContainsKey(unknown.Id),"unknown saved override removed");
// Legacy stored values are retained as-is; no schema bump or new migration.
config.Saved["PreserveFixedRules"]="{\"version\":3,\"categories\":[\"STORAGE\",\"MACHINE\",\"ENERGY_CELL\"],\"overrides\":{\"fridge\":true,\"animal_cage\":false},\"seeded\":[\"satchel\"],\"touched\":[\"satchel\"]}";
Reload();Check(FixedRules.Overrides["fridge"]&&!FixedRules.Overrides["animal_cage"],"saved equal-category booleans preserved");
Check(!FixedRules.Overrides.ContainsKey("satchel"),"explicit removed preset preserved");
FixedRules.Reset();Check(!FixedRules.Customized&&FixedRules.Overrides.Count==5,"reset retains original defaults");
var cage=FixedRules.Items["animal_cage"];FixedRules.SetItem(cage,false);FixedRules.SetItem(FixedRules.Items["fridge"],true);
foreach(var (code,categoryQuery) in new[]{("zh","机器"),("en","Machine"),("ru","Устройство")})
{
 LocHelper.Code=code;GameLanguage.Refresh();Time.frameCount++;gui.LeaveFixedPage();gui.OpenFixedPage();
 gui.Search=categoryQuery;Check(gui.RuleRows().Any(i=>i.Id=="fridge"),"localized category search "+code);
 gui.Search="";Draw();
 Check(GUI.Texts.Contains(FixedRules.TypeName("MACHINE")),"actual category rendered "+code);
 Check(bag.Types.Length==0&&cage.Types.Length==0,"no invented category for native untyped bag/cage "+code);
 File.WriteAllText(Path.Combine(args[0],"debug.json"),JsonSerializer.Serialize(GUI.Operations));var cell=Hit("cat:ENERGY_CELL");var caption=JArray.Parse(JsonSerializer.Serialize(GUI.Operations)).Single(o=>(string?)o["kind"]=="text"&&(string?)o["text"]==FixedRules.TypeName("ENERGY_CELL"));
 Check((float)caption["r"]!["x"]!>=cell.x+(SettingsVisualStyle.TagLeft+SettingsVisualStyle.TagCheck+SettingsVisualStyle.TagTextGap)*(cell.height/SettingsVisualStyle.TagHeight),"check gutter separate from caption "+code);
 Check((float)caption["r"]!["x"]!+(float)caption["r"]!["width"]!<=cell.x+cell.width,"chip text inside measured width "+code);
 var remove=Hit("remove:backpack_large");var movable=Hit("move:backpack_large");Check(remove.x>=movable.x+movable.width+8,"remove gap "+code);
 Input.mousePosition=new(0,0,0);Draw();File.WriteAllText(Path.Combine(args[0],"fixed-"+code+"-normal.json"),JsonSerializer.Serialize(GUI.Operations));
 Input.mousePosition=new(remove.x+remove.width/2,Screen.height-remove.y-remove.height/2,0);Draw();
 Check(JArray.Parse(JsonSerializer.Serialize(GUI.Operations)).Any(o=>(string?)o["kind"]=="fill"&&Math.Abs((float)o["r"]!["x"]!-remove.x)<.1&&Math.Abs((float)o["color"]!["r"]!-40/255f)<.001),"hover background "+code);
 File.WriteAllText(Path.Combine(args[0],"fixed-"+code+"-hover.json"),JsonSerializer.Serialize(GUI.Operations));
}
mod.OnDisable();Console.WriteLine($"RULE_REMOVE PASS checks={checks}/{checks} explicitUntilRemove=True sameCategoryRetained=True removalPersistent=True search=True threeLanguages=True hover=True exit=0");

