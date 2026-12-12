using Il2Cpp;
using SmartInventoryArrange;
using SmartInventoryArrange.Core;
using System.Reflection;
public static class TransferRecalculation {
 static int serial=100000;
 static GameItemElement Item(string id,int x=0,int y=0,int w=1,int h=1)=>new GameItemElement(){identifier=id,Name=id,uniqueId=++serial,modifiedShape=GridShape.Rect(w,h,x,y),itemTypes=new(){"MATERIAL"}};
 public static int Run(){
  NativeIdentity.Initialize();
  int passed=0;
  foreach(var mode in new[]{"counter","retail","hover","both","machine","machineNested","machinePart","machineParent","raw","counterRealPrice","box","boxNested","boxRealPrice","boxNestedGroup","boxGroupControl","table","plainNested"}){
   try { Go(mode);passed++;Console.WriteLine(mode+" PASS"); }
   catch(Exception e){ Console.WriteLine(mode+" FAIL "+e); }
  }
  Console.WriteLine($"TRANSFER_RECALC {passed}/17");
  return passed==17?0:1;
 }
 static void Go(string mode){
  bool route=mode.StartsWith("box")||mode=="table"||mode=="plainNested";
  bool group=mode.Contains("Group");
  bool machine=mode.StartsWith("machine");
  bool nested=mode is "boxNested" or "boxNestedGroup" or "boxRealPrice" or "machineParent";
  bool counter=(!machine&&!route&&mode!="raw")||mode=="machineNested";
  bool hovered=mode is not ("counter" or "retail" or "boxGroupControl" or "plainNested" or "raw");
  bool retail=mode is "retail" or "both";
  bool persistent=mode.Contains("RealPrice");
  var parent=new GameGridInventory(10,10){identifier=nested||mode=="machineNested"||mode=="machinePart"?"backInv":"ordinary"};
  var src=new GameGridInventory(6,4){identifier="source"};
  var dst=new GameGridInventory(4,2){identifier=counter&&mode!="machineNested"?"backInv":"target"};
  if(route&&mode!="table"||mode=="machineParent"){var box=Item("source_crate");parent.Add(box);src.Owner=box;}
  if(machine){var device=Item("device");parent.Add(device);dst.Owner=device;}
  var id=group?"coffee_bean":mode=="machinePart"?"gun_part":machine?"precision_tool":"laf_mashed_potato";
  var arr=Enumerable.Range(0,group?3:1).Select(i=>Item(id,i,0,route?1:2,route?1:2)).ToArray();
  foreach(var item in arr){
   src.Add(item);if(persistent)item.state.dict["BOUGHT_PRICE_TAG"]=new(){identifier="BOUGHT_PRICE_TAG",valueEnabled=true,valueInt=10};
   item.RecomputeFixture();
   if(hovered&&item==arr[0])item.InspectFixtureTag("BOUGHT_PRICE_TAG");
   if(ReferenceEquals(item.state,item.modifiedState)||ReferenceEquals(item.state.dict,item.modifiedState.dict)||
      item.state.dict.ContainsKey("BOUGHT_PRICE_TAG")!=persistent)throw new Exception("state aliased or mutated");
  }
  var sw=new OpenInventories.Target(src,"box");
  var q=arr.Select((it,k)=>new SmartInsertItem(it,src,1,1,UndoInventory.Geometry(it.modifiedShape),"\u0001insert:"+id+"\u001f"+it.uniqueId.ToString("D10")+":"+k.ToString("D4"),sw)).ToArray();
  var r=new SmartInsertRequest(new(dst,"target"),q,0,0,false,false,new InsertUndo());
  int writes=0,returns=0;
  dst.AfterAccept=i=>{writes++;if(retail)i.FixtureRetail(true);};
  dst.AfterExpel=i=>{if(retail)i.FixtureRetail(false);};
  src.AfterAccept=i=>returns++;
  PageRouteGesture? g=null;
   if(route){
    WindowsHandler.current=new();
    var owner=Item("warehouse");new GameGridInventory(4,3).Add(owner);
    var other=new GameGridInventory(4,2){Owner=owner};dst.Owner=owner;
    dst.Add(Item(id,3,1));
    var tabs=new MachineryTabs{selected=0};tabs.Tabs.Add(other);tabs.Tabs.Add(dst);
    var row=new MachineryPanelRow();row.Panels["storage"]=new MachineryPanel("storage",tabs);
    var win=new PixelWindow{Visible=false,childElement=row};owner.children.Add(win);owner.contentWindow=win;
    r=r with{ClosedScope=ClosedInsertScope.Capture(owner)??throw new Exception("scope unbound")};
    g=(PageRouteGesture)Activator.CreateInstance(typeof(PageRouteGesture),BindingFlags.NonPublic|BindingFlags.Instance,null,new object[]{r,PageRouteTiming.Start(),group},null)!;
    foreach(var i in arr)g.Intercepted.Add(i);
    var c=new ClosedInsertOperation(g.Request);
    foreach(var step in c.RunByContents(x=>x,()=>{},()=>true,_=>{},_=>{})){}
    if(!c.Success||g.RollbackUnsafe||g.AcceptedUnits!=arr.Length)throw new Exception("route receipt");
   }else{
    dst.Add(Item("bar",1,0,2,1));dst.Add(Item("bar",1,1,2,1));
    var snaps=new[]{new InsertInventorySnapshot(src),new InsertInventorySnapshot(dst)};
    foreach(var s in snaps)foreach(var v in s.Capture()){}
    InventoryTransaction.LightInsertPage light=null!;
    foreach(var v in InventoryTransaction.LightInsertPage.Steps(dst,false,l=>light=l)){}
    var model=InventoryTransaction.CaptureInsertGeometryModel(arr[0],q[0].Id,false);
    var plan=InsertPlanner.Plan(light.Problem,light.Originals,new[]{model},()=>false);
    if(!plan.Complete||plan.LocalMoves==0)throw new Exception("no local plan");
    var tx=new SmartInsertTransaction(light,r,snaps);
    tx.Commit(plan,()=>true);
   }
  if(writes!=arr.Length||returns!=0||arr.Any(i=>i.parentInventory!=dst||i.unitCount!=1||src.childItems.Contains(i)||
     dst.childItems.Count(t=>ReferenceEquals(i,t))!=1||i.modifiedState.dict.ContainsKey("BOUGHT_PRICE_TAG")!=persistent||
     i.itemFeatures.Count!=(retail?1:0)))throw new Exception("membership, quantity or callback");
 }
}
