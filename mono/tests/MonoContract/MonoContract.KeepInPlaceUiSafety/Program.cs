using Il2Cpp;
using SmartInventoryArrange;
using UnityEngine;
using System.Reflection;
using System.Text.Json;
int checks=0;void Check(bool condition,string text){checks++;if(!condition)throw new Exception(text);}
var output=Path.GetFullPath(args[0]);Directory.CreateDirectory(output);
var mod=new SmartArrangeMonoMod();mod.Init(new());mod.OnEnable();var gui=SettingsRuntime.Gui!;
void Draw(string? name=null){GUI.Texts.Clear();GUI.Operations.Clear();gui.Draw();if(name!=null)File.WriteAllText(Path.Combine(output,name+".json"),JsonSerializer.Serialize(GUI.Operations));}
void ActionClick(SettingsAction action)
{
    Draw();var r=UnifiedSettingsGui.Bounds(action);Input.Frame();Input.mousePosition=new(r.x+3,Screen.height-r.y-3);Input.MouseDown=true;gui.Update();Input.Frame();Input.MouseUp=true;gui.Update();
}
void RuleClick(string key)
{
    Draw();var hits=(List<(string Key,Rect Rect,Action Click)>)typeof(UnifiedSettingsGui).GetField("_ruleHits",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(gui)!;var r=hits.Single(h=>h.Key==key).Rect;
    Input.Frame();Input.mousePosition=new(r.x+r.width/2,Screen.height-r.y-r.height/2);Input.MouseDown=true;gui.Update();Input.Frame();Input.MouseUp=true;gui.Update();
}
Screen.width=1920;Screen.height=1800;gui.Model.IsOpen=true;
Check(!SettingsRuntime.ArrangeHotkeyEnabled&&!SettingsRuntime.AutoInsert&&SettingsRuntime.ShowSmartInsertStatus,"defaults unchanged, status preference retained");
foreach(string id in new[]{"fridge","recharger","wine_rack"})
{
    Check(FixedRules.Items[id].Types.Contains("MACHINE")&&!FixedRules.Items[id].Window,"machine metadata "+id);
    Check(FixedRules.Overrides.TryGetValue(id,out bool value)&&!value,"new default compatibility exception, not imported "+id);
}
Draw();Check(UnifiedSettingsGui.ActionEnabled(SettingsAction.ModePreserve)&&UnifiedSettingsGui.ActionEnabled(SettingsAction.FixedRulesLink),"mode/card link independent of hotkeys");
var saved=JsonSerializer.Serialize(SettingsRuntime.Config!.Saved);ActionClick(SettingsAction.FixedRulesLink);
Check(gui.FixedPage&&!SettingsRuntime.ShortcutPreserve,"nested button opens page without selecting mode");Check(saved==JsonSerializer.Serialize(SettingsRuntime.Config.Saved),"navigation writes no preferences");
RuleClick("back");ActionClick(SettingsAction.ModePreserve);Check(SettingsRuntime.ShortcutPreserve,"preserve card background selects");ActionClick(SettingsAction.ModeSmart);Check(!SettingsRuntime.ShortcutPreserve,"smart card background selects");
gui.Activate(SettingsAction.AutoInsertStatus);Check(SettingsRuntime.ShowSmartInsertStatus,"disabled status action does not clear checked value");
foreach(var action in new[]{SettingsAction.ArrangeModify,SettingsAction.UndoModify,SettingsAction.ScopeMouse}){Check(!UnifiedSettingsGui.ActionEnabled(action),"disabled hotkey child "+action);}
Check(UnifiedSettingsGui.ActionEnabled(SettingsAction.OpenModify),"window binding independent");
var names=new Dictionary<string,(string En,string Ru)> {
 ["backpack_large"]=("Large backpack","Большой рюкзак"),["backpack_medium"]=("Basic backpack","Обычный рюкзак"),["backpack_small"]=("Small backpack","Маленький рюкзак"),["backpack_medium_military"]=("Military backpack","Военный рюкзак"),["backpack_large_military"]=("Large military backpack","Большой военный рюкзак"),
 ["beerCase"]=("Red Devil beer case","Ящик пива «Красный дьявол»"),["dossier"]=("Dossier case","Папка с документами"),["eng_box"]=("Engineering supply crate","Ящик инженерных припасов"),["evidence_box"]=("Evidence cabinet","Шкаф вещдоков"),["fanny_pack"]=("Waist bag","Поясная сумка"),["med_box"]=("Medical supply crate","Ящик медикаментов"),["nutrient_tablet_container"]=("Nutrient tablet bottle","Бутылка питательных таблеток"),["nutrifruit_seed_packet"]=("Nutrient-fruit seed packet","Пакет семян питательных плодов"),["satchel"]=("Small satchel","Маленькая сумка"),["sec_box"]=("Security supply crate","Ящик припасов охраны"),["service_box"]=("Service supply crate","Ящик служебных припасов"),["trashcan"]=("Trash can","Мусорный бак"),["tutorial_book"]=("Mentor handbook","Руководство наставника"),["water_pitcher"]=("Water jug","Кувшин воды"),["water_tablet_container"]=("Water purification tablets","Таблетки для очистки воды"),["water_test_container"]=("Water quality test kit","Набор проверки качества воды"),
 ["desequencer"]=("Code desequencer","Дешифратор"),["furnace"]=("Furnace","Печь"),["livestock_feed_dispenser"]=("Livestock feed dispenser","Кормушка для скота"),["mirage_projector"]=("Mirage projector","Проектор миражей"),["moisture_farm"]=("Moisture collector","Сборщик влаги"),["security_alarm"]=("Security alarm","Охранная сигнализация"),["toolbox"]=("Toolbox","Ящик инструментов"),["water_purifier"]=("Water purifier","Очиститель воды"),
 ["fridge"]=("Refrigerator","Холодильник"),["recharger"]=("Charger","Зарядное устройство"),["wine_rack"]=("Wine aging rack","Стеллаж для выдержки вина")};
LocHelper.ItemLocalization=(key,fallback)=>{
    foreach(var item in FixedRules.Items.Values)if(key=="item_"+item.Id+"_name")return names.TryGetValue(item.Id,out var n)?(GameLanguage.Chinese?fallback:GameLanguage.Russian?n.Ru:n.En):fallback;
    return fallback;
};
gui.Model.TrySet(SettingsBinding.Arrange,new(KeyCode.Z),out _);gui.Model.TrySet(SettingsBinding.Undo,new(KeyCode.Z,true),out _);
foreach(string locale in new[]{"zh-Hans","en","ru"})
{
    LocHelper.Code=locale;GameLanguage.Reset();GameLanguage.Refresh();gui.Close();gui.Model.IsOpen=true;SettingsRuntime.SetBatch(false);SettingsRuntime.SetAutoInsert(false);SettingsRuntime.SetInsertStatus(true);
    Draw("main-"+locale+"-disabled");Check(GUI.Texts.Any(t=>t.Contains("3.17.58-mono.1")),"actual assembly version shown "+locale);
    Check(!GUI.Texts.Contains(locale=="zh-Hans"?"其他":locale=="ru"?"Прочее":"Other"),"Other group removed "+locale);
    var lines=GUI.Texts.Where(t=>t.Length>0&&"，。；：！？、,.;:!?)]}»".Contains(t[0])).ToArray();Check(lines.Length==0,"no line starts with closing punctuation "+locale);
    SettingsRuntime.SetBatch(true);SettingsRuntime.SetAutoInsert(true);Draw("main-"+locale+"-enabled");
    SettingsRuntime.SetBatch(false);SettingsRuntime.SetAutoInsert(false);gui.OpenFixedPage();Draw("fixed-"+locale);
    Check(GUI.Texts.Contains(locale=="zh-Hans"?"未分类":locale=="ru"?"Без категории":"Unclassified"),"uncategorized display fallback "+locale);
    Check(!GUI.Texts.Any(t=>t.Contains("固定")||t=="Fixed items"||t=="Fixed categories"),"no fixed terminology on page "+locale);
    gui.LeaveFixedPage();
}
LocHelper.Code="zh-Hans";GameLanguage.Reset();GameLanguage.Refresh();gui.Model.TrySet(SettingsBinding.Arrange,new(KeyCode.F8,true,true,true),out _);gui.Model.TrySet(SettingsBinding.Undo,new(KeyCode.F7,true,true,true),out _);gui.Model.IsOpen=true;Draw();
Check(UnifiedSettingsGui.Bounds(SettingsAction.ArrangeClear).x+UnifiedSettingsGui.Bounds(SettingsAction.ArrangeClear).width<=UnifiedSettingsGui.Bounds(SettingsAction.UndoModify).x,"long chord actions remain separate");
foreach(string locale in new[]{"zh-Hans","en","ru"}){LocHelper.Code=locale;GameLanguage.Reset();GameLanguage.Refresh();Screen.width=480;Screen.height=720;gui.Close();gui.Model.IsOpen=true;Draw("main-"+locale+"-narrow");Check(UnifiedSettingsGui.Panel().width==460,"narrow layout "+locale);gui.OpenFixedPage();Draw("fixed-"+locale+"-narrow");gui.LeaveFixedPage();}
mod.OnDisable();Console.WriteLine($"KEEP_IN_PLACE_UI PASS checks={checks}/{checks} cardButtonIndependent=True disabledStates=True locales=3 defaultsUnchanged=True syntheticOnly=True exit=0");
