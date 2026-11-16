using HarmonyLib;
using Il2Cpp;
using MelonLoader;
using SmartInventoryArrange;
using UnityEngine;

public static class FixedPlacementChecks
{
    private static int _id=80000,_checks;
    private static void Check(bool ok,string label){_checks++;if(!ok)throw new InvalidOperationException(label);}
    private static GameItemElement Machine(GridShape shape,bool window=true)=>new(){uniqueId=++_id,Name="machine",identifier="test_machine",
        itemTypes=new(){"MACHINERY"},modifiedShape=shape,contentWindow=window?new PixelWindow():null};
    private static GameItem Item(GridShape shape,bool pinned=false)=>new(){uniqueId=++_id,Name="item",identifier="item_"+_id,
        itemTypes=new(){"MATERIAL"},modifiedShape=shape,Pinned=pinned};
    private static string[] Geometry(GameGridInventory grid)=>grid.childItems.Select(i=>UndoInventory.Geometry(i.modifiedShape)).ToArray();
    private static void View(GameGridInventory grid,bool main=true)
    {
        ArrangeUndo.Clear();ArrangeFeedback.ResetTransient();
        EmporiumEntry.Instance=new(){invElement=main?grid:new GameGridInventory()};
        WindowsHandler.current=new(){visibleWindows={new PixelWindow{Visible=true,childElement=grid}}};
        RenderHandler.RaycastInventory=grid;
    }
    private static int Drop(GameGridInventory grid,GameItemElement machine,GridShape desired,GameItem? hit,bool alt=true,Action? pending=null,int? amount=null)
    {
        machine.Preview=desired;
        RenderHandler.RaycastItem=hit;
        Input.Frame(alt?new[]{KeyCode.LeftAlt}:Array.Empty<KeyCode>());
        int native=0;
        var drag=new ItemMouseDragHandler{currentItem=machine,lastInventory=hit==null?grid:null,lastItem=hit,
            currentRemove=amount??machine.unitCount,IsDraggingItem=true,NativeDropAction=()=>native++};
        ItemMouseDragHandler.current=drag;
        drag.EndDrag();
        Check(!drag.IsDraggingItem,"original drag cleanup still runs");
        pending?.Invoke();
        MelonCoroutines.Drain();
        return native;
    }
    public static int RunLegacy()
    {
        var h=new Harmony("codex.sia.fixed-placement.legacy");
        try
        {
            var original=AccessTools.DeclaredMethod(typeof(ItemMouseDragHandler),"EndDrag",Type.EmptyTypes);
            Check(original!=null,"legacy EndDrag fixture");
            foreach(var t in new[]{typeof(FixedPlacementDrop),typeof(SmartInsertSingleDrop),typeof(PostInsertSingleGesture)})
                h.CreateClassProcessor(t).Patch();
            var patches=Harmony.GetPatchInfo(original!);
            Check(patches.Prefixes.All(p=>p.PatchMethod.DeclaringType!=typeof(FixedPlacementDrop)),"Alt patch skipped");
            Check(patches.Prefixes.Any(p=>p.PatchMethod.DeclaringType==typeof(SmartInsertSingleDrop))&&
                patches.Prefixes.Any(p=>p.PatchMethod.DeclaringType==typeof(PostInsertSingleGesture)),"other drag patches registered");
            Console.WriteLine("LEGACY_DRAG PASS EndDrag() AltSkipped=True OtherDragHooks=True");
            return 0;
        }
        finally{h.UnpatchAll(h.Id);}
    }
    public static int Run()
    {
#if SIA_LEGACY_DRAG
        return RunLegacy();
#else
        var h=new Harmony("codex.sia.fixed-placement");
        var mod=new SmartArrangeMonoMod();
        try
        {
            mod.Init(new());mod.OnEnable();
            Check(!SettingsRuntime.FixedPlacement,"default off");
            SettingsRuntime.SetShortcutPreserve(true);
            SettingsRuntime.SetDefaultOrientation(true);
            foreach(var t in new[]{typeof(FixedPlacementDrop),typeof(SmartInsertSingleDrop),typeof(SmartInsertDragStart)})
                h.CreateClassProcessor(t).Patch();
            var grid=new GameGridInventory(6,4);
            var box=Machine(GridShape.Rect(2,2));
            var obstacle=Item(GridShape.Rect(1,1,3,1));
            var pinned=Item(GridShape.Rect(1,1,5,0),true);
            var far=Item(GridShape.Rect(1,1,5,3));
            foreach(var i in new GameItem[]{box,obstacle,pinned,far})grid.Add(i);
            View(grid);
            var original=Geometry(grid);
            var wanted=GridShape.Rect(2,2,3,1,1);
            wanted.flipped=true;
            Check(Drop(grid,box,wanted,obstacle)==1&&Geometry(grid).SequenceEqual(original),"default leaves native input untouched");
            SettingsRuntime.SetFixedPlacement(true);
            Check(Drop(grid,box,wanted,obstacle,alt:false)==1&&Geometry(grid).SequenceEqual(original),"without Alt stays native");
            Check(Drop(grid,box,GridShape.Rect(2,2,1,2),null)==1&&Geometry(grid).SequenceEqual(original),"free space stays native");
            ItemMultiSelectHandler.current=new(){IsGroupDragging=true};
            Check(Drop(grid,box,wanted,obstacle)==1&&Geometry(grid).SequenceEqual(original),"group drag stays native" );
            ItemMultiSelectHandler.current=null;
            Check(Drop(grid,box,wanted,obstacle)==0,"occupied drop skips native item interactions");
            Check(UndoInventory.Geometry(box.modifiedShape)==UndoInventory.Geometry(wanted),"exact coordinate, orientation and flip");
            Check(UndoInventory.Geometry(obstacle.modifiedShape)!=original[1],"blocker moved");
            Check(UndoInventory.Geometry(pinned.modifiedShape)==original[2]&&UndoInventory.Geometry(far.modifiedShape)==original[3],"fixed and unrelated items unchanged by local route");
            Check(ArrangeUndo.StartLatest(),"one undo recorded");
            MelonCoroutines.Drain();
            Check(Geometry(grid).SequenceEqual(original),"one undo restored everything");

            View(grid,false);
            SettingsRuntime.SetShortcutPreserve(false);
            Check(Drop(grid,box,wanted,obstacle)==0&&UndoInventory.Geometry(box.modifiedShape)==UndoInventory.Geometry(wanted),"non-main grid and smart mode supported");
            Check(ArrangeUndo.StartLatest(),"non-main undo");MelonCoroutines.Drain();
            Check(Geometry(grid).SequenceEqual(original),"non-main undo restores");
            SettingsRuntime.SetShortcutPreserve(true);
            View(grid);
            var hitFixed=GridShape.Rect(2,2,4,0);
            Check(Drop(grid,box,hitFixed,pinned)==0&&Geometry(grid).SequenceEqual(original),"another fixed item blocks requested landing");
            Check(ArrangeFeedback.ToastText(true).Contains("找不到可用布局"),"explicit rejection even without regular toast setting");
            Check(Drop(grid,box,GridShape.Rect(2,2,5,0),pinned)==0&&Geometry(grid).SequenceEqual(original),"out of bounds never clamps");

            var blocked=new GameGridInventory(3,3);
            var divider=Machine(GridShape.Rect(1,3));
            var square=Item(GridShape.Rect(2,2,1,0));
            blocked.Add(divider);blocked.Add(square);View(blocked);
            var old=Geometry(blocked);
            Check(Drop(blocked,divider,GridShape.Rect(1,3,1,0),square)==0&&Geometry(blocked).SequenceEqual(old),"no complete packing; no automatic nearby placement");
            Check(ArrangeFeedback.ToastText(true).Contains("找不到可用布局")&&!ArrangeUndo.StartLatest(),"no plan does not create undo");

            var full=new GameGridInventory(7,4);
            var machine=Machine(GridShape.Rect(2,2),window:false);full.Add(machine);
            var residents=new[]{Item(GridShape.Rect(1,1,3,0)),Item(GridShape.Rect(1,1,4,0)),Item(GridShape.Rect(1,1,3,1)),Item(GridShape.Rect(1,1,4,1))};
            foreach(var item in residents)full.Add(item);
            var keep=Machine(GridShape.Rect(1,1,6,3));full.Add(keep);
            View(full);
            var fullOriginal=Geometry(full);
            var destination=GridShape.Rect(2,2,3,0);
            Check(Drop(full,machine,destination,residents[0])==0,"global relocation bypasses native target action");
            Check(UndoInventory.Geometry(machine.modifiedShape)==UndoInventory.Geometry(destination),"global path uses the exact requested anchor");
            Check(UndoInventory.Geometry(keep.modifiedShape)==fullOriginal[^1]&&full.childItems.Count==6,"global path keeps all objects and other machines");
            Check(residents.All(i=>!i.modifiedShape.Cells.Any(c=>destination.Get(i.modifiedShape.minX+c.X,i.modifiedShape.minY+c.Y)!=0)),"global path cleared all four blockers");
            Check(ArrangeUndo.StartLatest(),"global undo");
            MelonCoroutines.Drain();
            Check(Geometry(full).SequenceEqual(fullOriginal),"global undo restores all");

            var irregular=new GameGridInventory(9,7);
            var mask=GridShape.Rect(3,2);
            mask.DefaultCells=new[]{(0,0),(1,0),(0,1)};
            var irregularBox=Machine(mask);irregular.Add(irregularBox);
            var pose=mask.Clone();pose.minX=4;pose.minY=2;pose.orientation=1;pose.flipped=true;
            var occupied=pose.Cells.First();
            var small=Item(GridShape.Rect(1,1,pose.minX+occupied.X,pose.minY+occupied.Y));irregular.Add(small);View(irregular);
            var irregularOriginal=Geometry(irregular);
            Check(Drop(irregular,irregularBox,pose,small)==0&&UndoInventory.Geometry(irregularBox.modifiedShape)==UndoInventory.Geometry(pose),
                "asymmetric mask keeps transparent padding, exact orientation and flip");
            Check(ArrangeUndo.StartLatest(),"irregular undo");
            MelonCoroutines.Drain();
            Check(Geometry(irregular).SequenceEqual(irregularOriginal),"irregular full rollback geometry");

            View(grid);
            grid.RejectSlot=true;
            Check(Drop(grid,box,wanted,obstacle)==0&&Geometry(grid).SequenceEqual(original),"native commit rejection rolls all shapes back");
            grid.RejectSlot=false;
            View(grid);
            Check(Drop(grid,box,wanted,obstacle,pending:()=>SettingsRuntime.SetFixedPlacement(false))==0&&Geometry(grid).SequenceEqual(original),"disable before apply cancels pending request");
            SettingsRuntime.SetFixedPlacement(true);
            SettingsRuntime.SetShortcutPreserve(false);
            var a=new GameGridInventory(2,1);var b=new GameGridInventory(2,1);
            var dragged=Machine(GridShape.Rect(2,1),window:false);dragged.itemTypes=new(){"MATERIAL"};
            var returned=Item(GridShape.Rect(2,1));
            a.Add(dragged);b.Add(returned);View(a);
            WindowsHandler.current!.visibleWindows.Add(new PixelWindow{Visible=true,childElement=b});
            Check(Drop(b,dragged,GridShape.Rect(2,1),returned,false)==1&&dragged.parentInventory==a,"cross without Alt stays native");
            Check(Drop(b,dragged,GridShape.Rect(2,1),returned)==0&&dragged.parentInventory==b&&returned.parentInventory==a,"full target exchanges blocker");
            Check(ArrangeUndo.StartLatest(),"cross undo available");MelonCoroutines.Drain();
            Check(dragged.parentInventory==a&&returned.parentInventory==b,"cross undo restores both memberships");
            b.BeforeAccept=i=>{if(ReferenceEquals(i,dragged)){b.BeforeAccept=null;throw new InvalidOperationException("injected native rejection");}};
            Check(Drop(b,dragged,GridShape.Rect(2,1),returned)==0&&dragged.parentInventory==a&&returned.parentInventory==b,"native rejection restores both memberships");
            b.BeforeAccept=null;
            dragged.StackLimit=10;dragged.unitCount=4;
            Check(Drop(b,dragged,GridShape.Rect(2,1),returned,amount:2)==0&&dragged.parentInventory==a&&dragged.unitCount==4,"partial stack rejected");
            returned.StackLimit=10;returned.identifier=dragged.identifier;
            Check(Drop(b,dragged,GridShape.Rect(2,1),returned)==1&&dragged.parentInventory==a,"native merge receives Alt drop");
            returned.identifier="return_item";returned.StackLimit=0;returned.contentWindow=new PixelWindow();
            var nested=new GameGridInventory(1,1){Owner=returned};
            var inside=Item(GridShape.Rect(1,1));nested.Add(inside);
            Check(Drop(b,dragged,GridShape.Rect(2,1),returned)==0&&dragged.parentInventory==b&&dragged.unitCount==4&&returned.parentInventory==a&&inside.parentInventory==nested,"whole stack and filled container exchange intact");
            Check(ArrangeUndo.StartLatest(),"whole stack and container undo");MelonCoroutines.Drain();
            Check(dragged.parentInventory==a&&dragged.unitCount==4&&returned.parentInventory==b&&inside.parentInventory==nested,"whole stack and contents restored");
            a.Owner=returned;
            Check(Drop(b,dragged,GridShape.Rect(2,1),returned)==0&&dragged.parentInventory==a&&returned.parentInventory==b,"reject returning container to itself");
            var intermediate=Item(GridShape.Rect(1,1));nested.Add(intermediate);a.Owner=intermediate;
            Check(Drop(b,dragged,GridShape.Rect(2,1),returned)==0&&dragged.parentInventory==a&&returned.parentInventory==b,"reject returning container to descendant");
            a.Owner=null;
            dragged.unitCount=1;dragged.StackLimit=0;returned.contentWindow=null;
            WindowsHandler.current.visibleWindows.RemoveAt(0);
            Check(Drop(b,dragged,GridShape.Rect(2,1),returned)==0&&dragged.parentInventory==a&&returned.parentInventory==b,"closed source rejected");
            WindowsHandler.current.visibleWindows.Insert(0,new PixelWindow{Visible=true,childElement=a});
            a.Owner=Item(GridShape.Rect(1,1));a.Owner.itemTypes=new(){"BACKPACK"};
            Check(Drop(b,dragged,GridShape.Rect(2,1),returned)==0&&dragged.parentInventory==b&&returned.parentInventory==a,"open backpack allows exchange");
            Check(ArrangeUndo.StartLatest(),"backpack undo");MelonCoroutines.Drain();
            Check(dragged.parentInventory==a&&returned.parentInventory==b,"backpack membership restored");
            a.Owner=null;a.CanSort=false;EmporiumEntry.Instance!.showcaseElement=a;
            Check(Drop(b,dragged,GridShape.Rect(2,1),returned)==0&&dragged.parentInventory==b&&returned.parentInventory==a,"open showcase allows exchange");
            Check(ArrangeUndo.StartLatest(),"showcase undo");MelonCoroutines.Drain();
            Check(dragged.parentInventory==a&&returned.parentInventory==b,"showcase membership restored");
            EmporiumEntry.Instance.showcaseElement=b;a.CanSort=true;b.CanSort=false;
            Check(Drop(b,dragged,GridShape.Rect(2,1),returned)==0&&dragged.parentInventory==b&&returned.parentInventory==a,"open showcase destination allows exchange");
            Check(ArrangeUndo.StartLatest(),"showcase destination undo");MelonCoroutines.Drain();
            Check(dragged.parentInventory==a&&returned.parentInventory==b,"showcase destination membership restored");
            EmporiumEntry.Instance.showcaseElement=null;b.CanSort=true;

            var roomy=new GameGridInventory(4,1);
            b.Expel(returned);roomy.Add(returned);
            WindowsHandler.current.visibleWindows.Add(new PixelWindow{Visible=true,childElement=roomy});
            Check(Drop(roomy,dragged,GridShape.Rect(2,1),returned)==0&&dragged.parentInventory==roomy&&returned.parentInventory==roomy,"cross drop first makes room inside destination");
            Check(ArrangeUndo.StartLatest(),"cross local undo");MelonCoroutines.Drain();
            Check(dragged.parentInventory==a&&returned.parentInventory==roomy,"cross local undo restores source");
            SettingsRuntime.SetShortcutPreserve(true);
            var prio=new GameGridInventory(5,3);
            var mover=Machine(GridShape.Rect(2,1),false);mover.itemTypes=new(){"MATERIAL"};
            var pressMachine=Machine(GridShape.Rect(1,1,1,1),false);
            var pressContainer=Item(GridShape.Rect(1,1,2,1));pressContainer.contentWindow=new();
            var keepArray=Item(GridShape.Rect(1,1,3,1));keepArray.identifier="powerblock";
            var keepMachine=Machine(GridShape.Rect(1,1,4,1),false);
            var keepContainer=Item(GridShape.Rect(1,1,4,2));keepContainer.contentWindow=new();
            foreach(var i in new[]{mover,pressMachine,pressContainer,keepArray,keepMachine,keepContainer})prio.Add(i);
            View(prio);
            prio.CanSort=false;EmporiumEntry.Instance!.showcaseElement=prio;
            var before=Geometry(prio);
            Check(Drop(prio,mover,GridShape.Rect(2,1,1,1),pressMachine)==0&&mover.modifiedShape.minY==1&&
                Geometry(prio).Skip(1).Take(2).Zip(before.Skip(1),(x,y)=>x!=y).All(x=>x)&&
                Geometry(prio).Skip(3).SequenceEqual(before.Skip(3)),"pressed machine and container move; unpressed protected items keep pose in preserve mode");
            Check(ArrangeUndo.StartLatest(),"same-grid protected item undo");MelonCoroutines.Drain();
            Check(Geometry(prio).SequenceEqual(before),"same-grid undo restores protected blockers");
            SettingsRuntime.SetShortcutPreserve(true);
            Check(Drop(prio,mover,GridShape.Rect(2,1,2,1),keepArray)==0&&mover.modifiedShape.minX==2&&
                Geometry(prio)[3]!=before[3]&&Geometry(prio)[1]==before[1]&&Geometry(prio)[4]==before[4]&&Geometry(prio)[5]==before[5],
                "pressed energy array moves while unpressed protected items keep pose in preserve mode");
            Check(ArrangeUndo.StartLatest(),"energy array undo");MelonCoroutines.Drain();
            Check(Geometry(prio).SequenceEqual(before),"energy array undo restores exact pose");
            var from=new GameGridInventory(2,2);var to=new GameGridInventory(4,2);
            var slab=Machine(GridShape.Rect(2,2),false);slab.itemTypes=new(){"MATERIAL"};
            var roadblock=Item(GridShape.Rect(2,1));
            var sideMachine=Machine(GridShape.Rect(1,1,2,0),false);
            var lockCell=Item(GridShape.Rect(1,1,3,1),true);
            from.Add(slab);to.Add(roadblock);to.Add(sideMachine);to.Add(lockCell);View(from);
            WindowsHandler.current!.visibleWindows.Add(new PixelWindow{Visible=true,childElement=to});
            var sidePose=UndoInventory.Geometry(sideMachine.modifiedShape);
            Check(Drop(to,slab,GridShape.Rect(2,2),roadblock)==0&&slab.parentInventory==to&&roadblock.parentInventory==from&&
                UndoInventory.Geometry(sideMachine.modifiedShape)==sidePose,"preserve mode exchanges instead of moving unpressed machine");
            Check(ArrangeUndo.StartLatest(),"preserve swap undo");MelonCoroutines.Drain();
            SettingsRuntime.SetShortcutPreserve(false);
            Check(Drop(to,slab,GridShape.Rect(2,2),roadblock)==0&&slab.parentInventory==to&&roadblock.parentInventory==to&&
                UndoInventory.Geometry(sideMachine.modifiedShape)!=sidePose,"smart mode moves unpressed machine to solve within target");
            Check(ArrangeUndo.StartLatest(),"smart relocation undo");MelonCoroutines.Drain();
            Check(slab.parentInventory==from&&roadblock.parentInventory==to&&UndoInventory.Geometry(sideMachine.modifiedShape)==sidePose,"smart undo exact");
            var compat=new GameGridInventory(5,3);
            var host=Item(GridShape.Rect(0,0,4,2));host.identifier="expanded_storage_save_bag_24x10";
            var compatDrag=Machine(GridShape.Rect(2,1),false);
            var compatBlock=Item(GridShape.Rect(1,1,2,1));
            compat.Add(host);compat.Add(compatDrag);compat.Add(compatBlock);View(compat);
            var originalHostShape=host.modifiedShape;
            bool HostUntouched()=>ReferenceEquals(host.modifiedShape,originalHostShape)&&
                ReferenceEquals(host.parentInventory,compat)&&compat.childItems.Count(i=>ReferenceEquals(i,host))==1;
            var normal=InventoryTransaction.Capture(compat);
            Console.WriteLine("EXPANDED_STORAGE capture accepted expanded_storage_save_bag_24x10");
            bool SnapshotRejects()
            {
                try{normal.AssertSnapshotCurrent("expanded-host-regression");return false;}
                catch(Exception ex) when(ex is InvalidOperationException or OperationCanceledException){return true;}
            }
            host.modifiedShape=GridShape.Rect(0,0,3,2);
            Check(SnapshotRejects(),"snapshot rejects zero-cell host pose change");
            host.modifiedShape=originalHostShape;
            compat.childItems.Remove(host);
            Check(SnapshotRejects(),"snapshot rejects missing host");
            compat.childItems.Insert(0,host);
            normal.AssertSnapshotCurrent("expanded-host-restored");
            Check(normal.Problem.Items.Count+normal.Problem.Fixed.Count==2,"known zero-cell host excluded only from layout");
            var compatId=normal.Problem.Items.Single(i=>i.ItemId==compatBlock.identifier).StableId;
            normal.Apply(normal.OriginalPlacements.Select(p=>p.StableId==compatId?p with{X=3}:p).ToArray());
            Check(compatBlock.modifiedShape.minX==3&&HostUntouched(),"ordinary commit leaves host untouched");
            var compatUndo=normal.CreateUndo()!;
            host.modifiedShape=GridShape.Rect(0,0,3,2);
            bool undoRejected=false;
            try{compatUndo.AssertCurrent();}
            catch(InvalidOperationException){undoRejected=true;}
            Check(undoRejected,"undo refuses altered host pose");
            host.modifiedShape=originalHostShape;
            ArrangeUndo.Remember(compatUndo);
            Check(ArrangeUndo.StartLatest(),"ordinary undo with host");MelonCoroutines.Drain();
            Check(compatBlock.modifiedShape.minX==2&&HostUntouched(),"ordinary undo restores only visible layout");
            Check(Drop(compat,compatDrag,GridShape.Rect(2,1,2,1),compatBlock)==0&&compatDrag.modifiedShape.minX==2,"layout works with host");
            Check(ArrangeUndo.StartLatest(),"undo with host");MelonCoroutines.Drain();
            Check(compatDrag.modifiedShape.minX==0&&ReferenceEquals(host.modifiedShape,originalHostShape)&&
                ReferenceEquals(host.parentInventory,compat)&&compat.childItems.Contains(host),"undo keeps host identity, shape and membership");
            foreach(var id in new[]{"unknown_empty_item","expanded_storage_save_bagged","Expanded_storage_save_bag_24x10"})
            {
                host.identifier=id;
                bool rejected=false;
                try{InventoryTransaction.Capture(compat);}
                catch(InvalidOperationException ex){rejected=ex.Message.Contains("empty collision mask");}
                Check(rejected,"unknown empty shape retains original exception: "+id);
            }
            foreach(var id in new[]{"expanded_storage_save_bag","expanded_storage_save_bag_future_format"})
            {
                host.identifier=id;
                normal=InventoryTransaction.Capture(compat);
                Check(normal.Problem.Items.Count+normal.Problem.Fixed.Count==2,"base or bounded prefix has no dimension parsing: "+id);
            }
            host.identifier="expanded_storage_save_bag_24x10";host.modifiedShape=GridShape.Rect(1,1,4,2);
            normal=InventoryTransaction.Capture(compat);
            Check(normal.Problem.Items.Count+normal.Problem.Fixed.Count==3,"nonempty matching ID follows normal rules");
            Console.WriteLine("EXPANDED_STORAGE PASS capture=True guard=True arrange=True undo=True unknownEmptyRejected=True");
            mod.OnDisable();
            Console.WriteLine($"FIXED_PLACEMENT PASS checks={_checks} exactPose=True global=True rejectedUnchanged=True undo=True API_doubles=True");
            return 0;
        }
        catch(Exception ex){Console.WriteLine(ex);foreach(var line in MelonLogger.Lines.TakeLast(12))Console.WriteLine(line);return 1;}
        finally{h.UnpatchAll(h.Id);}
#endif
    }
}
