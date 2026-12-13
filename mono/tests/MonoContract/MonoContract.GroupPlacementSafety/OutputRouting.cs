using System.Collections;
using System.Reflection;
using HarmonyLib;
using Il2Cpp;
using MelonLoader;
using SmartInventoryArrange;
using UnityEngine;

public static class OutputRoutingChecks
{
    public static int Run()=>GroupMatrix.RunOutputs();
}

public static partial class GroupMatrix
{
    public static int RunOutputs()
    {
        var mod=new SmartArrangeMonoMod();
        var patches=new Harmony("sia.offline.output-routing");
        try
        {
            mod.Init(new());mod.OnEnable();
            Application.systemLanguage=SystemLanguage.ChineseSimplified;
            Application.version="1.0.1.5";
            ModHelper.InterceptBackground=run=>{run(default);return true;};
            typeof(SmartArrangeMonoMod).GetMethod("StartPrewarm",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(mod,null);
            if(!SmartArrangeMonoMod.BatchRoutingReady)throw new Exception("batch planner cold");
            foreach(var patch in new[]{typeof(PageRouteSingleDrop),typeof(PageRouteGroupDrop),typeof(PageRouteNativeSlot),
                typeof(SmartInsertSingleDrop),typeof(SmartInsertGroupDrop),typeof(FacilityDropPreview),
                typeof(SmartInsertSplitBegin),typeof(SmartInsertSplitCreated),typeof(NativeInsertUndoCapture),
                typeof(SmartInsertDragStart),typeof(PostInsertNativeAccept),typeof(PostInsertGroupGesture)})
                patches.CreateClassProcessor(patch).Patch();

            int failures=0,count=0;
            Console.WriteLine("case\tmachine\tgroup\tnames\texperiment\tfacility\tactive\troom\tpending\tpages\tamounts\tundo\tpass");
            foreach(string machine in new[]{"auto_butcher","hydroponic"})
            foreach(bool group in new[]{false,true})
            foreach(bool names in new[]{false,true})
            foreach(bool exp in new[]{false,true})
            foreach(bool facility in new[]{false,true})
            foreach(string test in new[]{"base","growth","rollback","no-room"})
                Exercise(machine,group,names,exp,facility,test);
            foreach(string test in new[]{"module","unknown","foreign","locked","limited","slot","route-off","closed","mixed"})
                Exercise("auto_butcher",true,true,false,false,test);
            Console.WriteLine($"OUTPUT cases={count} failures={failures}");
            return failures==0?0:1;

            void Exercise(string machine,bool group,bool names,bool exp,bool facility,string test)
            {
                count++;
                SmartInsertController.Cancel();ArrangeUndo.Clear();FacilityDropPreview.Clear();SmartInsertFeedback.Cancel();
                SmartInsertFeedback.ClearFacilityFailure();PostInsertArrange.Clear();InsertFailureMemo.Cache.Clear();
                SettingsRuntime.SetRouteByContents(test!="route-off");SettingsRuntime.SetReferenceTabNames(names);
                SettingsRuntime.SetBatchPageRoom(exp);SettingsRuntime.SetAutoInsert(test!="no-room");SettingsRuntime.SetIncludeHiddenPages(test!="no-room");
                SettingsRuntime.SetArrangeAfterInsert(false);SettingsRuntime.SetDefaultOrientation(true);
                GameItem.RouteFixtureSortSearch=false;GameItem.RouteFixtureSearchProbe=null;
                RenderHandler.RaycastInventory=null;MachineryTabs.DropTarget=null;Application.isFocused=true;
                OverlayHandler.current=new();MelonLogger.Lines.Clear();Time.frameCount++;Time.unscaledDeltaTime=1f/60;
                var src=new GameGridInventory(10,10){CanSort=false,Owner=Make(machine,0,0,cat:"MACHINE")};
                src.handler.parent=new MachineryPanel(test is "module" or "unknown"?test:"output",src).handler;
                var regular=new GameGridInventory(12,8);
                var owner=Make(facility?"hypertech_bay":"storage",11,7,cat:"STORAGE");regular.Add(owner);
                var pages=Enumerable.Range(0,3).Select(_=>new GameGridInventory(8,6){Owner=owner}).ToArray();
                var tabs=new MachineryTabs{selected=0};tabs.Tabs.AddRange(pages);
                tabs.SetCaption(0,"杂物").SetCaption(1,"食物").SetCaption(2,"奢侈品");
                var row=new MachineryPanelRow{searchUsingPriority=facility};
                row.Panels["storage"]=new MachineryPanel("storage",tabs);
                owner.contentWindow=new PixelWindow{Visible=false,childElement=row};owner.children.Add(owner.contentWindow);
                WindowsHandler.current=new();
                foreach(var grid in new[]{regular,src})
                    WindowsHandler.current.visibleWindows.Add(new PixelWindow{Visible=grid!=src||test!="closed",childElement=grid});
                bool meat=machine=="auto_butcher";
                var first=Make(meat?"raw_meat":"coffee_bean",0,0,2,1,2,20,"FOOD");
                if(meat)first.itemTypes.Add("LUXURY_ITEM");
                var second=Make(meat?"small_raw_meat":"wine_berry",0,2,1,1,2,20,"FOOD");
                var input=group?new[]{first,second}:new[]{first};
                src.Add(first);
                if(test=="slot")second.parentInventory=new GameSlotInventory{currentItem=second};
                else if(group)(test=="mixed"?regular:src).Add(second);
                if(test=="foreign")second.FixtureOwned=false;
                if(test=="locked")second.Removable=false;
                if(test=="limited")second.MaxRemovable=1;
                var pose=input.Select(i=>UndoInventory.Geometry(i.modifiedShape)).ToArray();
                int active=0,room=0,callbacks=0;
                if(test=="rollback")
                    foreach(var page in pages)page.AfterAccept=_=>{if(active>0&&++callbacks>=input.Length)throw new InvalidOperationException("output callback");};
                void Native()
                {
                    active=PageRouteGesture.Active?.Request.Items.Length??0;
                    room=NativeInsertUndoCapture.Active?.Items.Length??0;
                    if(test is "base" or "growth" or "rollback" or "mixed" or "no-room")
                        foreach(var item in input)GraphUtils.TryAcceptAll(owner,item,-1);
                }
                RenderHandler.RaycastItem=owner;
                if(group)
                {
                    var multi=ItemMultiSelectHandler.current=new();
                    multi.selectedItems.AddRange(input);multi.StartGroupDrag();multi.NativeDropAction=Native;
                    multi.EndGroupDrag();ItemMultiSelectHandler.current=null;
                }
                else
                {
                    var single=ItemMouseDragHandler.current=new(){lastItem=owner,currentItem=first,currentRemove=first.unitCount,
                        IsDraggingItem=true,NativeDropAction=Native};
                    single.EndDrag();ItemMouseDragHandler.current=null;
                }
                RenderHandler.RaycastItem=null;
                int pending=SmartInsertController.PendingCount;
                if(test=="growth"&&ReferenceEquals(first.parentInventory,src))first.unitCount+=2;
                SmartInsertController.Tick();
                foreach(IEnumerator job in MelonCoroutines.Jobs.ToArray())
                {
                    int steps=0;
                    while(job.MoveNext()){Time.frameCount++;if(++steps>10000)throw new Exception("timeout");if(steps%3==0)Thread.Sleep(1);}
                }
                MelonCoroutines.Jobs.Clear();SmartInsertController.DrainRouteFallbacks();
                var targets=input.Select(i=>Array.FindIndex(pages,p=>ReferenceEquals(p,i.parentInventory))).ToArray();
                bool protectedSource=test is not ("base" or "growth" or "rollback" or "mixed" or "no-room");
                bool ok=protectedSource?active==0&&room==0&&pending==0:
                    active==input.Length&&pending==1&&room==0&&ArrangeUndo.RetainedItems==0;
                if(!protectedSource)
                {
                    var all=pages.Append(src).Append(regular).SelectMany(p=>p.childItems).Where(i=>i!=owner).ToArray();
                    ok&=all.Length==input.Length&&input.All(i=>all.Count(it=>ReferenceEquals(i,it))==1)
                        &&first.unitCount==(test=="growth"?4:2)&&second.unitCount==2;
                    if(test=="rollback")
                        ok&=callbacks>=input.Length&&input.All(i=>ReferenceEquals(i.parentInventory,src))
                            &&input.Select(i=>UndoInventory.Geometry(i.modifiedShape)).SequenceEqual(pose);
                    else
                        ok&=targets.All(i=>i>=0)&&(!names||targets[0]==(meat?2:1)&&(!group||targets[1]==1));
                }
                Console.WriteLine($"{test}\t{machine}\t{group}\t{names}\t{exp}\t{facility}\t{active}\t{room}\t{pending}\t{string.Join(",",targets)}\t{string.Join(",",input.Select(i=>i.unitCount))}\t{ArrangeUndo.RetainedItems}\t{ok}");
                if(!ok)failures++;
            }
        }
        catch(Exception ex){Console.WriteLine(ex);return 1;}
        finally{patches.UnpatchAll(patches.Id);mod.OnDisable();}
    }
}
