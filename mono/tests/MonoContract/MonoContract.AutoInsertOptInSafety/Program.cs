using SmartInventoryArrange;
using UnityEngine;

int checks=0;
void Check(bool value,string label){checks++;if(!value)throw new Exception(label);}
string marker=MonoDiagnostics.ModId+"/"+SettingsRuntime.AutoInsertMigrationFile;
var unchanged=new Dictionary<string,string>{
    ["OpenSettingsHotkey"]="F8",["ArrangeOpenContainersHotkey"]="Ctrl+R",["UndoArrangeHotkey"]="Ctrl+Z",
    ["ArrangeHotkeyEnabled"]="True",["ArrangeShortcutMode"]="Preserve",["ArrangeShortcutScope"]="UnderMouse",
    ["PreserveContainersMenuEnabled"]="False",["ArrangeMenuOnTop"]="True",["ShowArrangeNotifications"]="True",
    ["ExperimentalDefaultOrientation"]="True",["ShowSmartInsertStatus"]="False",["KeepContainers"]="False",
    ["DetailedDiagnostics"]="True",["MeasureArrangeTimings"]="True",["FutureUnknownOption"]="unchanged"
};
foreach(string? previous in new string?[]{null,"False","True"})
{
    ModHelper.Configs.Clear();ModHelper.Data.Clear();ModHelper.BeforeWrite=null;
    var config=ModHelper.GetConfig(MonoDiagnostics.ModId);
    foreach(var kv in unchanged)config.Saved[kv.Key]=kv.Value;
    if(previous!=null)config.Saved["ExperimentalSmartInsert"]=previous;
    var mod=new SmartArrangeMonoMod();mod.Init(new());mod.OnEnable();
    Check(!SettingsRuntime.AutoInsert&&config.Saved["ExperimentalSmartInsert"]=="False","initial/migration OFF "+previous);
    Check(ModHelper.Data.TryGetValue(marker,out var state)&&state=="completed","one-time marker persisted "+previous);
    Check(unchanged.All(kv=>config.Saved[kv.Key]==kv.Value),"ALL unrelated saved settings preserved "+previous);
    Check(!config.Entries.ContainsKey(SettingsRuntime.AutoInsertMigrationFile),"migration adds no visible setting");
    Check(SettingsRuntime.Gui!.Model.Open==new SettingsHotkey(KeyCode.F8)&&SettingsRuntime.ShortcutPreserve&&SettingsRuntime.ShortcutScope==ArrangeShortcutScope.UnderMouse,"bindings/mode/scope preserved");
    int writes=ModHelper.DataWrites,saves=config.Saves;
    SettingsRuntime.SceneChanged();mod.OnDisable();mod.OnEnable();
    Check(ModHelper.DataWrites==writes&&config.Saves==saves&&!SettingsRuntime.AutoInsert,"scene/re-enable does not rerun migration");
    SettingsRuntime.Gui!.Activate(SettingsAction.AutoInsert);
    Check(SettingsRuntime.AutoInsert&&config.Saved["ExperimentalSmartInsert"]=="True","user explicit opt-in saved");
    mod.OnDisable();config.Entries.Clear();mod.Init(new());mod.OnEnable();
    Check(SettingsRuntime.AutoInsert&&ModHelper.DataWrites==writes,"restart keeps explicit opt-in, no migration rewrite");
    Check(unchanged.All(kv=>config.Saved[kv.Key]==kv.Value),"unrelated settings preserved after restart");
    SettingsRuntime.Gui!.Activate(SettingsAction.Defaults);
    Check(!SettingsRuntime.AutoInsert&&config.Saved["ExperimentalSmartInsert"]=="False","Reset All OFF");
    Check(SettingsRuntime.ShowSmartInsertStatus&&!SettingsRuntime.ShowArrangeNotifications&&!SettingsRuntime.DefaultOrientation,"other reset defaults unchanged");
    mod.OnDisable();config.Entries.Clear();mod.Init(new());mod.OnEnable();
    Check(!SettingsRuntime.AutoInsert&&ModHelper.DataWrites==writes,"reset survives restart, migration stays completed");
    SettingsRuntime.Gui!.Activate(SettingsAction.AutoInsert);
    mod.OnDisable();config.Entries.Clear();mod.Init(new());mod.OnEnable();
    Check(SettingsRuntime.AutoInsert,"opt-in after reset survives restart");mod.OnDisable();
}
// I/O failure simulation is an API-contract test, not a claim about native disk failures.
foreach(bool saveFailure in new[]{false,true})
{
    ModHelper.Configs.Clear();ModHelper.Data.Clear();
    var config=ModHelper.GetConfig(MonoDiagnostics.ModId);config.Saved["ExperimentalSmartInsert"]="True";
    config.FailSave=saveFailure;
    ModHelper.BeforeWrite=saveFailure?null:(path,text)=>throw new IOException("marker write failure");
    var mod=new SmartArrangeMonoMod();mod.Init(new());
    Check(!SettingsRuntime.AutoInsert&&!ModHelper.Data.ContainsKey(marker),"failed persistence leaves runtime OFF and no completion marker");
    config.FailSave=false;ModHelper.BeforeWrite=null;mod.Init(new());
    Check(!SettingsRuntime.AutoInsert&&config.Saved["ExperimentalSmartInsert"]=="False"&&ModHelper.Data[marker]=="completed","retry completes migration");
}
ModHelper.Configs.Clear();ModHelper.Data[marker]="incomplete";
var invalid=ModHelper.GetConfig(MonoDiagnostics.ModId);invalid.Saved["ExperimentalSmartInsert"]="True";
new SmartArrangeMonoMod().Init(new());
Check(!SettingsRuntime.AutoInsert&&ModHelper.Data[marker]=="completed","incomplete marker cannot skip migration");
Console.WriteLine($"AUTO_INSERT_OPT_IN checks={checks}/{checks} defaultOff=True legacyOnce=True reenablePersists=True resetOff=True otherSettingsPreserved=True noVisibleSetting=True linkedProduction=True UnityGameLaunched=False exit=0");
