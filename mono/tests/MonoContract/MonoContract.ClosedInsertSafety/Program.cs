using HarmonyLib;
using Il2Cpp;
using MelonLoader;
using SmartInventoryArrange;
using SmartInventoryArrange.Core;
using UnityEngine;

public static class ClosedInsertChecks
{
    private sealed record Storage(GameItem Owner,MachineryTabs Tabs,GameGridInventory Source,GameGridInventory[] Pages);
    // Observe actual production calls with test-only prefixes; no counters in the mod.
    private static readonly List<GameGridInventory> FullCaptures=new();
    private static int expansions;
    [HarmonyPatch(typeof(InventoryTransaction),nameof(InventoryTransaction.CaptureSteps))]
    private static class ObserveFull
    {
        private static void Prefix(GameGridInventory inventory)=>FullCaptures.Add(inventory);
    }
    [HarmonyPatch(typeof(InventoryTransaction.LightInsertPage),nameof(InventoryTransaction.LightInsertPage.Expand))]
    private static class ObserveExpansion
    {
        private static void Prefix()=>expansions++;
    }
    public static int Run()
    {
        int checks=0,serial=99000;
        void Check(bool ok,string label){checks++;if(!ok)throw new InvalidOperationException(label+" | "+string.Join(" | ",MelonLogger.Lines.TakeLast(8)));}
        var harmony=new Harmony("sia.closed-insert.contract");
        try
        {
            var mod=new SmartArrangeMonoMod();mod.Init(new());mod.OnEnable();
            foreach(var patch in new[]{typeof(SmartInsertSingleDrop),typeof(SmartInsertGroupDrop),typeof(SmartInsertDragStart),
                typeof(SmartInsertSplitBegin),typeof(SmartInsertSplitCreated),typeof(NativeInsertUndoCapture),typeof(UnifiedUndoPatch),typeof(ObserveFull),typeof(ObserveExpansion)})
                harmony.CreateClassProcessor(patch).Patch();
            Check(!SettingsRuntime.AutoInsert&&!SettingsRuntime.IncludeHiddenPages,"Master and hidden child default off");
            // Existing opt-in in a private test build is not consent to opt in after updating.
            var old=SettingsRuntime.Config!.Define("SmartInsertHiddenPages",true,"Arrangement",()=>"",null,false);
            old.Set(true);
            Check(!SettingsRuntime.IncludeHiddenPages,"test.3 flag cannot implicitly opt in");
            GameItemElement Item(string id,int w=1,int h=1,int x=0,int y=0)=>new()
            {identifier=id,Name=id,uniqueId=++serial,unitCount=1,modifiedShape=GridShape.Rect(w,h,x,y),itemTypes=new(){"MATERIAL"}};
            Storage Fixture(int w,int h,int pages=2)
            {
                Check(!SmartInsertController.Busy,"previous request finished");
                SmartInsertController.Cancel();ArrangeUndo.Clear();MelonLogger.Lines.Clear();FullCaptures.Clear();expansions=0;
                ItemMultiSelectHandler.current=null;ItemMouseDragHandler.current=null;
                RenderHandler.RaycastItem=null;RenderHandler.RaycastInventory=null;MachineryTabs.DropTarget=null;
                SettingsRuntime.SetAutoInsert(true);SettingsRuntime.SetIncludeHiddenPages(true);
                SettingsRuntime.SetDefaultOrientation(false);SettingsRuntime.SetShortcutPreserve(false);
                EmporiumEntry.Instance=null;DirectoryMaster.Factory=id=>Item(id);
                var parent=new GameGridInventory(8,8);var owner=Item("cabinet",1,1,7,7);parent.Add(owner);
                var grids=Enumerable.Range(0,pages).Select(_=>new GameGridInventory(w,h){Owner=owner}).ToArray();
                var tabs=new MachineryTabs{selected=0};tabs.Tabs.AddRange(grids);var row=new MachineryPanelRow();
                row.Panels["storage"]=new MachineryPanel("storage",tabs);
                owner.contentWindow=new PixelWindow{Visible=false,childElement=row};
                WindowsHandler.current=new();WindowsHandler.current.visibleWindows.Add(new PixelWindow{Visible=true,childElement=parent});
                return new(owner,tabs,parent,grids);
            }
            string Pose(GameGridInventory grid)=>string.Join("|",grid.childItems.OrderBy(i=>i.uniqueId)
                .Select(i=>i.uniqueId+":"+i.unitCount+":"+UndoInventory.Geometry(i.modifiedShape)));
            string PoseAll(Storage s)=>Pose(s.Source)+string.Join(":",s.Pages.Select(Pose));
            void Drop(Storage s,GameItem item,int? tab,Action? native=null)
            {
                MachineryTabs.DropTarget=tab.HasValue?s.Pages[tab.Value]:null;
                ItemMouseDragHandler.current=new(){currentItem=item,currentRemove=item.unitCount,lastItem=tab.HasValue?null:s.Owner,IsDraggingItem=true,NativeDropAction=native};
                ItemMouseDragHandler.current.EndDrag();
            }
            void Group(Storage s,GameItem[] items,int? tab=null,Action? native=null)
            {
                MachineryTabs.DropTarget=tab.HasValue?s.Pages[tab.Value]:null;
                RenderHandler.RaycastItem=tab.HasValue?null:s.Owner;
                ItemMultiSelectHandler.current=new(){IsGroupDragging=true,NativeDropAction=native};
                ItemMultiSelectHandler.current.selectedItems.AddRange(items);
                ItemMultiSelectHandler.current.EndGroupDrag();
            }
            void Execute(){SmartInsertController.Tick();MelonCoroutines.Drain();Time.frameCount++;Time.unscaledDeltaTime=.016f;}
            void PrepareBars(GameGridInventory grid){grid.Add(Item("bars",2,1,1,0));grid.Add(Item("bars",2,1,1,1));}
            void Block(GameGridInventory grid,bool fixedItems=false)
            {for(int y=1;y<=2;y++)for(int x=1;x<=2;x++){var i=Item("blocker",1,1,x,y);i.Pinned=fixedItems;grid.Add(i);}}

            var a=Fixture(4,2);PrepareBars(a.Pages[1]);var box=Item("box",2,2);a.Source.Add(box);
            string before=PoseAll(a);
            Drop(a,box,1);Execute();
            Check(ReferenceEquals(box.parentInventory,a.Pages[1])&&a.Pages[0].childItems.Count==0,"A rearranges only clicked hidden page");
            Check(FullCaptures.Count==0&&expansions==0,"local-only success performs no full page capture/expansion");
            Check(box.modifiedShape.minX==0||box.modifiedShape.minX==2,"resident bars stay on page and validate target");
            Check(a.Pages[1].childItems.Count==3&&a.Source.childItems.Count==1,"two residents plus one transfer, source owner untouched");
            Check(ArrangeUndo.StartLatest(),"A publishes undo");MelonCoroutines.Drain();
            Check(PoseAll(a)==before,"A undo restores both pages and source");

            var g=Fixture(4,4);Block(g.Pages[1]);var big=Item("big",3,3);g.Source.Add(big);
            Drop(g,big,1);Execute();
            Check(ReferenceEquals(big.parentInventory,g.Pages[1]),"A full pass succeeds after four blockers prevent local moves");
            Check(FullCaptures.Count==1&&ReferenceEquals(FullCaptures[0],g.Pages[1]),"A full fallback captures exactly the selected page");

            var fail=Fixture(4,4);Block(fail.Pages[1],true);var bad=Item("big2",3,3);fail.Source.Add(bad);before=PoseAll(fail);
            Drop(fail,bad,1);Execute();
            Check(PoseAll(fail)==before&&SmartInsertController.LastOutcome=="no-layout","fixed blockers: A fails without moving anything or selecting another page");

            var b=Fixture(2,2);var x=Item("box1",2,2);var y2=Item("box2",2,2,2);b.Source.Add(x);b.Source.Add(y2);
            var bp=PoseAll(b);Group(b,new GameItem[]{x,y2});Execute();
            Check(ReferenceEquals(x.parentInventory,b.Pages[0])&&ReferenceEquals(y2.parentInventory,b.Pages[1]),"B reserves direct destinations in native tab order across pages");
            Check(ArrangeUndo.StartLatest(),"B one restore group");MelonCoroutines.Drain();
            Check(PoseAll(b)==bp,"B single undo restores all direct cross-page transfers");

            var partial=Fixture(4,4);Block(partial.Pages[0]);Block(partial.Pages[1]);
            var one=Item("large-a",3,3);var two=Item("large-b",3,3,4);
            partial.Source.Add(one);partial.Source.Add(two);
            var untouched=Pose(partial.Pages[1]);Group(partial,new GameItem[]{one,two});Execute();
            Check(partial.Source.childItems.Contains(one)^partial.Source.childItems.Contains(two),"B batch may accept some and leave rest");
            Check(Pose(partial.Pages[1])==untouched,"B only reorders the one selected page");

            if(InsertBudgetTable.Get(24,3).Extra)
            {
                var secondary=Fixture(6,4,3);
                for(int r=0;r<2;r++)
                {
                    var page=secondary.Pages[r];Block(page);
                    if(r==0)
                    {
                        for(int y=0;y<4;y++)for(int cx=4;cx<6;cx++)
                        {
                            var pin=Item("fixed-wall",1,1,cx,y);pin.Pinned=true;page.Add(pin);
                        }
                    }
                    else foreach(int cx in new[]{3,4})foreach(int y in new[]{1,2})
                    {
                        if(cx==3&&y==1||cx==4&&y==2)page.Add(Item("blocker",1,1,cx,y));
                    }
                }
                for(int cx=0;cx<6;cx++)for(int y=0;y<4;y++)
                {
                    var pin=Item("other-closed-page",1,1,cx,y);pin.Pinned=true;secondary.Pages[2].Add(pin);
                }
                var a2=Item("large-left",3,3);var b2=Item("large-right",3,3,4);
                secondary.Source.Add(a2);secondary.Source.Add(b2);
                string firstUnchanged=Pose(secondary.Pages[0]);string snapshot=PoseAll(secondary);
                Group(secondary,new GameItem[]{a2,b2});Execute();
                Check(ReferenceEquals(a2.parentInventory,secondary.Pages[1])&&ReferenceEquals(b2.parentInventory,secondary.Pages[1]),
                    "the second global page may beat a partial first page");
                Check(Pose(secondary.Pages[0])==firstUnchanged,"losing first page never mutates");
                Check(expansions==2&&FullCaptures.Count==1&&ReferenceEquals(FullCaptures[0],secondary.Pages[1]),
                    "two pure expansions, exactly one final full-page capture on the winning page");
                Check(ArrangeUndo.StartLatest(),"secondary-page selection creates one undo");MelonCoroutines.Drain();
                Check(PoseAll(secondary)==snapshot,"secondary-page undo restores the original geometry");
            }

            var guard=Fixture(4,2);PrepareBars(guard.Pages[1]);var guardItem=Item("guard",2,2);guard.Source.Add(guardItem);
            guard.Pages[1].InsertAllowed=false;before=PoseAll(guard);
            Drop(guard,guardItem,1);Execute();Check(PoseAll(guard)==before&&SmartInsertController.PendingCount==0,"A respects native page acceptance");
            guard.Pages[1].InsertAllowed=true;before=PoseAll(guard);
            Drop(guard,guardItem,1);guard.Owner.contentWindow!.Visible=true;Execute();
            Check(PoseAll(guard)==before&&SmartInsertController.LastOutcome=="cancelled","revealing target during queue cancels");

            var undoGuard=Fixture(3,2);var u=Item("undo-item",2,2);undoGuard.Source.Add(u);
            Drop(undoGuard,u,null);Execute();
            Check(ReferenceEquals(u.parentInventory,undoGuard.Pages[0]),"B target receives a transfer before fingerprint test");
            var extra=Item("late",1,1,2,1);undoGuard.Pages[0].Add(extra);before=PoseAll(undoGuard);
            Check(ArrangeUndo.StartLatest(),"undo accepted for evaluation");MelonCoroutines.Drain();
            Check(PoseAll(undoGuard)==before,"changed involved page refuses undo before mutations");

            var rollback=Fixture(2,2);var ra=Item("first",2,2);var rb=Item("second",2,2,2);rollback.Source.Add(ra);rollback.Source.Add(rb);
            rollback.Pages[1].RejectAcceptAfterAttach=true;before=PoseAll(rollback);
            Group(rollback,new GameItem[]{ra,rb});Execute();
            Check(PoseAll(rollback)==before&&SmartInsertController.LastOutcome=="failed","native reject after attach restores both target pages and full sources");

            var bstack=Fixture(2,2);var receiver=Item("stack");receiver.StackLimit=4;receiver.unitCount=1;bstack.Pages[0].Add(receiver);
            var sender=Item("stack",2,2);sender.StackLimit=6;sender.unitCount=5;bstack.Source.Add(sender);before=PoseAll(bstack);
            Drop(bstack,sender,null);Execute();
            Check(receiver.unitCount==4&&bstack.Pages[1].childItems.Any(i=>i.identifier=="stack"&&i.unitCount==2),"B plans stack then distinct direct page");
            Check(ArrangeUndo.StartLatest(),"stack/split undo queued");MelonCoroutines.Drain();
            Check(PoseAll(bstack)==before,"B undo restores stack counts and removes intermediate split");

            var nativeFirst=Fixture(2,2);var paid=Item("already-accepted",2,2);var unpaid=Item("remainder",2,2,2);
            nativeFirst.Source.Add(paid);nativeFirst.Source.Add(unpaid);before=PoseAll(nativeFirst);
            Group(nativeFirst,new GameItem[]{paid,unpaid},native:()=>nativeFirst.Pages[0].TryInventorySlot(
                paid,1,GridShape.Rect(2,2),paid.modifiedState).TryAcceptOnce());
            Execute();
            Check(ReferenceEquals(paid.parentInventory,nativeFirst.Pages[0])&&ReferenceEquals(unpaid.parentInventory,nativeFirst.Pages[1]),
                "native part remains accepted and the mod processes only the leftover");
            Check(ArrangeUndo.StartLatest(),"native and mod portions share one undo");MelonCoroutines.Drain();
            Check(PoseAll(nativeFirst)==before,"one undo restores original automatic and native placements");

            foreach(bool open in new[]{false,true})
            {
                var mid=Fixture(4,2);PrepareBars(mid.Pages[1]);var m=Item("mid-solve",2,2);mid.Source.Add(m);
                Action<CancellationToken>? resume=null;
                ModHelper.InterceptBackground=work=>{resume=work;return true;};
                Drop(mid,m,1);SmartInsertController.Tick();var job=MelonCoroutines.Jobs.Single();
                int guardSteps=100;
                while(resume==null&&guardSteps-->0)Check(job.MoveNext(),"capture waits before blocked background worker");
                Check(resume!=null,"verified waiting on detached solve");
                if(open)mid.Owner.contentWindow!.Visible=true;
                else mid.Pages[1].childItems[0].modifiedShape.minX=0;
                before=PoseAll(mid);
                Task.Run(()=>resume!(default)).GetAwaiter().GetResult();MelonCoroutines.Drain();
                ModHelper.InterceptBackground=null;
                Check(SmartInsertController.LastOutcome=="cancelled"&&PoseAll(mid)==before,
                    open?"opening target during active solve cancels":"page change while solver waits is preserved and planned commit is dropped");
            }

            var modarea=Fixture(4,2);PrepareBars(modarea.Pages[1]);var mi=Item("module-test",2,2);modarea.Source.Add(mi);
            modarea.Owner.itemTypes=new(){"MACHINE"};
            modarea.Owner.ModuleGrid=modarea.Pages[1];before=PoseAll(modarea);
            Drop(modarea,mi,1);Execute();Check(PoseAll(modarea)==before,"machine module area remains native-only");

            var off=Fixture(4,2);PrepareBars(off.Pages[1]);var oi=Item("off",2,2);off.Source.Add(oi);before=PoseAll(off);
            SettingsRuntime.SetIncludeHiddenPages(false);Drop(off,oi,1);Execute();
            Check(!SettingsRuntime.IncludeHiddenPages&&PoseAll(off)==before,"hidden suboption off stays native-only");
            SettingsRuntime.SetIncludeHiddenPages(true);EmporiumEntry.Instance=new(){showcaseElement=off.Pages[1]};
            Drop(off,oi,1);Execute();Check(PoseAll(off)==before,"excluded showcase remains native-only");
            EmporiumEntry.Instance=null;
            MachineryTabs.DropTarget=null;ItemMouseDragHandler.current=new(){currentItem=oi,currentRemove=1,IsDraggingItem=true};
            ItemMouseDragHandler.current.EndDrag();Execute();Check(PoseAll(off)==before,"no indicated owner or page leaves native behavior");
            var gui=SettingsRuntime.Gui!;SettingsRuntime.SetAutoInsert(false);
            foreach(var language in new[]{"zh-Hans","en","ru"})
            {
                LocHelper.Code=language;GameLanguage.Refresh();gui.Model.IsOpen=true;
                string caption=language=="zh-Hans"?"关着的容器也腾位":language=="ru"?
                    "Также закрытые контейнеры и другие вкладки":"Also closed containers and other tabs";
                const SettingsAction child=SettingsAction.AutoInsertHidden;
                void DrawChild(){Time.frameCount++;GUI.Texts.Clear();gui.Draw();}
                foreach(bool saved in new[]{false,true})
                {
                    SettingsRuntime.SetAutoInsert(true);SettingsRuntime.SetIncludeHiddenPages(!saved);
                    DrawChild();
                    var hit=UnifiedSettingsGui.HitBounds(child);var panel=UnifiedSettingsGui.Panel();
                    Check(GUI.Texts.Count(t=>t==caption)==1&&hit.width>0&&hit.height>0&&hit.x>=panel.x&&hit.y>=panel.y&&
                        hit.x+hit.width<=panel.x+panel.width&&hit.y+hit.height<=panel.y+panel.height,"F6 child visible and clickable "+language);
                    gui.Activate(child);
                    var store=ModHelper.GetConfig(MonoDiagnostics.ModId).Saved;
                    Check(SettingsRuntime.IncludeHiddenPages==saved&&store["SmartInsertHiddenPagesOptIn"]==saved.ToString(),"child saved "+language);
                    gui.Activate(SettingsAction.AutoInsert);DrawChild();
                    Check(!SettingsRuntime.AutoInsert&&!GUI.Texts.Contains(caption)&&UnifiedSettingsGui.Bounds(child).width==0&&
                        UnifiedSettingsGui.HitBounds(child).width==0&&!UnifiedSettingsGui.ActionEnabled(child),"hidden child has no hit "+language);
                    gui.Activate(child);
                    Check(SettingsRuntime.IncludeHiddenPages==saved&&store["SmartInsertHiddenPagesOptIn"]==saved.ToString(),"hidden value retained "+language);
                    gui.Activate(SettingsAction.AutoInsert);DrawChild();
                    Check(SettingsRuntime.IncludeHiddenPages==saved&&GUI.Texts.Contains(caption),"child restored "+language);
                }
                SettingsRuntime.SetAutoInsert(false);
            }
            gui.Activate(SettingsAction.AutoInsertHidden);
            Check(SettingsRuntime.IncludeHiddenPages,"disabled parent prevents toggling hidden child");
            Check(!ModHelper.Data.Keys.Any(k=>k.Contains("/Timing/")||k.EndsWith(".csv",StringComparison.OrdinalIgnoreCase)),
                "no test timing files written by any closed path");
            Console.WriteLine($"CLOSED_INSERT_CONTRACT PASS {checks}/{checks} zeroResidentCrossPage=True nativeApaDoubles=True");
            return 0;
        }
        catch(Exception e){Console.WriteLine(e);return 1;}
        finally{harmony.UnpatchAll(harmony.Id);}
    }
}
