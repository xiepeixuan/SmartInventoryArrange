using SmartInventoryArrange;
using UnityEngine;
int checks=0;
void Check(bool ok,string label){checks++;if(!ok)throw new Exception(label);}
SmartArrangeMonoMod? mod=null;
string orientationKey=MonoDiagnostics.ModId+"/"+OrientationIntro.MarkerFile;
void Fresh(string? name=null,string? binding=null,bool keep=false,string? disk=null)
{
    mod?.OnDisable();
    ModHelper.Configs.Clear();
    if(!keep)ModHelper.Data.Clear();
    ModHelper.DataRoot=disk;
    ModHelper.BeforeWrite=null;ModHelper.BeforeRead=null;ModHelper.BeforeExists=null;
    var config=ModHelper.GetConfig(MonoDiagnostics.ModId);
    config.Saved["ExperimentalDefaultOrientation"]="False";
    if(name!=null)config.Saved[name]=binding!;
    Application.isFocused=true;Screen.width=1280;Screen.height=720;Input.Frame();WindowsHandler.current=new();ItemMouseDragHandler.current=null;
    LocHelper.Code="zh-Hans";mod=new();mod.Init(new());mod.OnEnable();GameLanguage.Refresh();
}
bool Marked()=>ModHelper.ModDataFileExists(MonoDiagnostics.ModId,SettingsIntro.MarkerFile);
void Offer()=>SettingsIntro.ArrangementFinished(ArrangeOutcome.Applied);
void Open(){Input.Frame(KeyCode.F6);SettingsRuntime.Gui!.Update();Check(SettingsRuntime.Gui.Model.IsOpen,"real settings key opens");}
string Draw(){GUI.Texts.Clear();SmartInsertStatusGui.Draw();return string.Join("\n",GUI.Texts);}
if(args.Length==2)
{
    Fresh(disk:Path.GetFullPath(args[1]));
    if(args[0]=="write"){Check(!Marked(),"fresh disk");Open();Check(Marked(),"open writes file");}
    else{Check(Marked(),"new process sees file");Offer();Check(Draw()=="","permanent skip");}
    Console.WriteLine($"F6_DISK PASS mode={args[0]} checks={checks} exit=0");return;
}
foreach(var (name,binding) in new[]{("OpenSettingsHotkey","F8"),("OpenSettingsHotkey","Ctrl+F6"),("ArrangeOpenContainersHotkey","F8"),("UndoArrangeHotkey","F8")})
{
    Fresh(name,binding);Offer();Check(Marked()&&Draw()=="","skip valid saved shortcut "+name+binding);
    SettingsRuntime.Gui!.Activate(SettingsAction.Defaults);Offer();Check(Draw()=="","skip after restoring defaults");
}
foreach(var (name,binding) in new[]{("OpenSettingsHotkey","F6"),("OpenSettingsHotkey","Escape"),("ArrangeOpenContainersHotkey","F6"),("UndoArrangeHotkey","None"),("ArrangeOpenContainersHotkey","invalid")})
{
    Fresh(name,binding);Check(!Marked()&&Draw()=="","invalid/default binding not treated as customization");Offer();Check(Draw().Contains("打开本模组设置"),"eligible default user");
}
Fresh();Offer();Open();Check(Marked()&&Draw()=="","opening cancels pending tip");SettingsRuntime.Gui!.Close();Offer();Check(Draw()=="","closing does not rearm");
Fresh();foreach(var outcome in new[]{ArrangeOutcome.Failed,ArrangeOutcome.Cancelled,ArrangeOutcome.NoCandidate,ArrangeOutcome.Empty})
{SettingsIntro.ArrangementFinished(outcome);Check(Draw()==""&&!Marked(),"no failed trigger");}
Offer();Application.isFocused=false;Check(Draw()==""&&!Marked(),"background defers");Application.isFocused=true;
ItemMouseDragHandler.current=new(){IsDraggingItem=true};Check(Draw()==""&&!Marked(),"drag defers");ItemMouseDragHandler.current=null;
SettingsRuntime.SetNotifications(true);var normal=ArrangeFeedback.Begin();Check(!Draw().Contains("打开本模组设置")&&!Marked(),"ordinary status takes precedence");
ArrangeFeedback.Finish(normal,ArrangeOutcome.Applied);Check(!Draw().Contains("打开本模组设置")&&!Marked(),"ordinary result takes precedence");
SettingsRuntime.SetNotifications(false);OrientationIntro.ArrangementFinished(false,ArrangeOutcome.Applied);
var first=Draw();
Check(first.Contains("你知道吗\n按 F6 打开本模组设置。")&&first.Contains("这条提示只出现一次。")&&Marked(),"F6 exact header/action/footer and independent of regular toggle");
Check(first.Contains("除了右键智能排列，还可以绑定一键整理和撤销快捷键、让物品按原版方向摆放、使用“保留原位排列”。"),"approved copy exact");
Check(!ModHelper.Data.ContainsKey(orientationKey),"orientation not marked by F6");
var panel=SmartInsertStatusGui.LastBounds;Check(panel.width==570&&panel.y==24&&first.Contains("×"),"shared top frame");
Input.Frame();Input.mousePosition=new(panel.x+panel.width-17,Screen.height-panel.y-12);Input.MouseDown=true;SettingsIntro.Update(SmartInsertFeedback.Now);
Check(SettingsIntro.BlocksPointer,"close press blocked");Input.Frame();Input.MouseUp=true;SettingsIntro.Update(SmartInsertFeedback.Now);
Check(SettingsIntro.BlocksPointer&&Draw()=="","close release blocked; no follow-up orientation on same sort");
OrientationIntro.ArrangementFinished(false,ArrangeOutcome.Applied);Offer();
Check(Draw().Contains("物品不旋转，保持原版方向")&&ModHelper.Data.ContainsKey(orientationKey),"later successful sort still offers orientation");
Fresh(keep:true);Offer();Check(Draw()=="","seen marker survived reenable");
Fresh();ModHelper.BeforeWrite=(file,_)=>{if(file==SettingsIntro.MarkerFile)throw new IOException();};Offer();Check(Draw()==""&&!Marked(),"no unrecorded display");
Fresh();foreach(var locale in new[]{"en","ru"})
{
    Fresh();LocHelper.Code=locale;GameLanguage.Refresh();Offer();
    Check(Draw().Contains(locale=="en"?"Did you know?":"Знаете ли вы?"),"localization "+locale);
}
Fresh();SettingsRuntime.SetDefaultOrientation(true);
var inventory=new GameGridInventory();inventory.Add(new GameItem{identifier="probe",Name="probe",modifiedShape=GridShape.Rect(1,2,8,5)});
SmartArrangeMod.Run(inventory);MelonLoader.MelonCoroutines.Drain();
Check(ArrangeFeedback.CurrentNotice!.Outcome is ArrangeOutcome.Applied or ArrangeOutcome.Unchanged,"actual controller success");
Check(Draw().Contains("打开本模组设置"),"actual controller hook, orientation enabled");
Console.WriteLine($"F6_INTRO PASS checks={checks} UnityGameLaunched=False exit=0");

