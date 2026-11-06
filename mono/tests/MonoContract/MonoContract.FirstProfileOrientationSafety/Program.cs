using SmartInventoryArrange;
using SmartInventoryArrange.Core;
using UnityEngine;
using System.Reflection;
using System.Text.Json;

int checks=0;void Check(bool value,string label){checks++;if(!value)throw new Exception(label);}
SmartArrangeMonoMod? mod=null;
void Fresh(Dictionary<string,string>? saved=null,bool oldMarker=false,bool introMarker=false,string? disk=null,bool failProbe=false)
{
    mod?.OnDisable();
    foreach(var f in typeof(OrientationIntro).GetFields(BindingFlags.Static|BindingFlags.NonPublic).Where(f=>!f.IsLiteral))
        f.SetValue(null,f.FieldType==typeof(bool)?false:f.FieldType==typeof(double)?(f.Name=="_lastNow"?-1d:0d):f.FieldType==typeof(int)?(f.Name=="_blockedPointerFrame"?-1:0):f.FieldType==typeof(Rect)?default(Rect):throw new Exception(f.Name));
    ModHelper.LegacyProfileFixture=false;ModHelper.Configs.Clear();ModHelper.Data.Clear();ModHelper.ConfigRoot=disk==null?null:Path.Combine(disk,"ModConfigs");ModHelper.DataRoot=disk==null?null:Path.Combine(disk,"ModData");
    ModHelper.BeforeWrite=null;ModHelper.BeforeRead=null;ModHelper.BeforeExists=failProbe?path=>throw new IOException("probe unavailable"):null;
    if(oldMarker)ModHelper.Data[MonoDiagnostics.ModId+"/"+SettingsRuntime.AutoInsertMigrationFile]="completed";
    if(introMarker)ModHelper.Data[MonoDiagnostics.ModId+"/"+OrientationIntro.MarkerFile]="seen";
    var config=ModHelper.GetConfig(MonoDiagnostics.ModId);if(saved!=null)foreach(var row in saved)config.Saved[row.Key]=row.Value;
    Application.isFocused=true;Screen.width=1920;Screen.height=1080;Input.Frame();WindowsHandler.current=new();ItemMouseDragHandler.current=null;
    GameLanguage.Reset();LocHelper.Code="zh-Hans";mod=new();mod.Init(new());mod.OnEnable();GameLanguage.Refresh();
}
ModConfig Config()=>ModHelper.GetConfig(MonoDiagnostics.ModId);
void State(bool expected,string name)
{
    Check(SettingsRuntime.DefaultOrientation==expected,name);
    Check(Config().Entries["ExperimentalDefaultOrientation"] is ConfigEntry<bool>,name+" real bool option");
    Check(Config().Entries["KeepContainers"] is ConfigEntry<bool>,name+" original keep option restored as bool");
    Check(!Config().Saved.Values.Any(v=>v.Contains("__SIA_UNCONFIGURED_PROFILE__")),name+" no probe value saved");
}
bool IntroMarked()=>ModHelper.ModDataFileExists(MonoDiagnostics.ModId,OrientationIntro.MarkerFile);

if(args.Length>1&&args[0].StartsWith("--",StringComparison.Ordinal))
{
    string root=Path.GetFullPath(args[1]);Fresh(disk:root);
    if(args[0]=="--new-off-write")
    {
        State(true,"fresh process newly generated configuration defaults on");
        Check(Config().Saved["ExperimentalDefaultOrientation"]=="True","initial default saved by existing migration path");
        SettingsRuntime.SetDefaultOrientation(false);Check(Config().Saved["ExperimentalDefaultOrientation"]=="False","turn off saved");
        Check(File.ReadAllText(Path.Combine(root,"ModConfigs",MonoDiagnostics.ModId+".json")).Contains("False"),"real isolated file written");
        Console.WriteLine($"FIRST_PROFILE_DISK_WRITE PASS checks={checks} newDefault=True userChoice=False savedToIsolatedDisk=True exit=0");return;
    }
    State(false,"fresh process preserves new user's saved off");
    Check(IntroMarked(),"existing once-only marker retained across restart");
    OrientationIntro.ArrangementFinished(false,ArrangeOutcome.Applied);Check(OrientationIntro.TryGetText(1)=="","no introduction rearm after switching off");
    Console.WriteLine($"FIRST_PROFILE_DISK_READ PASS checks={checks} newProcess=True savedOffRetained=True introRepeated=False exit=0");return;
}

