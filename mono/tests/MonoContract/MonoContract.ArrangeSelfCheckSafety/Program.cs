using System.Globalization;
using Il2Cpp;
using MelonLoader;
using SmartInventoryArrange;
using UnityEngine;
using UnityEngine.EventSystems;

static void Check(bool condition,string reason)
{if(!condition)throw new InvalidOperationException(reason);}
var mod=new SmartArrangeMonoMod();mod.Init(new());mod.OnEnable();
SettingsRuntime.SetDefaultOrientation(true);
WindowsHandler.current=new();EventSystem.current=new();
var grid=new GameGridInventory(16,30);
for(int i=0;i<105;i++)
    grid.Add(new GameItem{identifier="unit",Name="Read-only fixture",uniqueId=i+1,modifiedShape=GridShape.Rect(1,1,i%15,4+i/15)});
grid.Add(new GameItem{identifier="gun",Name="Read-only fixture gun",uniqueId=199,itemTypes=new(){"FIREARM"},
    modifiedShape=new(){BaseWidth=4,BaseHeight=2,DefaultCells=new[]{(0,0),(1,0),(2,0),(0,1)},minX=2,minY=22,orientation=0}});
var window=new PixelWindow{Visible=true,childElement=grid,titleString="Read-only fixture"};
window.handler.window=window;grid.handler.parent=window.handler;grid.handler.gameObject.parent=window.handler.gameObject;
WindowsHandler.current.visibleWindows.Add(window);
EventSystem.current.Hits.Add(new(){gameObject=grid.handler.gameObject});
string Pose()=>string.Join(";",grid.childItems.Select(i=>$"{i.uniqueId}/{i.modifiedShape.minX}/{i.modifiedShape.minY}/{i.modifiedShape.orientation}/{i.modifiedShape.flipped}/{i.unitCount}"));
string before=Pose();var initialFiles=ModHelper.Data.Keys.ToHashSet(StringComparer.Ordinal);

var a=new CaptureFrameBudget();
for(int i=0;i<3;i++)Check(!a.BeginFrame(41,false,false),"old arm still has three idle frames");
Check(a.BeginFrame(41,false,false)&&a.BudgetMs==1,"old arm 4th frame");
a.EndFrame();
var b=new CaptureFrameBudget(16);
for(int k=0;k<27;k++)
{
    Check(b.BeginFrame(24,false,true),"new arm has no scroll or slow-frame skip");
    double expected=k<8?4:k<17?2:1;
    Check(b.BudgetMs==expected,"new 4→2→1 budget");
    b.EndFrame();
}
Check(!b.BeginFrame(24,true,false),"real drag still pauses");
var lackingBaseline=new CaptureFrameBudget(0);
for(int i=0;i<18;i++){Check(lackingBaseline.BeginFrame(100,false,false)&&lackingBaseline.BudgetMs==4,"no invented baseline");lackingBaseline.EndFrame();}

void Trigger()
{
    var gui=SettingsRuntime.Gui!;
    Input.Frame(KeyCode.LeftControl,KeyCode.LeftAlt,KeyCode.LeftShift,KeyCode.F9);
    gui.Update();Input.Frame();
}
void Drain()
{
    int count=0;
    foreach(var job in MelonCoroutines.Jobs.ToArray())
        while(job.MoveNext())
        {
            Time.frameCount++;Time.unscaledDeltaTime=1f/24;
            Check(++count<=2000,"self-check finishes");
        }
    MelonCoroutines.Jobs.Clear();
}
Trigger();
Check(ArrangeSelfCheck.Running&&SmartArrangeMod.Busy,"one action schedules read-only diagnostic and interlocks normal sort");
Drain();
Check(!ArrangeSelfCheck.Running&&!SmartArrangeMod.Busy,"completion releases busy");
Check(grid.Validations==0&&Pose()==before&&!ArrangeUndo.Start(grid),"no mutation, native Validate, or undo record");
var file=ModHelper.Data.Single(x=>x.Key.StartsWith(MonoDiagnostics.ModId+"/Timing/selfcheck-",StringComparison.Ordinal));
var rows=file.Value.TrimEnd().Split('\n');
Check(rows.Length==5&&!file.Key.Contains("-partial"),"one trace with the four successful trials");
string[] header=rows[0].Split(',');
var fields=rows.Skip(1).Select(s=>s.Split(',')).ToArray();
Check(fields.Select(x=>x[1]).SequenceEqual(new[]{"0","1","1","0"}),"ABBA counterbalance");
foreach(var row in fields)
{
    Check(row.Length==header.Length&&row.All(x=>double.TryParse(x,NumberStyles.Float,CultureInfo.InvariantCulture,out _)),"numeric only");
    Check(row[11]=="-1.000"&&row[^1]=="0","missing Unity CPU counter is explicit");
    Check(row[4]=="106"&&row[5]=="1"&&row[16]!="0.000"&&row[18]!="0","same board and completed frame data");
}
Check(ModHelper.Data.Keys.Count(k=>!initialFiles.Contains(k))==1&&!file.Value.Contains("fixture",StringComparison.OrdinalIgnoreCase),"no other inventories, positions, names, exports, or click rows");

Trigger();Check(ArrangeSelfCheck.Running,"can start again");
var interrupted=MelonCoroutines.Jobs.Single();
Check(interrupted.MoveNext(),"baseline starts");
window.Visible=false;Time.frameCount++;Drain();
Check(!ArrangeSelfCheck.Running&&Pose()==before&&ModHelper.Data.Keys.Count(k=>!initialFiles.Contains(k))==1,"closing window cancels without writes");
mod.OnDisable();
Console.WriteLine("SELF_CHECK PASS fourNumericRows=True order=ABBA preservesPose=True noSolverCommitExport=True closedCancels=True adaptive=4/2/1 noSlowSkips=True oldArmExact=True");
