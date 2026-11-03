using SmartInventoryArrange;
using UnityEngine;
int checks=0;void Check(bool v,string s){checks++;if(!v)throw new Exception(s);}
var mod=new SmartArrangeMonoMod();mod.Init(new());mod.OnEnable();var config=ModHelper.GetConfig("smart_inventory_arrange");var gui=SettingsRuntime.Gui!;
foreach(var os in new[]{SystemLanguage.English,SystemLanguage.ChineseSimplified})
foreach(var code in new[]{"zh-Hans","zh-CN","zh-Hant","zh-TW","ZH_hans","en","en-US","ja"})
{
 Application.systemLanguage=os;LocHelper.Code=code;GameLanguage.Refresh();bool cn=code.StartsWith("zh",StringComparison.OrdinalIgnoreCase);Check(GameLanguage.Chinese==cn,"game overrides OS "+os+code);
 gui.Model.IsOpen=true;GUI.Texts.Clear();gui.Draw();Check(GUI.Texts.Any(t=>t.Contains(cn?"显示整理通知":"Show arrange notifications")),"F6 uses live game locale");gui.Close();
 Check(config.Labels["DetailedDiagnostics"]()==(cn?"详细整理诊断导出":"Detailed arrangement exports"),"export delegate live localized");
 Check(config.Labels["MeasureArrangeTimings"]()==(cn?"记录整理阶段耗时":"Measure arrangement phases"),"timing delegate live localized");
 Check(config.Tips["DetailedDiagnostics"]().Contains(cn?"不控制屏幕通知":"does not control screen notifications"),"tip explains independent scope");
 var owner=new Il2Cpp.ItemContextHandler();NativeSmartMenu.Open(owner);Check(NativeSmartMenu.Button!.Text==(cn?"智能排列":"Smart Arrange"),"menu language");
 LocHelper.Code=cn?"en":"zh-Hans";GameLanguage.Refresh();NativeSmartMenu.Open(owner);Check(NativeSmartMenu.Button!.Text==(cn?"Smart Arrange":"智能排列"),"same owner menu rebuilt after language change");NativeSmartMenu.Restore();
 Check(!SettingsRuntime.ShowArrangeNotifications&&!MonoDiagnostics.DetailedEnabled&&!MonoDiagnostics.TimingsEnabled,"locale does not enable flags");
}
foreach(bool fail in new[]{false,true})foreach(var os in new[]{SystemLanguage.English,SystemLanguage.ChineseSimplified})
{GameLanguage.Reset();LocHelper.Code="";GameLanguage.Refresh();LocHelper.Fail=fail;Application.systemLanguage=os;Check(GameLanguage.Chinese==(os==SystemLanguage.ChineseSimplified),"early-init fallback");}LocHelper.Fail=false;
LocHelper.Code="zh-Hans";GameLanguage.Refresh();Check(config.Labels["ShowArrangeNotifications"]()=="显示整理通知","native show label localized");
LocHelper.Code="en";GameLanguage.Refresh();Check(config.Labels["ShowArrangeNotifications"]()=="Show arrangement notifications","native label changes without re-register");

Check(LocHelper.Reads==0,"no synchronous locale API during Init/Enable/UI");
Check(UnityEngine.Localization.Settings.LocalizationSettings.DangerousReads==0,"no initializing property");
GameLanguage.Reset();Application.systemLanguage=SystemLanguage.English;
UnityEngine.Localization.Settings.LocalizationSettings.Clear();GameLanguage.Refresh();Check(!GameLanguage.Chinese,"missing singleton fallback");
foreach(var state in new[]{(false,true,"Succeeded"),(true,false,"Succeeded"),(true,true,"Failed")})
{UnityEngine.Localization.Settings.LocalizationSettings.Set("zh-Hans",state.Item1,state.Item2,state.Item3);GameLanguage.Refresh();Check(!GameLanguage.Chinese,"not-ready does not consume Result");}
UnityEngine.Localization.Settings.LocalizationSettings.Set("zh-Hans");GameLanguage.Refresh();Check(GameLanguage.Chinese,"completed selection observed");
UnityEngine.Localization.Settings.LocalizationSettings.Clear();GameLanguage.Refresh();Check(GameLanguage.Chinese,"retain last good on unavailable");
UnityEngine.Localization.Settings.LocalizationSettings.Set("en");Time.frameCount=100;GameLanguage.Tick();Check(!GameLanguage.Chinese,"tick detects live switch");
UnityEngine.Localization.Settings.LocalizationSettings.Set("zh-Hans");Time.frameCount=101;GameLanguage.Tick();Check(!GameLanguage.Chinese,"poll throttled");Time.frameCount=130;GameLanguage.Tick();Check(GameLanguage.Chinese,"next poll follows switch");
mod.OnDisable();Console.WriteLine($"LOCALE_SAFETY checks={checks}/{checks} gameLocaleFirst=True runtimeSwitch=True diagnosticsLocalized=True menuRefresh=True fallback=True defaultFlagsUnchanged=True syntheticOnly=True exit=0");