Fresh();State(true,"new profile");
Check(Config().Saved["ExperimentalDefaultOrientation"]=="True","new default persisted on first initialization");
Check(IntroMarked(),"new default already enabled therefore acknowledged without recommendation");
OrientationIntro.ArrangementFinished(true,ArrangeOutcome.Applied);Check(OrientationIntro.TryGetText(0)=="","enabled new player receives no enable recommendation");
Check(!SettingsRuntime.AutoInsert&&!SettingsRuntime.ShowArrangeNotifications&&!SettingsRuntime.ArrangeHotkeyEnabled&&SettingsRuntime.PreserveMenuEnabled&&SettingsRuntime.ShortcutScope==ArrangeShortcutScope.AllOpen&&!SettingsRuntime.ShortcutPreserve,"all other defaults unchanged");
var newDefaults=Config().Saved.ToDictionary(row=>row.Key,row=>row.Value);
Check(((ConfigEntry<bool>)Config().Entries["KeepContainers"]).Default,"native keep option default remains true");
var newSaved=Config().Saved.ToDictionary(row=>row.Key,row=>row.Value);
Fresh(newSaved,oldMarker:true);State(true,"new user restarting with saved on");

foreach(bool enabled in new[]{false,true})foreach(bool oldMarker in new[]{false,true})
{
    var saved=new Dictionary<string,string>{{"ExperimentalDefaultOrientation",enabled.ToString()},{"KeepContainers","False"},{"ArrangeHotkeyEnabled","True"},{"ArrangeShortcutScope","UnderMouse"},{"ArrangeShortcutMode","Preserve"},{"ArrangeMenuOnTop","True"},{"ShowArrangeNotifications","True"},{"OpenSettingsHotkey","F8"},{"ArrangeOpenContainersHotkey","Ctrl+R"},{"UndoArrangeHotkey","Ctrl+Z"},{"UnknownFutureKey","retain-me"}};
    Fresh(saved,oldMarker:oldMarker);State(enabled,"legacy saved "+enabled+" marker="+oldMarker);
    foreach(var row in saved)Check(Config().Saved[row.Key]==row.Value,"legacy key preserved "+row.Key);
    Check(!SmartArrangeMod.KeepContainers.Value&&SettingsRuntime.ArrangeHotkeyEnabled&&SettingsRuntime.ShortcutScope==ArrangeShortcutScope.UnderMouse&&SettingsRuntime.ShortcutPreserve&&SettingsRuntime.MenuOnTop&&SettingsRuntime.ShowArrangeNotifications,"all unrelated selected behaviors preserved");
    Check(SettingsRuntime.Gui!.Model.Open.ToString()=="F8"&&SettingsRuntime.Gui.Model.Arrange.ToString()=="Ctrl+R"&&SettingsRuntime.Gui.Model.Undo.ToString()=="Ctrl+Z","all bindings preserved");
}

