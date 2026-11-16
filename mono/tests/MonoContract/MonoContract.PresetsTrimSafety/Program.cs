using SmartInventoryArrange;
using Il2Cpp;
using UnityEngine;
using Newtonsoft.Json;
using System.Text.Json;
int checks=0;void Check(bool value,string name){checks++;if(!value)throw new Exception(name);}
var mod=new SmartArrangeMonoMod();mod.Init(new());mod.OnEnable();var config=SettingsRuntime.Config!;var gui=SettingsRuntime.Gui!;
var keep=new[]{"backpack_large","backpack_medium","backpack_small","fanny_pack","satchel"};
Check(FixedRules.Overrides.Count==5&&FixedRules.Overrides.Keys.OrderBy(s=>s).SequenceEqual(keep.OrderBy(s=>s))&&FixedRules.Overrides.Values.All(v=>v),"fresh defaults exactly five true overrides");
Check(!FixedRules.Customized,"new defaults not customized");
gui.Model.IsOpen=true;gui.OpenFixedPage();
Check(gui.RuleRows().Count==5&&gui.RuleRows().All(i=>keep.Contains(i.Id)),"empty search exactly five rows");
foreach(string system in new[]{"back_inv_save_bag","hidden_save_bag","save_bag","showcase_save_bag","sold_save_bag"})
{
    gui.Search="Save Bag";Check(gui.RuleRows().All(i=>i.Id!=system),"system item hidden in search "+system);
    Check(FixedRules.Effective(FixedRules.Items[system]),"system still protected "+system);
    Check(FixedRules.Preserve(new GameItem{identifier=system},false),"system preserve guard independent of overrides "+system);
}
foreach(var item in FixedRules.Items.Values.Where(i=>!i.SystemProtected).ToArray())
{
    bool expected=keep.Contains(item.Id)||item.Types.Any(FixedRules.DefaultTypes.Contains);
    Check(FixedRules.Effective(item)==expected,"new default membership "+item.Id);
    var native=new GameItem{identifier=item.Id,Name=item.Name,itemTypes=item.Types.ToList(),contentWindow=item.Window?new PixelWindow():null};
    Check(FixedRules.Preserve(native,item.Window)==expected,"observing cannot reinsert old preset "+item.Id);
}
Check(FixedRules.Overrides.Count==5,"observing entire catalogue keeps five defaults");
foreach(string id in new[]{"fridge","recharger","wine_rack","toolbox","furnace","desequencer","livestock_feed_dispenser","mirage_projector","moisture_farm","security_alarm","water_purifier"})
    Check(!FixedRules.Overrides.ContainsKey(id)&&FixedRules.Effective(FixedRules.Items[id]),"removed movable exception follows selected category "+id);
foreach(string id in new[]{"water_tablet_container","dossier","beerCase","backpack_large_military"})Check(!FixedRules.Effective(FixedRules.Items[id]),"removed positive preset movable by category "+id);
var legacy=FixedRules.Items.Values.Where(i=>i.Legacy!=i.Types.Any(FixedRules.DefaultTypes.Contains)).ToDictionary(i=>i.Id,i=>i.Legacy);
config.Saved["PreserveFixedRules"]=JsonConvert.SerializeObject(new {version=2,categories=FixedRules.DefaultTypes,overrides=legacy,seeded=FixedRules.Items.Keys.ToArray(),touched=Array.Empty<string>()});
FixedRules.Initialize(config);FixedRules.SaveInitial();Check(FixedRules.Overrides.Count==5,"schema2 generated defaults trimmed");
Check((int)Newtonsoft.Json.Linq.JObject.Parse(config.Saved["PreserveFixedRules"])["version"]! ==3,"migration saved schema3");
legacy["fridge"]=false;legacy["water_tablet_container"]=true;legacy.Remove("satchel");
config.Saved["PreserveFixedRules"]=JsonConvert.SerializeObject(new {version=2,categories=new[]{"STORAGE","MACHINE","ENERGY_CELL","FOOD"},overrides=legacy,seeded=FixedRules.Items.Keys.ToArray(),touched=new[]{"fridge","water_tablet_container","satchel"}});
FixedRules.Initialize(config);FixedRules.SaveInitial();
Check(FixedRules.Categories.Contains("FOOD"),"custom categories retained");
Check(FixedRules.Overrides.TryGetValue("fridge",out bool fridge)&&!fridge&&FixedRules.Overrides["water_tablet_container"]&&!FixedRules.Overrides.ContainsKey("satchel"),"explicit user overrides and deleted override retained");
FixedRules.Initialize(config);Check(!FixedRules.Overrides.ContainsKey("satchel"),"reload never reseeds user removal");
FixedRules.Reset();Check(FixedRules.Overrides.Count==5&&FixedRules.Categories.SetEquals(FixedRules.DefaultTypes),"reset exactly five presets and original categories");
var newcomer=new GameItem{identifier="unknown_window_item",Name="New container",contentWindow=new PixelWindow()};FixedRules.Observe(newcomer);Check(!FixedRules.Overrides.ContainsKey(newcomer.identifier)&&!FixedRules.Preserve(newcomer,true),"unknown window does not become unsolicited preset");
gui.Search="";Screen.width=1920;Screen.height=1080;LocHelper.Code="zh-Hans";GameLanguage.Reset();GameLanguage.Refresh();
GUI.Operations.Clear();gui.Draw();Directory.CreateDirectory(args[0]);File.WriteAllText(Path.Combine(args[0],"fixed-zh-Hans.json"),System.Text.Json.JsonSerializer.Serialize(GUI.Operations));
Check(gui.RuleRows().Count==5,"final visible count five");mod.OnDisable();
Console.WriteLine($"PRESETS_TRIM PASS checks={checks}/{checks} presets=5 systemHidden=True systemProtected=True generatedMigration=True userEditsRetained=True reset=True exit=0");
