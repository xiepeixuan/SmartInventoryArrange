using Il2Cpp;
using MelonLoader;
using SmartInventoryArrange;
using SmartInventoryArrange.Core;
using System.Reflection;
using UnityEngine;

int checks=0,serial=70000;
void Check(bool value,string label){checks++;if(!value)throw new Exception(label);}
var mod=new SmartArrangeMonoMod();mod.Init(new());mod.OnEnable();
Check(!SettingsRuntime.DefaultOrientation&&!SettingsRuntime.AutoInsert,"existing experimental defaults remain off");
var config=ModHelper.GetConfig(MonoDiagnostics.ModId);int entryCount=config.Entries.Count;
var search=(GlobalArrangeController)typeof(SmartArrangeMod).GetField("Search",BindingFlags.NonPublic|BindingFlags.Static)!.GetValue(null)!;
Native34Solver Kernel()
{
    var session=typeof(GlobalArrangeController).GetField("_session",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(search)!;
    return (Native34Solver)typeof(Native34Solver.SearchSession).GetField("_owner",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(session)!;
}
GameGridInventory Inventory(bool container=false)
{
    var inv=new GameGridInventory(12,10);
    for(int k=0;k<3;k++)inv.Add(new GameItem{identifier="ordinary",Name="ordinary",uniqueId=++serial,itemTypes=new(){"MATERIAL"},modifiedShape=GridShape.Rect(2,1,5+k*2,6)});
    if(container)inv.Add(new GameItem{identifier="container",Name="container",uniqueId=++serial,itemTypes=new(){"CONTAINER"},contentWindow=new PixelWindow(),modifiedShape=GridShape.Rect(2,2,9,8)});
    return inv;
}
string Pose(GameGridInventory inv)=>string.Join("|",inv.childItems.Select(i=>i.uniqueId+":"+UndoInventory.Geometry(i.modifiedShape)));
foreach(bool enabled in new[]{false,true})foreach(bool preserve in new[]{false,true})
{
    SettingsRuntime.SetDefaultOrientation(enabled);var inv=Inventory(true);string before=Pose(inv);var fixedItem=inv.childItems.Last();string fixedBefore=UndoInventory.Geometry(fixedItem.modifiedShape);
    SmartArrangeMod.Run(inv,preserve);MelonCoroutines.Drain();
    Check(!SmartArrangeMod.Busy&&Kernel().DefaultOrientationVisuals==enabled,"actual common right-click entry routes by captured option "+enabled+"/"+preserve);
    Check(inv.Validations==1,"native application validation retained "+enabled+"/"+preserve);
    if(enabled)Check(inv.childItems.Where(i=>i.identifier=="ordinary").All(i=>i.modifiedShape.orientation==0),"ordinary items keep vanilla orientation");
    if(preserve)Check(UndoInventory.Geometry(fixedItem.modifiedShape)==fixedBefore,"preserve mode fixed container unchanged");
    Check(ArrangeUndo.Start(inv),"unified mod undo available");MelonCoroutines.Drain();Check(Pose(inv)==before,"undo restores exact original in both algorithms");ArrangeUndo.Clear();
}
var gui=SettingsRuntime.Gui!;SettingsRuntime.SetBatch(true);SettingsRuntime.SetScope(ArrangeShortcutScope.AllOpen);
Check(gui.Model.TrySet(SettingsBinding.Arrange,new SettingsHotkey(KeyCode.R,true),out _),"existing binding API accepts custom Ctrl+R");gui.Model.IsOpen=false;
foreach(bool enabled in new[]{false,true})
{
    SettingsRuntime.SetDefaultOrientation(enabled);OpenInventoryBatch.Clear();WindowsHandler.current=new();
    var inv=Inventory();var root=new PixelElement();root.children.Add(inv);WindowsHandler.current.visibleWindows.Add(new PixelWindow{Visible=true,childElement=root});
    Input.Frame();gui.Update();Input.Frame(KeyCode.LeftControl,KeyCode.R);gui.Update();
    Check(OpenInventoryBatch.PendingCount==1,"configured shortcut keeps batch dispatch");OpenInventoryBatch.Tick();MelonCoroutines.Drain();
    Check(Kernel().DefaultOrientationVisuals==enabled&&inv.Validations==1,"configured shortcut uses the same option route "+enabled);
    OpenInventoryBatch.Clear();Input.Frame();gui.Update();
    // Unity's X key is120; the existing minimal contract enum omits its name.
    foreach(var key in new[]{(KeyCode)120,KeyCode.Z}){Input.Frame(key);gui.Update();Check(OpenInventoryBatch.PendingCount==0&&!gui.Model.IsOpen,"no private bare developer key "+key);Input.Frame();gui.Update();}
}
Check(config.Entries.Count==entryCount,"routing adds no preference or visible entry");
Check(typeof(SmartArrangeMod).Assembly.GetType("SmartInventoryArrange.DeveloperAlgorithmHotkeys")==null&&typeof(SmartArrangeMod).Assembly.GetType("SmartInventoryArrange.Phase0FrameProbe")==null,"no developer routes or frame collector compiled into user host");

// The same square problem has identical geometry/pose/context in both modes.
// Mode alone must restart its frontier; the legacy three-argument API stays V1.
var mask=new ShapeMask(new[]{new Cell(0,0)});
var item=new LayoutItem{StableId="square",ItemId="square",PrimaryCategory="MATERIAL",Categories=new[]{"MATERIAL"},OriginalX=2,OriginalY=2,OriginalMask=mask,Orientations=new[]{new Orientation(0,mask,false)}};
var usable=new bool[4,4];for(int y=0;y<4;y++)for(int x=0;x<4;x++)usable[x,y]=true;
var problem=new LayoutProblem{Width=4,Height=4,Usable=usable,Items=new[]{item},Fixed=Array.Empty<Placement>(),CategoryOrder=new Dictionary<string,int>{{"MATERIAL",0}}};
IReadOnlyList<Placement> pose=new[]{new Placement("square",2,2,0,mask,"MATERIAL",false)};
using var controller=new GlobalArrangeController();
var request=controller.Begin(problem,pose,"same");var progress=request.Session.Advance(500,8);controller.Complete(request,problem,progress.Result.Placements);pose=progress.Result.Placements;
Check(request.Restarted&&request.NodeBudget==250000,"legacy API starts V1 with original initial budget");
request=controller.Begin(problem,pose,"same",true);Check(request.Restarted&&request.NodeBudget==250000,"mode-only change starts new V7 frontier");
progress=request.Session.Advance(500,8);controller.Complete(request,problem,progress.Result.Placements);pose=progress.Result.Placements;
request=controller.Begin(problem,pose,"same",true);Check(!request.Restarted&&request.NodeBudget==25000&&request.SolutionBatch==64,"same V7 mode preserves original continuation budgets");
progress=request.Session.Advance(500,8);controller.Complete(request,problem,progress.Result.Placements);pose=progress.Result.Placements;
request=controller.Begin(problem,pose,"same");Check(request.Restarted,"legacy API switches back to V1 rather than resuming V7");
progress=request.Session.Advance(500,8);controller.Complete(request,problem,progress.Result.Placements);
mod.OnDisable();
Console.WriteLine("DEFAULT_VISUAL_ROUTING PASS checks="+checks+" off=V1 on=V7-perf11 commonEntry=True configuredHotkey=True preserveAndUndo=True modeSwitchRestart=True legacyApi=True privateKeys=False frameProbe=False UnityGameLaunched=False exit=0");