// All valid native saved profiles include the long-standing KeepContainers key.
// This specifically covers versions predating the orientation option, without
// assuming an auto-insert marker or reflection/direct file access in the mod.
foreach(string keep in new[]{"True","False",""})
{
    Fresh(new(){{"KeepContainers",keep},{"OpenSettingsHotkey","F8"}});State(false,"old profile missing orientation keep="+keep);
    Check(Config().Saved["ExperimentalDefaultOrientation"]=="False","missing old key materialized with legacy false");
    Check(SettingsRuntime.Gui!.Model.Open.ToString()=="F8","pre-orientation user binding kept");
}
foreach(bool intro in new[]{false,true})
{
    Fresh(oldMarker:!intro,introMarker:intro);State(false,"history marker alone preserves old default");
}
Fresh(new(){{"ExperimentalDefaultOrientation","False"}});State(false,"partial old profile explicit off preserved without core key or marker");
Fresh(new(){{"ExperimentalDefaultOrientation","True"}});State(true,"partial old profile explicit on preserved without core key or marker");
Fresh(failProbe:true);State(false,"native history detection failure retains legacy default");ModHelper.BeforeExists=null;

Fresh();SettingsRuntime.SetDefaultOrientation(false);var off=Config().Saved.ToDictionary(row=>row.Key,row=>row.Value);State(false,"new user can opt back to rotation");
SettingsRuntime.SceneChanged();mod!.OnDisable();mod.OnEnable();State(false,"scene and reenable do not force on");
Fresh(off,oldMarker:true,introMarker:true);State(false,"saved off wins on complete reload");
OrientationIntro.ArrangementFinished(false,ArrangeOutcome.Unchanged);Check(OrientationIntro.TryGetText(0)=="","permanent intro marker not reset");

Fresh(new(){{"KeepContainers","True"}});var legacyDefaults=Config().Saved.ToDictionary(row=>row.Key,row=>row.Value);
foreach(var row in newDefaults.Where(row=>row.Key!="ExperimentalDefaultOrientation"))Check(legacyDefaults[row.Key]==row.Value,"only orientation initial value differs "+row.Key);
SettingsRuntime.SetDefaultOrientation(true);SettingsRuntime.Gui!.Activate(SettingsAction.Defaults);State(false,"existing F6 Reset All behavior intentionally unchanged");

Fresh();var inv=new GameGridInventory(12,10);inv.Add(new GameItem{identifier="ordinary",Name="ordinary",uniqueId=74501,itemTypes=new(){"MATERIAL"},modifiedShape=GridShape.Rect(2,1,5,6)});
SmartArrangeMod.Run(inv);MelonLoader.MelonCoroutines.Drain();
Check(inv.Validations==1&&ArrangeFeedback.CurrentNotice!.Outcome is ArrangeOutcome.Applied or ArrangeOutcome.Unchanged,"new default executes existing complete checked sort");
var controller=(GlobalArrangeController)typeof(SmartArrangeMod).GetField("Search",BindingFlags.NonPublic|BindingFlags.Static)!.GetValue(null)!;
var session=typeof(GlobalArrangeController).GetField("_session",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(controller)!;
var kernel=(Native34Solver)typeof(Native34Solver.SearchSession).GetField("_owner",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(session)!;
Check(kernel.DefaultOrientationVisuals,"new user routes to existing V7perf11 without algorithm modification");
Check(inv.childItems[0].modifiedShape.orientation==0,"new user ordinary item retains vanilla direction");
int exists=ModHelper.DataExistsChecks,reads=ModHelper.DataReads,writes=ModHelper.DataWrites;
for(int i=0;i<1000;i++){OrientationIntro.Update(i);OrientationIntro.TryGetText(i);}
Check(ModHelper.DataExistsChecks==exists&&ModHelper.DataReads==reads&&ModHelper.DataWrites==writes,"no per-frame profile detection or storage I/O");
mod!.OnDisable();
Console.WriteLine($"FIRST_PROFILE_ORIENTATION PASS checks={checks}/{checks} freshDefault=True savedOnOffPreserved=True legacyMissingKey=False otherOptionsUnchanged=True newOptOutPersists=True resetBehaviorUnchanged=True introOncePreserved=True route=V7perf11 UnityGameLaunched=False exit=0");
