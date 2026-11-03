using SmartInventoryArrange;
using SmartInventoryArrange.Core;
using Il2Cpp;
using MelonLoader;
#if BASELINE
bool baseline=true;
#else
bool baseline=false;
#endif
int checks=0;void Check(bool yes,string name){checks++;if(!yes)throw new Exception(name);}
void Reject(Action action,string name){bool rejected=false;try{action();}catch(InvalidOperationException){rejected=true;}Check(rejected,name);}
NativeIdentity.Initialize();MonoLog.Logger=new ModLog();SmartArrangeMod.KeepContainers=new ConfigEntry<bool>(true);SmartArrangeMod.Lifecycle.Enable();
GameItem Cell(string category,int charge=50,string name="not a battery",int x=8,int y=4,int orientation=1){var item=new GameItem{identifier="test_cell",Name=name,uniqueId=0,itemTypes=new(){category},modifiedShape=GridShape.Rect(2,1,x,y,orientation)};item.state.dict["power_source_item_energy"]=new(){identifier="power_source_item_energy",valueInt=charge};return item;}
string Pose(GameItem i)=>$"{i.modifiedShape.minX},{i.modifiedShape.minY},{i.modifiedShape.orientation}:"+string.Join(";",i.modifiedShape.Cells);
LayoutResult Solve(InventoryTransaction tx){tx.PrepareManaged();using var search=new GlobalArrangeController();var request=search.Begin(tx.Problem,tx.OriginalPlacements,tx.SessionContext);return tx.OrderInstances(request.Session.Advance(request.NodeBudget,request.SolutionBatch).Result);}
foreach(bool preserve in new[]{false,true})foreach(int charge in new[]{0,50,100})foreach(string category in new[]{"ENERGY_CELL","energy_cell","ENERGY_CELL_EXTRA","MATERIAL"})foreach(string name in new[]{"Energy battery","ordinary"}){
 var inv=new GameGridInventory(24,14);var cell=Cell(category,charge,name);inv.Add(cell);string pose=Pose(cell);var tx=InventoryTransaction.Capture(inv,preserve);bool fixedExpected=preserve&&!baseline&&category=="ENERGY_CELL";
 Check(tx.FixedCount==(fixedExpected?1:0)&&tx.MovableCount==(fixedExpected?0:1),"exact native category/mode predicate");Check(tx.PreservedContainerCount==(fixedExpected?1:0),"preserved count accurate");Check(Pose(cell)==pose&&cell.state.dict["power_source_item_energy"].valueInt==charge,"capture never changes pose/charge");
 tx.AssertSnapshotCurrent();Check(inv.Validations==0,"capture and validation never apply");
}
foreach(bool preserve in new[]{false,true}){
 var inv=new GameGridInventory(24,14);var first=Cell("ENERGY_CELL",0,x:8,y:4,orientation:1);var second=Cell("ENERGY_CELL",100,x:13,y:5,orientation:3);var fake=Cell("MATERIAL",0,"Energy battery",x:3,y:2);var array=new GameItem{identifier="powerblock",modifiedShape=GridShape.Rect(2,2,18,8,2)};inv.Add(first);inv.Add(second);inv.Add(fake);inv.Add(array);for(int k=0;k<6;k++)inv.Add(new GameItem{identifier="material",uniqueId=k+1,itemTypes=new(){"MATERIAL"},modifiedShape=GridShape.Rect(1,1,k,12)});
 string a=Pose(first),b=Pose(second),ar=Pose(array);var tx=InventoryTransaction.Capture(inv,preserve);var result=Solve(tx);Check(result.Complete&&!result.UsedFallback&&Native34Solver.ValidateLayout(tx.Problem,result.Placements),"legal full mixed layout");tx.Apply(result.Placements);
 if(preserve&&!baseline){Check(Pose(first)==a&&Pose(second)==b,"all same-id/zero-id cells preserve exact poses");Check(!inv.LastIgnored.Contains(first)&&!inv.LastIgnored.Contains(second),"cells are real collision obstacles");}
 else Check(inv.LastIgnored.Contains(first)&&inv.LastIgnored.Contains(second),"normal smart mode or legacy retains movable cells");
 Check(!preserve||Pose(array)==ar,"powerblock rule preserved");Check(inv.LastIgnored.Contains(fake),"energy-state tag or display name alone never fixes unrelated type");Check(first.state.dict["power_source_item_energy"].valueInt==0&&second.state.dict["power_source_item_energy"].valueInt==100,"charge remains exact after apply");tx.RestoreCapturedSnapshot();Check(Pose(first)==a&&Pose(second)==b,"full rollback restores all poses");
}
if(!baseline){
 foreach(bool fixedCorruption in new[]{false,true}){
  var inv=new GameGridInventory(24,14);var cell=Cell("ENERGY_CELL");inv.Add(cell);inv.Add(new GameItem{identifier="material",modifiedShape=GridShape.Rect(1,1,20,10)});string original=Pose(cell);var tx=InventoryTransaction.Capture(inv,true);var result=Solve(tx);
  if(fixedCorruption)inv.OnValidate=()=>{inv.OnValidate=null;cell.modifiedShape=GridShape.Rect(2,1,1,1);};else inv.RejectSlot=true;
  Reject(()=>tx.Apply(result.Placements),"slot failure or callback moving fixed cell rejected");Check(Pose(cell)==original&&tx.RollbackStatus=="restored-verified","failed apply restores exact battery pose");
 }
 foreach(string change in new[]{"category","charge","pose"}){
  var inv=new GameGridInventory(24,14);var cell=Cell("ENERGY_CELL");inv.Add(cell);var tx=InventoryTransaction.Capture(inv,true);
  if(change=="category")cell.itemTypes.Clear();if(change=="charge")cell.state.dict["power_source_item_energy"].valueInt=49;if(change=="pose")cell.modifiedShape.minX=7;
  Reject(()=>tx.AssertSnapshotCurrent(),"fresh guard rejects changed "+change);Check(inv.Validations==0,"guard rejection never applies");
 }
 foreach(bool config in new[]{false,true})foreach(bool preserve in new[]{false,true}){
  var inv=new GameGridInventory(24,14);var cell=Cell("ENERGY_CELL");inv.Add(cell);string original=Pose(cell);SmartArrangeMod.KeepContainers.Value=config;SmartArrangeMod.Run(inv,preserve);MelonCoroutines.Drain();
  Check(!SmartArrangeMod.Busy,"runner releases busy");if(config&&preserve)Check(Pose(cell)==original&&inv.Validations==0,"runner preserve config fixes every cell");else Check(inv.Validations==1,"ordinary or config-off path still arranges cells");
 }
}
Console.WriteLine($"ENERGY_CELL_SAFETY checks={checks}/{checks} baseline={baseline} exactCategory=True chargeIndependent=True sharedCaptureAndGuard=True rollbackVerified=True normalModeUnchanged=True syntheticOnly=True exit=0");
