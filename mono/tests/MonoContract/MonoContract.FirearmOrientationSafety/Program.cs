using Il2Cpp;
using MelonLoader;
using SmartInventoryArrange;
using SmartInventoryArrange.Core;
using System.Diagnostics;

// Linked production sources, game-shipped Mono VM, managed native API doubles.
// Synthetic gun-like masks, NOT a Unity scene or a player-inventory benchmark.
public static class FirearmOrientationChecks
{
    public static int Run()
    {
        try
        {
            int checks=0,serial=40000;
            void Check(bool yes,string label){checks++;if(!yes)throw new Exception(label);}
            void Reject(Action act,string label){bool bad=false;try{act();}catch(InvalidOperationException){bad=true;}Check(bad,label);}
            var mod=new SmartArrangeMonoMod();mod.Init(new());mod.OnEnable();
            bool baseline=Environment.GetEnvironmentVariable("SIA_FIREARM_BASELINE")=="1";
            var measurements=new List<object>();
            string[][] shapes={new[]{"#######","##.....","##....."},new[]{"####","#..."},new[]{"..######","..##....","........"}};
            GridShape Shape(string[] rows,int x,int y,int orientation=0,bool flip=false)=>new(){
                minX=x,minY=y,orientation=orientation,flipped=flip,BaseWidth=rows[0].Length,BaseHeight=rows.Length,
                DefaultCells=rows.SelectMany((row,yy)=>row.Select((ch,xx)=>(ch,xx,yy))).Where(c=>c.ch=='#').Select(c=>(c.xx,c.yy)).ToArray()};
            GameItem Item(string name,string[] mask,int x,int y,int orientation=0,bool flip=false,string type="FIREARM")
                =>new(){identifier=name,Name=name,uniqueId=++serial,itemTypes=new(){type},modifiedShape=Shape(mask,x,y,orientation,flip)};
            string Pose(GameGridInventory inv)=>string.Join("|",inv.childItems.Select(i=>i.uniqueId+":"+UndoInventory.Geometry(i.modifiedShape)));
            LayoutResult Solve(InventoryTransaction tx)=>new Native34Solver{NodeLimit=25000}.Solve(tx.Problem,tx.OriginalPlacements);
            int BoxOverlap(IReadOnlyList<Placement> q)=>q.SelectMany((a,k)=>q.Skip(k+1).Select(b=>(a,b))).Count(v=>
                Math.Max(v.a.X,v.b.X)<Math.Min(v.a.X+v.a.Mask.Width,v.b.X+v.b.Mask.Width)&&
                Math.Max(v.a.Y,v.b.Y)<Math.Min(v.a.Y+v.a.Mask.Height,v.b.Y+v.b.Mask.Height));
            int Envelope(IReadOnlyList<Placement> q)=>(q.Max(p=>p.X+p.Mask.Width)-q.Min(p=>p.X))*(q.Max(p=>p.Y+p.Mask.Height)-q.Min(p=>p.Y));

            // Same source fixture can demonstrate the old strict-0 result.
            SettingsRuntime.SetDefaultOrientation(true);
            foreach(var scene in new[]{(Name:"large-6",Mask:shapes[0],Count:6),(Name:"small-5",Mask:shapes[1],Count:5)})
            {
                var inv=new GameGridInventory(28,20);
                for(int n=0;n<scene.Count;n++)inv.Add(Item(scene.Name,scene.Mask,n%3*9,10+n/3*4));
                var tx=InventoryTransaction.Capture(inv);var r=Solve(tx);
                Check(r.Complete&&!r.UsedFallback&&Native34Solver.ValidateLayout(tx.Problem,r.Placements),"complete valid gun layout "+scene.Name);
                Check(tx.Problem.Items.All(i=>baseline?i.Orientations.All(o=>o.GameOrientation==0):i.Orientations.Count>1),"captured permission policy "+scene.Name);
                if(baseline)Check(r.Placements.All(p=>p.GameOrientation==0),"baseline strict same-facing gun result");
                else
                {
                    Check(r.Placements.All(p=>p.Mask.Height>p.Mask.Width),"guns reuse original portrait preference "+scene.Name);
                    Check(BoxOverlap(r.Placements)>0,"gun bounding rectangles interlock without mask collision "+scene.Name);
                    tx.Apply(r.Placements);Check(inv.ShapeChecks>0&&inv.SlotChecks>0,"native precheck and slot checks retained");
                }
                measurements.Add(new{kind="synthetic-layout",scene.Name,scene.Count,baseline,container="28x20",envelopeCells=Envelope(r.Placements),portrait=r.Placements.Count(p=>p.Mask.Height>p.Mask.Width),interlockPairs=BoxOverlap(r.Placements),key=Native34Solver.Key(r.Placements)});
            }
            if(baseline)
            {
                File.WriteAllText(Environment.GetEnvironmentVariable("SIA_MONO_TEST_OUTPUT")!,SmartInventoryArrange.Serialization.GameJson.Serialize(measurements));
                Console.WriteLine($"FIREARM_BASELINE checks={checks}/{checks} strictZero=True syntheticOnly=True exit=0");return 0;
            }
            // Every captured rotation and mirror keeps native semantics and padding.
            foreach(var mask in shapes)foreach(bool flip in new[]{false,true})foreach(int orientation in new[]{0,1,2,3})
            {
                var inv=new GameGridInventory(16,16);inv.inventoryShape.minX=11;inv.inventoryShape.minY=-7;
                var gun=Item("rotated-gun",mask,17,-2,orientation,flip);inv.Add(gun);
                var fixedItem=Item("fixed",new[]{"#"},25,7,type:"MATERIAL");fixedItem.Removable=false;inv.Add(fixedItem);
                string before=Pose(inv);var tx=InventoryTransaction.Capture(inv);var r=tx.OrderInstances(Solve(tx));
                Check(r.Complete&&!r.UsedFallback&&Native34Solver.ValidateLayout(tx.Problem,r.Placements),"rotated mirrored padded original accepted");
                tx.Apply(r.Placements);Check(gun.modifiedShape.flipped==flip,"rotation never changes native mirror");
                Check(fixedItem.modifiedShape.minX==25&&fixedItem.modifiedShape.minY==7,"fixed item never moves");
                ArrangeUndo.Remember(tx.CreateUndo());Check(ArrangeUndo.Start(inv),"undo accepts experimental rotation");MelonCoroutines.Drain();
                Check(Pose(inv)==before,"undo restores precise pre-sort pose even if policy would reject that pose");ArrangeUndo.Clear();
            }
            // Broad WEAPON, ammunition, name matches, unknowns, crates and batteries
            // are NOT firearm exceptions. No shape/name-based guessing.
            foreach(string type in new[]{"WEAPON","MELEE_WEAPON","AMMUNITION","MATERIAL","~unknown","ENERGY_CELL","SUPPLY_CRATE"})
            {
                var inv=new GameGridInventory(16,16);var item=Item("pistol-name-is-not-type",shapes[0],7,5,type:type);inv.Add(item);
                var tx=InventoryTransaction.Capture(inv);Check(tx.Problem.Items.Single().Orientations.Single().GameOrientation==0,"non-firearm remains strict default "+type);
                var old=tx.OriginalPlacements.Single();string before=Pose(inv);
                var turned=Shape(shapes[0],0,0,1);var normalized=new ShapeMask(turned.Cells.Select(c=>new Cell(c.X,c.Y)));
                Reject(()=>tx.Apply(new[]{old with{GameOrientation=1,Mask=normalized}}),"non-firearm nonzero rejected "+type);
                Check(Pose(inv)==before,"orientation rejection makes no mutation");
            }
            // Normal/experimental gun-only scenes have identical native options and
            // exact deterministic output: existing interlock search is reused.
            foreach(bool flip in new[]{false,true})
            {
                var inv=new GameGridInventory(28,20);
                for(int k=0;k<8;k++)inv.Add(Item(k<4?"large":"small",shapes[k<4?0:1],k%4*7,10+k/4*4,flip:flip));
                SettingsRuntime.SetDefaultOrientation(false);var off=InventoryTransaction.Capture(inv);var roff=Solve(off);
                SettingsRuntime.SetDefaultOrientation(true);var on=InventoryTransaction.Capture(inv);var ron=Solve(on);
                Check(Native34Solver.Key(roff.Placements)==Native34Solver.Key(ron.Placements),"gun-only exact original algorithm output flip="+flip);
                var mapping=on.Problem.Items.ToDictionary(i=>i.StableId);
                Check(ron.Placements.GroupBy(p=>mapping[p.StableId].ItemId).All(g=>BoxOverlap(g.ToArray())>0),"large and small each interlock within their shape family");
                Check(ron.Complete&&!ron.UsedFallback,"mixed-size complete result");
            }
            // Mode off remains unrestricted for non-firearms too.
            SettingsRuntime.SetDefaultOrientation(false);
            {
                var inv=new GameGridInventory(16,12);inv.Add(Item("ordinary",shapes[0],7,5,type:"MATERIAL"));var tx=InventoryTransaction.Capture(inv);
                Check(tx.Problem.Items.Single().Orientations.Count==4,"off keeps all original options for non-firearms");
            }
            SettingsRuntime.SetDefaultOrientation(true);
            // No default-facing layout for a non-firearm: keep the legal original.
            {
                var inv=new GameGridInventory(1,4);var item=Item("narrow",new[]{"####"},0,0,1,type:"MATERIAL");inv.Add(item);string before=Pose(inv);
                var tx=InventoryTransaction.Capture(inv);var r=Solve(tx);Check(r.UsedFallback&&Native34Solver.SameLayout(r.Placements,tx.OriginalPlacements),"no legal default layout keeps original");
                Reject(()=>tx.Apply(tx.OriginalPlacements),"old nondefault pose is rollback-only, not a fresh candidate exception");
                SmartArrangeMod.Run(inv);MelonCoroutines.Drain();Check(Pose(inv)==before&&!SmartArrangeMod.Busy,"controller leaves no-candidate inventory untouched");
            }
            // Current state/type and option changes must still invalidate capture.
            foreach(string mutation in new[]{"types","membership"})
            {
                var inv=new GameGridInventory(16,12);var gun=Item("changed",shapes[0],7,5);inv.Add(gun);var tx=InventoryTransaction.Capture(inv);var r=Solve(tx);string before=Pose(inv);
                if(mutation=="types")gun.itemTypes.Clear();if(mutation=="membership")inv.Add(Item("new",new[]{"#"},15,11,type:"MATERIAL"));
                Reject(()=>tx.Apply(r.Placements),"capture mutation rejected "+mutation);
                Check(UndoInventory.Geometry(gun.modifiedShape)==before.Split(':',2)[1],"rejected capture does not move gun");
                SettingsRuntime.SetDefaultOrientation(true);
            }
            {
                var inv=new GameGridInventory(16,12);inv.Add(Item("cancel",shapes[0],7,5));string before=Pose(inv);
                SmartArrangeMod.Run(inv);SettingsRuntime.SetDefaultOrientation(false);MelonCoroutines.Drain();
                Check(Pose(inv)==before&&!SmartArrangeMod.Busy,"setting change cancels controller by existing lifecycle guard");SettingsRuntime.SetDefaultOrientation(true);
            }
            foreach(string fault in new[]{"slot","mask","identity","overlap"})
            {
                var inv=new GameGridInventory(16,12);for(int k=0;k<2;k++)inv.Add(Item("fault",shapes[0],k*8,7));
                var tx=InventoryTransaction.Capture(inv);var r=Solve(tx);string before=Pose(inv);var q=r.Placements.ToArray();
                if(fault=="slot")inv.RejectSlot=true;
                if(fault=="mask")q[0]=q[0] with{Mask=new ShapeMask(new[]{new Cell(0,0)})};
                if(fault=="identity")q[0]=q[0] with{StableId="unknown"};
                if(fault=="overlap")q[1]=q[1] with{X=q[0].X,Y=q[0].Y,GameOrientation=q[0].GameOrientation,Mask=q[0].Mask};
                Reject(()=>tx.Apply(q),"retained candidate/native checks "+fault);Check(Pose(inv)==before,"failed commit keeps exact original "+fault);
                if(fault=="slot")Check(tx.RollbackStatus=="restored-verified"&&inv.SlotChecks>0,"slot failure rolls back after staging");
            }
            // Real controller -> captured policy -> background search -> ordering ->
            // commit -> journal -> undo. Also exercise preserve mode and batteries.
            foreach(bool preserve in new[]{false,true})
            {
                var inv=new GameGridInventory(28,20);
                for(int k=0;k<4;k++)inv.Add(Item("controller-gun",shapes[0],k*7,12));
                var battery=Item("battery",new[]{"##"},20,18,type:"ENERGY_CELL");inv.Add(battery);string before=Pose(inv);
                SmartArrangeMod.Run(inv,preserve);MelonCoroutines.Drain();Check(!SmartArrangeMod.Busy&&Pose(inv)!=before,"controller completes experimental firearm sort");
                Check(inv.childItems.Where(i=>i!=battery).All(i=>i.modifiedShape.globalHeight>i.modifiedShape.globalWidth),"controller gun portrait result");
                Check(preserve?battery.modifiedShape.minX==20&&battery.modifiedShape.minY==18:battery.modifiedShape.orientation==0,"preserve batteries fixed / smart strict default");
                Check(ArrangeUndo.Start(inv),"controller undo published");MelonCoroutines.Drain();Check(Pose(inv)==before,"controller and preserve undo restore all");ArrangeUndo.Clear();
            }
            mod.OnDisable();
            File.WriteAllText(Environment.GetEnvironmentVariable("SIA_MONO_TEST_OUTPUT")!,SmartInventoryArrange.Serialization.GameJson.Serialize(measurements));
            Console.WriteLine($"FIREARM_ORIENTATION_SAFETY checks={checks}/{checks} portraitInterlock=True nonFirearmsStrict0=True normalModeExact=True paddedFlips=True nativeGuards=True undoAndRollback=True solverUnchanged=True apiDoubles=True UnityGameLaunched=False exit=0");return 0;
        }
        catch(Exception ex){Console.WriteLine(ex);return 1;}
    }
}

