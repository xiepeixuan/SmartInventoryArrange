using SmartInventoryArrange;
using SmartInventoryArrange.Core;
using Il2Cpp;
using System.Text.Json;
using MelonLoader;
int checks=0;void Check(bool v,string n){checks++;if(!v)throw new Exception(n);}
NativeIdentity.Initialize();MonoLog.Logger=new ModLog();
GameItem Box(string id,int amount,int uid=1,bool visible=false,bool stack=false)
{
 string content=id=="water_test_container"?"water_test_strip":id=="nutrient_tablet_container"?"nutrient_tablet":"water_tablet";
 var grid=new GameGridInventory(20,2);var window=new PixelWindow{childElement=grid,Visible=visible};
 var item=new GameItem{identifier=id,Name="Same box",uniqueId=uid,contentWindow=window,modifiedShape=GridShape.Rect(1,2),itemTypes=new(){"WATER_PURIFICATION_SUPPLY"}};grid.Owner=item;
 if(stack&&amount>0)grid.Add(new GameItem{identifier=content,unitCount=amount,uniqueId=1000+uid});
 else for(int k=0;k<amount;k++)grid.Add(new GameItem{identifier=content,uniqueId=uid*100+k});
 return item;
}
#if !BASELINE
GameGridInventory Inside(GameItem i)=>(GameGridInventory)i.contentWindow!.childElement!;
string State(GameItem i)=>JsonSerializer.Serialize(new {i.identifier,i.uniqueId,i.unitCount,tags=i.state.dict,pose=UndoInventory.Geometry(i.modifiedShape),contents=Inside(i).childItems.Select(c=>new{c.identifier,c.uniqueId,c.unitCount,tags=c.state.dict,pose=UndoInventory.Geometry(c.modifiedShape)}).ToArray()});
#endif
var ids=new[]{"water_tablet_container","water_test_container","nutrient_tablet_container"};
#if BASELINE
foreach(string id in ids)
{
 var full=Box(id,9);var empty=Box(id,0,2);
 Check(InstanceOrderNative.Read(full,"f").RemainingUses==null,"baseline full contents unread");
 Check(InstanceOrderNative.Read(empty,"e").RemainingUses==null,"baseline empty contents unread");
 var a=new InstanceOrderInfo("a",id,"box"){RemainingUses=0};var b=new InstanceOrderInfo("b",id,"box"){RemainingUses=9};
 Check(InstanceOrder.Compare(a,b)<0,"baseline falls back stable identity rather than contents");
}
Console.WriteLine($"SUPPLY_BOX_BASELINE PASS checks={checks}/{checks} contentCountUnread=True exit=0");
#else
SettingsRuntime.Initialize(new ModConfig("supply_box_fixture"));
Directory.CreateDirectory(args[0]);var examples=new List<object>();
foreach(string id in ids)
{
 int max=id=="water_test_container"?10:9;
 foreach(bool visible in new[]{false,true})foreach(bool stack in new[]{false,true})foreach(int amount in new[]{0,1,3,max})
 {
  var item=Box(id,amount,visible:visible,stack:stack);var before=State(item);var info=InstanceOrderNative.Read(item,"box");
  Check(info.RemainingUses==amount,"actual inner quantity "+id);
  Check(State(item)==before,"read never moves, mutates tags or changes contents");
  Check(item.contentWindow!.Visible==visible,"closed box never opens");
 }
 var inv=new GameGridInventory(12,5);var amounts=new[]{0,max,3,1,max,7};
 for(int k=0;k<amounts.Length;k++){var box=Box(id,amounts[k],k+1);box.CustomDisplayName=k%2==0?"AAA":"ZZZ";box.modifiedShape=GridShape.Rect(1,2,k+3,2);inv.Add(box);}
 var original=inv.childItems.ToDictionary(i=>i,i=>UndoInventory.Geometry(i.modifiedShape));
 var contents=inv.childItems.ToDictionary(i=>i,i=>Inside(i).childItems.Select(c=>c).ToArray());
 foreach(bool defaultOrientation in new[]{false,true})foreach(bool keep in new[]{false,true})
 {
  SettingsRuntime.SetDefaultOrientation(defaultOrientation);
  var tx=InventoryTransaction.Capture(inv,keep);tx.PrepareManaged();var raw=new Native34Solver{NodeLimit=5000}.Solve(tx.Problem,tx.OriginalPlacements);
  Check(raw.Complete&&!raw.UsedFallback,"complete layout with existing solver");
  var sorted=tx.OrderInstances(raw);Check(Native34Solver.ValidateLayout(tx.Problem,sorted.Placements),"unchanged full layout validator passes");
  string Slots(IReadOnlyList<Placement> ps)=>string.Join(";",ps.OrderBy(p=>p.Y).ThenBy(p=>p.X).Select(p=>$"{p.X},{p.Y}:{p.Mask.Signature}:{p.GameOrientation}"));
  Check(Slots(raw.Placements)==Slots(sorted.Placements),"only identities permuted; geometry and orientations unchanged");
  var beforeUndo=UndoInventory.Capture(inv);tx.Apply(sorted.Placements);
  var ordered=inv.childItems.OrderBy(i=>i.modifiedShape.minY).ThenBy(i=>i.modifiedShape.minX).Select(i=>InstanceOrderNative.Read(i,"").RemainingUses!.Value).ToArray();
  Check(ordered.SequenceEqual(amounts.OrderByDescending(x=>x)),"full first, descending, empty last in row-major slots");
  if(!keep)examples.Add(new{id,defaultOrientation,input=amounts,output=ordered});
  foreach(var item in inv.childItems)Check(contents[item].SequenceEqual(Inside(item).childItems),"inner members remain in same box");
  var undo=UndoInventory.Finish(inv,beforeUndo);Check(undo!=null,"normal undo snapshot retained");
  undo!.AssertCurrent();_=undo.Precheck().ToArray();undo.Stage(true);undo.CheckSlots();undo.Refresh();undo.AssertResult(true);
  Check(inv.childItems.All(i=>UndoInventory.Geometry(i.modifiedShape)==original[i]),"actual undo restores each box original pose");
  foreach(var item in inv.childItems)Check(contents[item].SequenceEqual(Inside(item).childItems),"undo never unpacks box");
 }
 SettingsRuntime.SetDefaultOrientation(false);
 var spoof=Box(id,3);spoof.state.dict["CURRENT_USE_COUNT_INT"]=new(){valueInt=999};Check(InstanceOrderNative.Read(spoof,"").RemainingUses==3,"native contents override unrelated use-count tag");
 var overflow=Box(id,int.MaxValue,stack:true);Inside(overflow).Add(new GameItem{identifier=Inside(overflow).childItems[0].identifier,unitCount=1});Check(InstanceOrderNative.Read(overflow,"").RemainingUses==null,"overflow never becomes an empty or negative count");
 var changed=Box(id,3);var parent=new GameGridInventory(8,4);parent.Add(changed);var captured=InventoryTransaction.Capture(parent);
 Inside(changed).childItems.RemoveAt(0);bool rejected=false;try{captured.AssertSnapshotCurrent();}catch(InvalidOperationException){rejected=true;}
 Check(rejected&&parent.Validations==0,"contents count change rejects before any commit");
 var stackBox=Box(id,3,stack:true);var outer=new GameGridInventory(8,4);outer.Add(stackBox);var stackTx=InventoryTransaction.Capture(outer);Inside(stackBox).childItems[0].unitCount=4;rejected=false;try{stackTx.AssertSnapshotCurrent();}catch(InvalidOperationException){rejected=true;}
 Check(rejected,"stack count change guarded");
 var fail=Box(id,2);fail.modifiedShape=GridShape.Rect(1,2,4,2);var failInv=new GameGridInventory(8,4);failInv.Add(fail);var failTx=InventoryTransaction.Capture(failInv);var failRaw=new Native34Solver{NodeLimit=3000}.Solve(failTx.Problem,failTx.OriginalPlacements);var failPlan=failTx.OrderInstances(failRaw);string failState=State(fail);failInv.RejectSlot=true;rejected=false;try{failTx.Apply(failPlan.Placements);}catch(InvalidOperationException){rejected=true;}
 Check(rejected&&State(fail)==failState&&failTx.RollbackStatus=="restored-verified","native slot failure fully rolls back box and preserves contents");
 var pinned=Box(id,max);pinned.Pinned=true;pinned.modifiedShape=GridShape.Rect(1,2,5,1);var fixedInv=new GameGridInventory(10,4);fixedInv.Add(pinned);fixedInv.Add(Box(id,0,2));
 var fixedTx=InventoryTransaction.Capture(fixedInv);Check(fixedTx.FixedCount==1&&fixedTx.MovableCount==1,"native pin remains fixed regardless of amount");
 var config=new ModConfig("fixture");FixedRules.Initialize(config);FixedRules.SetItem(FixedRules.Items[id],true);
 fixedTx=InventoryTransaction.Capture(fixedInv,true);Check(fixedTx.MovableCount==0,"selected preserve rule never swapped by amount");FixedRules.Reset();
 foreach(string malformed in new[]{"window","inventory","wrong-id","negative","duplicate","multiple","nested"})
 {
  var item=Box(id,2);var inside=Inside(item);
  if(malformed=="window")item.contentWindow=null;
  if(malformed=="inventory")item.contentWindow!.childElement=null;
  if(malformed=="wrong-id")inside.childItems[0].identifier="unrelated";
  if(malformed=="negative")inside.childItems[0].unitCount=-1;
  if(malformed=="duplicate")inside.childItems.Add(inside.childItems[0]);
  if(malformed=="multiple")item.contentWindow!.CollectedRoots=new(){inside,new GameGridInventory(1,1)};
  if(malformed=="nested")item.contentWindow!.childElement=null;
  Check(InstanceOrderNative.Read(item,"").RemainingUses==null,"unknown malformed structure is not empty: "+malformed);
 }
}
var strips=Box("water_test_container",3);Inside(strips).childItems[0].state.dict["IS_SPENT"]=new(){valueEnabled=true};
Check(InstanceOrderNative.Read(strips,"").RemainingUses==2,"used strip not counted as usable");
var stripParent=new GameGridInventory(8,4);stripParent.Add(strips);var spentTx=InventoryTransaction.Capture(stripParent);Inside(strips).childItems[1].state.dict["IS_SPENT"]=new(){valueEnabled=true};bool spentRejected=false;try{spentTx.AssertSnapshotCurrent();}catch(InvalidOperationException){spentRejected=true;}Check(spentRejected,"spent status change invalidates quantity snapshot");
foreach(string id in new[]{"nutrifruit_seed_packet","beerCase","backpack_large","water_tablet_container_mod","fixture_box"})
{
 var item=Box(id,5);var old=ReleaseBaselineOrderNative.Read(item,"x");var now=InstanceOrderNative.Read(item,"x");
 Check(SmartInventoryArrange.Serialization.GameJson.Serialize(old)==SmartInventoryArrange.Serialization.GameJson.Serialize(now),"non-target native metadata byte-identical "+id);
}
var random=new Random(6171);var profiles=new[]{"name","food","water","chemical","uses","energy","condition","durability","wine"};
for(int k=0;k<1500;k++)
{
 string id="other_"+(k%11);InstanceOrderInfo Info(string uid)=>new(uid,id,"name_"+random.Next(3)){Profile=profiles[k%profiles.Length],RemainingUses=random.Next(10),RemainingEnergy=random.Next(100),Durability=random.Next(100),IsEmpty=random.Next(2)==0,QualityRank=random.Next(3),BrewingFruitQuality=random.Next(4),FreshnessRank=random.Next(4),EquipmentRank=random.Next(4),WineState=random.Next(3),AgeDays=random.Next(50)};
 var a=Info("a");var b=Info("b");Check(Math.Sign(InstanceOrder.Compare(a,b))==Math.Sign(ReleaseBaselineInstanceOrder.Compare(a,b)),"non-target comparator unchanged");
}
var tiedA=InstanceOrderNative.Read(Box(ids[0],3,1),"a");var tiedB=InstanceOrderNative.Read(Box(ids[0],3,2),"b");Check(InstanceOrder.Compare(tiedA,tiedB)==ReleaseBaselineInstanceOrder.Compare(tiedA,tiedB),"same quantity retains prior tie-break");
File.WriteAllText(Path.Combine(args[0],"examples.json"),JsonSerializer.Serialize(examples));
Console.WriteLine($"SUPPLY_BOX_ORDER PASS checks={checks}/{checks} exactIds=3 descending=True fullFirst=True emptyLast=True closedBoxes=True guarded=True undo=True rollback=True nonTargetsUnchanged=True exit=0");
#endif
