using System.Reflection;
using Il2Cpp;
using MelonLoader;
using SmartInventoryArrange;
using SmartInventoryArrange.Core;

public static class LayeredInstanceOrderSafety
{
    public static int Run()
    {
        try
        {
            bool baseline=Environment.GetEnvironmentVariable("SIA_EXPECT_MISSING")=="1";
            int checks=0,misses=0,serial=100;
            void Check(bool ok,string label){checks++;if(!ok)throw new Exception(label);}
            var mod=new SmartArrangeMonoMod();mod.Init(new());mod.OnEnable();
            SettingsRuntime.SetDefaultOrientation(true);
            Liquid.Liquids=new(){new Liquid{currentPart="DUST_AMOUNT"}};
            var cache=(FinalLayoutCache)typeof(SmartArrangeMod).GetField("LayeredFinalResults",BindingFlags.Static|BindingFlags.NonPublic)!.GetValue(null)!;
            foreach(var size in new[]{(12,8,false),(20,16,false),(20,16,true)})
            {
                var (w,h,gun)=size;
                SmartArrangeMod.ClearLayeredFinalResults();ArrangeUndo.Clear();
                var inv=new GameGridInventory(w,h);
                inv.inventoryShape.Disabled.Add((w-1,h-1));
                GameItem Add(string id,string type,int k,int row,int width=1,int height=1)
                {
                    var item=new GameItem{identifier=id,Name=id,uniqueId=++serial,itemTypes=new(){type},modifiedShape=GridShape.Rect(width,height,3+k,row)};
                    inv.Add(item);return item;
                }
                GameItem[] Group(string id,string type,int row)=>Enumerable.Range(0,3).Select(k=>Add(id,type,k,row)).ToArray();
                var battery=Group("test_same_cell","ENERGY_CELL",3);
                var dust=Group("dream_dust","MEDICAL",4);
                var wine=Group("wine_bottle","ALCOHOL",5);
                void Tag(GameItem item,string key,int value)=>item.state.dict[key]=new TagState{identifier=key,valueInt=value};
                int[] amounts={20,80,50};
                for(int i=0;i<3;i++)
                {
                    Tag(battery[i],"power_source_item_energy",amounts[i]);
                    Tag(dust[i],"CHEM_ITEM_TAG",1);Tag(dust[i],"CHEMICAL_PRODUCT_TAG",1);Tag(dust[i],"DUST_AMOUNT",amounts[i]);
                    Tag(wine[i],"WINE_CONTAINER_STATE",2);Tag(wine[i],"AGE_INT",amounts[i]);
                }
                if(gun)Add("handmade_pistol","FIREARM",5,0,2,3);
                string Snapshot()=>string.Join("|",inv.childItems.Select(i=>i.uniqueId+":"+UndoInventory.Geometry(i.modifiedShape)));
                string Geometry(IEnumerable<string> entries)=>string.Join("|",entries.OrderBy(x=>x,StringComparer.Ordinal));
                string Key(string id,int x,int y,int orientation,string cells)=>$"{id}:{x},{y},{orientation}:{cells}";
                string ActualLayout()=>Geometry(inv.childItems.Select(i=>
                {
                    var shape=i.modifiedShape;
                    return Key(i.identifier,shape.minX,shape.minY,shape.orientation,
                        string.Join(";",shape.Cells.OrderBy(c=>c.Y).ThenBy(c=>c.X).Select(c=>$"{c.X},{c.Y}")));
                }));
                string ValueOrder(GameItem[] items,string tag)=>string.Join(",",items.OrderBy(i=>i.modifiedShape.minY).ThenBy(i=>i.modifiedShape.minX).Select(i=>i.state.dict[tag].valueInt));
                void Expect(GameItem[] items,string tag,string values)
                {
                    string actual=ValueOrder(items,tag);
                    Console.WriteLine($"ORDER grid={w}x{h} gun={gun} item={items[0].identifier} values={actual} expected={values}");
                    if(baseline){if(actual!=values)misses++;}
                    else Check(actual==values,"wrong state order: "+items[0].identifier);
                }
                void Sort(){SmartArrangeMod.Run(inv);MelonCoroutines.Drain();Check(!SmartArrangeMod.Busy,"worker released");}
                var before=Snapshot();
                var tx=InventoryTransaction.Capture(inv);
                using var planOnly=new BlockSegmentArrangeController();
                var selected=planOnly.Arrange(tx.Problem,tx.OriginalPlacements,tx.SessionContext,true,routeGunsToCanonical63:true);
                Check(selected.Applicable,"layout is applicable");
                Check(w*h<=300||gun?selected.Path=="direct-31763":selected.Path!="direct-31763","intended search route: "+selected.Path);
                var types=tx.Problem.Items.ToDictionary(i=>i.StableId,i=>i.ItemId);
                var geometry=Geometry(selected.Placements.Select(q=>Key(types[q.StableId],q.X,q.Y,q.GameOrientation,
                    string.Join(";",q.Mask.Cells.OrderBy(c=>c.Y).ThenBy(c=>c.X).Select(c=>$"{c.X},{c.Y}")))));
                Sort();
                Check(ActualLayout()==geometry,"unchanged grid cells, type and orientation");
                Expect(battery,"power_source_item_energy","80,50,20");Expect(dust,"DUST_AMOUNT","80,50,20");Expect(wine,"AGE_INT","80,50,20");
                Check(inv.ShapeChecks>0&&inv.SlotChecks>0,"native transaction checks still run");
                string sorted=Snapshot();int validated=inv.Validations;
                Sort();
                Check(Snapshot()==sorted&&inv.Validations==validated,"second sort neither moves nor recommits");
                Check(ArrangeUndo.Start(inv),"undo record exists");MelonCoroutines.Drain();
                Check(Snapshot()==before,"undo restores every original instance pose");
                Tag(battery[0],"power_source_item_energy",99);Tag(battery[1],"power_source_item_energy",1);
                var updated=InventoryTransaction.Capture(inv);
                using var sameCache=new BlockSegmentArrangeController(cache);
                var cached=sameCache.Arrange(updated.Problem,updated.OriginalPlacements,updated.SessionContext,true,routeGunsToCanonical63:true);
                Check(cached.ResultCacheHit,"actual controller layout cache lookup hit after charge changed");
                Console.WriteLine($"CACHE_HIT grid={w}x{h} gun={gun} path={cached.Path}");
                Sort();Expect(battery,"power_source_item_energy","99,50,1");
                Check(ActualLayout()==geometry,"cached geometry/type/orientation unchanged after charge update");
                Check(ArrangeUndo.Start(inv),"cache-hit undo record exists");MelonCoroutines.Drain();
                Check(Snapshot()==before&&battery[0].state.dict["power_source_item_energy"].valueInt==99,"cache-hit undo restores poses, not charges");
            }
            if(!baseline)
            {
                var inv=new GameGridInventory(12,8);
                var items=Enumerable.Range(0,4).Select(i=>new GameItem
                {
                    identifier="battery_pose_guard",Name="battery_pose_guard",uniqueId=++serial,itemTypes=new(){"ENERGY_CELL"},
                    modifiedShape=new GridShapeBuilder(GridShape.Rect(1,1,i,0)).SetFlipped(i==2).Build(),
                    Pinned=i==3
                }).ToArray();
                int[] energy={5,15,90,100};
                for(int i=0;i<items.Length;i++)
                {
                    items[i].state.dict["power_source_item_energy"]=new TagState{valueInt=energy[i]};
                    inv.Add(items[i]);
                }
                var tx=InventoryTransaction.Capture(inv);
                var result=new LayoutResult(true,tx.OriginalPlacements,default,false,false,TimeSpan.Zero,0,0);
                var ranked=tx.OrderLayeredInstances(result);
                Check(!Native34Solver.SameLayout(result.Placements,ranked.Placements),"identity-only swap is not unchanged");
                Check(ranked.Placements.Single(p=>p.X==2).StableId==result.Placements.Single(p=>p.X==2).StableId,"mirrored candidate is not substituted");
                var mask=new ShapeMask(new[]{new Cell(0,0)});
                var facing=new[]{new Orientation(0,mask,false),new Orientation(2,mask,false)};
                var witness=new LayoutProblem{Width=2,Height=1,Usable=new[,]{{true},{true}},Items=new[]{
                    new LayoutItem{StableId="left",ItemId="cell",Orientations=facing},
                    new LayoutItem{StableId="right",ItemId="cell",Orientations=facing}}};
                var mixed=new[]{new Placement("left",0,0,0,mask,"~unknown",false),new Placement("right",1,0,2,mask,"~unknown",false)};
                var order=new[]{new InstanceOrderInfo("left","cell","cell",RemainingEnergy:5){Profile="energy"},
                    new InstanceOrderInfo("right","cell","cell",RemainingEnergy:15){Profile="energy"}};
                var flips=new Dictionary<string,bool>{{"left",false},{"right",false}};
                Check(Native34Solver.ValidateLayout(witness,mixed),"orientation witness is legal");
                Check(ReferenceEquals(mixed,InstanceOrder.ApplyPreservingPose(witness,mixed,order,flips)),"distinct selected orientations never swap");
                string fixedBefore=UndoInventory.Geometry(items[3].modifiedShape);
                tx.Apply(ranked.Placements);
                Check(items[0].modifiedShape.minX==1&&items[1].modifiedShape.minX==0,"same pose identities can swap on unchanged footprint");
                Check(UndoInventory.Geometry(items[3].modifiedShape)==fixedBefore&&items[2].modifiedShape.flipped,"fixed and flipped states unchanged");
                ArrangeUndo.Remember(tx.CreateUndo());
                Check(ArrangeUndo.Start(inv),"identity-only swap gets undo record");MelonCoroutines.Drain();
                Check(items.Select(i=>i.modifiedShape.minX).SequenceEqual(new[]{0,1,2,3}),"undo restores identity-only swap");

                SmartArrangeMod.ClearLayeredFinalResults();ArrangeUndo.Clear();
                var blocked=new GameGridInventory(12,8);
                for(int i=0;i<3;i++)
                {
                    var cell=new GameItem{identifier="test_guarded_cell",Name="test_guarded_cell",uniqueId=++serial,itemTypes=new(){"ENERGY_CELL"},modifiedShape=GridShape.Rect(1,1,i+4,3)};
                    cell.state.dict["power_source_item_energy"]=new TagState{valueInt=i};blocked.Add(cell);
                }
                string BlockedPose()=>string.Join("|",blocked.childItems.Select(i=>UndoInventory.Geometry(i.modifiedShape)));
                string original=BlockedPose();blocked.RejectSlot=true;
                SmartArrangeMod.Run(blocked);MelonCoroutines.Drain();
                Check(BlockedPose()==original&&!ArrangeUndo.Start(blocked)&&blocked.SlotChecks>0,"rejected native slot rolls back every item and creates no undo entry");
                Console.WriteLine("POSE_GUARDS PASS exact orientation, fixed item, flip, identity-only undo, native rejection");
            }
            mod.OnDisable();
            Check(!baseline||misses>0,"baseline regression must reproduce");
            Console.WriteLine($"LAYERED_INSTANCE_ORDER {(baseline?"BASELINE_REPRODUCED":"PASS")} checks={checks} stateOrderMismatches={misses} UnityGameLaunched=False");
            return 0;
        }
        catch(Exception e){Console.WriteLine(e);foreach(var line in MelonLogger.Lines.TakeLast(28))Console.WriteLine(line);return 1;}
    }
}
