using SmartInventoryArrange;
using SmartInventoryArrange.Core;
using SmartInventoryArrange.Serialization;
using UnityEngine;
using LS=UnityEngine.Localization.Settings.LocalizationSettings;
using Handle=UnityEngine.Localization.Settings.Handle;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;
int checks=0;void Check(bool yes,string name){checks++;if(!yes)throw new Exception(name);}
var mod=new SmartArrangeMonoMod();LS.Clear();mod.Init(new());mod.OnEnable();var config=ModHelper.GetConfig("smart_inventory_arrange");var gui=SettingsRuntime.Gui!;
Check(LS.DangerousReads==0&&LocHelper.Reads==0,"startup never uses blocking locale/initialization API");
int start=LS.AsyncReads;GameLanguage.Refresh();Check(LS.AsyncReads==start,"no settings: do not create a default or request a selection");
foreach(var os in new[]{SystemLanguage.English,SystemLanguage.ChineseSimplified,SystemLanguage.Russian})
foreach(string locale in new[]{"en","en-US","zh-Hans","zh-CN","zh-Hant","ZH_tw","ru","ru-RU","RU_ru","ja"})
{
 Application.systemLanguage=os;LS.Set(locale);GameLanguage.Refresh();bool cn=locale.StartsWith("zh",StringComparison.OrdinalIgnoreCase),ru=locale.StartsWith("ru",StringComparison.OrdinalIgnoreCase);
 Check(GameLanguage.Chinese==cn&&GameLanguage.Russian==ru,"game locale overrides OS "+os+locale);
 gui.Model.IsOpen=true;GUI.Texts.Clear();gui.Draw();Check(GUI.Texts.Contains(cn?"智能仓库排列设置":ru?"Настройки умной сортировки":"Smart Inventory Arrange Settings"),"F6 title follows public API");gui.Close();
 Check(config.Labels["DetailedDiagnostics"]()==(cn?"详细整理诊断导出":ru?"Подробный экспорт диагностики":"Detailed arrangement exports"),"diagnostic config follows public API");
 var owner=new Il2Cpp.ItemContextHandler();NativeSmartMenu.Open(owner);Check(NativeSmartMenu.Button!.Text==(cn?"智能排列":ru?"Умная сортировка":"Smart Arrange"),"menu follows public API");NativeSmartMenu.Restore();
 Check(!SettingsRuntime.ShowArrangeNotifications&&!MonoDiagnostics.DetailedEnabled&&!MonoDiagnostics.TimingsEnabled,"language reads leave settings unchanged");
}
LS.Set("ru");GameLanguage.Refresh();int reads=Handle.ResultReads;
foreach(var state in new[]{(false,true,"Succeeded"),(true,false,"Succeeded"),(true,true,"Failed"),(true,true,"None")})
{LS.Set("zh-Hans",state.Item1,state.Item2,state.Item3);GameLanguage.Refresh();Check(Handle.ResultReads==reads&&GameLanguage.Russian,"not-ready handle never consumed and last language retained");}
LS.ThrowAsync=true;GameLanguage.Refresh();Check(GameLanguage.Russian,"async getter error keeps last good language");LS.ThrowAsync=false;
LS.Clear();GameLanguage.Refresh();Check(GameLanguage.Russian,"missing settings retains last good language");
foreach(var os in new[]{SystemLanguage.English,SystemLanguage.ChineseSimplified,SystemLanguage.Russian})
{GameLanguage.Reset();Application.systemLanguage=os;GameLanguage.Refresh();Check(GameLanguage.Chinese==(os==SystemLanguage.ChineseSimplified)&&GameLanguage.Russian==(os==SystemLanguage.Russian),"OS fallback when game locale absent");}
LS.Set("en");Time.frameCount=2000;GameLanguage.Tick();LS.Set("ru");Time.frameCount=2001;GameLanguage.Tick();Check(!GameLanguage.Russian,"existing polling throttle unchanged");Time.frameCount=2030;GameLanguage.Tick();Check(GameLanguage.Russian,"public async poll sees locale update");
Check(LS.DangerousReads==0&&LocHelper.Reads==0,"no synchronous or full-initialization calls through any path");

// Byte oracle: original3.17.30 serializer copied only into tests. Production uses
// provided MemberInfo; no arbitrary target property lookup remains in the DLL.
var previous=System.Globalization.CultureInfo.CurrentCulture;var random=new Random(310130);
try{foreach(string culture in new[]{"en-US","zh-CN","ru-RU","tr-TR","fr-FR"}){
 System.Globalization.CultureInfo.CurrentCulture=new(culture);
 for(int k=0;k<180;k++){
  string text=new[]{"", "中文 Русский 😀", "\"\\\n<>&+'`", "\uD800", "a\0b"}[k%5];
  var dto=new Sample{PublicField=k,Name=text,Value=k-90,Optional=k%3==0?null:k,Hidden="hidden",Items=new[]{k,0,-k}};
  Check(GameJson.Serialize(dto)==LegacyGameJson.Serialize(dto),"property/field/indexer/inheritance byte equality "+culture+k);
  var anon=new{label=text,values=new[]{random.NextDouble(),k/13.0,-0.0},empty=(string?)null,mask=new{x=k%20,y=k%7},nested=new[]{dto},state=new StateTag(text,false,text,true,k,k*300L,k,k,false,text)};
  Check(GameJson.Serialize(anon)==LegacyGameJson.Serialize(anon),"anonymous/numeric/state byte equality");
  var ordered=new OptIn{Name=text,Field=k,PrivateGetter=k};
  Check(GameJson.Serialize(ordered)==LegacyGameJson.Serialize(ordered),"attribute contract byte equality");
 }
}}finally{System.Globalization.CultureInfo.CurrentCulture=previous;}
Check(GameJson.Serialize(new Sample{PublicField=44}).Contains("\"PublicField\"")==false,"public fields still excluded");
Check(GameJson.Serialize(new Sample()).Contains("\"Item\":")==false,"indexers still excluded");
Check(GameJson.Serialize(new OptIn{Field=55}).Contains("Field")==false,"attributed fields still excluded");
string global=JsonConvert.SerializeObject(new{value=1});_ = GameJson.Serialize(new{name="Русский"});Check(JsonConvert.SerializeObject(new{value=1})==global,"game-wide Newtonsoft defaults untouched");
System.Threading.Tasks.Parallel.For(0,64,k=>{var value=new{name="Русский"+k,value=k};if(GameJson.Serialize(value)!=LegacyGameJson.Serialize(value))throw new Exception("parallel serializer mismatch");});checks+=64;
mod.OnDisable();Console.WriteLine($"PUBLIC_API_SAFETY checks={checks}/{checks} publicAsyncLocale=True blockingLocaleReads=0 threeLanguages=True legacyDtoBytes=True cultures=5 concurrent=64 localMetadataOnly=True syntheticOnly=True exit=0");

public class ParentSample {public string Parent=>"parent";public static string Static=>"not serialized";}
public sealed class Sample:ParentSample
{
 public int PublicField;
 public string? Name {get;set;}
 public int Value {get;set;}
 public int? Optional {get;set;}
 [JsonIgnore]public string? Hidden {get;set;}
 public int[]? Items {get;set;}
 public int this[int index]=>index;
 public string WriteOnly {set{}}
}
[JsonObject(MemberSerialization.OptIn)]
public sealed class OptIn
{
 [JsonProperty("name",Order=2)]public string? Name {get;set;}
 [JsonProperty(Order=1)]public int Field;
 [JsonProperty]public int PrivateGetter {private get;set;}
}
