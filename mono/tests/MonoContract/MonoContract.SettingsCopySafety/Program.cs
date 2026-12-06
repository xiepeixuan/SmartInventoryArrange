using SmartInventoryArrange;
using UnityEngine;
using System.Text.Json;
using static SmartInventoryArrange.SettingsVisualStyle;

int checks=0;
void Check(bool yes,string label){checks++;if(!yes)throw new Exception(label);}
var mod=new SmartArrangeMonoMod();mod.Init(new());mod.OnEnable();var config=ModHelper.GetConfig(MonoDiagnostics.ModId);var gui=SettingsRuntime.Gui!;
Check(!SettingsRuntime.AutoInsert,"fresh config auto insert OFF");
Check(!SettingsRuntime.DefaultOrientation&&!SettingsRuntime.ShowArrangeNotifications&&SettingsRuntime.ShowSmartInsertStatus,"unrelated defaults retained");
foreach(bool saved in new[]{false,true})
{
    mod.OnDisable();config.Entries.Clear();config.Saved["ExperimentalSmartInsert"]=saved.ToString();
    config.Saved["OpenSettingsHotkey"]="F8";config.Saved["ArrangeOpenContainersHotkey"]="Ctrl+R";
    mod.Init(new());mod.OnEnable();gui=SettingsRuntime.Gui!;
    Check(SettingsRuntime.AutoInsert==saved,"existing insert choice preserved "+saved);
    Check(gui.Model.Open==new SettingsHotkey(KeyCode.F8)&&gui.Model.Arrange==new SettingsHotkey(KeyCode.R,true),"existing bindings retained");
    gui.Activate(SettingsAction.AutoInsert);
    Check(SettingsRuntime.AutoInsert!=saved&&config.Saved["ExperimentalSmartInsert"]==(!saved).ToString(),"checkbox auto-saves");
}
gui.Activate(SettingsAction.Defaults);
Check(!SettingsRuntime.AutoInsert&&config.Saved["ExperimentalSmartInsert"]=="False","reset remains OFF");
Check(!SettingsRuntime.DefaultOrientation&&!SettingsRuntime.ShowArrangeNotifications&&!SettingsRuntime.ArrangeHotkeyEnabled&&SettingsRuntime.ShowSmartInsertStatus,"reset preserves unrelated defaults");

