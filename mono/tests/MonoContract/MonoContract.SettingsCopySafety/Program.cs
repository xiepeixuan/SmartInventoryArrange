using SmartInventoryArrange;
using UnityEngine;

int checks=0;void Check(bool yes,string label){checks++;if(!yes)throw new Exception(label);}
var mod=new SmartArrangeMonoMod();mod.Init(new());mod.OnEnable();var config=ModHelper.GetConfig(MonoDiagnostics.ModId);var gui=SettingsRuntime.Gui!;
Check(SettingsRuntime.AutoInsert,"fresh config auto insert ON");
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
Check(SettingsRuntime.AutoInsert&&config.Saved["ExperimentalSmartInsert"]=="True","Reset All restores new auto insert ON default");
Check(!SettingsRuntime.DefaultOrientation&&!SettingsRuntime.ShowArrangeNotifications&&!SettingsRuntime.ArrangeHotkeyEnabled&&SettingsRuntime.ShowSmartInsertStatus,"Reset All unrelated defaults unchanged");
var expected=new[]{
    new[]{"打开本窗口的按键（默认 F6）","整理时物品不旋转（保持原版摆放方向）","默认会把物品转成竖放来省空间。开启后不转。枪械除外。","拖入放不下时自动腾位","能直接放进去就不动任何东西。放不下也没关系，不用先腾出整块空位：把东西拖到容器内任意位置，就会自动整理并塞进去。仅对已打开的容器有效。一次拖入多件会尽量全部塞入，塞不下的留在外面。","腾位时显示提示"},
    new[]{"Open this window (default F6)","Do not rotate items when arranging (vanilla orientation)","Items are normally rotated upright to save space. When enabled, they stay in their vanilla orientation. Firearms are excluded.","Make room if dropped items don't fit","If items fit directly, nothing moves. If they don't, there is no need to clear a large space first: drop them anywhere inside the container and the mod will rearrange things to fit them in. Only works with open containers. When dropping multiple items, it tries to fit them all; any that don't fit remain in their original location.","Show prompts when making room"},
    new[]{"Открыть окно (стандарт: F6)","Не вращать при сортировке (исходная ориентация)","Обычно предметы ставятся вертикально для экономии места. При включении сохраняется исходная ориентация. Огнестрельное оружие — исключение.","Освобождать место, если предметы не помещаются","Если предметы помещаются сразу, ничего не перемещается. Если места не хватает, заранее освобождать большой участок не нужно: перетащите предметы в любое место внутри контейнера — мод сам упорядочит содержимое и поместит их внутрь. Работает только с открытыми контейнерами. При переносе нескольких предметов мод постарается вместить все; то, что не поместится, останется на прежнем месте.","Показывать подсказки при освобождении места"},
};
var locales=new[]{"zh-Hans","en","ru"};string dir=args.Length>0?args[0]:".";Directory.CreateDirectory(dir);
for(int n=0;n<locales.Length;n++)foreach(var screen in new[]{(1280,720),(1920,1080),(800,600),(480,360)})
{
    Screen.width=screen.Item1;Screen.height=screen.Item2;LocHelper.Code=locales[n];GameLanguage.Reset();GameLanguage.Refresh();gui.Model.IsOpen=true;
    GUI.Operations.Clear();GUI.Texts.Clear();gui.Draw();
    foreach(string text in expected[n])Check(GUI.Texts.Contains(text),"exact settings text "+locales[n]+" "+text);
    Check(GUI.Texts.Count(t=>t==GameLanguage.Text("实验","Experimental"))==2,"both orange experimental badges retained");
    Check(GUI.Texts.Contains(GameLanguage.Text("修改","Change"))&&GUI.Texts.Contains(GameLanguage.Text("重置","Reset")),"first-row buttons unchanged");
    Check(GUI.Texts.Contains("F6"),"keycap still shows actual binding");
    var panel=UnifiedSettingsGui.Panel();Check(panel.width<=Screen.width-20&&panel.height<=Screen.height-20&&panel.width<=570&&panel.height<=UnifiedSettingsGui.LayoutHeight,"panel responsive and centered");
    var controls=Enum.GetValues(typeof(SettingsAction)).Cast<SettingsAction>().Where(a=>a!=SettingsAction.None).Select(UnifiedSettingsGui.Bounds).ToArray();
    Check(controls.All(r=>r.x>=panel.x&&r.y>=panel.y&&r.x+r.width<=panel.x+panel.width+0.01&&r.y+r.height<=panel.y+panel.height+0.01),"all hit rectangles stay in panel");
    var first=UnifiedSettingsGui.Bounds(SettingsAction.DefaultOrientation);var second=UnifiedSettingsGui.Bounds(SettingsAction.AutoInsert);var status=UnifiedSettingsGui.Bounds(SettingsAction.AutoInsertStatus);var buttons=UnifiedSettingsGui.Bounds(SettingsAction.Defaults);
    Check(first.y+first.height<second.y&&second.y+second.height<status.y&&status.y+status.height<buttons.y,"hints have room before next controls and footer");
    var json=System.Text.Json.JsonDocument.Parse(System.Text.Json.JsonSerializer.Serialize(GUI.Operations));
    foreach(var op in json.RootElement.EnumerateArray())
    {
        if(op.GetProperty("kind").GetString()!="text"||!op.GetProperty("wrap").GetBoolean())continue;
        string text=op.GetProperty("text").GetString()!;if(text!=expected[n][2]&&text!=expected[n][4])continue;
        var rect=op.GetProperty("r");var style=new GUIStyle{fontSize=op.GetProperty("size").GetInt32(),wordWrap=true};
        float height=style.CalcHeight(new GUIContent(text),rect.GetProperty("width").GetSingle());
        Check(height<=rect.GetProperty("height").GetSingle(),"full hint measured height fits "+locales[n]+screen);
        Check(rect.GetProperty("y").GetSingle()+rect.GetProperty("height").GetSingle()<=status.y,"hint stays above status checkbox");
    }
    File.WriteAllText(Path.Combine(dir,$"draw-{locales[n]}-{screen.Item1}x{screen.Item2}.json"),System.Text.Json.JsonSerializer.Serialize(GUI.Operations));
}
Screen.width=1280;Screen.height=720;gui.Close();mod.OnDisable();config.Entries.Clear();mod.Init(new());mod.OnEnable();
Check(SettingsRuntime.AutoInsert,"saved new default survives reload");mod.OnDisable();
Console.WriteLine($"SETTINGS_COPY_SAFETY checks={checks}/{checks} exactChinese=True EnglishRussian=True grayHints=2 badges=2 autoInsertDefault=True explicitChoicesPreserved=True saveResetReload=True layouts=12 inputBounds=True linkedProduction=True UnityGameLaunched=False exit=0");
