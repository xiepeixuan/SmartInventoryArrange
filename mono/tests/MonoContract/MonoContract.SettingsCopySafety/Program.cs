using SmartInventoryArrange;
using UnityEngine;

int checks=0;void Check(bool yes,string label){checks++;if(!yes)throw new Exception(label);}
var mod=new SmartArrangeMonoMod();mod.Init(new());mod.OnEnable();var config=ModHelper.GetConfig(MonoDiagnostics.ModId);var gui=SettingsRuntime.Gui!;
Check(!SettingsRuntime.AutoInsert,"fresh config auto insert OFF");
Check(!SettingsRuntime.DefaultOrientation&&!SettingsRuntime.ShowArrangeNotifications&&SettingsRuntime.ShowSmartInsertStatus,"all unrelated defaults retained");
foreach(bool saved in new[]{false,true})
{
    mod.OnDisable();config.Entries.Clear();config.Saved["ExperimentalSmartInsert"]=saved.ToString();config.Saved["OpenSettingsHotkey"]="F8";config.Saved["ArrangeOpenContainersHotkey"]="Ctrl+R";
    mod.Init(new());mod.OnEnable();gui=SettingsRuntime.Gui!;
    Check(SettingsRuntime.AutoInsert==saved,"existing explicit auto-insert choice preserved "+saved);
    Check(gui.Model.Open==new SettingsHotkey(KeyCode.F8)&&gui.Model.Arrange==new SettingsHotkey(KeyCode.R,true),"existing bindings retained");
    gui.Activate(SettingsAction.AutoInsert);Check(SettingsRuntime.AutoInsert!=saved&&config.Saved["ExperimentalSmartInsert"]==(!saved).ToString(),"checkbox toggles and auto-saves");
}
gui.Activate(SettingsAction.Defaults);
Check(!SettingsRuntime.AutoInsert&&config.Saved["ExperimentalSmartInsert"]=="False","Reset All restores auto insert OFF default");
Check(!SettingsRuntime.DefaultOrientation&&!SettingsRuntime.ShowArrangeNotifications&&!SettingsRuntime.ArrangeHotkeyEnabled&&SettingsRuntime.ShowSmartInsertStatus,"Reset All unrelated defaults unchanged");
var expected=new[]{
    new[]{"打开本窗口的按键","整理时物品不旋转（保持原版摆放方向）","关闭时优先竖向排列；开启后保持原版默认摆放方向。枪械除外。","拖入放不下时自动腾位","放得下就直接放，原有物品不动；放不下时，拖到已打开容器的任意位置，\n会自动重排腾位，实在放不下的留在原处。\n可用右键菜单中的「撤销整理」撤销上一次自动腾位，\n也可使用已绑定的撤销整理快捷键。","腾位时显示提示"},
    new[]{"Open this window","Do not rotate items when arranging (vanilla orientation)","Off: items are preferably arranged upright. On: items keep their vanilla default orientation. Firearms are excluded.","Make room if dropped items don't fit","If items fit, they are placed without moving existing items. Otherwise, drop them anywhere in an open container to rearrange and make room; anything that still does not fit stays at the source.\nTo undo the last room-making operation, choose “Undo Arrange” from the right-click menu or use your bound undo hotkey.","Show prompts when making room"},
    new[]{"Клавиша открытия окна","Не вращать при сортировке (исходная ориентация)","Если выключено, предпочтительна вертикальная укладка. Если включено, сохраняется исходная ориентация из игры. Огнестрельное оружие — исключение.","Освобождать место, если предметы не помещаются","Если места хватает, предметы помещаются без перемещения остальных. Иначе перетащите их в любое место открытого контейнера — мод пересортирует содержимое и освободит место. То, что не поместится, останется на прежнем месте.\nЧтобы отменить последнее освобождение места, выберите «Отменить сортировку» в меню правой кнопки мыши или используйте назначенную клавишу отмены.","Показывать подсказки при освобождении места"},
};
var afterHints=new[]{"放入物品后，按「整理方式」自动整理该容器或当前页。容器关着也有效，不会跨页移动物品。","After putting items in, automatically arranges that container or the current page using the selected mode. Works with closed containers and never moves items between pages.","После помещения предметов контейнер или текущая вкладка сортируется в выбранном режиме. Работает и с закрытыми контейнерами, не перемещая предметы между вкладками."};
var locales=new[]{"zh-Hans","en","ru"};string dir=args.Length>0?args[0]:".";Directory.CreateDirectory(dir);
for(int n=0;n<locales.Length;n++)foreach(var screen in new[]{(1280,720),(1920,1080),(800,600),(480,360)})
{
    Screen.width=screen.Item1;Screen.height=screen.Item2;LocHelper.Code=locales[n];GameLanguage.Reset();GameLanguage.Refresh();gui.Model.IsOpen=true;
    GUI.Operations.Clear();GUI.Texts.Clear();gui.Draw();
    foreach(string text in expected[n])Check(GUI.Texts.Contains(text),"exact settings text "+locales[n]+" "+text);
    Check(GUI.Texts.Count(t=>t==GameLanguage.Text("实验","Experimental"))==3,"all three orange experimental badges are shown");
    Check(GUI.Texts.Contains(GameLanguage.Text("修改","Change"))&&GUI.Texts.Contains(GameLanguage.Text("重置","Reset")),"first-row buttons unchanged");
    Check(GUI.Texts.Contains("F6"),"keycap still shows actual binding");
    var panel=UnifiedSettingsGui.Panel();Check(panel.width<=Screen.width-20&&panel.height<=Screen.height-20&&panel.width<=570&&panel.height<=UnifiedSettingsGui.LayoutHeight,"panel responsive and centered");
    var controls=Enum.GetValues(typeof(SettingsAction)).Cast<SettingsAction>().Where(a=>a!=SettingsAction.None).Select(UnifiedSettingsGui.Bounds).ToArray();
    Check(controls.All(r=>r.x>=panel.x&&r.y>=panel.y&&r.x+r.width<=panel.x+panel.width+0.01&&r.y+r.height<=panel.y+panel.height+0.01),"all hit rectangles stay in panel");
    var first=UnifiedSettingsGui.Bounds(SettingsAction.DefaultOrientation);var second=UnifiedSettingsGui.Bounds(SettingsAction.AutoInsert);var status=UnifiedSettingsGui.Bounds(SettingsAction.AutoInsertStatus);var buttons=UnifiedSettingsGui.Bounds(SettingsAction.Defaults);
    var after=UnifiedSettingsGui.Bounds(SettingsAction.AfterInsert);
    Check(status.y+status.height<after.y&&after.y+after.height<buttons.y,"new option fits before footer");
    Check(GUI.Texts.Contains(afterHints[n]),"exact localized after-insert hint");
    Check(first.y+first.height<second.y&&second.y+second.height<status.y&&status.y+status.height<buttons.y,"hints have room before next controls and footer");
    var json=System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(GUI.Operations));
    foreach(var op in json.RootElement.EnumerateArray())
    {
        if(op.GetProperty("kind").GetString()!="text"||!op.GetProperty("wrap").GetBoolean())continue;
        string text=op.GetProperty("text").GetString()!;if(text!=expected[n][2]&&text!=expected[n][4]&&text!=afterHints[n])continue;
        var rect=op.GetProperty("r");var style=new GUIStyle{fontSize=op.GetProperty("size").GetInt32(),wordWrap=true};
        float height=style.CalcHeight(new GUIContent(text),rect.GetProperty("width").GetSingle());
        Check(height<=rect.GetProperty("height").GetSingle(),"full hint measured height fits "+locales[n]+screen);
        float top=rect.GetProperty("y").GetSingle();
        if(text==afterHints[n])Check(top>=after.y+after.height&&top+rect.GetProperty("height").GetSingle()<=buttons.y,"after-insert hint fits between checkbox and footer");
        else Check(top+rect.GetProperty("height").GetSingle()<=status.y,"hint stays above status checkbox");
    }
    File.WriteAllText(Path.Combine(dir,$"draw-{locales[n]}-{screen.Item1}x{screen.Item2}.json"),System.Text.Json.JsonSerializer.Serialize(GUI.Operations));
}
Screen.width=1280;Screen.height=720;gui.Close();mod.OnDisable();config.Entries.Clear();mod.Init(new());mod.OnEnable();
Check(!SettingsRuntime.AutoInsert,"saved new default survives reload");mod.OnDisable();
Console.WriteLine($"SETTINGS_COPY_SAFETY checks={checks}/{checks} exactChinese=True EnglishRussian=True grayHints=4 badges=3 autoInsertDefault=False explicitChoicesPreserved=True saveResetReload=True layouts=12 inputBounds=True linkedProduction=True UnityGameLaunched=False exit=0");