var common=new[]{
  new[]{"智能仓库排列设置","整理","按快捷键或右键菜单整理一个容器","智能排列","所有物品重新排列","保留原位排列","选中的物品不动，","选择物品",
      "物品不旋转，保持原版方向","关闭后竖放物品更省空间，枪械除外","整理快捷键","右键菜单","显示\"保留原位排列\"","不切换方式也能用另一种整理",
      "模组功能置顶","SIA 的选项排在菜单最上面","放入物品时","拖东西进容器时自动处理","拖进打开的容器","拖到容器图标上","按内容选页","放不下就腾位","放入后整理",
      "拖入放不下时自动腾位","重排腾出位置，可撤销","放入仓库时按内容选页","拖到多页仓库图标时自动挑页","放入后自动整理","只整理放入的地方，按上面的整理方式",
      "按住 Alt 强制放置","放在指定位置，挡路的东西让开","窗口与提示","查看最近一次更新说明","打开本窗口","F6","显示提示：","整理时","自动腾位时","有新功能时","恢复默认","修改后自动保存","关闭"},
  new[]{"Smart Inventory Arrange Settings","Arrange a container using a shortcut or its right-click menu","Rearrange all items","Choose items","Arrange shortcut","Right-click menu","Into an open container","Onto a container icon","Pick by contents","Make room if needed","Arrange after drop","Window and prompts","View latest update notes","Open this window","Show prompts:","Making room","New features","Close"},
  new[]{"Настройки умной сортировки","Горячая клавиша или меню сортирует один контейнер","Перестроить все вещи","Выбрать вещи","Клавиша сортировки","Контекстное меню","В открытый контейнер","На значок контейнера","Выбор вкладки","Освободить место","Автосортировка","Окно и подсказки","Последние изменения","Открыть окно","Показывать:","При тесноте","О новом","Закрыть"},
};
var children=new[]{
  new[]{"撤销","也能撤销放入时的腾位和整理","作用于","鼠标所在容器","所有打开的","关着的容器也腾位","拖到容器图标或其他页上时也腾位",
     "参考标签页名字","名叫「食物」的页优先放食物","跨页归类","实验","顺手把放错页的少量物品挪回去","编辑","打开的容器，等关闭后再整理","免得东西在眼前跳动"},
  new[]{"Also undoes room-making and sorting on drop","Applies to","Also makes room on container icons or other tabs","Prefers a tab named “Food” for food","Moves a few misplaced items back to suitable tabs","Experimental","Edit","Keeps items from jumping while you look at them"},
  new[]{"Отменяет также освобождение места и сортировку при переносе","Область","Также при переносе на значок контейнера или другую вкладку","Еда — прежде всего на вкладку «Еда»","Возвращает несколько вещей на подходящие вкладки","Эксперимент","Изменить","Чтобы вещи не прыгали на глазах"},
};
var locales=new[]{"zh-Hans","en","ru"};string dir=args.Length>0?args[0]:".";Directory.CreateDirectory(dir);
void Draw(){GUI.Operations.Clear();GUI.Texts.Clear();gui.Draw();}
bool ContainsCopy(string text)
{
    if(GUI.Texts.Contains(text))return true;
    // Same copy can span measured labels at high DPI or in a narrow row.
    static string Flat(string value)=>string.Concat(value.Where(c=>!char.IsWhiteSpace(c)));
    var labels=GUI.Texts.ToArray();string flat=Flat(text);
    for(int start=0;start<labels.Length;start++)
    for(int count=2;count<=Math.Min(4,labels.Length-start);count++)
        if(Flat(string.Concat(labels.Skip(start).Take(count)))==flat)return true;
    return false;
}
for(int n=0;n<locales.Length;n++)foreach(var screen in new[]{(1280,720),(1920,1080),(487,720),(480,360)})
{
    gui.Close();Screen.width=screen.Item1;Screen.height=screen.Item2;
    LocHelper.Code=locales[n];GameLanguage.Reset();GameLanguage.Refresh();
    gui.Activate(SettingsAction.Defaults);gui.Model.IsOpen=true;Draw();
    foreach(string text in common[n])Check(ContainsCopy(text),"exact new copy "+locales[n]+" "+text);
    Check(children[n].All(t=>!GUI.Texts.Contains(t)),"hidden child copy absent "+locales[n]);
    var p=UnifiedSettingsGui.Panel();Check(p.width<=Screen.width-20&&p.height<=Screen.height-20&&p.width<=F6Width,"panel responsive");
    SettingsRuntime.SetBatch(true);SettingsRuntime.SetAutoInsert(true);SettingsRuntime.SetRouteByContents(true);SettingsRuntime.SetArrangeAfterInsert(true);Draw();
    foreach(string text in children[n])Check(ContainsCopy(text),"exact child copy "+locales[n]+" "+text);
    Check(!GUI.Texts.Contains(SettingsRuntime.BatchPageRoomCaption)&&GUI.Texts.Count(t=>t==(n==0?"实验":n==1?"Experimental":"Эксперимент"))==1,"experiment suffix not part of the old caption");
    var notice=UnifiedSettingsGui.Bounds(SettingsAction.ReplayReleaseNotice);
    var first=UnifiedSettingsGui.Bounds(SettingsAction.TopClose);
    var last=UnifiedSettingsGui.Bounds(SettingsAction.Close);
    Check(first.y<notice.y&&notice.y<last.y,"navigation and footer remain in order");
    File.WriteAllText(Path.Combine(dir,$"draw-{locales[n]}-{screen.Item1}x{screen.Item2}.json"),JsonSerializer.Serialize(GUI.Operations));
}
gui.Activate(SettingsAction.Defaults);
Screen.width=1280;Screen.height=720;gui.Close();mod.OnDisable();config.Entries.Clear();mod.Init(new());mod.OnEnable();
Check(!SettingsRuntime.AutoInsert,"saved default survives reload");mod.OnDisable();
Console.WriteLine($"SETTINGS_COPY_SAFETY_RC3 PASS checks={checks}/{checks} languages=3 layouts=12 exactChinese=True settingsPreserved=True exit=0");
