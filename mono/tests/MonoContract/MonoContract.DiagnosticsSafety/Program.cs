using Il2Cpp;
using MelonLoader;
using SmartInventoryArrange;
using SmartInventoryArrange.Core;
using Newtonsoft.Json.Linq;
using System.Reflection;
using System.Text;

int checks=0;var labels=new List<string>();
void Check(bool v,string label){checks++;labels.Add(label);if(!v)throw new Exception(label);}
var mod=new SmartArrangeMonoMod();mod.Init(new());mod.OnEnable();
var config=ModHelper.GetConfig(MonoDiagnostics.ModId);
void Set(string key,bool v)=>((ConfigEntry<bool>)config.Entries[key]).Set(v);
GameGridInventory Inventory(){var i=new GameGridInventory();i.Add(new GameItem{identifier="probe",Name="测试 item",modifiedShape=GridShape.Rect(1,2,8,5)});return i;}
void Run(GameGridInventory i,bool preserve=false){SmartArrangeMod.Run(i,preserve);MelonCoroutines.Drain();}
int initialReads=ModHelper.DataReads,initialExists=ModHelper.DataExistsChecks;
void NoReads(){Check(ModHelper.DataReads==initialReads&&ModHelper.DataExistsChecks==initialExists,"arrangement performs no reads/existence checks after settings initialization");}
Check(!MonoDiagnostics.DetailedEnabled&&!MonoDiagnostics.TimingsEnabled,"both troubleshooting options default false");
Check(ArrangeTiming.Begin()==null,"disabled profiling allocates no measurement object");
const string legacy="smart_inventory_arrange/SmartInventoryArrange-Snapshot.log";
ModHelper.Data[legacy]=new string('x',10*1024*1024);
ModHelper.Data["smart_inventory_arrange/Inputs/old.json"]="untouched";
int writes=ModHelper.DataWrites;
var tx=InventoryTransaction.Capture(Inventory());int names=GameItem.DisplayNameReads;
Check(!tx.DetailedEnabled,"transaction captures disabled export policy");
Check(tx.WriteDiagnosticSnapshot()==""&&tx.WriteExactInput()=="","disabled writers return before serializing");
tx.WriteResultSnapshot(tx.OriginalPlacements,"test");
Check(GameItem.DisplayNameReads==names,"disabled writers do not read diagnostic display names");
Check(typeof(InventoryTransaction).GetField("_diagnostics",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(tx)==null,"diagnostic DTOs not constructed");
var inv=Inventory();Run(inv);Check(ArrangeFeedback.CurrentNotice!.Outcome==ArrangeOutcome.Applied&&inv.Validations==1,"default controller still applies");
Run(inv);Check(ArrangeFeedback.CurrentNotice!.Outcome==ArrangeOutcome.Unchanged,"default unchanged result still visible");
Run(new());Check(ArrangeFeedback.CurrentNotice!.Outcome==ArrangeOutcome.Empty,"default empty still visible");
Check(ModHelper.DataWrites==writes,"default real controller performs zero detailed IO");NoReads();

Set("DetailedDiagnostics",true);
tx=InventoryTransaction.Capture(Inventory());names=GameItem.DisplayNameReads;
Check(tx.DetailedEnabled&&typeof(InventoryTransaction).GetField("_diagnostics",BindingFlags.NonPublic|BindingFlags.Instance)!.GetValue(tx)==null,"enabled capture defers diagnostic DTO work");
string snapshot=tx.WriteDiagnosticSnapshot(),input=tx.WriteExactInput();tx.WriteResultSnapshot(tx.OriginalPlacements,"probe");
Check(GameItem.DisplayNameReads==names+1,"diagnostic names read once and cached across result export");
var exact=JObject.Parse(ModHelper.Data[MonoDiagnostics.ModId+"/"+input]);
Check((int)exact["schemaVersion"]! ==2&&(string)exact["version"]! =="3.17.47-mono.1","full exact input schema preserved");
Check(ModHelper.Data[MonoDiagnostics.ModId+"/"+snapshot].Contains((string)exact["diagnosticSessionId"]!),"input and log correlated by per-request session id");
Check(snapshot.StartsWith("Diagnostics/session-")&&input.StartsWith("Diagnostics/session-"),"only bounded diagnostic namespace written");NoReads();

for(int i=0;i<25;i++)
{
    tx=InventoryTransaction.Capture(Inventory(),i%2==0);tx.WriteDiagnosticSnapshot();tx.WriteExactInput();tx.WriteResultSnapshot(tx.OriginalPlacements,"rotation");
}
var generated=ModHelper.Data.Where(x=>x.Key.Contains("/Diagnostics/")).ToArray();
Check(generated.Length==DetailedExport.SlotCount*2,"many requests overwrite exactly eight pairs");
foreach(var f in generated)Check(f.Key.EndsWith(".json")?Encoding.UTF8.GetByteCount(f.Value)<=DetailedExport.MaxInputBytes:f.Value.Length<=DetailedExport.MaxLogChars,"bounded file "+f.Key);
Check(ModHelper.Data[legacy].Length==10*1024*1024&&ModHelper.Data["smart_inventory_arrange/Inputs/old.json"]=="untouched","legacy files never rewritten or deleted");
NoReads();
var export=new DetailedExport(0);export.WriteSnapshot(new string('中',DetailedExport.MaxLogChars*2));export.WriteResult(new string('文',DetailedExport.MaxLogChars*2)+"FINAL-RESULT");
var text=ModHelper.Data[MonoDiagnostics.ModId+"/"+export.LogPath];
Check(text.Length<=DetailedExport.MaxLogChars&&text.Contains("truncated")&&text.EndsWith("FINAL-RESULT"),"bounded text retains head and final result");
foreach(int cut in new[]{DetailedExport.MaxLogChars/3,DetailedExport.MaxLogChars,2*DetailedExport.MaxLogChars/3})
{
    string bounded=DetailedExport.Bound(new string('a',cut)+"😀"+new string('b',DetailedExport.MaxLogChars));
    new UTF8Encoding(false,true).GetBytes(bounded);Check(bounded.Length<=DetailedExport.MaxLogChars,"Unicode truncation has no split surrogate");
}
export.WriteInput("{\"old\":true}");export.WriteInput(new string('中',DetailedExport.MaxInputBytes));
var omitted=JObject.Parse(ModHelper.Data[MonoDiagnostics.ModId+"/"+export.InputPath]);
Check((bool)omitted["diagnosticInputOmitted"]!&&omitted["old"]==null&&(string)omitted["sessionId"]! ==export.SessionId,"oversized input replaces stale JSON with valid explicit marker");

// Actual controller: disk errors before/after solving never turn success into rollback.
NoReads();mod.Init(new());initialReads=ModHelper.DataReads;initialExists=ModHelper.DataExistsChecks;
int warnings=MelonLogger.Lines.Count(x=>x.Contains("Detailed export skipped"));
ModHelper.BeforeWrite=(_,_)=>throw new IOException("simulated full disk");
inv=Inventory();Run(inv);
Check(inv.Validations==1&&ArrangeFeedback.CurrentNotice!.Outcome==ArrangeOutcome.Applied&&!SmartArrangeMod.Busy,"all export IO errors leave completed layout applied");
Run(inv);Check(ArrangeFeedback.CurrentNotice!.Outcome==ArrangeOutcome.Unchanged,"IO error does not change unchanged outcome");
Check(MelonLogger.Lines.Count(x=>x.Contains("Detailed export skipped"))==warnings+1,"export failure warning throttled once per initialization");
inv=Inventory();inv.RejectSlot=true;Run(inv);
Check(ArrangeFeedback.CurrentNotice!.Outcome==ArrangeOutcome.Failed&&inv.childItems[0].modifiedShape.minX==8,"export errors cannot mask genuine slot rejection and rollback");
ModHelper.BeforeWrite=(p,t)=>{if(t.Contains("Smart Arrange Result"))throw new IOException("result-only write failure");};
inv=Inventory();Run(inv);Check(inv.Validations==1&&ArrangeFeedback.CurrentNotice!.Outcome==ArrangeOutcome.Applied,"post-commit export failure does not restore old layout");
ModHelper.BeforeWrite=null;

// Real transaction rejection and cancellation still fail closed when detailed mode is on.
inv=Inventory();inv.RejectSlot=true;Run(inv);
Check(ArrangeFeedback.CurrentNotice!.Outcome==ArrangeOutcome.Failed&&inv.childItems[0].modifiedShape.minX==8,"genuine slot rejection still restores old layout");
inv=Inventory();SmartArrangeMod.Run(inv);MelonCoroutines.Jobs.Single().MoveNext();inv.childItems[0].modifiedShape.minX=7;MelonCoroutines.Drain();
Check(ArrangeFeedback.CurrentNotice!.Outcome==ArrangeOutcome.InventoryChanged&&inv.Validations==0,"snapshot guard remains effective with diagnostics enabled");
inv=Inventory();SmartArrangeMod.Run(inv);SmartArrangeMod.Lifecycle.Invalidate();MelonCoroutines.Drain();
Check(ArrangeFeedback.CurrentNotice!.Outcome==ArrangeOutcome.Cancelled&&inv.Validations==0,"lifecycle cancellation remains effective");

Set("DetailedDiagnostics",false);writes=ModHelper.DataWrites;
inv=Inventory();SmartArrangeMod.Run(inv);Set("DetailedDiagnostics",true);MelonCoroutines.Drain();
Check(ModHelper.DataWrites==writes,"toggle during request cannot turn disabled transaction into partial exports");
inv=Inventory();SmartArrangeMod.Run(inv);Set("DetailedDiagnostics",false);MelonCoroutines.Drain();
Check(ModHelper.DataWrites>writes,"enabled request completes its captured export policy");

Set("MeasureArrangeTimings",true);int logStart=MelonLogger.Lines.Count;
Run(Inventory());
var timingLines=MelonLogger.Lines.Skip(logStart).Where(x=>x.Contains("Smart arrange timings:")).ToArray();
Check(timingLines.Length==1&&new[]{"capture=","solve=","export=0.000ms","commit=","outcome=Applied","background wall-time"}.All(s=>timingLines[0].Contains(s)),"opt-in timing reports four phases once, zero export cost when off");
Set("MeasureArrangeTimings",false);logStart=MelonLogger.Lines.Count;Run(Inventory());
Check(!MelonLogger.Lines.Skip(logStart).Any(x=>x.Contains("Smart arrange timings:")),"disabled timing emits no measurement history");
foreach(bool detailed in new[]{false,true})foreach(bool preserve in new[]{false,true})
{
    Set("DetailedDiagnostics",detailed);
    inv=Inventory();var fixedContainer=new GameItem{identifier="powerblock",Name="energy",modifiedShape=GridShape.Rect(1,1,5,3)};inv.Add(fixedContainer);
    Run(inv,preserve);
    Check(ArrangeFeedback.CurrentNotice!.Outcome is ArrangeOutcome.Applied or ArrangeOutcome.Unchanged,"normal/preserve still completes with either diagnostic mode");
    Check(inv.childItems.Count==2&&(!preserve||(fixedContainer.modifiedShape.minX==5&&fixedContainer.modifiedShape.minY==3)),"preserve mode retains energy-array original slot, diagnostics independent");
}
NoReads();Set("DetailedDiagnostics",true);config.Entries.Clear();mod.Init(new());initialReads=ModHelper.DataReads;initialExists=ModHelper.DataExistsChecks;
Check(MonoDiagnostics.DetailedEnabled&&!MonoDiagnostics.TimingsEnabled,"native config values persist without F6 diagnostic page");
NoReads();mod.OnDisable();
var dir=args.Length>0?args[0]:".";Directory.CreateDirectory(dir);File.WriteAllLines(Path.Combine(dir,"diagnostic-checks.txt"),labels);
Console.WriteLine($"DIAGNOSTICS_SAFETY checks={checks}/{checks} defaultZeroIO=True lazyDTO=True boundedSlots=8 legacyUntouched=True ioFailureIsolated=True realRollbackRetained=True optionalPhases=True syntheticOnly=True exit=0");
