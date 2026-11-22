using HarmonyLib;
using Il2Cpp;
using MelonLoader;
using SmartInventoryArrange;
using SmartInventoryArrange.Core;
using UnityEngine;

public static class FacilityInsertChecks
{
    private sealed record Board(GameItem Owner, GameGridInventory Source, GameGridInventory[] Pages, MachineryTabs Tabs, MachineryPanelRow Row);
    private static readonly List<GameGridInventory> FullCaptures=new();
    private static int ExpansionCount;
    [HarmonyPatch(typeof(InventoryTransaction),nameof(InventoryTransaction.CaptureSteps))]
    private static class CountFull
    {
        private static void Prefix(GameGridInventory inventory)=>FullCaptures.Add(inventory);
    }
    [HarmonyPatch(typeof(InventoryTransaction.LightInsertPage),nameof(InventoryTransaction.LightInsertPage.Expand))]
    private static class CountExpansion
    {
        private static void Prefix()=>ExpansionCount++;
    }

    public static int Run()
    {
        var harmony=new Harmony("sia.facility-insert.contract");
        try
        {
            var mod=new SmartArrangeMonoMod();mod.Init(new());mod.OnEnable();
            foreach(var t in new[]{typeof(SmartInsertSingleDrop),typeof(SmartInsertGroupDrop),typeof(SmartInsertDragStart),
                typeof(FacilityDropPreview),typeof(NativeInsertUndoCapture),typeof(SmartInsertSplitBegin),
                typeof(SmartInsertSplitCreated),typeof(UnifiedUndoPatch),typeof(CountFull),typeof(CountExpansion),typeof(PostInsertQuickGesture)})
                harmony.CreateClassProcessor(t).Patch();

            int checks=0,serial=33000,nativeDrops=0;
            void Need(bool condition,string what)
            {checks++;if(!condition)throw new InvalidOperationException(what+" | "+string.Join(" | ",MelonLogger.Lines.TakeLast(8)));}
            GameItemElement Item(string name,int w,int h,int x=0,int y=0)=>new()
            {identifier=name,Name=name,uniqueId=++serial,unitCount=1,modifiedShape=GridShape.Rect(w,h,x,y),itemTypes=new(){"MATERIAL"}};
            Board Setup(int w=4,int h=2,int count=2)
            {
                SmartInsertController.Cancel();ArrangeUndo.Clear();SmartInsertFeedback.Cancel();FacilityDropPreview.Clear();
                InsertFailureMemo.Cache.Clear();RichTextGenerator.FailureCalls=0;OverlayHandler.current=new();FullCaptures.Clear();ExpansionCount=0;
                SettingsRuntime.SetAutoInsert(true);SettingsRuntime.SetIncludeHiddenPages(true);SettingsRuntime.SetInsertStatus(true);
                SettingsRuntime.SetDefaultOrientation(true);SettingsRuntime.SetShortcutPreserve(false);
                ItemMouseDragHandler.current=null;ItemMultiSelectHandler.current=null;RenderHandler.RaycastInventory=null;
                RenderHandler.RaycastItem=null;MachineryTabs.DropTarget=null;MelonLogger.Lines.Clear();Application.isFocused=true;
                var owner=Item("hypertech_bay",1,1,11,7);owner.itemTypes=new(){"STORAGE"};
                var source=new GameGridInventory(12,8);source.Add(owner);
                WindowsHandler.current=new();WindowsHandler.current.visibleWindows.Add(new PixelWindow{Visible=true,childElement=source});
                var pages=Enumerable.Range(0,count).Select(_=>new GameGridInventory(w,h){Owner=owner}).ToArray();
                var tabs=new MachineryTabs{selected=1%count};tabs.Tabs.AddRange(pages);
                var row=new MachineryPanelRow{searchUsingPriority=true};
                row.Panels["storage"]=new MachineryPanel("storage",tabs);
                owner.contentWindow=new PixelWindow{Visible=false,childElement=row};
                return new(owner,source,pages,tabs,row);
            }
            GameItemElement Pistol(Board s)
            {
                var item=Item("pistol",2,2);
                item.modifiedShape.DefaultCells=new[]{(0,0),(1,0),(0,1)};
                item.itemTypes=new(){"FIREARM"};s.Source.Add(item);return item;
            }
            void FillBars(GameGridInventory grid,bool pinned=false)
            {
                for(int y=0;y<2;y++)
                {
                    var b=Item("bar",2,1,1,y);b.Pinned=pinned;grid.Add(b);
                }
            }
            void Full(GameGridInventory grid){grid.Add(Item("whole",grid.inventoryShape.width,grid.inventoryShape.height));}
            string Pose(GameGridInventory grid)=>string.Join("|",grid.childItems.OrderBy(i=>i.uniqueId).Select(i=>i.uniqueId+":"+i.unitCount+":"+UndoInventory.Geometry(i.modifiedShape)));
            string All(Board s)=>string.Join(";",s.Pages.Prepend(s.Source).Select(Pose));
            RichText? Preview(Board s,GameItem item,bool canInsert=false,Action? native=null)
            {
                ItemMouseDragHandler.current=new(){lastItem=s.Owner,currentItem=item,currentRemove=item.unitCount,IsDraggingItem=true,NativeDropAction=()=>{
                    nativeDrops++;native?.Invoke();
                }};
                return RichTextGenerator.InsertItemInOtherItem(item,s.Owner,canInsert);
            }
            void Release()
            {
                ItemMouseDragHandler.current!.EndDrag();
                ItemMouseDragHandler.current=null;
            }
            void RunToEnd(){SmartInsertController.Tick();MelonCoroutines.Drain();Time.frameCount++;Time.unscaledDeltaTime=.016f;InsertTiming.OnFrame();}
            int TraceCount()=>ModHelper.Data.Keys.Count(x=>x.Contains("/Timing/insert-",StringComparison.Ordinal));
            Dictionary<string,string>[] Traces()=>ModHelper.Data.Where(x=>x.Key.Contains("/Timing/insert-",StringComparison.Ordinal)).Select(x=>
            {
                string[] lines=x.Value.Split('\n',StringSplitOptions.RemoveEmptyEntries);
                if(lines.Length!=2)throw new InvalidOperationException("Timing must contain exactly one operation row.");
                var keys=lines[0].Split(',');var cells=lines[1].Split(',');
                if(keys.Length!=30||keys.Length!=cells.Length)throw new InvalidOperationException("Timing must retain all 27 columns and append 3 columns.");
                return keys.Zip(cells,(key,value)=>(key,value)).ToDictionary(k=>k.key,k=>k.value,StringComparer.Ordinal);
            }).ToArray();

            var good=Setup();Full(good.Pages[0]);FillBars(good.Pages[1]);var pistol=Pistol(good);
            var original=All(good);var untouched=Pose(good.Pages[0]);int start=nativeDrops,traces=TraceCount();
            Need(Preview(good,pistol)==null&&RichTextGenerator.FailureCalls==0,"facility hides only the red native preview");
            Need(All(good)==original&&SmartInsertController.PendingCount==0,"hover neither moves nor queues any item");
            Release();
            Need(nativeDrops==start+1&&All(good)==original&&SmartInsertController.PendingCount==1,"release runs native first; its miss leaves item at its source");
            RunToEnd();
            Need(SmartInsertController.LastOutcome=="inserted"&&ReferenceEquals(pistol.parentInventory,good.Pages[1]),"closed facility makes room for irregular handgun");
            Need(Pose(good.Pages[0])==untouched&&good.Pages[1].childItems.Count==3,"unselected page and all resident membership unchanged");
            Need(RichTextGenerator.FailureCalls==0&&SmartInsertFeedback.FacilityFailureText(SmartInsertFeedback.Now)==null,"success never generates the native failure");
            Need(!good.Owner.contentWindow!.Visible,"window is not opened by the mod");
            var successful=Traces().Last();
            Need(TraceCount()==traces+1&&successful["operationCategory"]=="facility"&&successful["result"]=="inserted"&&
                successful["noTriggerReason"]==""&&successful["finalPrompt"]=="mod-room-made"&&successful["maxLightPages"]=="5"&&
                successful["appendSecond"]=="0"&&successful["commitFrameMs"]!="","successful facility publishes one full-schema timing record");
            Need(ArrangeUndo.StartLatest(),"one native transfer/arrange undo");MelonCoroutines.Drain();
            Need(All(good)==original&&ReferenceEquals(pistol.parentInventory,good.Source),"one undo restores both layouts and pistol source");

            var blocked=Setup();Full(blocked.Pages[0]);Full(blocked.Pages[1]);var stuck=Pistol(blocked);
            var before=All(blocked);
            for(int attempt=0;attempt<2;attempt++)
            {
                RichTextGenerator.FailureCalls=0;
                Need(Preview(blocked,stuck)==null,"a capacity miss is not displayed until release completes");
                int dispatched=0;
                ModHelper.InterceptBackground=work=>{dispatched++;_ = Task.Run(()=>work(default));return true;};
                Release();RunToEnd();ModHelper.InterceptBackground=null;
                Need(SmartInsertController.LastOutcome=="no-layout"&&All(blocked)==before&&ReferenceEquals(stuck.parentInventory,blocked.Source),
                    "budgeted all-fail preserves exact layouts, counts and source");
                Need(RichTextGenerator.FailureCalls==1&&SmartInsertFeedback.Completed==null,"only one failure is emitted, never a second mod failure");
                Need(SmartInsertStatusGui.SelectText(SmartInsertFeedback.Now)=="mech_drag_cant_insert:pistol:hypertech_bay","displayed string is the native localized failure");
                Need(InsertFailureMemo.Cache.Count==1,"stable facility failure enters the existing memo");
                if(attempt==1)Need(dispatched==0,"cached miss needs no detached solve");
                var miss=Traces().Last();
                Need(miss["operationCategory"]=="facility"&&miss["result"]=="no-layout"&&miss["finalPrompt"]=="native-failure"&&
                    double.Parse(miss["usedEqMs"],System.Globalization.CultureInfo.InvariantCulture)<=
                    double.Parse(miss["allocatedEqMs"],System.Globalization.CultureInfo.InvariantCulture),"failure row respects the budget and records the exact prompt kind");
                Need(!ArrangeUndo.StartLatest(),"a rejected facility attempt creates no undo");
            }

            var native=Setup();var fits=Pistol(native);int calls=nativeDrops;
            Need(Preview(native,fits,true,()=>native.Pages[1].TryInventorySlot(fits,1,GridShape.Rect(2,2),fits.state).TryAcceptOnce(1))!=null,
                "positive preview stays native");
            Release();RunToEnd();
            Need(nativeDrops==calls+1&&ReferenceEquals(fits.parentInventory,native.Pages[1])&&SmartInsertController.PendingCount==0&&
                RichTextGenerator.FailureCalls==0,"native success stays native, no second move or failure");
            Need(!ArrangeUndo.StartLatest(),"native-only success does not manufacture a new mod undo");

            var tie=Setup(4,2,3);foreach(var page in tie.Pages)FillBars(page);var orderPistol=Pistol(tie);tie.Tabs.selected=0;
            Need(ClosedInsertScope.Capture(tie.Owner,null,true)!.NativeOrder.Select(p=>p.Tab).SequenceEqual(new[]{1,3,2}),"selected then reverse is the native equal-priority preference");
            tie.Tabs.selected=2;
            Preview(tie,orderPistol);Release();RunToEnd();
            Need(ReferenceEquals(orderPistol.parentInventory,tie.Pages[2]),"when equal the selected page is planned first");

            // This tier normally permits a second reflow. The first page
            // can only fit one 3x3 item; the next page could fit two after
            // full reflow. Facility fallback may not try the second reflow.
            var global=Setup(6,4,3);global.Tabs.selected=0;
            for(int page=0;page<2;page++)
                for(int y=1;y<=2;y++)for(int x=1;x<=2;x++)global.Pages[page].Add(Item("blocker",1,1,x,y));
            for(int y=0;y<4;y++)for(int x=4;x<6;x++)
            {var wall=Item("wall",1,1,x,y);wall.Pinned=true;global.Pages[0].Add(wall);}
            global.Pages[1].Add(Item("blocker",1,1,3,1));global.Pages[1].Add(Item("blocker",1,1,4,2));
            Full(global.Pages[2]);
            var firstItem=Item("large-a",3,3);var secondItem=Item("large-b",3,3,4);global.Source.Add(firstItem);global.Source.Add(secondItem);
            var pageBefore=global.Pages.Select(Pose).ToArray();var groupBefore=All(global);
            RenderHandler.RaycastItem=global.Owner;
            ItemMultiSelectHandler.current=new(){IsGroupDragging=true};
            ItemMultiSelectHandler.current.selectedItems.AddRange(new[]{firstItem,secondItem});
            ItemMultiSelectHandler.current.EndGroupDrag();RunToEnd();
            Need(InsertBudgetTable.Get(24,3).Extra&&ExpansionCount==0&&FullCaptures.SequenceEqual(new[]{global.Pages[0]}),
                "facility reflows exactly the rank-one page even in a tier with an ordinary appended second page");
            int usedPage=Array.FindIndex(global.Pages,p=>ReferenceEquals(p,firstItem.parentInventory)||ReferenceEquals(p,secondItem.parentInventory));
            Need(usedPage>=0&&global.Pages.Where((p,i)=>i!=usedPage).All(p=>Pose(p)==pageBefore[Array.IndexOf(global.Pages,p)])&&
                (global.Source.childItems.Contains(firstItem)^global.Source.childItems.Contains(secondItem)),
                "all unchosen pages are untouched and the unplaced batch member stays at source");
            Need(ArrangeUndo.StartLatest(),"facility batch creates exactly one undo");MelonCoroutines.Drain();
            Need(All(global)==groupBefore&&!ArrangeUndo.StartLatest(),"batch undo restores source and involved page exactly");

            var gate=Setup();var gated=Pistol(gate);var beforeGate=All(gate);
            SettingsRuntime.SetIncludeHiddenPages(false);
            Need(Preview(gate,gated)!=null&&RichTextGenerator.FailureCalls==1,"off setting leaves native preview intact");
            Release();RunToEnd();
            Need(SmartInsertController.PendingCount==0&&All(gate)==beforeGate&&RichTextGenerator.FailureCalls==1,"off does not emit or queue a second failure");
            SettingsRuntime.SetIncludeHiddenPages(true);
            gate.Row.Panels["module"]=new MachineryPanel("module",new GameGridInventory(2,2));
            Need(Preview(gate,gated)!=null,"mixed module-storage topology stays native");
            Release();RunToEnd();Need(All(gate)==beforeGate&&SmartInsertController.PendingCount==0,"unknown topology is not guessed");
            gate.Row.Panels.Remove("module");
            gate.Pages[0].slotPriorityFunc=(_,_,_)=>10;
            Need(Preview(gate,gated)!=null,"custom priorities do not hide the native preview");
            Release();RunToEnd();Need(All(gate)==beforeGate&&SmartInsertController.PendingCount==0,"custom priority facility stays native");
            gate.Pages[0].slotPriorityFunc=null;
            gate.Owner.contentWindow!.Visible=true;
            Need(Preview(gate,gated)!=null,"opened facility retains native icon behavior");
            Release();RunToEnd();Need(All(gate)==beforeGate&&SmartInsertController.PendingCount==0,"opened window icon unchanged");
            gate.Owner.contentWindow.Visible=false;
            foreach(var page in gate.Pages)page.InsertAllowed=false;
            Preview(gate,gated);Release();RunToEnd();
            Need(All(gate)==beforeGate&&SmartInsertController.PendingCount==0,"native page pre-rejection is never bypassed");
            foreach(var page in gate.Pages)page.InsertAllowed=true;
            gated.TargetsItems=true;
            Need(Preview(gate,gated)!=null,"native item action is not deferred");Release();RunToEnd();
            Need(All(gate)==beforeGate&&SmartInsertController.PendingCount==0,"native item action is not treated as a capacity miss");
            gated.TargetsItems=false;

            var reject=Setup();var changedRules=Pistol(reject);var unchanged=All(reject);
            Need(Preview(reject,changedRules)==null,"accepted preview can be deferred before native rules change");
            foreach(var page in reject.Pages)page.InsertAllowed=false;
            Release();RunToEnd();
            Need(All(reject)==unchanged&&SmartInsertController.PendingCount==0&&RichTextGenerator.FailureCalls==1,
                "late native rule refusal shows the deferred native failure once without queuing room-making");

            var change=Setup();FillBars(change.Pages[1]);var changed=Pistol(change);
            Preview(change,changed);Release();change.Owner.contentWindow!.Visible=true;
            var newState=All(change);RunToEnd();
            Need(SmartInsertController.LastOutcome=="cancelled"&&All(change)==newState,"opening after release cancels the facility plan");
            Need(RichTextGenerator.FailureCalls==0,"an obsolete request does not reintroduce a stale tooltip");

            var quick=Setup();var quickItem=Pistol(quick);
            new ItemQuickTransferHandler{currentItem=quickItem,isQuickTransfer=true}.OnEventRelease(new HashSet<KeyCode>());
            InsertTiming.Flush();
            var rows=Traces();
            Need(rows.Any(row=>row["operationCategory"]=="C"&&row["noTriggerReason"]=="unrecognized-target"),"generic quick transfer is diagnosed as C only");
            Need(rows.Any(row=>row["operationCategory"]=="facility"&&row["noTriggerReason"]=="sub-option-disabled"&&row["finalPrompt"]=="native-failure-preview"),
                "the disabled suboption is accurately diagnosed without overriding the preview");
            Need(rows.Any(row=>row["operationCategory"]=="facility"&&row["noTriggerReason"]=="native-pre-rejection"&&row["finalPrompt"]=="native-failure"),
                "changed original admission rules are distinguished from layout failure");
            Need(rows.Any(row=>row["operationCategory"]=="facility"&&row["noTriggerReason"]=="unrecognized-target"),"uncertain facility topology has a no-target reason");
            File.WriteAllText(Environment.GetEnvironmentVariable("SIA_MONO_TEST_OUTPUT")!,
                SmartInventoryArrange.Serialization.GameJson.Serialize(new{checks,rows,synthetic=true}));
            mod.OnDisable();
            Console.WriteLine($"FACILITY_INSERT_CONTRACT PASS checks={checks}/{checks} residentCrossPage=0 UnityGameLaunched=False");
            return 0;
        }
        catch(Exception ex){Console.WriteLine(ex);return 1;}
        finally{ModHelper.InterceptBackground=null;harmony.UnpatchAll(harmony.Id);}
    }
}
