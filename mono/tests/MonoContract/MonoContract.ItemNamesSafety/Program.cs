using Il2Cpp;
using SmartInventoryArrange;
using UnityEngine;
using Newtonsoft.Json.Linq;
using System.Text.Json;
int checks=0;
void Check(bool value,string label){checks++;if(!value)throw new Exception(label);}
Directory.CreateDirectory(args[0]);
DirectoryMaster.Factory=_=>throw new Exception("No name lookup may invoke item factories");
var mod=new SmartArrangeMonoMod();mod.Init(new());mod.OnEnable();
var gui=SettingsRuntime.Gui!;
string rules=SettingsRuntime.Config!.Saved["PreserveFixedRules"];
var beforeRules=JsonSerializer.Serialize(new{FixedRules.Categories,FixedRules.Overrides,FixedRules.Revision});
void Language(string code){LocHelper.Code=code;GameLanguage.Refresh();Time.frameCount++;}
string Name(string id)=>FixedRules.Name(FixedRules.Items[id]);
var counts=new Dictionary<string,int>();
foreach(var (code,query,expected) in new[]{("zh","笼","动物笼"),("en","cage","Animal Cage"),("ru","клет","Клетка для животных")})
{
    Language(code);gui.Model.IsOpen=true;gui.OpenFixedPage();
    Check(Name("animal_cage")==expected,"exact animal cage game name "+code);
    gui.Search=query;Check(gui.RuleRows().Any(x=>x.Id=="animal_cage"),"localized cage search "+code);
    GUI.Operations.Clear();GUI.Texts.Clear();gui.Draw();
    Check(GUI.Texts.Contains(expected),"actual rendered cage row "+code);
    File.WriteAllText(Path.Combine(args[0],"fixed-"+code+".json"),JsonSerializer.Serialize(GUI.Operations));
    int rows=0;
    foreach(var prop in NativeNameFixture.ExpectedNames.Properties())
    {
        var text=prop.Value[code];
        if(text?.Type!=JTokenType.String)continue;
        Check(Name(prop.Name)==(string?)text,"native source oracle "+code+"/"+prop.Name);rows++;
    }
    counts[code]=rows;
    gui.Search="";Check(!gui.RuleRows().Any(x=>x.Id=="animal_cage"),"empty search retains original discrepancy filter "+code);
}
Check(NativeNameFixture.Queries.Any(q=>q.Contains("|Mechanic|husbandry_cage_name|")),"actual Mechanic source used");
Check(!NativeNameFixture.Queries.Any(q=>q.Contains("item_animal_cage_name")),"no guessed animal cage key");
// Search names/IDs has no gameplay or profile side effects.
Check(JsonSerializer.Serialize(new{FixedRules.Categories,FixedRules.Overrides,FixedRules.Revision})==beforeRules,"name reads leave rule semantics and revision unchanged");
Check(SettingsRuntime.Config.Saved["PreserveFixedRules"]==rules,"name reads do not rewrite saved rules");
Language("en");string en=Name("animal_cage");
NativeNameFixture.TablesReady=false;Language("ru");
Check(Name("animal_cage").StartsWith("Название ещё"),"pending Russian table cannot display stale English or Chinese");
NativeNameFixture.TablesReady=true;Time.frameCount++;
Check(Name("animal_cage")=="Клетка для животных","late table resolves without reopening");
Language("zh");Check(Name("animal_cage")=="动物笼","switch back to Chinese");
Language("en");Check(Name("animal_cage")=="Animal Cage","switch back to English");
var modNames=new Dictionary<string,string>{{"zh","测试模组笼"},{"en","Fixture Mod Cage"},{"ru","Клетка тестового мода"}};
DirectoryMaster.RegisteredItemIds.Add("fixture_mod_cage");
DirectoryMaster.RegisteredItemIds.Add("expanded_storage_save_bag_24x10");FixedRules.RefreshCatalog();
Check(!FixedRules.Items.ContainsKey("expanded_storage_save_bag_24x10"),"raw save-host key is not exposed before native shape verification");
Check(FixedRules.Items.ContainsKey("fixture_mod_cage"),"late mod registration indexed without factory");
Check(Name("fixture_mod_cage").StartsWith("Name pending"),"unseen mod has honest placeholder, not historical Chinese");
Check(!FixedRules.Items["fixture_mod_cage"].MetadataKnown,"a registered ID does not invent category metadata");
bool rejected=false;try{FixedRules.SetItem(FixedRules.Items["fixture_mod_cage"],false);}catch(InvalidOperationException){rejected=true;}
Check(rejected&&!FixedRules.Overrides.ContainsKey("fixture_mod_cage"),"unknown categories cannot erase a requested movable override");
gui.Search="fixture_mod_cage";Check(gui.RuleRows().Any(x=>x.Id=="fixture_mod_cage"),"unresolved item remains searchable by ID");
FixedRules.Items["fixture_stale_catalog"]=new FixedRules.Item{Id="fixture_stale_catalog",Name="旧中文目录名称"};
FixedRules.Observe(new GameItem{identifier="fixture_stale_catalog",Name=""});
Check(Name("fixture_stale_catalog").StartsWith("Name pending"),"empty native name never falls back to old Chinese metadata");
gui.Search="旧中文目录名称";Check(!gui.RuleRows().Any(x=>x.Id=="fixture_stale_catalog"),"old Chinese metadata is not a search alias");
var native=new GameItem{identifier="fixture_mod_cage",Name=modNames["en"],itemTypes=new(){"MACHINE"}};
FixedRules.Observe(native);
Check(FixedRules.Items["fixture_mod_cage"].MetadataKnown,"real observation enables normal rule editing");
FixedRules.SetItem(FixedRules.Items["fixture_mod_cage"],false);
Check(FixedRules.Overrides.TryGetValue("fixture_mod_cage",out bool movable)&&!movable,"observed machine can be individually released");
Check(Name("fixture_mod_cage")==native.GetDisplayName(false),"ordinary mod native name read without adapter");
native.CustomDisplayName="My private cage nickname";
Time.frameCount++;Check(Name("fixture_mod_cage")!=native.GetDisplayName(true),"instance nickname never becomes the type name");
var variant=new GameItem{identifier="fixture_mod_cage",Name="Another observed variant"};FixedRules.Observe(variant);FixedRules.Observe(native);
gui.Search="Another observed variant";Check(gui.RuleRows().Any(x=>x.Id=="fixture_mod_cage"),"real observed same-ID variant is searchable without new rules");
foreach(var lang in new[]{"zh","en","ru"})
{
    native.Name=modNames[lang];Language(lang);
    Check(Name("fixture_mod_cage")==native.GetDisplayName(false),"mod-updated native name follows game "+lang);
}
Language("ru");
gui.Search="Another observed variant";Check(!gui.RuleRows().Any(x=>x.Id=="fixture_mod_cage"),"old-language variant aliases are cleared");
native.Name="Untranslated Mod Cage";Time.frameCount++;
Check(Name("fixture_mod_cage")=="Untranslated Mod Cage","untranslated mod literal matches game; no invented Russian");
Language("en");
Check(Name("fixture_mod_cage").StartsWith("Name pending"),"unchanged old-language instance is not assumed to be freshly localized");
FixedRules.Observe(native);
Check(Name("fixture_mod_cage").StartsWith("Name pending"),"opening the same old instance does not certify its language");
ItemNameCompatibility.Register("fixture_mod_cage",()=>native.GetDisplayName(false));
Check(Name("fixture_mod_cage")=="Untranslated Mod Cage","explicit native name provider can certify a fixed-language mod name");
ItemNameCompatibility.Unregister("fixture_mod_cage");
ItemNameCompatibility.Register("fixture_other",()=>modNames[GameLanguage.LocaleCode!]);
foreach(var lang in new[]{"zh","en","ru"}){Language(lang);Check(Name("fixture_other")==modNames[lang],"custom-table/dynamic mod provider "+lang);}
var overriddenVanilla=new GameItem{identifier="animal_cage",Name=modNames["ru"]};
FixedRules.Observe(overriddenVanilla);
Check(Name("animal_cage")==modNames["ru"],"observed mod replacing vanilla ID is honored without adapter");
overriddenVanilla.Name="Animal Cage";Time.frameCount++;
Check(Name("animal_cage")=="Клетка для животных","stale vanilla English instance cannot override Russian source");
ItemNameCompatibility.Register("animal_cage",()=>modNames[GameLanguage.LocaleCode!]);
Check(Name("animal_cage")==modNames["ru"],"provider supports mod replacing vanilla ID");
ItemNameCompatibility.Unregister("animal_cage");
Check(Name("animal_cage")=="Клетка для животных","unregister restores native source");
ItemNameCompatibility.Register("fixture_broken",()=>throw new Exception("fixture only"));
Check(Name("fixture_broken").StartsWith("Название ещё"),"broken mod name isolated");
gui.Search="fixture_broken";Check(gui.RuleRows().Any(x=>x.Id=="fixture_broken"),"broken provider still accessible by ID");
var twin1=new GameItem{identifier="fixture_same_name_1",Name="Same"};
var twin2=new GameItem{identifier="fixture_same_name_2",Name="Same"};
FixedRules.Observe(twin1);FixedRules.Observe(twin2);gui.Search="same";
Check(gui.RuleRows().Count(x=>x.Id.StartsWith("fixture_same_name"))==2,"same display names do not merge IDs");
FixedRules.SetItem(FixedRules.Items[twin1.identifier],true);
Check(FixedRules.Overrides.ContainsKey(twin1.identifier)&&!FixedRules.Overrides.ContainsKey(twin2.identifier),"same name rules stay independent");
Check(LocalizationDangerousReads()==0,"no synchronous language initialization");
int LocalizationDangerousReads()=>UnityEngine.Localization.Settings.LocalizationSettings.DangerousReads;
mod.OnDisable();
File.WriteAllText(Path.Combine(args[0],"counts.json"),JsonSerializer.Serialize(counts));
Console.WriteLine($"ITEM_NAMES PASS checks={checks}/{checks} zh={counts["zh"]} en={counts["en"]} ru={counts["ru"]} factories=0 UnityGameLaunched=False");

