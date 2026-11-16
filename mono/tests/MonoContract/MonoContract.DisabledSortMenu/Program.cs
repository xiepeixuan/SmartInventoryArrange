using HarmonyLib;
using Il2Cpp;
using SmartInventoryArrange;
using UnityEngine;
using System.Reflection;
using System.Reflection.Emit;

public static class DisabledSortMenuChecks
{
 public static int Run()
 {
  try
  {
   string[] args={Path.GetDirectoryName(Environment.GetEnvironmentVariable("SIA_MONO_TEST_OUTPUT"))!};
int checks=0;var labels=new List<string>();
void Check(bool value,string label){checks++;labels.Add(label);if(!value)throw new Exception(label);}
NativeIdentity.Initialize();MonoLog.Logger=new ModLog();SmartArrangeMod.KeepContainers=new(true);SmartArrangeMod.Lifecycle.Enable();
var config=new ModConfig("smart_inventory_arrange");SettingsRuntime.Initialize(config);
foreach(var language in new[]{SystemLanguage.English,SystemLanguage.Chinese,SystemLanguage.ChineseSimplified,SystemLanguage.ChineseTraditional})
foreach(bool disabled in new[]{false,true})foreach(bool preserve in new[]{false,true})
{
    Application.systemLanguage=language;EmporiumOption.Disabled=disabled;SettingsRuntime.SetPreserve(preserve);
    var owner=new ItemContextHandler();var original=owner.sortWindow.childElement;int oldWidth=owner.sortWindow.widthPixels,oldHeight=owner.sortWindow.heightPixels;
    var native=new[]{owner.buttonSortBigStart,owner.buttonSortSmallStart,owner.buttonSortBigEnd,owner.buttonSortSmallEnd,owner.buttonSortUndo};
    Check(NativeSmartMenu.TryOpen(owner),"menu injected "+language+disabled+preserve);
    var grid=(GridPixelElement)owner.sortWindow.childElement!;int offset=disabled?1:5,added=preserve?2:1;
    Check(grid.gridHeight==offset+added&&grid.Children.Count==offset+added,"exact visible row count");
    Check(ReferenceEquals(grid.GetElement(0,offset),NativeSmartMenu.Button),"smart row positioned without gaps");
    Check(preserve?ReferenceEquals(grid.GetElement(0,offset+1),NativeSmartMenu.PreserveButton):NativeSmartMenu.PreserveButton==null,"optional preserve row");
    foreach(var button in native)Check(grid.Children.Values.Contains(button)==(!disabled||ReferenceEquals(button,owner.buttonSortUndo)),"native buttons visible iff option permits");
    Check(NativeSmartMenu.Button!.Text==(language==SystemLanguage.English?"Smart Arrange":"智能排列"),"same native styled localized smart row");
    if(disabled)Check(owner.sortWindow.heightPixels<oldHeight,"mods-only window shrinks; no five-row blank space");
    NativeSmartMenu.Open(owner);Check(ReferenceEquals(grid,owner.sortWindow.childElement),"same-mode injection idempotent");
    EmporiumOption.Disabled=!disabled;NativeSmartMenu.Open(owner);var changed=(GridPixelElement)owner.sortWindow.childElement!;
    Check(changed.gridHeight==(!disabled?1:5)+added,"option toggle rebuilds without duplicates");
    Check(EmporiumOption.SortMenuDisabled==!disabled,"mod never changes global option");
    NativeSmartMenu.Restore();Check(ReferenceEquals(owner.sortWindow.childElement,original)&&((GridPixelElement)original!).Children.Count==5,"all native references restored");
    Check(owner.sortWindow.widthPixels==oldWidth&&owner.sortWindow.heightPixels==oldHeight,"captured native size restored");
}

// Verify the production transpiler does not mutate input instructions/labels.
var getter=AccessTools.PropertyGetter(typeof(EmporiumOption),nameof(EmporiumOption.SortMenuDisabled));
var source=new List<CodeInstruction>{new(OpCodes.Nop),new(OpCodes.Call,getter),new(OpCodes.Ret)};
var labelsField=typeof(CodeInstruction).GetField("labels")!;
var sourceLabels=(System.Collections.IList)labelsField.GetValue(source[1])!;
sourceLabels.Add(Activator.CreateInstance(labelsField.FieldType.GetGenericArguments()[0]));source[1].blocks.Add(new(ExceptionBlockType.BeginExceptionBlock));
var patched=DisabledSortRightClickPatch.Transpiler(source).ToList();
Check(patched.Count==source.Count&&Equals(source[1].operand,getter),"transpiler clones original input");
Check(patched[0].opcode==source[0].opcode&&patched[2].opcode==source[2].opcode&&patched[1].opcode==source[1].opcode,"all native opcodes unchanged");
Check(((System.Collections.IEnumerable)labelsField.GetValue(patched[1])!).Cast<object>().SequenceEqual(sourceLabels.Cast<object>())&&patched[1].blocks.SequenceEqual(source[1].blocks),"branch labels and exception blocks preserved");
Check(((MethodInfo)patched[1].operand).Name==nameof(DisabledSortRightClickPatch.BlockRightClickSortMenu),"only exact option call replaced");

// Real Harmony detours on HEADLESS doubles: this exercises the actual native-
// equivalent event branches plus the exact production patch implementations.
var harmony=new Harmony("codex.sia.disabled-sort-menu.contract");
var press=AccessTools.Method(typeof(ItemContextHandler),nameof(ItemContextHandler.OnEventPress));
var open=AccessTools.Method(typeof(ItemContextHandler),nameof(ItemContextHandler.TryOpenSortMenu));
var trigger=AccessTools.Method(typeof(ItemContextHandler),nameof(ItemContextHandler.TriggerButton));
harmony.CreateClassProcessor(typeof(DisabledSortRightClickPatch)).Patch();
harmony.CreateClassProcessor(typeof(ContextSortOpenPatch)).Patch();
harmony.CreateClassProcessor(typeof(ContextTriggerPatch)).Patch();
try
{
    var owner=new ItemContextHandler{HoveredInventory=new GameGridInventory()};
    foreach(bool disabled in new[]{false,true})foreach(bool preserve in new[]{false,true})
    {
        EmporiumOption.Disabled=disabled;SettingsRuntime.SetPreserve(preserve);owner.sortWindow.Visible=false;
        int before=owner.SortMenuOpens;owner.OnEventPress(new HashSet<KeyCode>{KeyCode.Mouse1});
        Check(owner.SortMenuOpens==before+1&&owner.sortWindow.Visible,"right-click opens in both native option modes");
        Check(((GridPixelElement)owner.sortWindow.childElement!).gridHeight==(disabled?1:5)+(preserve?2:1),"detoured open uses correct combination");
        Check(EmporiumOption.SortMenuDisabled==disabled,"native setting unchanged after real detour");
    }
    EmporiumOption.Disabled=true;SettingsRuntime.SetPreserve(true);
    var smartInventory=new GameGridInventory();smartInventory.Add(new GameItem{identifier="x",Name="x",modifiedShape=GridShape.Rect(1,2,8,5)});
    owner.HoveredInventory=smartInventory;owner.OnEventPress(new HashSet<KeyCode>{KeyCode.Mouse1});owner.TriggerButton(NativeSmartMenu.Button!);
    Check(!owner.sortWindow.Visible&&SmartArrangeMod.Busy,"mods-only smart button closes menu and dispatches");
    MelonLoader.MelonCoroutines.Drain();Check(smartInventory.Validations==1&&!SmartArrangeMod.Busy,"mods-only smart action successfully applies");
    var preserveInventory=new GameGridInventory();var bag=new GameItem{identifier="bag",Name="bag",contentWindow=new PixelWindow(),modifiedShape=GridShape.Rect(1,2,6,5)};
    preserveInventory.Add(bag);preserveInventory.Add(new GameItem{identifier="x",Name="x",modifiedShape=GridShape.Rect(1,2,8,5)});
    owner.HoveredInventory=preserveInventory;owner.OnEventPress(new HashSet<KeyCode>{KeyCode.Mouse1});owner.TriggerButton(NativeSmartMenu.PreserveButton!);
    MelonLoader.MelonCoroutines.Drain();Check(preserveInventory.Validations==1&&bag.modifiedShape.minX==6&&bag.modifiedShape.minY==5,"mods-only preserve action applies and retains container pose");
    foreach(string flag in new[]{nameof(owner.Equipped),nameof(owner.ClicksBlocked),nameof(owner.Dragging),nameof(owner.DisplayOnly)})
    {
        typeof(ItemContextHandler).GetField(flag)!.SetValue(owner,true);int before=owner.SortMenuOpens;
        owner.OnEventPress(new HashSet<KeyCode>{KeyCode.Mouse1});Check(owner.SortMenuOpens==before,"original guard retained: "+flag);
        typeof(ItemContextHandler).GetField(flag)!.SetValue(owner,false);
    }
    int opens=owner.SortMenuOpens;owner.HoveredItem=new GameItem();owner.OnEventPress(new HashSet<KeyCode>{KeyCode.Mouse1});
    Check(owner.ItemMenuOpens==1&&owner.SortMenuOpens==opens,"right-click item menu unchanged");owner.HoveredItem=null;
    owner.HoveredInventory=null;owner.OnEventPress(new HashSet<KeyCode>{KeyCode.Mouse1});Check(owner.SortMenuOpens==opens,"noninventory background does not open");
    owner.HoveredInventory=new GameGridInventory{CanSort=false};owner.OnEventPress(new HashSet<KeyCode>{KeyCode.Mouse1});Check(owner.SortMenuOpens==opens,"native inventory eligibility remains enforced");
    owner.HoveredInventory=new GameGridInventory();owner.OnEventPress(new HashSet<KeyCode>{KeyCode.F1});
    Check(owner.SortMenuOpens==opens+1&&((GridPixelElement)owner.sortWindow.childElement!).gridHeight==3,"native sort-menu shortcut also gets filtered rows");
    NativeSmartMenu.Restore();owner.sortWindow.Visible=false;GridPixelElement.FailRow=0;
    int attempts=owner.SortMenuOpens;owner.OnEventPress(new HashSet<KeyCode>{KeyCode.Mouse1});
    Check(owner.SortMenuOpens==attempts&&!owner.sortWindow.Visible,"failed disabled-mode injection never leaks native menu");
    Check(((GridPixelElement)owner.sortWindow.childElement!).Children.Count==5,"failed injection retains recoverable native tree");
    owner.OnEventPress(new HashSet<KeyCode>{KeyCode.Mouse1});Check(owner.SortMenuOpens==attempts+1,"next opening recovers after injection failure");
    NativeSmartMenu.Restore();SmartArrangeMod.Lifecycle.Disable();owner.sortWindow.Visible=false;attempts=owner.SortMenuOpens;
    owner.OnEventPress(new HashSet<KeyCode>{KeyCode.Mouse1});Check(owner.SortMenuOpens==attempts&&!owner.sortWindow.Visible,"disabled mod restores native disabled-option block");
    EmporiumOption.Disabled=false;owner.OnEventPress(new HashSet<KeyCode>{KeyCode.Mouse1});
    Check(owner.SortMenuOpens==attempts+1&&((GridPixelElement)owner.sortWindow.childElement!).gridHeight==5,"disabled mod leaves original five native rows");
}
finally
{
    harmony.Unpatch(press,HarmonyPatchType.All,harmony.Id);harmony.Unpatch(open,HarmonyPatchType.All,harmony.Id);harmony.Unpatch(trigger,HarmonyPatchType.All,harmony.Id);
    NativeSmartMenu.Restore();EmporiumOption.Disabled=false;SmartArrangeMod.Lifecycle.Enable();
}
// Shape mismatches no longer abort PatchAll: keep IL unchanged and isolate
// the native-disabled-menu bridge. Test last because disable is process-lifetime.
foreach(int count in new[]{0,2})
{
    var input=Enumerable.Range(0,count).Select(_=>new CodeInstruction(OpCodes.Call,getter)).ToArray();
    var unchanged=DisabledSortRightClickPatch.Transpiler(input).ToArray();
    Check(unchanged.Length==count&&unchanged.All(i=>i.Calls(getter)),"unexpected gate shape preserves native IL "+count);
    Check(!StartupCompatibility.Available(CompatFeature.DisabledMenu)&&StartupCompatibility.Available(CompatFeature.Menu),"only disabled-menu bridge stopped "+count);
}
string output=args.Length>0?args[0]:".";Directory.CreateDirectory(output);File.WriteAllLines(Path.Combine(output,"disabled-sort-menu-checks.txt"),labels);
Console.WriteLine($"DISABLED_SORT_MENU checks={checks}/{checks} combinations=4 languages=4 realHarmonyDoubles=True nativeGuards=True nativeOptionUnchanged=True dynamicRows=True restored=True syntheticOnly=True exit=0");

   return 0;
  }
  catch(Exception ex){Console.WriteLine(ex);return 1;}
 }
}
