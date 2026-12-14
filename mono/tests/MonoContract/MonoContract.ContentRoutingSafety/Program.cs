using System.Diagnostics;
using System.Collections;
using System.Reflection;
using Newtonsoft.Json;
using HarmonyLib;
using Il2Cpp;
using MelonLoader;
using SmartInventoryArrange;
using SmartInventoryArrange.Core;
using UnityEngine;

public static class ContentRoutingChecks
{
    private sealed record Board(GameItem Owner,GameGridInventory Source,GameGridInventory[] Pages,MachineryTabs Tabs,MachineryPanelRow Row);
    private static readonly List<(GameItem Item,GameGridInventory Grid,bool Native)> Receipts=new();
    private static Action<IEnumerable>? InspectCommit;
    private static void BeforeRouteWrite(object __0)=>InspectCommit?.Invoke((IEnumerable)__0);
    private static Func<bool>? RejectBatchAcceptance;
    private static bool BeforeBatchAccept(ref int __result)
    {
        if(RejectBatchAcceptance?.Invoke()!=true)return true;
        __result=0;return false;
    }
    private static void Accepted(SlotMarker __instance,int __result)
    {
        if(__result>0&&__instance.item is {} item&&(__instance.targetItem?.parentInventory??__instance.inventory) is GameGridInventory grid)
            Receipts.Add((item,grid,NativeInsertUndoCapture.Active!=null));
    }
    public static int Run()
    {
        var harmony=new Harmony("sia.storage-routing.contract");
        var mod=new SmartArrangeMonoMod();
        try
        {
            mod.Init(new());mod.OnEnable();
            foreach(var t in new[]{typeof(PageRouteSingleDrop),typeof(PageRouteGroupDrop),typeof(PageRouteNativeSlot),typeof(SmartInsertSingleDrop),
                typeof(SmartInsertGroupDrop),typeof(FacilityDropPreview),typeof(SmartInsertSplitBegin),typeof(SmartInsertSplitCreated),
                typeof(NativeInsertUndoCapture),typeof(UnifiedUndoPatch),typeof(SmartInsertDragStart)})
                harmony.CreateClassProcessor(t).Patch();
            harmony.Patch(AccessTools.Method(typeof(SlotMarker),nameof(SlotMarker.TryAcceptOnce)),
                postfix:new HarmonyMethod(typeof(ContentRoutingChecks),nameof(Accepted)));
            int checks=0,gold=0,serial=8100;
            void Need(bool ok,string message)
            {checks++;if(!ok)throw new InvalidOperationException(message+" | "+string.Join(" | ",MelonLogger.Lines.TakeLast(12)));}
            GameItemElement Item(string id,string tags,int x=0,int y=0,int width=1,int height=1,int units=1)=>new()
            {
                identifier=id,Name=id,uniqueId=++serial,unitCount=units,modifiedShape=GridShape.Rect(width,height,x,y),
                itemTypes=tags.Split('+',StringSplitOptions.RemoveEmptyEntries).ToList()
            };
            Board Setup(bool facility=false,int count=3,int w=8,int h=6,int selected=0)
            {
                SmartInsertController.Cancel();ArrangeUndo.Clear();FacilityDropPreview.Clear();SmartInsertFeedback.Cancel();PostInsertArrange.Clear();
                InsertFailureMemo.Cache.Clear();RichTextGenerator.FailureCalls=0;OverlayHandler.current=new();
                SettingsRuntime.SetRouteByContents(true);SettingsRuntime.SetAutoInsert(false);SettingsRuntime.SetIncludeHiddenPages(false);
                SettingsRuntime.SetArrangeAfterInsert(false);SettingsRuntime.SetInsertStatus(true);SettingsRuntime.SetDefaultOrientation(true);
                PostInsertScopes.Reset();GameItem.RouteFixtureSortSearch=false;GameItem.RouteFixtureSearchProbe=null;
                ItemMouseDragHandler.current=null;ItemMultiSelectHandler.current=null;RenderHandler.RaycastInventory=null;
                RenderHandler.RaycastItem=null;MachineryTabs.DropTarget=null;MelonLogger.Lines.Clear();Application.isFocused=true;
                ModHelper.Data.Clear();Receipts.Clear();Time.frameCount++;Time.unscaledDeltaTime=1f/60;
                var source=new GameGridInventory(12,8);
                var owner=Item(facility?"hypertech_bay":"storage","STORAGE",11,7);source.Add(owner);
                var pages=Enumerable.Range(0,count).Select(_=>new GameGridInventory(w,h){Owner=owner}).ToArray();
                var tabs=new MachineryTabs{selected=selected};tabs.Tabs.AddRange(pages);
                var row=new MachineryPanelRow{searchUsingPriority=facility};row.Panels["storage"]=new MachineryPanel("storage",tabs);
                owner.contentWindow=new PixelWindow{Visible=false,childElement=row};owner.children.Add(owner.contentWindow);
                WindowsHandler.current=new();WindowsHandler.current.visibleWindows.Add(new PixelWindow{Visible=true,childElement=source});
                return new(owner,source,pages,tabs,row);
            }
            void Drop(Board b,GameItem item)
            {
                ItemMouseDragHandler.current=new(){lastItem=b.Owner,currentItem=item,currentRemove=item.unitCount,IsDraggingItem=true,
                    NativeDropAction=()=>GraphUtils.TryAcceptAll(b.Owner,item,item.unitCount)};
                ItemMouseDragHandler.current.EndDrag();
                ItemMouseDragHandler.current=null;
            }
            void Group(Board b,params GameItem[] items)
            {
                RenderHandler.RaycastItem=b.Owner;ItemMultiSelectHandler.current=new(){IsGroupDragging=true};
                ItemMultiSelectHandler.current.selectedItems.AddRange(items);
                ItemMultiSelectHandler.current.NativeDropAction=()=>{foreach(var item in items)GraphUtils.TryAcceptAll(b.Owner,item,item.unitCount);};
                ItemMultiSelectHandler.current.EndGroupDrag();ItemMultiSelectHandler.current=null;RenderHandler.RaycastItem=null;
            }
            (int Frames,double Total,double MaxSlice) RunPending()
            {
                SmartInsertController.Tick();
                return DrainJobs();
            }
            (int Frames,double Total,double MaxSlice) DrainJobs()
            {
                long start=Stopwatch.GetTimestamp();double max=0;int frames=0;
                foreach(var job in MelonCoroutines.Jobs.ToArray())
                {
                    while(true)
                    {
                        long stamp=Stopwatch.GetTimestamp();
                        bool next=job.MoveNext();
                        max=Math.Max(max,(Stopwatch.GetTimestamp()-stamp)*1000d/Stopwatch.Frequency);
                        if(!next)break;
                        if(++frames>12000)throw new Exception("route fixture cancellation deadline");
                        Time.frameCount++;Time.unscaledDeltaTime=1f/60;
                        if(frames%3==0)Thread.Sleep(1);
                    }
                }
                MelonCoroutines.Jobs.Clear();
                return (frames,(Stopwatch.GetTimestamp()-start)*1000d/Stopwatch.Frequency,max);
            }
            string Prompt()=>RichTextGenerator.FailureCalls!=0?"native-failure":
                SmartInsertFeedback.Completed?.Result.StartsWith("Placed on page",StringComparison.Ordinal)==true?"routed":"none";
            bool Saw(GameItem item,GameGridInventory grid,bool native)
                =>Receipts.Any(r=>ReferenceEquals(r.Item,item)&&ReferenceEquals(r.Grid,grid)&&r.Native==native);
            string Snapshot(Board s)=>string.Join(";",s.Pages.Prepend(s.Source).Select(g=>string.Join("|",g.childItems.OrderBy(i=>i.uniqueId)
                .Select(i=>i.uniqueId+":"+i.unitCount+":"+UndoInventory.Geometry(i.modifiedShape)))));
            int Landed(Board b,GameItem i)=>Array.FindIndex(b.Pages,p=>ReferenceEquals(i.parentInventory,p))+1;

            var queue=(IDictionary)typeof(PostInsertArrange).GetField("Queue",BindingFlags.Static|BindingFlags.NonPublic)!.GetValue(null)!;
            bool Waiting(GameGridInventory grid)=>queue.Contains(NativeIdentity.Of(grid));
            void FinishPostJobs()
            {
                var now=SmartInsertFeedback.Now+1;
                for(int n=0;n<16&&(PostInsertArrange.PendingCount!=0||PostInsertArrange.Active);n++)
                {
                    PostInsertArrange.Tick(now+n*.7);DrainJobs();
                }
            }

            if(Environment.GetEnvironmentVariable("SIA_ROUTE_RECOVERY")=="1")
            {
                string Canonical(Board b)=>string.Join("|",b.Pages.Prepend(b.Source).Select(g=>string.Join(";",g.childItems.OrderBy(i=>i.identifier)
                    .ThenBy(i=>UndoInventory.Geometry(i.modifiedShape)).Select(i=>i.identifier+":"+i.unitCount+":"+UndoInventory.Geometry(i.modifiedShape)))));
                string Units(Board b)=>string.Join("|",b.Pages.Prepend(b.Source).SelectMany(g=>g.childItems).GroupBy(i=>i.identifier)
                    .OrderBy(g=>g.Key).Select(g=>g.Key+"="+g.Sum(i=>i.unitCount)));
                var postTestCompat=typeof(StartupCompatibility).GetField("_disabled",BindingFlags.Static|BindingFlags.NonPublic);
                void Clean()
                {
                    GameWork.Enabled();ModHelper.InterceptCoroutine=null;ModHelper.InterceptBackground=null;SettingsRuntime.Gui!.Close();EmporiumEntry.Instance=null;
                    postTestCompat?.SetValue(null,0);
                    SmartInsertController.DrainRouteFallbacks();
                }
                void BaselineDrop(Board b,GameItem i,int amount)
                {
                    if(!i.MayRemove()||i.parentInventory!=b.Source)return;
                    // Fixture's single native delegate uses GraphUtils. Positive-slot/zero retries are
                    // tested explicitly below to distinguish actual single and group IL.
                    GraphUtils.TryAcceptAll(b.Owner,i,Math.Min(amount,i.unitCount));
                }
                foreach(var kind in new[]{"host-paused","host-null","host-throws","disposed","settings-open","option","batch-option","name-option","auto-insert-option",
                    "closed-option","epoch","lifecycle","orientation","mode","unfocused","source-window-closed","source-window-rebound","source-count","partial-drag",
                    "source-pose","source-parent","source-uid","source-id","source-not-removable","source-not-sortable","source-destroyed",
                    "target-visibility","selected-tab","target-rebound","target-destroyed","page-admission","compatibility","budget","target-full","scene-change","stopped"})
                {
                    string Run(bool modRoute,bool facility)
                    {
                        Clean();var b=Setup(facility:facility,count:2,w:4,h:3);
                        SettingsRuntime.SetShortcutPreserve(false);SettingsRuntime.SetBatchPageRoom(false);SettingsRuntime.SetReferenceTabNames(false);
                        var item=Item("water_tank","FOOD",0,0,units:kind=="source-count"||kind=="partial-drag"?4:1);
                        item.StackLimit=10;b.Source.Add(item);b.Pages[1].Add(Item("water_tank","FOOD",3,2));
                        if(modRoute){Drop(b,item);Need(SmartInsertController.PendingCount==1&&Landed(b,item)==0,"native exact lookup was intercepted: "+kind);}
                        else SettingsRuntime.SetRouteByContents(false);
                        switch(kind)
                        {
                            case "host-paused": if(modRoute)GameWork.Rejected("contract");break;
                            case "host-null": if(modRoute)ModHelper.InterceptCoroutine=_=>null;break;
                            case "host-throws": if(modRoute)ModHelper.InterceptCoroutine=_=>throw new InvalidOperationException("host fixture");break;
                            case "disposed": if(modRoute){SmartInsertController.Tick();GameWork.DisposeCoroutines();}break;
                            case "settings-open": SettingsRuntime.Gui!.Model.IsOpen=true;break;
                            case "option":SettingsRuntime.SetRouteByContents(false);break;
                            case "batch-option":SettingsRuntime.SetBatchPageRoom(true);break;
                            case "name-option":SettingsRuntime.SetReferenceTabNames(true);break;
                            case "auto-insert-option":SettingsRuntime.SetAutoInsert(true);break;
                            case "closed-option":SettingsRuntime.SetIncludeHiddenPages(true);break;
                            case "epoch":SmartInsertController.Cancel("contract-epoch");break;
                            case "lifecycle":SmartArrangeMod.Invalidate();break;
                            case "orientation":SettingsRuntime.SetDefaultOrientation(false);break;
                            case "mode":SettingsRuntime.SetShortcutPreserve(true);break;
                            case "unfocused":Application.isFocused=false;break;
                            case "source-window-closed":WindowsHandler.current!.visibleWindows[0].Visible=false;break;
                            case "source-window-rebound":WindowsHandler.current!.visibleWindows[0].childElement=new GameGridInventory(3,3);break;
                            case "source-count":item.unitCount=2;break;
                            case "partial-drag":item.MaxRemovable=2;break;
                            case "source-pose":item.modifiedShape.minX=2;break;
                            case "source-parent":b.Source.Expel(item);b.Pages[1].Add(item);break;
                            case "source-uid":item.uniqueId++;break;
                            case "source-id":item.identifier="replacement";break;
                            case "source-not-removable":item.Removable=false;break;
                            case "source-not-sortable":b.Source.CanSort=false;break;
                            case "source-destroyed":item.Destroyed=true;break;
                            case "target-visibility":b.Owner.contentWindow!.Visible=true;break;
                            case "selected-tab":b.Tabs.selected=1;break;
                            case "target-rebound":b.Owner.contentWindow=new PixelWindow();break;
                            case "target-destroyed":((GameItemElement)b.Owner).Destroyed=true;break;
                            case "page-admission":foreach(var g in b.Pages)g.Admit=_=>false;break;
                            case "compatibility":if(modRoute)postTestCompat!.SetValue(null,1<<(int)CompatFeature.MakeRoom);break;
                            case "budget":if(modRoute)b.Pages[1].OnShapeCheck=()=>
                            {
                                if(SmartInsertController.NativeFallbackRunning)return;
                                b.Pages[1].OnShapeCheck=null;
                                throw new OperationCanceledException("injected routing budget stop");
                            };break;
                            case "target-full":
                                b.Owner.contentWindow!.Visible=true;
                                b.Pages[1].Expel(b.Pages[1].childItems.Single());
                                foreach(var g in b.Pages)g.Add(Item("obstacle","MATERIAL",0,0,4,3));break;
                            case "scene-change":SmartInsertController.Cancel("scene-changed");break;
                            case "stopped":SmartInsertController.Cancel("host-stopped",silent:true);break;
                        }
                        string total=Units(b);
                        if(modRoute)
                        {
                            RunPending();SmartInsertController.Tick();
                            bool discarded=kind is "scene-change" or "stopped";
                            Need(MelonLogger.Lines.Count(l=>l.Contains("SIA_ROUTE_FALLBACK"))==(discarded?0:1),"exactly one fallback or old-world discard: "+kind);
                            if(!discarded)
                            {
                                bool placed=Landed(b,item)>0&&kind!="source-parent"||item.unitCount<(kind=="source-count"?2:kind=="partial-drag"?4:1);
                                string result=SmartInsertFeedback.FacilityFailureText(SmartInsertFeedback.Now)?.Text??"";
                                Need(result==(placed?"Content-based tab selection did not complete. Items were placed using the game's rules.":"No room."),
                                    "short non-room-making localized notice: "+kind+" was "+result);
                            }
                            Need(PostInsertArrange.PendingCount==0&&!ArrangeUndo.StartLatest()&&!SmartInsertController.Busy&&SmartInsertController.PendingCount==0,"no room-making or undo published: "+kind);
                        }
                        else if(kind is not ("source-parent" or "source-uid" or "source-id" or "source-destroyed" or "target-destroyed" or
                            "target-rebound" or "scene-change" or "stopped"))
                            BaselineDrop(b,item,kind=="source-count"||kind=="partial-drag"?4:1);
                        Need(Units(b)==total,"exact quantities conserved: "+kind);
                        return Canonical(b);
                    }
                    foreach(bool facility in new[]{false,true})
                    {
                        string reference=Run(false,facility);
                        Need(Run(true,facility)==reference,"matches current vanilla drop or guarded stale identity: "+kind+" facility="+facility);
                    }
                    Console.WriteLine("ROUTE_RECOVERY_CAUSE PASS "+kind);
                }
                foreach(bool facility in new[]{false,true})
                foreach(string failure in new[]{"before-commit","s-and-native-throw","s-and-native-split-throw","s-and-native-receipt-then-error","s-and-native-merge-then-error"})
                {
                    string Run(bool injected)
                    {
                        Clean();var b=Setup(facility:facility,count:2,w:8,h:6);SettingsRuntime.SetShortcutPreserve(false);
                        var a=Item("a","FOOD");var n=Item("n","DOCUMENT",2,1,units:failure.Contains("split")?3:1);
                        var c=Item("c","WATER",3,1);b.Source.Add(a);b.Source.Add(n);b.Source.Add(c);
                        b.Pages[1].Add(Item("food","FOOD",6,5));
                        if(failure.Contains("split"))b.Pages[0].InsertLimit=1;
                        if(failure.Contains("merge"))
                        {
                            // The two-unit stack cannot take the whole three-unit group, and no
                            // direct cell on this page can take all three. Native can merge.
                            b.Pages[0].InsertLimit=2;
                            var merge=Item("n","DOCUMENT",7,5,units:2);merge.StackLimit=3;n.StackLimit=3;n.unitCount=3;b.Pages[0].Add(merge);
                        }
                        string total=Units(b);bool hit=false;
                        var subject=failure.Contains("then-error")?c:n;
                        if(injected)
                        {
                            if(failure=="before-commit")b.Pages[1].AfterAccept=i=>
                            {if(!hit&&ReferenceEquals(i,a)){hit=true;throw new InvalidOperationException("fixture after direct attach");}};
                            else b.Pages[0].AfterAccept=i=>
                            {
                                if(hit||SmartInsertController.NativeFallbackRunning||!ReferenceEquals(i,subject)&&!(failure.Contains("split")&&i.identifier=="n"))return;
                                Need(ReferenceEquals(a.parentInventory,b.Pages[1]),"first routed stage was already committed");
                                if(failure.Contains("then-error"))Need(n.unitCount>0&&(ReferenceEquals(n.parentInventory,b.Pages[0])||failure.Contains("merge")&&n.unitCount==1),"native receipt occurred before error");
                                hit=true;throw new InvalidOperationException("fixture after native attach");
                            };
                        }
                        else SettingsRuntime.SetRouteByContents(false);
                        Group(b,a,n,c);RunPending();
                        if(injected)Need(hit&&MelonLogger.Lines.Count(l=>l.Contains("SIA_ROUTE_FALLBACK")&&l.Contains("result=native-inserted"))==1&&
                            !ArrangeUndo.StartLatest(),"verified rollback followed by one fresh native pass: "+failure);
                        Need(Units(b)==total,"mixed or split route conserved units: "+failure);
                        return Canonical(b);
                    }
                    Need(Run(true)==Run(false),"mixed committed stages restored before replay: "+failure+" facility="+facility);
                    Console.WriteLine("ROUTE_RECOVERY_ROLLBACK PASS "+failure+" facility="+facility);
                }
                foreach(var locale in new[]{"zh-Hans","en","ru"})
                foreach(bool success in new[]{false,true})
                {
                    Clean();var b=Setup(true,2);LocHelper.Code=locale;GameLanguage.Refresh();
                    var i=Item("water_tank","WATER");b.Source.Add(i);Drop(b,i);
                    if(!success)foreach(var g in b.Pages)g.Admit=_=>false;
                    SmartInsertController.Cancel("contract-language");
                    string expectedNotice=(locale,success) switch
                    {
                        ("zh-Hans",true)=>"按内容选页未完成，已按原版放入。",("zh-Hans",false)=>"放不下。",
                        ("ru",true)=>"Не удалось выбрать вкладку по содержимому. Предметы размещены по правилам игры.",("ru",false)=>"Нет места.",
                        (_,true)=>"Content-based tab selection did not complete. Items were placed using the game's rules.",_=>"No room."
                    };
                    Need(SmartInsertStatusGui.SelectText(SmartInsertFeedback.Now)==expectedNotice,"actual overlay wording "+locale+" success="+success);
                }
                foreach(string source in new[]{"purchase-grid","not-owned","delivery-owned","machine-output"})
                {
                    Clean();var b=Setup(true,2);LocHelper.Code="en";GameLanguage.Refresh();
                    var i=Item("water_tank","FOOD",units:1);b.Source.Add(i);b.Pages[1].Add(Item("water_tank","FOOD"));
                    if(source=="purchase-grid")EmporiumEntry.Instance=new(){bazarLeftinvElement=b.Source};
                    if(source=="not-owned")i.FixtureOwned=false;
                    if(source=="machine-output"){b.Source.CanSort=false;b.Source.handler.parent=new MachineryPanel("output",b.Source).handler;}
                    bool native=source is "purchase-grid" or "not-owned";
                    int receipts=0;b.Pages[0].AfterAccept=_=>receipts++;
                    Drop(b,i);
                    Need(SmartInsertController.PendingCount==(native?0:1),"commerce is not intercepted; owned delivery/output can route");
                    if(!native){SmartInsertController.Cancel("contract-recover-"+source);RunPending();}
                    Need(Landed(b,i)==1&&receipts==1&&!ArrangeUndo.StartLatest(),"one native transfer, no extra undo: "+source);
                }
                {
                    Clean();var b=Setup(true,2);var subject=Item("water_tank","FOOD");b.Source.Add(subject);
                    b.Pages[1].Add(Item("food","FOOD"));Drop(b,subject);
                    b.Pages[1].AfterAccept=i=>{if(ReferenceEquals(i,subject))throw new InvalidOperationException("first direct rejection");};
                    b.Pages[0].AfterAccept=i=>{if(ReferenceEquals(i,subject))throw new InvalidOperationException("native callback also faulted");};
                    string initial=Units(b);RunPending();
                    Need(Units(b)==initial&&ReferenceEquals(subject.parentInventory,b.Source)&&
                        MelonLogger.Lines.Count(l=>l.Contains("SIA_ROUTE_FALLBACK")&&l.Contains("result=native-error"))==1,
                        "an exception during native fallback restores this slot and never retries");
                }
                {
                    Clean();var b=Setup(true,2);var i=Item("same","FOOD");b.Source.Add(i);b.Pages[1].Add(Item("same","FOOD"));
                    Drop(b,i);ItemMouseDragHandler.current=new(){IsDraggingItem=true};SmartInsertController.Cancel("new-drag");
                    Need(Landed(b,i)==0,"fallback waits while another native drag is active");
                    ItemMouseDragHandler.current=null;
                    Drop(b,i);RunPending();
                    Need(Landed(b,i)==2&&b.Pages.SelectMany(g=>g.childItems).Count(x=>ReferenceEquals(x,i))==1,
                        "a newer claimed gesture supersedes the stale receipt without duplication");
                }
                harmony.Patch(AccessTools.Method(typeof(SlotMarker),nameof(SlotMarker.TryAcceptOnce)),
                    prefix:new HarmonyMethod(typeof(ContentRoutingChecks),nameof(BeforeBatchAccept)));
                foreach(bool groupMode in new[]{false,true})
                {
                    Clean();var b=Setup(true,2);var i=Item("water_tank","WATER");b.Source.Add(i);
                    if(groupMode)Group(b,i);else Drop(b,i);
                    int calls=0;
                    RejectBatchAcceptance=()=>SmartInsertController.NativeFallbackRunning&&++calls==1;
                    try{SmartInsertController.Cancel("contract-zero-accept");RunPending();}
                    finally{RejectBatchAcceptance=null;}
                    Need(calls==(groupMode?1:2)&&Landed(b,i)==(groupMode?0:1),
                        "positive slot with zero accepted: single retries, group stops as in native IL");
                }
                {
                    Clean();var b=Setup(true,2);var a=Item("a","FOOD");var n=Item("n","DOCUMENT",1,1);
                    b.Source.Add(a);b.Source.Add(n);b.Pages[1].Add(Item("food","FOOD",6,5));
                    b.Pages[0].AfterAccept=i=>
                    {
                        if(!ReferenceEquals(i,n))return;
                        // No longer possible to reverse the earlier routed placement. Do not
                        // risk a second placement over this externally protected result.
                        b.Pages[1].BeforeExpel=o=>{if(ReferenceEquals(a,o))throw new InvalidOperationException("fixture restore refused");};
                        throw new InvalidOperationException("later native callback error");
                    };
                    string total=Units(b);Group(b,a,n);RunPending();
                    Need(Units(b)==total&&Landed(b,a)==2&&Landed(b,n)==0&&
                        MelonLogger.Lines.Any(l=>l.Contains("result=rollback-not-verified"))&&!ArrangeUndo.StartLatest(),
                        "unverified compensating rollback cannot replay or publish undo");
                }
                {
                    Clean();var b=Setup(true,2);SettingsRuntime.SetArrangeAfterInsert(true);
                    var i=Item("water_tank","WATER");b.Source.Add(i);Drop(b,i);
                    var observing=PostInsertArrange.Begin(i);
                    SmartInsertController.Cancel("contract-native-accept-observer");PostInsertArrange.Finish(observing,true);
                    Need(Landed(b,i)==1&&PostInsertArrange.PendingCount==0&&!ArrangeUndo.StartLatest(),
                        "recovery cannot queue post-sort or publish undo even inside a gesture observer");
                }
                Console.WriteLine($"PAGE_ROUTING_RECOVERY PASS checks={checks}");
                return 0;
            }


            if(Environment.GetEnvironmentVariable("SIA_SYNCHRONOUS_HOST")=="1")
            {
                // The real scheduler calls MoveNext inline; only a yielding iterator gets queued.
                int ended=0,started=0;
                object? Inline(IEnumerator routine)
                {
                    started++;
                    if(routine.MoveNext())return MelonCoroutines.Start(routine);
                    ended++;return null;
                }
                ModHelper.InterceptBackground=work=>{work(CancellationToken.None);return true;};
                void CheckHost(string path)
                {
                    GameWork.TickHost();
                    Need(GameWork.AutomaticAllowed&&!MelonLogger.Lines.Any(l=>l.Contains("SIA_HOST_REJECTED")||l.Contains("SIA_SORT_ERROR"))&&
                        !ArrangeFeedback.OverlayText(SmartInsertFeedback.Now).Contains("temporarily stopped SIA"),path+" no false rejection, pause, error or prompt");
                }
                void FirstStep(string name,Action scenario)
                {
                    // JIT can exhaust the normal capture slice on the first run. Retain the
                    // actual frame budget rather than stubbing it; repeat with fresh fixtures.
                    for(int attempt=0;attempt<15;attempt++)
                    {
                        int before=ended, calls=started;
                        scenario();
                        Need(started==calls+1,name+" schedules exactly one job");
                        CheckHost(name);
                        if(ended>before){Console.WriteLine("INLINE_FIRST_STEP PASS "+name);return;}
                    }
                    Need(false,name+" never completed in its first MoveNext");
                }
                ModHelper.InterceptCoroutine=Inline;
                FirstStep("manual-arrange-cancel-before-capture",()=>
                {
                    var b=Setup();b.Source.Add(Item("arrange_subject","MATERIAL",5,4));
                    int eligible=0;string initial=Snapshot(b);
                    SmartArrangeMod.Run(b.Source,stillEligible:()=>++eligible==1);
                    DrainJobs();
                    Need(!SmartArrangeMod.Busy&&b.Source.Validations==0&&Snapshot(b)==initial&&
                        ArrangeFeedback.CurrentNotice?.Outcome==ArrangeOutcome.Cancelled,"manual early cancellation is read-only");
                });
                FirstStep("post-insert-cancel-before-capture",()=>
                {
                    var b=Setup();b.Source.Add(Item("post_insert_subject","FOOD",5,4));
                    SettingsRuntime.SetArrangeAfterInsert(true);
                    var job=new PostInsertArrange.Job(b.Source,b.Source.GetParentItem(),SmartArrangeMod.Lifecycle.Generation);
                    ModHelper.InterceptCoroutine=routine=>{job.Cancel();return Inline(routine);};
                    string initial=Snapshot(b);
                    SmartArrangeMod.RunAfterInsert(job,new());DrainJobs();
                    ModHelper.InterceptCoroutine=Inline;
                    Need(job.Finished&&job.Outcome==ArrangeOutcome.Cancelled&&b.Source.Validations==0&&Snapshot(b)==initial,"automatic early cancellation is complete and read-only");
                    job.DisposeCompleted();
                });
                foreach(bool automatic in new[]{false,true})
                {
                    var b=Setup();b.Source.Add(Item("arrange_subject","MATERIAL",5,4));
                    var initial=Snapshot(b);int start=started;
                    if(automatic)
                    {
                        SettingsRuntime.SetArrangeAfterInsert(true);
                        var job=new PostInsertArrange.Job(b.Source,b.Source.GetParentItem(),SmartArrangeMod.Lifecycle.Generation);
                        SmartArrangeMod.RunAfterInsert(job,new());DrainJobs();
                        Need(job.Finished&&job.Outcome==ArrangeOutcome.Applied,"automatic result published");
                        job.DisposeCompleted();
                    }
                    else {SmartArrangeMod.Run(b.Source);DrainJobs();}
                    Need(started==start+1&&!SmartArrangeMod.Busy&&b.Source.Validations>0&&b.Source.Recomputes==b.Source.Validations&&
                        Snapshot(b)!=initial,"yielding arrangement completes and refreshes, automatic="+automatic);
                    CheckHost("yielding arrangement");
                }
                FirstStep("open-room-making-stack",()=>
                {
                    var b=Setup();var target=b.Pages[0];
                    WindowsHandler.current!.visibleWindows.Add(new PixelWindow{Visible=true,childElement=target});
                    SettingsRuntime.SetAutoInsert(true);
                    var donor=Item("stack","MATERIAL",units:2);donor.StackLimit=10;b.Source.Add(donor);
                    var receiver=Item("stack","MATERIAL",units:2);receiver.StackLimit=10;target.Add(receiver);
                    var request=SmartInsertController.Capture(target,new[]{((GameItem)donor,2)});
                    Need(request!=null,"room-making request");
                    SmartInsertController.Queue(request!);RunPending();SmartInsertController.Tick();
                    Need(receiver.unitCount==4&&donor.unitCount==0&&!SmartInsertController.Busy&&SmartInsertController.PendingCount==0,"stack received once, no repeat");
                });
                typeof(SmartArrangeMonoMod).GetMethod("StartPrewarm",BindingFlags.Instance|BindingFlags.NonPublic)!.Invoke(mod,null);
                Need(SmartArrangeMonoMod.BatchRoutingReady,"production planning prewarm ready");
                foreach(bool experimental in new[]{false,true})
                FirstStep("page-routing-experiment-"+experimental,()=>
                {
                    var b=Setup(facility:!experimental,count:2);
                    SettingsRuntime.SetBatchPageRoom(experimental);
                    var donor=Item("fruit","FOOD");b.Source.Add(donor);b.Pages[1].Add(Item("fruit","FOOD"));
                    int callbacks=0;b.Pages[1].AfterAccept=_=>callbacks++;
                    Drop(b,donor);RunPending();SmartInsertController.Tick();
                    Need(Landed(b,donor)==2&&Receipts.Count(x=>ReferenceEquals(x.Item,donor))==1&&!SmartInsertController.Busy&&
                        SmartInsertController.PendingCount==0&&callbacks==1,"route receives once and the native refresh callback runs once");
                    SettingsRuntime.SetBatchPageRoom(false);
                });
                foreach(bool altCancelled in new[]{true,false})
                {
                    Action scenario=()=>
                    {
                        var b=Setup();SettingsRuntime.SetFixedPlacement(true);
                        var item=Item("alt_subject","MATERIAL",1,1);b.Source.Add(item);
                        EmporiumEntry.Instance=new(){invElement=b.Source};
                        var target=GridShape.Rect(1,1,2,1);
                        var initial=Snapshot(b);
                        if(altCancelled)ModHelper.InterceptCoroutine=routine=>{FixedPlacementController.Cancel();return Inline(routine);};
                        FixedPlacementController.Start(FixedPlacementController.Capture(b.Source,item,target,1,new()));DrainJobs();
                        ModHelper.InterceptCoroutine=Inline;
                        Need(!FixedPlacementController.Busy&&(altCancelled?
                            Snapshot(b)==initial&&b.Source.Validations==0:
                            UndoInventory.Geometry(item.modifiedShape)==UndoInventory.Geometry(target)&&
                            b.Source.Validations>0&&b.Source.Recomputes==b.Source.Validations),"Alt result and refresh, cancelled="+altCancelled);
                    };
                    if(altCancelled)FirstStep("alt-cancel-before-capture",scenario);
                    else {int start=started;scenario();Need(started==start+1,"Alt schedules once");CheckHost("yielding Alt");}
                }
                FirstStep("arrange-undo",()=>
                {
                    var b=Setup();var item=Item("bottled_water","WATER",1,1);b.Source.Add(item);
                    var initial=UndoInventory.Capture(b.Source);
                    item.modifiedShape=GridShape.Rect(1,1,2,1);
                    ArrangeUndo.Remember(UndoInventory.Finish(b.Source,initial));
                    Need(ArrangeUndo.StartLatest(),"completed undo still reports accepted");DrainJobs();
                    Need(!ArrangeUndo.StartLatest()&&item.modifiedShape.minX==1&&b.Source.Validations==1&&b.Source.Recomputes==1,
                        "undo restored once, validate and background exactly once, journal consumed");
                });
                FirstStep("insertion-undo",()=>
                {
                    ModHelper.InterceptCoroutine=null;
                    var b=Setup();var item=Item("fruit","FOOD");b.Source.Add(item);
                    b.Pages[1].Add(Item("fruit","FOOD"));var initial=Snapshot(b);
                    Drop(b,item);RunPending();
                    Need(Landed(b,item)==2,"routed receipt can be undone");
                    ModHelper.InterceptCoroutine=Inline;
                    Need(ArrangeUndo.StartLatest(),"synchronous insertion undo is accepted");DrainJobs();
                    Need(Snapshot(b)==initial&&b.Pages[1].Validations>0&&b.Pages[1].Recomputes>0&&!ArrangeUndo.StartLatest(),
                        "restore source/target once and consume insertion journal");
                    // Count only the explicit synchronous undo (the default fixture scheduled the drop).
                });
                foreach(string change in new[]{"membership","added-member","pose","count","lock","type"})
                {
                    var b=Setup();var item=Item("bottled_water","WATER",1,1);item.Name="Bottled Water (localized)";b.Source.Add(item);
                    var initial=UndoInventory.Capture(b.Source);
                    item.modifiedShape=GridShape.Rect(1,1,2,1);
                    ArrangeUndo.Remember(UndoInventory.Finish(b.Source,initial));
                    switch(change)
                    {
                        case "membership": b.Source.childItems.Remove(item);break;
                        case "added-member": b.Source.Add(Item("extra_item","WATER",3,1));break;
                        case "pose": item.modifiedShape.minX=3;break;
                        case "count": item.unitCount++;break;
                        case "lock": item.Pinned=true;break;
                        case "type": item.itemTypes.Add("DRINK");break;
                    }
                    string movedId=change=="added-member"?"extra_item":"bottled_water",reason=change=="added-member"?"membership":change;
                    var staleBefore=Snapshot(b);
                    Need(ArrangeUndo.StartLatest(),"stale journal consumed by coroutine");DrainJobs();
                    Need(MelonLogger.Lines.Count(l=>l=="SIA_UNDO_REFUSED item="+movedId+" change="+reason)==1&&
                        Snapshot(b)==staleBefore&&b.Source.Validations==0&&b.Source.Recomputes==0&&!ArrangeUndo.StartLatest(),change+" refusal is read-only, logs once and consumes stale journal");
                    foreach(var (locale,messagePart) in new[]{("zh-Hans","无法撤销"),("en","Cannot undo"),("ru","Отмена невозможна")})
                    {
                        LocHelper.Code=locale;GameLanguage.Refresh();
                        var feedback=ArrangeFeedback.OverlayText(SmartInsertFeedback.Now);
                        Need(feedback.Contains(messagePart)&&(change=="added-member"||feedback.Contains("Bottled Water (localized)")),change+" locale "+locale);
                    }
                    LocHelper.Code="en";GameLanguage.Refresh();CheckHost(change);
                }
                Setup();
                int unstarted=0;
                IEnumerator Immediate(){yield break;}
                ModHelper.InterceptCoroutine=_=>null;
                Need(!GameWork.StartCoroutine(Immediate(),()=>unstarted++)&&unstarted==1&&!GameWork.AutomaticAllowed&&
                    MelonLogger.Lines.Count(l=>l.Contains("SIA_HOST_REJECTED"))==1,"never entered still rejects and releases once");
                GameWork.TickHost();
                Need(ArrangeFeedback.OverlayText(SmartInsertFeedback.Now).Contains("temporarily stopped SIA"),"genuine rejection shows notice");
                Time.frameCount+=121;GameWork.TickHost();
                Need(!GameWork.AutomaticAllowed,"probe with no entry cannot clear suspension");
                ModHelper.InterceptCoroutine=probe=>{while(probe.MoveNext()){}return null;};
                Time.frameCount+=121;GameWork.TickHost();
                Need(GameWork.AutomaticAllowed&&MelonLogger.Lines.Count(l=>l.Contains("SIA_HOST_RECOVERED"))==1,"probe entry with no handle can clear suspension after successful background probe");
                Console.WriteLine($"SYNCHRONOUS_HOST PASS checks={checks}");
                return 0;
            }


            if(Environment.GetEnvironmentVariable("SIA_OUTPUT_HOST_RECOVERY")=="1")
            {
                System.Collections.IEnumerator Throws()
                {yield return null;throw new InvalidOperationException("fixture routine exception");}
                void Locales(string cn,string en,string ru,bool host=false)
                {
                    var entries=new[]{("zh-Hans",cn),("en",en),("ru",ru)};
                    foreach(var (locale,expected) in entries)
                    {
                        LocHelper.Code=locale;GameLanguage.Refresh();
                        if(!host)SmartInsertFeedback.OutputReceipt(1,2);
                        string observed=host?ArrangeFeedback.OverlayText(SmartInsertFeedback.Now):SmartInsertFeedback.FacilityFailureText(SmartInsertFeedback.Now)?.Text??"";
                        Need(observed.Contains(expected,StringComparison.Ordinal),"localized feedback "+locale+" was "+observed);
                    }
                }
                GameItemElement Source(Board b,int count=4)
                {
                    var item=Item("coffee_bean","FOOD",units:count);item.StackLimit=20;
                    b.Source.Add(item);b.Source.CanSort=false;
                    b.Source.handler.parent=new MachineryPanel("output",b.Source).handler;
                    return item;
                }
                foreach(bool partialOutput in new[]{false,true})
                {
                    var board=Setup(facility:true);var subject=Source(board);
                    var existing=Item("coffee_bean","FOOD",units:3);existing.StackLimit=20;board.Pages[1].Add(existing);
                    int requested=partialOutput?2:4;
                    Need(!InventorySortHelper.CanSort(board.Source)&&BatchInventoryPolicy.IsOutputArea(board.Source),"take-only output role confirmed");
                    Need(PageRouteGesture.CanDeferPreview(board.Owner,subject,requested),"shared preview accepts output");
                    var intent=PageRouteGesture.Begin(board.Owner,new[]{((GameItem)subject,requested)});
                    Need(intent!=null&&intent.Request.Undo.SuppressPublication,"shared release accepts no-undo output");
                    intent!.Intercepted.Add(subject);PageRouteGesture.End(intent,true);
                    subject.unitCount=6;
                    RunPending();
                    Need(existing.unitCount==(partialOutput?5:9)&&subject.unitCount==(partialOutput?4:0),"queued growth keeps explicit amount, whole-drag follows live quantity");
                    Need(!ArrangeUndo.StartLatest(),"output is not added to player undo");
                    Need(SmartInsertFeedback.FacilityFailureText(SmartInsertFeedback.Now)?.Text.Contains("cannot be undone",StringComparison.Ordinal)==true,"explicit no-undo success notice");
                }
                Locales("不可撤销","cannot be undone","нельзя отменить");
                {
                    var board=Setup(facility:true);var output=Source(board);
                    var matching=Item("fruit","FOOD",3,3);board.Pages[1].Add(matching);
                    string held=Snapshot(board);
                    int injected=0;
                    foreach(var page in board.Pages)
                        page.AfterAccept=_=>{injected++;throw new InvalidOperationException("output transfer callback");};
                    Drop(board,output);RunPending();
                    Need(injected>0&&held==Snapshot(board)&&ReferenceEquals(output.parentInventory,board.Source)&&!ArrangeUndo.StartLatest(),
                        "output rollback restores exact source instance after target attached and callback failed");
                }
                foreach(var (change,prefix) in new[]{("count","source-count"),("pose","source-pose"),("closed","source-closed"),("admission","page-admission"),("identity","source-uniqueId")})
                {
                    var board=Setup(facility:true);var subject=Source(board);
                    var intent=PageRouteGesture.Begin(board.Owner,new[]{((GameItem)subject,4)})!;
                    Need(intent!=null,"queue admissible beforeOutput "+change);
                    intent!.Intercepted.Add(subject);PageRouteGesture.End(intent,true);
                    switch(change)
                    {
                        case "count":subject.unitCount=3;break;
                        case "pose":subject.modifiedShape.minX=1;break;
                        case "closed":WindowsHandler.current!.visibleWindows.Clear();break;
                        case "admission":foreach(var tab in board.Pages)tab.Admit=_=>false;break;
                        case "identity":subject.uniqueId++;break;
                    }
                    string beforeOutput=Snapshot(board);
                    RunPending();
                    bool legal=change is "count" or "pose" or "closed";
                    Need((legal?Landed(board,subject)==1&&subject.unitCount==(change=="count"?3:4):beforeOutput==Snapshot(board))&&
                        !ArrangeUndo.StartLatest()&&MelonLogger.Lines.Any(x=>x.Contains("SIA_INSERT_CANCEL")&&x.Contains("reason="+prefix)),
                        "original acceptance or no write, with clear reason: "+change);
                }
                {
                    var board=Setup(facility:true);var item=Source(board);
                    Need(!PageRouteGesture.CanDeferPreview(board.Owner,item,5),"invalid amount leaves preview vanilla");
                    Need(PageRouteGesture.Begin(board.Owner,new[]{((GameItem)item,5)})==null&&MelonLogger.Lines.Any(x=>x.Contains("reason=partial-drag")),"invalid amount leaves release vanilla and names amount");
                    board.Source.handler.parent=new MachineryPanel("module",board.Source).handler;
                    Need(!PageRouteGesture.CanDeferPreview(board.Owner,item,4)&&PageRouteGesture.Begin(board.Owner,new[]{((GameItem)item,4)})==null,"module not allowed by either path");
                    FacilityDropPreview.Clear();
                }
                {
                    var board=Setup(facility:true);var item=Source(board);var beforeOutput=Snapshot(board);
                    ModHelper.InterceptCoroutine=_=>null;
                    var intent=PageRouteGesture.Begin(board.Owner,new[]{((GameItem)item,4)})!;
                    intent.Intercepted.Add(item);PageRouteGesture.End(intent,true);
                    SmartInsertController.Tick();
                    Need(!GameWork.AutomaticAllowed&&Landed(board,item)==1&&SmartInsertController.PendingCount==0&&!SmartInsertController.Busy&&
                        !ArrangeUndo.StartLatest(),"null handle releases request and invokes exactly one original placement with no undo");
                    beforeOutput=Snapshot(board);
                    GameWork.TickHost();
                    Locales("自动功能暂停","Automatic features are paused","приостановлены",host:true);
                    Need(!GameWork.StartCoroutine(Throws())&&MelonLogger.Lines.Count(x=>x.Contains("SIA_HOST_REJECTED"))==1,"duplicate failure does not log again");
                    Need(!PageRouteGesture.CanDeferPreview(board.Owner,item,4)&&PageRouteGesture.Begin(board.Owner,new[]{((GameItem)item,4)})==null,"paused lets native drop and preview through");
                    ModHelper.InterceptCoroutine=null;Time.frameCount+=121;GameWork.TickHost();
                    Need(GameWork.AutomaticAllowed,"recovery after successful host probes");DrainJobs();
                    ModHelper.InterceptBackground=_=>false;
                    try{GameWork.Run(_=>5).GetAwaiter().GetResult();Need(false,"background refusal must cancel");}
                    catch(GameWork.HostRejected){Need(!GameWork.AutomaticAllowed&&beforeOutput==Snapshot(board),"background false schedules nothing");}
                    Time.frameCount+=121;GameWork.TickHost();Need(!GameWork.AutomaticAllowed,"cannot recover while background refuses");
                    ModHelper.InterceptBackground=null;Time.frameCount+=121;GameWork.TickHost();DrainJobs();Need(GameWork.AutomaticAllowed,"background recovery");
                    Need(GameWork.StartCoroutine(Throws()),"coroutine queued");DrainJobs();
                    Need(MelonLogger.Lines.Count(x=>x.Contains("stage=owned-coroutine"))==1&&!SmartInsertController.Busy&&beforeOutput==Snapshot(board),"coroutine exceptions observed once without leaking to Guarded");
                    try{GameWork.Run<int>(_=>throw new InvalidOperationException("fixture worker exception")).GetAwaiter().GetResult();Need(false,"expected worker fault");}
                    catch(InvalidOperationException ex){Need(ex.Message=="fixture worker exception"&&GameWork.AutomaticAllowed&&beforeOutput==Snapshot(board),"worker error remains a fault, not a host refusal");}
                    var loaded=ModLoader.Mods.Single(x=>x.Manifest.ID==MonoDiagnostics.ModId);
                    loaded.IsEnabled=false;Time.frameCount++;
                    Need(!GameWork.Running&&!PageRouteGesture.CanDeferPreview(board.Owner,item,4)&&
                        PageRouteGesture.Begin(board.Owner,new[]{((GameItem)item,4)})==null&&beforeOutput==Snapshot(board),"stop without OnDisable: patches do not claim");
                    Need(!GameWork.Running&&MelonLogger.Lines.Count(x=>x.Contains("SIA_HOST_STOPPED"))==1,"once per stop episode");
                    loaded.IsEnabled=true;Time.frameCount++;Need(GameWork.AutomaticAllowed,"resume when loader again says running");
                }
                Console.WriteLine($"OUTPUT_HOST_RECOVERY PASS checks={checks}");
                return 0;
            }
            if(Environment.GetEnvironmentVariable("SIA_CROSS_PAGE_COMPONENTS")=="1")
            {
                var board=Setup();
                var scope=ClosedInsertScope.Capture(board.Owner,null,false)!;
                var direct=board.Pages[0];var neighbor=board.Pages[1];
                var only=Item("single","FOOD",0,0);direct.Add(only);
                var mixedItem=Item("mixed","FOOD",1,0);var other=Item("mixed","FOOD",2,0);direct.Add(mixedItem);direct.Add(other);
                mixedItem.StackLimit=other.StackLimit=1;
                other.state.dict["DURABILITY"]=new TagState{valueInt=8};
                Need(CrossPageNativeAdmission.Capture(scope,()=>false)==null,"budgeted walk stops without certificate");
                var warehouseAdmission=CrossPageNativeAdmission.Capture(scope,()=>true)!;
                Need(warehouseAdmission.AllowsWarehouse(scope)&&warehouseAdmission.TopologyCurrent(()=>true),"warehouse scope valid without external roots");
                Need(warehouseAdmission.AllowsItemMove(only,direct,neighbor,()=>true),"single warehouse instance allowed");
                var outside=Item("single","FOOD",0,0);board.Source.Add(outside);
                Need(warehouseAdmission.AllowsItemMove(only,direct,neighbor,()=>true),"same ID outside warehouse ignored");
                Need(!warehouseAdmission.AllowsItemMove(mixedItem,direct,neighbor,()=>true),"mixed state type alone rejected");
                other.state.dict.Clear();
                Need(warehouseAdmission.AllowsItemMove(mixedItem,direct,neighbor,()=>true),"equal nonstack state ignores position and unique ID");
                mixedItem.StackLimit=other.StackLimit=5;mixedItem.unitCount=other.unitCount=5;
                Need(warehouseAdmission.AllowsItemMove(mixedItem,direct,neighbor,()=>true),"native directional stack equivalence allowed");
                only.examineWindow=new PixelWindow();
                Need(!CrossPageNativeAdmission.MayMoveWhole(only,direct,neighbor),"examine subtree cannot move");
                only.examineWindow=null;
                var extraPanel=new GameGridInventory(4,4){Owner=board.Owner};
                var extraPeer=Item("single","FOOD",0,0);extraPeer.state.dict["DURABILITY"]=new TagState{valueInt=8};extraPanel.Add(extraPeer);
                board.Row.Panels["extra"]=new MachineryPanel("extra",extraPanel);
                Need(!warehouseAdmission.TopologyCurrent(()=>true),"row changes invalidate certificate");
                var externalPanel=CrossPageNativeAdmission.Capture(scope,()=>true)!;
                Need(externalPanel.AllowsItemMove(only,direct,neighbor,()=>true),"panel after all tabs cannot interleave");
                board.Row.NativePanelOrder=new(){direct,extraPanel,neighbor,board.Pages[2]};
                var interleaved=CrossPageNativeAdmission.Capture(scope,()=>true)!;
                Need(!interleaved.AllowsItemMove(only,direct,neighbor,()=>true),"same-depth interleaved panel is checked");
                Need(!externalPanel.TopologyCurrent(()=>true),"same panel identities reordered invalidate certificate");
                board.Row.NativePanelOrder=null;
                board.Row.searchUsingPriority=true;
                Need(CrossPageNativeAdmission.Capture(scope,()=>true)==null,"priority row excluded");
                board.Row.searchUsingPriority=false;
                Need(CrossPageNativeAdmission.MayMoveWhole(only,direct,neighbor),"whole native removal");
                only.MaxRemovable=0;
                Need(!CrossPageNativeAdmission.MayMoveWhole(only,direct,neighbor),"partial or prohibited removal refuses");
                only.MaxRemovable=1;
                var shape=GridShape.Rect(1,1,0,0);
                Need(CrossPageNativeAdmission.ExactSlot(only,direct,neighbor,shape,null,1)?.numTransfer==1,"actual exact slot API");
                neighbor.Admit=_=>false;
                Need(CrossPageNativeAdmission.ExactSlot(only,direct,neighbor,shape,null,1)==null,"native refusal stays refusal");
                var p4=new SmartInventoryArrange.Core.BatchRouting.CrossPageBoard();
                var allCells=new bool[5,2];for(int y=0;y<2;y++)for(int x=0;x<5;x++)allCells[x,y]=true;
                var dot=new ShapeMask(new[]{new Cell(0,0)});
                var pair=new ShapeMask(new[]{new Cell(0,0),new Cell(1,0)});
                Need(p4.Reset(2,2,1,0)&&p4.AddPage(0,allCells)&&p4.AddPage(1,allCells),"detached geometry initializes");
                Need(p4.AddItem(0,0,1,dot,0,0)&&p4.AddItem(1,1,2,dot,4,1)&&p4.AddItem(2,-1,1,pair,0,0),"geometry indexes original occupants");
                Need(p4.TryRelief(0,0,1,0,0,0,dot,pair,0,0,false,true,1,out var move)&&move.From==0&&move.To==1,"relief finds detached landing");
                Need(!p4.TryRelief(0,0,1,0,0,0,dot,pair,0,0,true,true,1,out _),"locked anchor is not moved");
                Need(p4.TryConsolidate(0,0,1,1,4,1,0,dot,false,true,true,true,1,1,1,2,out _),"pure whole stack candidate");
                Need(!p4.TryConsolidate(0,0,1,1,4,1,0,dot,false,true,true,true,1,0,1,2,out _),"denied native pair remains denied");
                Need(!p4.Capped(3,4,1)&&!p4.Capped(3,2,2),"move weights and area capped using smallest usable page");
                Need(!p4.TryOpenEmpty(2,1,pair,0,true,true,false,1,out _),"E area below threshold rejected");
                Need(p4.TryOpenEmpty(2,1,pair,0,true,true,false,2,out _),"E area at threshold accepted");
                for(int fault=0;fault<=4;fault++)CrossWrite(fault);
                Console.WriteLine($"CROSS_PAGE_COMPONENTS PASS checks={checks} nativeDoubles=True noLiveCommit=True");

                void CrossWrite(int fault)
                {
                    var fixture=Setup();
                    var sourcePage=fixture.Pages[0];var destPage=fixture.Pages[1];
                    bool merge=fault is 2 or 4;
                    var resident=Item("p4_lime","FOOD",2,2,units:merge?2:1);sourcePage.Add(resident);
                    sourcePage.Add(Item("p4_post","DOCUMENT",5,3));
                    var receiver=Item(merge?"p4_lime":"p4_other","FOOD",7,5);
                    receiver.StackLimit=10;resident.StackLimit=10;destPage.Add(receiver);
                    var arrival=Item("p4_new","FOOD",0,0);fixture.Source.Add(arrival);
                    var s=ClosedInsertScope.Capture(fixture.Owner,null,false)!;
                    var r=SmartInsertController.Capture(s.NativeOrder[0].Grid,new[]{((GameItem)arrival,1)},s,selectPage:true)!;
                    Need(r!=null,"capture actual drag request");
                    var certificate=CrossPageNativeAdmission.Capture(s,()=>true)!;
                    var snaps=new[]{fixture.Source,sourcePage,destPage}.Select(x=>new InsertInventorySnapshot(x)).ToArray();
                    foreach(var snap in snaps)foreach(var step in snap.Capture()){}
                    string BeforeOrder()=>string.Join(";",new[]{fixture.Source,sourcePage,destPage}
                        .Select(g=>string.Join("|",g.childItems.Select(i=>i.uniqueId+":"+i.unitCount+":"+UndoInventory.Geometry(i.modifiedShape)))));
                    string before=BeforeOrder();
                    int injected=0;
                    void Fail()
                    {
                        if(injected++==0)throw new InvalidOperationException("injected native cross-page failure");
                    }
                    if(fault==1)sourcePage.AfterExpel=x=>{if(x==resident)Fail();};
                    if(fault==2)receiver.onChangeAmountItemFunc=_=>Fail();
                    if(fault==3)sourcePage.AfterAccept=x=>{if(x==arrival)Fail();};
                    var shift=new ClosedInsertOperation.CrossPageLanding(resident,sourcePage,destPage,resident.unitCount,
                        merge?null:new Placement("resident",1,1,0,dot,"FOOD",false),merge?receiver:null);
                    var add=new ClosedInsertOperation.CrossPageLanding(arrival,fixture.Source,sourcePage,1,
                        new Placement("arrival",2,2,0,dot,"FOOD",false),null);
                    var take=new ClosedInsertOperation(r!).TryCommitCrossPageWitness(certificate,new[]{shift},new[]{add},snaps,
                        FixedRules.Revision,()=>true,()=>true,2_000_000);
                    if(fault is 0 or 4)
                    {
                        Need(take!=null&&ReferenceEquals(arrival.parentInventory,sourcePage),"all arrivals and moves committed once");
                        Need(merge?resident.parentInventory==null&&receiver.unitCount==3:
                            ReferenceEquals(resident.parentInventory,destPage),"old resident moved as a whole");
                        take!.Undo.Execute(()=>true);
                        Need(BeforeOrder()==before,"undo restores identities, quantities, poses and page order");
                    }
                    else
                    {
                        Need(injected>0&&take==null,"real native mutation failure was injected, no partial receipt");
                        Need(BeforeOrder()==before&&ReferenceEquals(resident.parentInventory,sourcePage),"verified rollback restores original instances and order");
                    }
                }
                return 0;
            }

            if(Environment.GetEnvironmentVariable("SIA_BATCH_ROUTE_ROLLBACK")=="1")
            {
                bool cold=true;
                Need(!SmartArrangeMonoMod.BatchRoutingReady,"cold path initially unready");
                string dropBaseline=RunBatchFault(0,false,false);
                Need(RunBatchFault(0,true,false)==dropBaseline,"cold opt-in uses unchanged fallback");
                harmony.Patch(AccessTools.Method(typeof(SlotMarker),nameof(SlotMarker.TryAcceptOnce)),
                    prefix:new HarmonyMethod(typeof(ContentRoutingChecks),nameof(BeforeBatchAccept)));
                var method=typeof(SmartArrangeMonoMod).GetMethod("StartPrewarm",BindingFlags.Instance|BindingFlags.NonPublic)!;
                ModHelper.InterceptBackground=run=>{run(default);return true;};
                method.Invoke(mod,null);
                Need(SmartArrangeMonoMod.BatchRoutingReady,"synthetic prewarm reaches ready state");
                cold=false;
                _=RunBatchFault(0,true,false);
                for(int step=1;step<=3;step++)
                    Need(RunBatchFault(step,true,false)==dropBaseline,"failure restores and yields original results at step "+step);
                Need(RunBatchFault(4,true,false)==dropBaseline,"callback exception restores and legacy results match");
                Need(RunBatchFault(2,true,true)==RunBatchFault(0,false,true),"stack merge before later failure restores then uses old route");
                var room=Setup(w:4,h:2);
                SettingsRuntime.SetReferenceTabNames(false);SettingsRuntime.SetBatchPageRoom(true);
                SettingsRuntime.SetAutoInsert(true);SettingsRuntime.SetIncludeHiddenPages(true);
                var a=Item("food_resident","FOOD",1,0);var b=Item("food_resident","FOOD",2,1);
                room.Pages[2].Add(a);room.Pages[2].Add(b);
                var wide=Item("test_food_wide","FOOD",0,0,2,2);
                room.Source.Add(wide);
                room.Pages[0].Admit=i=>i!=wide;room.Pages[1].Admit=i=>i!=wide;
                string original=Snapshot(room);
                Group(room,wide);RunPending();
                Need(Landed(room,wide)==3&&Receipts.Any(x=>ReferenceEquals(x.Item,wide)&&!x.Native),"whole-batch room tried a matching page");
                Need(ArrangeUndo.StartLatest(),"local moves and landing publish one undo");DrainJobs();
                Need(Snapshot(room)==original,"local moves and landing undo restores original instances");
                ModHelper.InterceptBackground=null;
                Console.WriteLine($"BATCH_ROUTE_ROLLBACK PASS checks={checks}");
                return 0;

                string RunBatchFault(int fault,bool enabled,bool merge)
                {
                    serial=8200;
                    var board=Setup();
                    SettingsRuntime.SetReferenceTabNames(false);
                    SettingsRuntime.SetBatchPageRoom(enabled);
                    var items=new[]{Item("p3_food","FOOD",1,1,units:merge?2:1),
                        Item("p3_med","MEDICINE",2,1),Item("p3_metal","MATERIAL",3,1)};
                    var stack=Item(merge?"p3_food":"old_food","FOOD",7,5,units:merge?2:1);
                    stack.StackLimit=merge?10:1; items[0].StackLimit=stack.StackLimit;board.Pages[2].Add(stack);
                    foreach(var x in items)board.Source.Add(x);
                    string before=Snapshot(board);
                    int count=0;bool injected=false,restoredBeforeLegacy=false;
                    int stackBefore=stack.unitCount;
                    RejectBatchAcceptance=fault==0?null:()=>
                    {
                        if(injected&&!restoredBeforeLegacy)
                        {
                            Need(Snapshot(board)==before,"all instances restored before first legacy write");
                            restoredBeforeLegacy=true;
                            return false;
                        }
                        if(fault==4||++count!=fault)return false;
                        if(merge)Need(stack.unitCount==stackBefore+2,"native stack really merged before injected rejection");
                        injected=true;
                        return true;
                    };
                    if(fault==4)
                        foreach(var page in board.Pages)
                            page.AfterAccept=_=>
                            {
                                if(++count!=2)return;
                                injected=true;
                                throw new InvalidOperationException("injected native post-accept callback");
                            };
                    try{Group(board,items);RunPending();}
                    finally{RejectBatchAcceptance=null;}
                    if(fault!=0)Need(injected&&restoredBeforeLegacy,"injection and pre-fallback verification exercised "+fault);
                    var result=Snapshot(board);
                    if(fault==0&&enabled&&!cold)
                        Need(items.All(item=>Receipts.Any(x=>ReferenceEquals(x.Item,item)&&!x.Native)),"warm trial committed every item through its atomic route");
                    bool undone=ArrangeUndo.StartLatest();DrainJobs();
                    Need(undone&&Snapshot(board)==before,"one undo restores every original instance");
                    return result;
                }
            }

            if(Environment.GetEnvironmentVariable("SIA_NAME_RANK_MATRIX") is {} matrixPath)
            {
                bool compareOlder=Environment.GetEnvironmentVariable("SIA_NAME_RANK_BASELINE")=="1";
                var settings=typeof(SmartArrangeMonoMod).GetMethod("StartPrewarm",BindingFlags.Instance|BindingFlags.NonPublic)!;
                ModHelper.InterceptBackground=work=>{work(default);return true;};
                settings.Invoke(mod,null);
                Need(SmartArrangeMonoMod.BatchRoutingReady,"production experimental prewarm ready");
                const string needle="black_injector",fruit="nutrifruit",med="MEDICAL_TOOL",foodTag="FOOD";
                var dictionary=NamedTabCatalog.Default;
                var literal=new NamedTabCatalog(new StringReader("item\tblack_injector\tfixture\tzh\t针管"));
                var scenarios=new[]{
                    ("neutral-default",needle,med,"标签页1","医疗",1,"S+ > T2"),
                    ("neutral-unknown",needle,med,"随意命名x","医疗",1,"S+ > T2"),
                    ("fallback-existing",fruit,foodTag,"杂物","食物",1,"S > T2 (fallback)"),
                    ("category-existing",fruit,foodTag,"食物2","食物",1,"S+ > T2"),
                    ("conflicting-existing",needle,med,"食物","医疗",1,"S > T2 (other category)"),
                    ("foreign-specific",needle,med,"免疫宁注射器","医疗",1,"S > T2 (other item)"),
                    ("specific-over-neutral",needle,med,"标签页1","赛纳普斯注射器",2,"T1 > S+"),
                    ("specific-over-compatible",needle,med,"医疗","赛纳普斯注射器",2,"T1 > S+"),
                    ("compatible-vs-native",fruit,foodTag,"食物2","随意命名x",1,"S+ ties use native order")
                };
                string[] frozenTitles={"吃喝","枪库","药柜2","配件","弹匣","武器库1","Potable water","medkits","обоймы","Оружейка2","Misc7","食物2","Raw stock","軍火","饮用水","工具柜"};
                File.WriteAllLines(Path.Combine(Path.GetDirectoryName(matrixPath)!,"rank-captions.jsonl"),
                    frozenTitles.Select(caption=>{var name=dictionary.Parse(caption);return JsonConvert.SerializeObject(new{caption,name.Items,name.Tags,name.Fallback});}));
                using var writer=new StreamWriter(matrixPath);
                foreach(var (key,id,tag,stockTitle,blankTitle,goldTab,tier) in scenarios)
                {
                    if(!compareOlder)
                    {
                        var stockIndex=new PageContentIndex();stockIndex.Add(id,1,1,new[]{tag});
                        var boardIndex=new[]{(1,stockIndex),(2,new PageContentIndex())};
                        var titles=new Dictionary<int,NamedTabCatalog.Name>{{1,dictionary.Parse(stockTitle)},{2,dictionary.Parse(blankTitle)}};
                        Need(NamedTabPreference.Rank(id,new[]{tag},boardIndex,titles).First().Tab.Tab==goldTab,"unit tier "+key);
                        if(id==needle)
                        {
                            titles[2]=literal.Parse("针管");
                            Need(NamedTabPreference.Rank(id,new[]{tag},boardIndex,titles).First().Tab.Tab==2,"literal exact fixture 针管 is T1 "+key);
                        }
                    }
                    foreach(bool exp in new[]{false,true})
                    foreach(bool names in new[]{false,true})
                    foreach(bool facility in new[]{false,true})
                    {
                        serial=200_000;var board=Setup(facility:facility,count:2,w:6,h:4);
                        SettingsRuntime.SetBatchPageRoom(exp);SettingsRuntime.SetReferenceTabNames(names);
                        board.Tabs.SetCaption(0,stockTitle);board.Tabs.SetCaption(1,blankTitle);
                        var stock=Item(id,tag,4,2);board.Pages[0].Add(stock);
                        var incoming=Item(id,tag);board.Source.Add(incoming);
                        var priorGrid=Snapshot(board);var priorPose=UndoInventory.Geometry(stock.modifiedShape);
                        Drop(board,incoming);RunPending();int landed=Landed(board,incoming);
                        int want=names?goldTab:1;
                        if(!compareOlder)Need(landed==want,"runtime "+key+" experiment="+exp+" names="+names+" facility="+facility+" goldTab "+want+" got "+landed);
                        Need(landed!=0&&ReferenceEquals(stock.parentInventory,board.Pages[0])&&UndoInventory.Geometry(stock.modifiedShape)==priorPose,"full receipt without priorPose move "+key);
                        bool undo=ArrangeUndo.StartLatest();DrainJobs();
                        Need(undo&&Snapshot(board)==priorGrid,"undo restores "+key);
                        writer.WriteLine(JsonConvert.SerializeObject(new{key,id,tier,stockTitle,blankTitle,exp,names,facility,landed,units=1,residentMoves=0,undo}));
                    }
                }
                Console.WriteLine($"NAME_RANK_MATRIX PASS compareOlder={compareOlder} cases={scenarios.Length*8} checks={checks}");
                return 0;
            }
            if(Environment.GetEnvironmentVariable("SIA_NAMED_TAB_FIXTURES") is {} namedDirectory)
                return NamedFixtures(namedDirectory);

            int NamedFixtures(string directory)
            {
                var parser=NamedTabCatalog.Default;
                static Newtonsoft.Json.Linq.JArray Corpus(string resource)
                {
                    using var stream=typeof(ContentRoutingChecks).Assembly.GetManifestResourceStream(resource)!;
                    using var reader=new StreamReader(stream);
                    return Newtonsoft.Json.Linq.JArray.Parse(reader.ReadToEnd());
                }
                var input=Corpus("NamedTabOriginalNames");
                var parsed=new List<object>();
                int parseMismatches=0;
                foreach(var row in input)
                {
                    string caption=(string)row["caption"]!;
                    var name=parser.Parse(caption);
                    var probes=row["tests"]!.Select(p=>
                    {
                        var tags=p["tags"]!.Values<string>().Select(x=>x!).ToArray();
                        string id=(string)p["id"]!;
                        return new {id,tags,expected=(int)p["strength"]!,actual=name.Match(id,tags)};
                    }).ToArray();
                    bool expected=(bool)row["fallback"]!;
                    bool ok=expected==name.Fallback&&probes.All(p=>p.expected==p.actual);
                    if(!ok)parseMismatches++;
                    parsed.Add(new{caption,expectedFallback=expected,actualFallback=name.Fallback,name.Items,name.Tags,probes,ok});
                }
                var serializer=new JsonSerializerSettings{Formatting=Formatting.None};
                using(var file=new StreamWriter(Path.Combine(directory,"named-parser-results.jsonl")))
                    foreach(var row in parsed)file.WriteLine(JsonConvert.SerializeObject(row,serializer));
                Need(parsed.Count>=300&&parseMismatches==0,"name parser gold mismatch count "+parseMismatches);
                Need(!parser.Parse("random\ud83d").Useful,"twelve UTF-16 cut must not break caption parsing");

                var authored=Corpus("NamedTabNaturalNames");
                var authoredRows=new List<object>();
                int authoredMiss=0;
                foreach(var row in authored)
                {
                    string caption=(string)row["caption"]!;
                    var name=parser.Parse(caption);
                    string[] tags=row["expectedTags"]!.Select(t=>(string)t!).ToArray();
                    string[] items=row["expectedItems"]!.Select(t=>(string)t!).ToArray();
                    bool checkItems=(bool)row["checkExactItems"]!,fallback=(bool)row["expectedFallback"]!;
                    bool ok=name.Tags.SequenceEqual(tags)&&(!checkItems||name.Items.SequenceEqual(items))&&name.Fallback==fallback;
                    if(!ok)authoredMiss++;
                    authoredRows.Add(new{locale=(string)row["locale"]!,caption,expectedTags=tags,actualTags=name.Tags,
                        expectedItems=items,actualItems=name.Items,checkItems,expectedFallback=fallback,actualFallback=name.Fallback,ok});
                }
                using(var file=new StreamWriter(Path.Combine(directory,"named-real-parser-results.jsonl")))
                    foreach(var row in authoredRows)file.WriteLine(JsonConvert.SerializeObject(row,serializer));
                Need(authored.Count>=200&&authoredMiss==0,"authored caption mismatches="+authoredMiss);
                Console.WriteLine($"NAMED_REAL_PARSER PASS {authored.Count}/{authored.Count} mismatches={authoredMiss}");

                // A dictionary without longer labels isolates the suffix
                // grammar from any built-in longer term (e.g. 枪械).
                var suffixOnly=new NamedTabCatalog(new StringReader("category\tFOOD\tfixture\tzh\t食\n"));
                var suffixes=new[]{"物","品","类","支","械","材","具","料","用品","库","柜","箱","区","類","庫","櫃","區"};
                foreach(string suffix in suffixes)
                {
                    Need(suffixOnly.Parse("食"+suffix+"2").Tags.SequenceEqual(new[]{"FOOD"}),"listed suffix "+suffix);
                    Need(!suffixOnly.Parse("未知食"+suffix).Useful,"no embedded single word "+suffix);
                    Need(!suffixOnly.Parse("食"+suffix+"灯").Useful,"whole-token suffix "+suffix);
                }
                Console.WriteLine($"NAMED_SUFFIX PASS spellings={suffixes.Length} checks={suffixes.Length*3}");

                foreach(string suffix in suffixes)
                foreach(string modifier in new[]{"备用","備用","备份","備份","储备","儲備","存放","库存","庫存","专用","專用"})
                {
                    Need(suffixOnly.Parse("食"+suffix+modifier+"2").Tags.SequenceEqual(new[]{"FOOD"}),"modified suffix "+suffix+modifier);
                    Need(!suffixOnly.Parse("食"+suffix+modifier+"灯").Useful,"no partial modified suffix "+suffix+modifier);
                }
                foreach(var label in new[]{"模组","Modules","Модули"})
                {
                    var name=parser.Parse(label);
                    Need(name.Match("probe",new[]{"MODULE"})==1&&name.Match("probe",new[]{"NODE"})==0&&
                        name.DisplayCategory=="MODULE","whole official module label is T2: "+label);
                    foreach(string longer in new[]{label+"2",label+" QXZV","QXZV "+label,label+"!"})
                        Need(!parser.Parse(longer).Tags.Contains("MODULE"),"no generic module substring: "+longer);
                }
                foreach(var label in new[]{"储藏","Storage","Cold Storage","Module","Node","Moddable",
                    "Restricted I","Restricted II","Restricted III","一级管制","二级管制","三级管制","Хранилище","Узел","Можно модифицировать"})
                    Need(!parser.Parse(label).Useful,"general category is not a page name: "+label);
                foreach(var label in new[]{"容器","背包","Containers","Backpacks","Рюкзаки","Контейнеры"})
                    Need(parser.Parse(label).Tags.Contains("STORAGE"),"explicit storage alias "+label);
                Need(parser.Parse("藥箱備用").Tags.Contains("MEDICAL"),"traditional suffix and modifier");
                var captionsBoard=Setup();
                captionsBoard.Tabs.SetCaption(0,"Food");
                var hiddenScope=ClosedInsertScope.Capture(captionsBoard.Owner)!;
                var hiddenCaption=NamedTabCaptions.Read(hiddenScope)!;
                Need(hiddenCaption.Captions[0]=="Food","hidden container caption stays in runtime graph");
                captionsBoard.Owner.contentWindow!.Visible=true;
                var openScope=ClosedInsertScope.Capture(captionsBoard.Owner)!;
                var openCaption=NamedTabCaptions.Read(openScope)!;
                Need(openCaption.Captions[0]=="Food"&&ReferenceEquals(openCaption.Names[1],hiddenCaption.Names[1]),
                    "open and hidden caption share the same parsed cache entry");
                captionsBoard.Tabs.SetCaption(0,"Drinks");
                var renamedCaption=NamedTabCaptions.Read(openScope)!;
                Need(!openCaption.Current(openScope)&&renamedCaption.Captions[0]=="Drinks"&&
                    !ReferenceEquals(renamedCaption.Names[1],openCaption.Names[1])&&ReferenceEquals(renamedCaption.Names[2],openCaption.Names[2]),
                    "only the changed caption is reparsed");

                var cases=new List<object>();
                int less=0,offUnits=0,onUnits=0,offMiss=0,onMiss=0,crossed=0,undoPassed=0;
                string[] scenario={"specific-before-similarity","explicit-name-before-nonmatching-same-id","item-name-before-category-name","named-empty-before-similarity",
                    "similar-before-fallback","fallback-only","unknown-and-default-native","native-selected-tie","descending-page-tie",
                    "full-named-page-falls-through","multi-group-two-named-pages","multiple-instances-in-one-group","merge-without-moving-receiver",
                    "no-inventory-space","native-permission-kept","rename-after-capture","protect-legacy-placement","exact-tag-not-routed",
                    "matching-and-same-before-exact","fallback-is-not-explicit","same-id-distinct-instance-tags","no-matching-name-keeps-same","magazine-russian-name-before-same"};
                for(int language=0;language<3;language++)
                for(int variant=0;variant<2;variant++)
                for(int facility=0;facility<2;facility++)
                for(int kind=0;kind<scenario.Length;kind++)
                {
                    string[] food={"食物","Foods","Еда"},gun={"枪械","Guns","Оружие"},misc={"杂物","Misc","Разное"};
                    string[] exact={"营养果","Nutrifruit","Нутрифрукты"},defaultNames={"标签页2","Tab 2","Вкладка 2"};
                    int shift=variant+facility;
                    int PageNo(int n)=>(n+shift)%3;
                    int selected=kind switch{0 or 2 or 3 or 9=>2,7=>1,_=>0};
                    int width=6+variant*2,height=4;
                    int[] logicalExpected=kind switch
                    {
                        0 or 1 or 2 or 3 or 5 or 7 or 17=>new[]{1},
                        12 or 18=>new[]{Environment.GetEnvironmentVariable("SIA_NAME_RANK_BASELINE")=="1"?1:2},
                        4 or 9 or 14 or 15 or 19 or 21=>new[]{2},
                        22=>new[]{1},
                        8=>new[]{PageNo(1)>PageNo(2)?1:2},
                        10 or 20=>new[]{1,2},11=>new[]{1,1},13=>new[]{-1},16=>new[]{1,1},
                        _=>new[]{0}
                    };
                    char expectedLayer=kind switch
                    {
                        19 or 21 or 22=>'S',4 or 9=>'C',5=>'F',6 or 13=>'N',17=>'-',_=>'T'
                    };
                    var paired=new List<(bool Names,object Data,int Units,int Moves,bool Undo,int[] Destinations,string Reason)>();
                    bool pairUndo=true;
                    foreach(bool withNames in new[]{false,true})
                    {
                        serial=100_000;
                        var board=Setup(facility!=0,3,width,height,PageNo(selected));
                        SettingsRuntime.SetReferenceTabNames(withNames);
                        LocHelper.Code=language==0?"zh-Hans":language==1?"en":"ru";GameLanguage.Refresh();
                        GameGridInventory Page(int n)=>board.Pages[PageNo(n)];
                        void Title(int n,string s)=>board.Tabs.SetCaption(PageNo(n),s);
                        void StockFood(int n,string id="stock_food")=>Page(n).Add(Item(id,"FOOD+FRESH_FOOD",width-2,0,2,1));
                        void Fill(int n)=>Page(n).Add(Item("wall","MATERIAL",0,0,width,height));
                        var added=new List<GameItem>{Item("nutrifruit","FOOD+FRESH_FOOD",0,1,variant+1,1,kind==12?4:1)};
                        switch(kind)
                        {
                            case 0:Title(1,exact[language]);StockFood(2);break;
                            case 1:Title(1,exact[language]);StockFood(2,"nutrifruit");break;
                            case 2:Title(1,exact[language]);Title(2,food[language]);StockFood(2);break;
                            case 3:Title(1,food[language]);StockFood(2);break;
                            case 4:Title(1,misc[language]);StockFood(2);break;
                            case 5:Title(1,misc[language]);break;
                            case 6:Title(1,defaultNames[language]);Title(2,"Fizzбзщ无名");break;
                            case 7:case 8:Title(1,food[language]);Title(2,food[language]);break;
                            case 9:Title(1,exact[language]);Fill(1);StockFood(2);Title(0,misc[language]);break;
                            case 10:Title(1,food[language]);Title(2,gun[language]);added.Add(Item("test_gun","FIREARM+WEAPON",4,2,2,1));break;
                            case 11:Title(1,food[language]);added.Add(Item("nutrifruit","FOOD",4,2));break;
                            case 12:
                                Title(1,food[language]);Title(2,exact[language]);var receiver=Item("nutrifruit","FOOD",width-2,0,units:3);receiver.StackLimit=8;
                                Page(1).Add(receiver);added[0].StackLimit=8;break;
                            case 13:Title(1,misc[language]);for(int k=0;k<3;k++)Fill(k);break;
                            case 14:Title(1,exact[language]);Title(2,food[language]);Page(1).Admit=_=>false;break;
                            case 15:Title(1,exact[language]);Title(2,exact[language]);SettingsRuntime.SetArrangeAfterInsert(withNames);break;
                            case 16:
                                Title(1,exact[language]);Fill(2);
                                Page(1).Add(Item("occupant","MATERIAL",variant+1,0,width-variant-1,height));
                                added.Add(Item("test_unmatched","DOCUMENT",4,2,variant+1,1));
                                Page(0).Admit=i=>i.identifier=="nutrifruit";
                                Page(1).Admit=i=>i.identifier is "nutrifruit" or "test_unmatched";
                                break;
                            case 17:Title(2,exact[language]);break;
                            case 18:Title(1,food[language]);Title(2,exact[language]);StockFood(1,"nutrifruit");break;
                            case 19:Title(1,misc[language]);StockFood(2,"nutrifruit");break;
                            case 20:
                                Title(1,food[language]);Title(2,gun[language]);
                                added.Add(Item("nutrifruit","FIREARM",4,2));
                                break;
                            case 21:
                                Title(1,misc[language]);Title(2,"食物2");
                                added[0]=Item("fixture_pistol","FIREARM",0,1,variant+1,1);
                                Page(2).Add(Item("fixture_pistol","FIREARM",width-2,0,2,1));
                                break;
                            case 22:
                                Title(1,"武器库1");Title(2,"обоймы（弹匣）");
                                added[0]=Item("mag_10mm_smg","AMMUNITION+MUNITION",0,1,variant+1,1);
                                Page(1).Add(Item("mag_10mm_smg","AMMUNITION+MUNITION",width-2,0,2,1));
                                break;
                        }
                        foreach(var item in added)board.Source.Add(item);
                        var existing=board.Pages.SelectMany((p,i)=>p.childItems.Select(x=>(Item:x,Page:i,Shape:UndoInventory.Geometry(x.modifiedShape)))).ToArray();
                        string before=Snapshot(board);
                        int[] requested=added.Select(x=>x.unitCount).ToArray();
                        int[] Destinations()=>added.Select(item=>
                        {
                            var receipt=Receipts.FirstOrDefault(r=>ReferenceEquals(r.Item,item));
                            int nativePage=Landed(board,item);
                            return nativePage==0?(receipt.Grid==null?0:Array.IndexOf(board.Pages,receipt.Grid)+1):nativePage;
                        }).ToArray();
                        object Cells()=>board.Pages.Prepend(board.Source).Select(g=>new
                        {
                            width=g.inventoryShape.width,height=g.inventoryShape.height,
                            items=g.childItems.OrderBy(x=>x.uniqueId).Select(x=>new{x.identifier,x.unitCount,
                                left=x.modifiedShape.minX,top=x.modifiedShape.minY,width=x.modifiedShape.globalWidth,height=x.modifiedShape.globalHeight}).ToArray()
                        }).ToArray();
                        var redraw=Cells();
                        if(kind==17)
                        {
                            var item=added[0];
                            ItemMouseDragHandler.current=new(){lastItem=board.Owner,lastInventory=Page(1),currentItem=item,currentRemove=item.unitCount,IsDraggingItem=true,
                                NativeDropAction=()=>Page(1).TryInventorySlot(item,item.unitCount,item.modifiedShape,item.modifiedState).TryAcceptOnce(item.unitCount)};
                            ItemMouseDragHandler.current.EndDrag();ItemMouseDragHandler.current=null;
                        }
                        else if(added.Count==1)Drop(board,added[0]);
                        else Group(board,added.ToArray());
                        if(kind==15&&withNames)
                        {
                            GameItem.RouteFixtureSearchProbe=(owner,item)=>
                            {
                                GameItem.RouteFixtureSearchProbe=null;
                                Title(1,defaultNames[language]);
                            };
                        }
                        var elapsed=RunPending();
                        var at=Destinations();
                        int units=added.Select((x,k)=>requested[k]-(ReferenceEquals(x.parentInventory,board.Source)?x.unitCount:0)).Sum();
                        int moves=existing.Count(e=>Array.IndexOf(board.Pages,e.Item.parentInventory)!=e.Page||
                            UndoInventory.Geometry(e.Item.modifiedShape)!=e.Shape);
                        int across=existing.Count(e=>Array.IndexOf(board.Pages,e.Item.parentInventory)!=e.Page);
                        crossed+=across;
                        string rowText=ModHelper.Data.Where(x=>x.Key.Contains("/Timing/route-",StringComparison.Ordinal))
                            .Select(x=>x.Value).SingleOrDefault()??"";
                        string reason=rowText.Length==0?"":rowText.Split('\n',StringSplitOptions.RemoveEmptyEntries)[1].Split(',').Last();
                        string prompt=SmartInsertFeedback.Completed?.Result??"";
                        bool unchangedOnFailure=units!=0||Snapshot(board)==before;
                        if(kind==15&&withNames)
                        {
                            Need(Waiting(Page(2))&&!Waiting(Page(1)),"register actually received renamed page for arrange");
                            Need(rowText.Contains("renamed while planning",StringComparison.Ordinal),"retry reason recorded after rename");
                        }
                        var afterCells=Cells();
                        bool undo=kind==17||units==0?true:ArrangeUndo.StartLatest();
                        if(kind!=17&&units>0){DrainJobs();undo&=Snapshot(board)==before;}
                        pairUndo&=undo;
                        paired.Add((withNames,new{before=redraw,after=afterCells,units,at,moves,across,unchangedOnFailure,elapsed,prompt,undo,csv=rowText},units,moves,undo,at,reason));
                        int[] expected=logicalExpected.Select(n=>n<0?0:PageNo(n)+1).ToArray();
                        if(withNames&&kind==15)expected=new[]{PageNo(2)+1};
                        // D09: the named fruit and the unmatched item both fit the named tab.
                        // Historical arms must still prove their own N-only behaviour, but
                        // all four arms are scored against the same new, independent target.
                        string layer=kind==16?"T|N":expectedLayer.ToString();
#if SIA_HISTORICAL_BEFORE_87
                        if(kind==16){expected=new[]{PageNo(0)+1,PageNo(1)+1};layer="N";}
#endif
                        if(withNames)
                        {
                            Need(at.SequenceEqual(expected),scenario[kind]+" "+language+"/"+variant+"/"+facility+": expected "+string.Join("/",expected)+", actual "+string.Join("/",at));
                            if(kind==13||kind==17)Need(reason.Length==0,"failure or exact-tag has no accepted routed layer");
                            else Need(reason==(kind==11&&Environment.GetEnvironmentVariable("SIA_NAME_RANK_BASELINE")!="1"?"S|T":layer),"timing actual decision layer for "+scenario[kind]+" was "+reason);
                            if(kind==5)Need(prompt.Contains(language==0?"兜底页":language==1?"fallback tab":"запасная вкладка",StringComparison.Ordinal),"fallback toast shows reason");
                            if(kind==4)Need(prompt.Contains(language==0?"品类相近":language==1?"similar categories":"похожие категории",StringComparison.Ordinal),"similarity toast shows reason");
                            if(kind==2)Need(prompt.Contains(exact[language],StringComparison.Ordinal),"T toast shows actual name");
                        }
                        Need(unchangedOnFailure&&moves==0,"direct route must not change existing poses or page on failure");
                        Need(undo,"undo must exactly restore the initial state");
                        Need(kind==17?rowText.Length==0:rowText.StartsWith("operationCategory,",StringComparison.Ordinal)&&rowText.Contains("retryReason,reason\n"),
                            "only routed gestures write one instrumented CSV row");
                    }
                    var old=paired[0];var now=paired[1];
                    int[] goldPages=logicalExpected.Select(n=>n<0?0:PageNo(n)+1).ToArray();
                    if(now.Units<old.Units)less++;
                    offUnits+=old.Units;onUnits+=now.Units;
                    if(old.Units==0)offMiss++;if(now.Units==0)onMiss++;
                    if(pairUndo)undoPassed++;
                    cases.Add(new{id=$"{scenario[kind]}-{language}-{variant}-{facility}",language,facility=facility!=0,
                        expected=goldPages,actual=now.Destinations,expectedLayer=kind==16?"T|N":expectedLayer.ToString(),old.Reason,reason=now.Reason,old=old.Data,candidate=now.Data,less=now.Units<old.Units});
                }
                using(var file=new StreamWriter(Path.Combine(directory,"named-route-results.jsonl")))
                    foreach(var row in cases)file.WriteLine(JsonConvert.SerializeObject(row,serializer));
                Need(cases.Count>=200&&crossed==0&&undoPassed==cases.Count&&less<=3&&onUnits>=offUnits&&onMiss<=offMiss,"named route acceptance gate");
                Console.WriteLine($"NAMED_PARSER PASS {parsed.Count}/{parsed.Count} mismatches={parseMismatches}");
                Console.WriteLine($"NAMED_ROUTE PASS gold={cases.Count}/{cases.Count} undo={undoPassed}/{cases.Count} units={offUnits}->{onUnits} misses={offMiss}->{onMiss} less={less} crossed={crossed} checks={checks}");
                return 0;
            }


            var reversed=Setup(true,2);
            var first=Item("material","MATERIAL",3,1);
            var match=Item("sorted-stock","FOOD",0,0,2,1);
            reversed.Pages[1].Add(first);reversed.Pages[1].Add(match);
            var selectedStock=Item("sorted-stock","FOOD");reversed.Source.Add(selectedStock);
            GameItem.RouteFixtureSortSearch=true;
            string beforeReorder=Snapshot(reversed);
            Drop(reversed,selectedStock);RunPending();
            if(Environment.GetEnvironmentVariable("SIA_REPRO_BASELINE")=="1")
            {
                Need(SmartInsertController.LastOutcome=="cancelled"&&Snapshot(reversed)==beforeReorder&&
                    MelonLogger.Lines.Any(x=>x.Contains("Storage content changed.",StringComparison.Ordinal)),"test.1 stock list reorder cancels");
                Console.WriteLine("BASELINE_FALSE_CANCEL_REPRO PASS fixture=facility-prediction-sort itemsMoved=0 reason=Storage_content_changed");
                return 0;
            }
            Need(Landed(reversed,selectedStock)==2&&reversed.Pages[1].childItems[0]==match&&SmartInsertController.LastOutcome=="inserted",
                "vanilla prediction reorders resident list without cancelling");
            Console.WriteLine("ROUTE_FIXTURES reorder=pass");

            // Two ordinary rapid drops of different physical items are not
            // a reason to discard either accepted player command.
            var burst=Setup(true,2);
            var oldDrop=Item("superseded","DOCUMENT",0,0);var newDrop=Item("queued-new","FOOD",1,0);
            burst.Source.Add(oldDrop);burst.Source.Add(newDrop);burst.Pages[1].Add(Item("queued-new","FOOD"));
            Drop(burst,oldDrop);Drop(burst,newDrop);
            Need(SmartInsertController.PendingCount==2,"independent rapid drops both queued");
            RunPending();RunPending();
            Need(SmartInsertController.PendingCount==0&&Receipts.Count==2&&SmartInsertController.LastOutcome=="inserted"&&Landed(burst,newDrop)==2&&Landed(burst,oldDrop)==1,
                "rapid distinct drop commits through one serial lane without cancellation");

            var receipt=Setup(true,3,selected:0);SettingsRuntime.SetArrangeAfterInsert(true);
            var food=Item("receipt-food","FOOD",6,4);receipt.Pages[1].Add(food);
            var part=Item("receipt-material","MATERIAL",6,4);receipt.Pages[2].Add(part);
            var receiptA=Item("receipt-food","FOOD",0);var receiptB=Item("receipt-wire","MATERIAL",2);var receiptC=Item("receipt-unknown","DOCUMENT",4);
            receipt.Source.Add(receiptA);receipt.Source.Add(receiptB);receipt.Source.Add(receiptC);
            string receiptBefore=Snapshot(receipt);
            Group(receipt,receiptA,receiptB,receiptC);RunPending();
            Need(Landed(receipt,receiptA)==2&&Landed(receipt,receiptB)==3&&Landed(receipt,receiptC)==1&&receipt.Pages.All(Waiting),
                "S/C/N mixed drop records all three physical receiving pages");
            FinishPostJobs();
            Need(!PostInsertArrange.Active&&PostInsertArrange.PendingCount==0&&receipt.Pages[1].Validations>1&&receipt.Pages[2].Validations>1,
                "actual receiving pages run post-insert arrange");
            Need(ArrangeUndo.StartLatest(),"routed undo survives post-insert arrange");DrainJobs();
            Need(Snapshot(receipt)==receiptBefore,"routed drop and automatic placements undo together");
            Console.WriteLine("ROUTE_FIXTURES receipt_S_C_N=pass post_sort_undo=pass");

            var defer=Setup(false,2);SettingsRuntime.SetArrangeAfterInsert(true);PostInsertScopes.SetWait(true);
            defer.Owner.contentWindow!.Visible=true;
            defer.Pages[1].Add(Item("deferred","FOOD",5,3));
            var da=Item("deferred","FOOD");var db=Item("deferred","FOOD",1);
            defer.Source.Add(da);defer.Source.Add(db);
            Drop(defer,da);RunPending();
            Drop(defer,db); // same receiving page; coalesce without losing the close gate
            ModHelper.Data.Clear();RunPending();
            int unchanged=defer.Pages[1].Validations;
            PostInsertArrange.Tick(SmartInsertFeedback.Now+2);
            Need(PostInsertArrange.PendingCount==1&&Waiting(defer.Pages[1])&&!PostInsertArrange.Active&&defer.Pages[1].Validations==unchanged&&
                Landed(defer,da)==2&&Landed(defer,db)==2,"visible container defers only receiver, second deposit coalesces");
            defer.Owner.contentWindow.Visible=false;
            FinishPostJobs();
            Need(defer.Pages[1].Validations>unchanged&&defer.Pages[0].Validations==0,"close arranges once and leaves nonreceiver unchanged");

            var suspended=Setup(true,3);SettingsRuntime.SetArrangeAfterInsert(true);
            suspended.Pages[0].Add(Item("older-receipt","FOOD",5,3));suspended.Pages[0].Add(Item("older-receipt","FOOD",6,3));
            suspended.Pages[2].Add(Item("new-receipt","MATERIAL",6,2));
            var next=Item("new-receipt","MATERIAL");suspended.Source.Add(next);
            PostInsertArrange.RoutedReceipt(suspended.Pages[0],SmartArrangeMod.Lifecycle.Generation);
            PostInsertArrange.Tick(SmartInsertFeedback.Now+1);
            Need(PostInsertArrange.Active&&!Waiting(suspended.Pages[0]),"older automatic job has left queue");
            ItemMouseDragHandler.current=new();
            ItemMouseDragHandler.current.StartDrag();
            DrainJobs(); // the older coroutine must survive as a receipt during the drag
            PostInsertArrange.Tick(SmartInsertFeedback.Now+.01);
            Need(Waiting(suspended.Pages[0]),"older receipt survives an in-progress drag before its release");
            Drop(suspended,next);RunPending();
            PostInsertArrange.Tick(SmartInsertFeedback.Now+.01);
            Need(Waiting(suspended.Pages[0])&&Waiting(suspended.Pages[2]),"preempted old receipted page requeues alongside the new receiving page");
            FinishPostJobs();
            Need(suspended.Pages[0].Validations!=0&&suspended.Pages[2].Validations!=0&&suspended.Pages[1].Validations==0,
                "both pages with deposits are arranged, other page untouched");
            Console.WriteLine("ROUTE_FIXTURES wait_for_close=pass superseded_arranger_requeued=pass");

            foreach(var kind in new[]{"once","membership","quantity","categories","pose","identity","source-count","source-id"})
            {
                var injected=Setup(true,2);SettingsRuntime.SetArrangeAfterInsert(true);
                var injectedResident=Item("injected","FOOD",5,3,units:2);injected.Pages[1].Add(injectedResident);
                var subject=Item("injected","FOOD",units:3);injected.Source.Add(subject);
                var newResident=Item("external","MEDICAL",7,5);
                int injections=0,fallbackLookups=0;
                GameItem.RouteFixtureSearchProbe=(owner,item)=>
                {
                    if(!ReferenceEquals(item,subject))return;
                    if(SmartInsertController.NativeFallbackRunning){fallbackLookups++;return;}
                    injections++;
                    switch(kind)
                    {
                        case "once":if(injections==1)injectedResident.modifiedShape.minX=6;break;
                        case "membership":
                            if(ReferenceEquals(newResident.parentInventory,injected.Pages[1]))injected.Pages[1].Expel(newResident);
                            else injected.Pages[1].Add(newResident);
                            break;
                        case "quantity":injectedResident.unitCount=injectedResident.unitCount==2?4:2;break;
                        case "categories":injectedResident.itemTypes=new(){injectedResident.itemTypes![0]=="FOOD"?"WATER":"FOOD"};break;
                        case "pose":injectedResident.modifiedShape.minX=injectedResident.modifiedShape.minX==5?6:5;break;
                        case "identity":injectedResident.uniqueId+=1;break;
                        case "source-count":subject.unitCount=2;break;
                        case "source-id":subject.uniqueId+=1;break;
                    }
                };
                Drop(injected,subject);RunPending();
                GameItem.RouteFixtureSearchProbe=null;
                if(kind=="once")
                {
                    Need(injections==2&&Landed(injected,subject)==2&&Waiting(injected.Pages[1]),
                        "safe target conflict rereads once and successful receipt is scheduled");
                    continue;
                }
                bool gone=kind=="source-id";
                Need(SmartInsertController.LastOutcome=="cancelled"&&Landed(injected,subject)==(gone?0:1)&&subject.unitCount==(kind=="source-count"?2:3)&&
                    PostInsertArrange.PendingCount==0&&Receipts.Count==(gone?0:1)&&!ArrangeUndo.StartLatest()&&
                    MelonLogger.Lines.Any(x=>x.Contains("expected=",StringComparison.Ordinal)),"precommit safety and native placement: "+kind);
                Need(injections==(kind.StartsWith("source-",StringComparison.Ordinal)?1:2)&&fallbackLookups==(gone?0:1),
                    "one stale-state retry at most, then one verified native lookup: "+kind);
                Need(SmartInsertFeedback.FacilityFailureText(SmartInsertFeedback.Now)?.Text==(gone?"No room.":
                    "Content-based tab selection did not complete. Items were placed using the game's rules."),"selection fallback caption");
                if(gone)
                {
                    ModHelper.Data.Clear();Drop(injected,subject);RunPending();
                    Need(Landed(injected,subject)==2&&Waiting(injected.Pages[1]),"fresh drag after instance ID changes still routes and notifies");
                }
            }
            Console.WriteLine("ROUTE_FIXTURES transient_conflict=pass persistent_injections=7/7 recovery=7/7");

            // These expected layers/pages were specified by fixture intent,
            // not fitted to the new selector. For each explicitly authored
            // case vary 3 native selected pages and both recognized gestures.
            var expected=new (string Id,string Tags,int Page,char Layer)[]
            {
                ("apple","FOOD",1,'S'),("fruit","FOOD+FRESH_FOOD",1,'C'),("steak","FOOD+LUXURY_ITEM",1,'C'),
                ("candy","FOOD+TREAT",1,'C'),("soda","BREVAGE+FOOD",1,'C'),("water","WATER_RATION",0,'N'),
                ("handgun","WEAPON+FIREARM",2,'S'),("rifle","WEAPON+FIREARM",2,'C'),("round","AMMUNITION",2,'C'),
                ("magazine","GUN_MOD",0,'N'),("grip","GUN_MOD+MODDABLE",0,'N'),("machine","MACHINE",0,'N'),
                ("ore","MATERIAL",3,'S'),("wire","MATERIAL+BASIC_MATERIAL",3,'C'),("parts","MATERIAL",3,'C'),
                ("badge","DOCUMENT+ACCESS_CARD",0,'N'),("oddity","CONTRABAND+HIGHEND",0,'N'),("unknown","",0,'N')
            };
            foreach(var fixture in expected)
                foreach(bool facility in new[]{false,true})
                    for(int selected=0;selected<3;selected++)
                    {
                        var b=Setup(facility,selected:selected);
                        b.Pages[0].Add(Item("apple","FOOD"));b.Pages[0].Add(Item("pear","FOOD",1));
                        var held=Item("handgun","WEAPON+FIREARM");held.Pinned=true;b.Pages[1].Add(held);
                        b.Pages[1].Add(Item("shotgun","WEAPON+FIREARM",1));
                        b.Pages[2].Add(Item("ore","MATERIAL"));b.Pages[2].Add(Item("steel","MATERIAL",1));
                        var incoming=Item(fixture.Id,fixture.Tags);b.Source.Add(incoming);
                        Drop(b,incoming);
                        Need(ReferenceEquals(incoming.parentInventory,b.Source)&&SmartInsertController.PendingCount==1,"golden waits at source");
                        RunPending();
                        int want=fixture.Page==0?selected+1:fixture.Page;
                        Need(Landed(b,incoming)==want&&Saw(incoming,b.Pages[want-1],fixture.Layer=='N'),
                            $"manual golden {fixture.Id}/{facility}/{selected}/{fixture.Layer}/{want}");
                        var expectedPrompt=want!=selected+1;
                        Need(Prompt()==(expectedPrompt?"routed":"none"),"golden feedback only on a changed destination");
                        gold++;
                    }

            var merge=Setup(selected:0);var stack=Item("stack","MATERIAL",units:3);stack.StackLimit=8;merge.Pages[1].Add(stack);
            var extra=Item("stack","MATERIAL",units:4);extra.StackLimit=8;merge.Source.Add(extra);Drop(merge,extra);RunPending();
            Need(stack.unitCount==7&&merge.Pages[1].childItems.Count==1&&Saw(extra,merge.Pages[1],false),"whole stack merges before trying empty space");
            Need(ArrangeUndo.StartLatest(),"merged whole stack produces an undo");MelonCoroutines.Drain();Need(stack.unitCount==3&&extra.unitCount==4&&ReferenceEquals(extra.parentInventory,merge.Source),"merged stack restores to source");

            var partial=Setup(selected:0);var near=Item("stack","MATERIAL",units:7);near.StackLimit=8;partial.Pages[1].Add(near);
            var entire=Item("stack","MATERIAL",units:4);entire.StackLimit=8;partial.Source.Add(entire);Drop(partial,entire);RunPending();
            Need(near.unitCount==7&&entire.unitCount==4&&Landed(partial,entire)==2,"when one merge cannot fit, S does not fracture the stack");

            var unrelated=Setup(selected:0);var resident=Item("kit","MATERIAL");unrelated.Pages[1].Add(resident);
            var child=Item("bottle","HOUSEHOLD_GOOD");resident.children.Add(child);
            var bottle=Item("bottle","HOUSEHOLD_GOOD");unrelated.Source.Add(bottle);Drop(unrelated,bottle);RunPending();
            Need(Landed(unrelated,bottle)==1&&Saw(bottle,unrelated.Pages[0],true),"nested children do not affect S or the C profile");

            var restricted=Setup(selected:0);restricted.Pages[1].Add(Item("rat","FOOD"));restricted.Pages[1].Admit=i=>i.identifier!="rat";
            restricted.Pages[2].Add(Item("morsel","FOOD"));var rat=Item("rat","FOOD");restricted.Source.Add(rat);
            Drop(restricted,rat);RunPending();
            Need(Landed(restricted,rat)==3&&Saw(rat,restricted.Pages[2],false),"native category restriction beats exact matching");

            var multi=Setup(selected:0);multi.Pages[1].Add(Item("mush","FOOD"));multi.Pages[2].Add(Item("bar","MATERIAL"));
            var m=Item("mush","FOOD",0,0,1,1);var bar=Item("bar","MATERIAL",3,0,3,2);multi.Source.Add(m);multi.Source.Add(bar);
            string before=Snapshot(multi);Group(multi,m,bar);RunPending();
            Need(Landed(multi,bar)==3&&Landed(multi,m)==2&&Receipts.Select(r=>r.Item).SequenceEqual(new[]{bar,m}),"group order is decreasing occupied area independent of selection");
            Need(ArrangeUndo.StartLatest(),"one batch undo");MelonCoroutines.Drain();Need(Snapshot(multi)==before&&!ArrangeUndo.StartLatest(),"combined undo restores all receiving pages and source once");

            var local=Setup(true,2,4,2,0);SettingsRuntime.SetAutoInsert(true);SettingsRuntime.SetIncludeHiddenPages(true);
            local.Pages[1].Add(Item("pistol","FIREARM",1,0,2,1));local.Pages[1].Add(Item("bar","MATERIAL",1,1,2,1));
            var pistol=Item("pistol","FIREARM",0,0,2,2);
            pistol.modifiedShape.DefaultCells=new[]{(0,0),(1,0),(0,1)};local.Source.Add(pistol);
            ItemMouseDragHandler.current=new(){lastItem=local.Owner,currentItem=pistol,IsDraggingItem=true,currentRemove=1};
            Need(RichTextGenerator.InsertItemInOtherItem(pistol,local.Owner,false)==null&&RichTextGenerator.FailureCalls==0,
                "neutral preview while a recognized facility may still fit");
            string residentPose=UndoInventory.Geometry(local.Pages[1].childItems[1].modifiedShape);
            Drop(local,pistol);RunPending();Need(Landed(local,pistol)==1&&Saw(pistol,local.Pages[0],true)&&RichTextGenerator.FailureCalls==0,
                "S never makes room when the whole item can land on the native page");
            Need(local.Pages[1].Validations==0&&
                UndoInventory.Geometry(local.Pages[1].childItems[1].modifiedShape)==residentPose,"direct-only preference never moves existing matching-page residents");

            var full=Setup(true,2,3,2);foreach(var page in full.Pages)page.Add(Item("block","MATERIAL",0,0,3,2));
            var stuck=Item("stuck","DOCUMENT");full.Source.Add(stuck);before=Snapshot(full);Drop(full,stuck);RunPending();
            Need(Snapshot(full)==before&&RichTextGenerator.FailureCalls==1&&Prompt()=="native-failure",
                "complete failure does not change layouts and uses one native failure");
            Need(!ArrangeUndo.StartLatest(),"failed route does not manufacture an undo");

            var legacy=Setup(selected:0);legacy.Pages[1].Add(Item("old","FOOD"));var old=Item("old","FOOD");legacy.Source.Add(old);
            SettingsRuntime.SetRouteByContents(false);Drop(legacy,old);RunPending();
            Need(Landed(legacy,old)==1&&ModHelper.Data.Count==0&&!ArrangeUndo.StartLatest(),"off path has exact native receipt and no route diagnostic");

            var exact=Setup(selected:0);exact.Pages[1].Add(Item("food","FOOD"));var tagged=Item("food","FOOD");exact.Source.Add(tagged);
            ItemMouseDragHandler.current=new(){lastItem=null,lastInventory=exact.Pages[0],currentItem=tagged,currentRemove=1,IsDraggingItem=true,
                NativeDropAction=()=>exact.Pages[0].TryInventorySlot(tagged,1,GridShape.Rect(1,1),tagged.state).TryAcceptOnce(1)};
            ItemMouseDragHandler.current.EndDrag();ItemMouseDragHandler.current=null;RunPending();
            Need(Landed(exact,tagged)==1&&ModHelper.Data.Count==0,"explicit grid not intercepted");

            var changedProfile=Setup(true,2,12,8);
            changedProfile.Pages[1].Add(Item("seed-profile","FRESH_FOOD",0,6));
            for(int i=0;i<7;i++)changedProfile.Pages[1].Add(Item("misc-"+i,"MATERIAL",i+1,6));
            var anchor=Item("seed-profile","FRESH_FOOD",0,0,3,2);
            var lifted=new[]{Item("flavor-a","FRESH_FOOD",4),Item("flavor-b","FRESH_FOOD",5),Item("flavor-c","FRESH_FOOD",6)};
            changedProfile.Source.Add(anchor);foreach(var it in lifted)changedProfile.Source.Add(it);
            Group(changedProfile,lifted.Append(anchor).ToArray());RunPending();
            Need(Landed(changedProfile,anchor)==2&&lifted.All(i=>Landed(changedProfile,i)==2&&Saw(i,changedProfile.Pages[1],false))&&Saw(anchor,changedProfile.Pages[1],false),
                "successful large S group updates the profile for several later C groups");

            string[] Themes={"JUNK","FOOD","WEAPON+FIREARM","MATERIAL","MEDICAL","WATER"};
            var matrix=new List<string>();
            var layers=new Dictionary<char,(int Good,int Total)>();
            int matrixUnits=0,nativeUnits=0,less=0,miss=0,legacyMiss=0,undoPass=0,changedPrompt=0,cancelled=0,crossed=0;
            string[] Grid(Board board,GameItem[] incoming)
            {
                var assigned=incoming.Select((item,index)=>(item,key:(char)('a'+index%26))).ToDictionary(i=>i.item,i=>i.key);
                return board.Pages.Select(grid=>
                {
                    var shape=grid.inventoryShape;int width=shape.width,height=shape.height;
                    var draw=Enumerable.Repeat('.',width*height).ToArray();
                    for(int y=0;y<height;y++)for(int x=0;x<width;x++)
                        if(shape.Get(x,y)!=0)draw[y*width+x]='#';
                    foreach(var item in grid.childItems)
                    {
                        var pos=item.modifiedShape;
                        foreach(var cell in pos.Cells)draw[(pos.minY+cell.Y)*width+pos.minX+cell.X]=assigned.GetValueOrDefault(item,'X');
                    }
                    return string.Join("\n",Enumerable.Range(0,height).Select(y=>new string(draw,y*width,width)));
                }).ToArray();
            }
            // Observe the real commit boundary rather than whether a particular
            // layer used a separate native call. The fixture includes mixed S/C/N.
            harmony.Patch(AccessTools.Method(typeof(ClosedInsertOperation),"Commit"),
                prefix:new HarmonyMethod(typeof(ContentRoutingChecks),nameof(BeforeRouteWrite)));
            for(int k=0;k<125;k++)
            {
                int pages=2+k%5;
                bool facility=(k&1)==0, dense=k%17==0;
                int count=dense?2+k%5:2+k*7%29;
                int kinds=Math.Min(count,2+k%11);
                int[] groupSizes=Enumerable.Range(0,kinds).Select(group=>Enumerable.Range(0,count).Count(v=>v%kinds==group)).ToArray();
                int[] wanted=Enumerable.Range(0,kinds).Select(g=>dense?0:g%5==0?1:2+g%(pages-1)).ToArray();
                char[] expectedLayers=Enumerable.Range(0,kinds).Select(g=>dense||wanted[g]==1?'N':g%2==0?'S':'C').ToArray();
                (Board board,GameItem[] incoming,string baseline,string[] before,(int Frames,double Total,double MaxSlice) profile,double total,
                    int[] actual,int accepted,string prompt,string status,string phase,double[] density,int crossedHere) RunMatrix(bool enabled)
                {
                    var inv=Setup(facility,pages,12,8);
                    SettingsRuntime.SetArrangeAfterInsert(enabled&&(k&2)!=0);
                    PostInsertScopes.SetWait((k&4)!=0);
                    GameItem.RouteFixtureSortSearch=true;
                    for(int page=0;page<pages;page++)
                    {
                        var grid=inv.Pages[page];
                        string theme=(page==5&&k%3==0)?"WATER+MEDICAL":Themes[page];
                        var exact=Enumerable.Range(0,kinds).Where(g=>wanted[g]==page+1&&expectedLayers[g]=='S').ToArray();
                        var decoys=Enumerable.Range(0,kinds).Where(g=>expectedLayers[g]=='S'&&wanted[g]!=page+1&&page>0&&k%3==0).ToArray();
                        int required=page==0?count:Enumerable.Range(0,kinds).Where(g=>wanted[g]==page+1).Sum(g=>groupSizes[g]);
                        int used=dense?94:Math.Min(48+(k%4)*10,96-required-2);
                        for(int pos=0;pos<used;pos++)
                        {
                            // Same IDs in two pages have two copies on the
                            // intended page, one on a lower-ranked decoy page.
                            string id=pos<2*exact.Length?"incoming-"+exact[pos/2]:
                                pos-2*exact.Length>=0&&pos-2*exact.Length<decoys.Length?"incoming-"+decoys[pos-2*exact.Length]:"stock-"+page+"-"+pos;
                            int cell=95-pos;
                            var stock=Item(id,theme,cell%12,cell/12);
                            if(dense)stock.Pinned=true;
                            grid.Add(stock);
                        }
                    }
                    var batch=new GameItem[count];
                    for(int i=0;i<count;i++)
                    {
                        int group=i%kinds;
                        string tags=wanted[group]<2?"DOCUMENT":Themes[wanted[group]-1];
                        if(dense)batch[i]=Item("incoming-"+group,"MATERIAL",(i%5)*2,(i/5)*2,2,2);
                        else batch[i]=Item("incoming-"+group,tags,i%11,i/11);
                        inv.Source.Add(batch[i]);
                    }
                    var startPoses=inv.Pages.SelectMany((p,index)=>p.childItems.Select(i=>(i,tab:index+1))).ToArray();
                    string beforeSnap=Snapshot(inv);var beforeGrid=Grid(inv,batch);
                    double[] density=inv.Pages.Select(g=>g.childItems.Count/96d).ToArray();
                    SettingsRuntime.SetRouteByContents(enabled);
                    int commits=0;
                    bool pristine=true,earlyWrite=false;
                    var planned=new Dictionary<GameItem,GameGridInventory>();
                    if(enabled)
                    {
                        inv.Source.BeforeExpel=_=>earlyWrite|=commits==0;
                        InspectCommit=actions=>
                        {
                            pristine&=Receipts.Count==0&&Snapshot(inv)==beforeSnap;
                            commits++;
                            foreach(object action in actions)
                            {
                                static object Read(object instance,string key)=>AccessTools.Property(instance.GetType(),key).GetValue(instance)!;
                                var request=(SmartInsertItem)Read(Read(action,"Incoming"),"Item");
                                var page=Read(action,"Page");
                                var target=(ClosedInsertScope.Page)AccessTools.Field(page.GetType(),"Target").GetValue(page)!;
                                pristine&=Read(action,"Pose") is Placement&&planned.TryAdd(request.Item,target.Grid);
                            }
                        };
                    }
                    long at=Stopwatch.GetTimestamp();
                    Group(inv,batch.Reverse().ToArray());
                    double inputSlice=(Stopwatch.GetTimestamp()-at)*1000d/Stopwatch.Frequency;
                    var profile=RunPending();
                    profile.MaxSlice=Math.Max(inputSlice,profile.MaxSlice);
                    double total=(Stopwatch.GetTimestamp()-at)*1000d/Stopwatch.Frequency;
                    var actual=batch.Select(i=>Landed(inv,i)).ToArray();
                    if(enabled)
                    {
                        InspectCommit=null;
                        inv.Source.BeforeExpel=null;
                        bool any=actual.Any(tab=>tab>0);
                        Need(pristine&&!earlyWrite&&commits==(any?1:0)&&planned.Count==(any?batch.Length:0),
                            "matrix: no writes before complete reservation, one commit or no changes: "+k);
                        Need(Receipts.Count==planned.Count&&batch.Select((item,index)=>actual[index]==0
                                ? !planned.ContainsKey(item)
                                : planned.TryGetValue(item,out var target)&&ReferenceEquals(target,inv.Pages[actual[index]-1])&&
                                  Receipts.Count(r=>ReferenceEquals(r.Item,item)&&ReferenceEquals(r.Grid,target))==1).All(ok=>ok),
                            "matrix: each planned instance has exactly one receipt on its actual page: "+k);
                        Need(ModHelper.Data.Where(entry=>entry.Key.Contains("/Timing/route-",StringComparison.Ordinal))
                            .All(entry=>entry.Value.Contains("retryReason,reason\n",StringComparison.Ordinal)),"test route timing stays in instrumented route files");
                    }
                    return (inv,batch,beforeSnap,beforeGrid,profile,total,actual,actual.Count(t=>t>0),enabled?Prompt():"none",enabled?SmartInsertController.LastOutcome:"native","",
                        density,startPoses.Count(x=>Landed(inv,x.i)!=x.tab));
                }

                var native=RunMatrix(false);var routed=RunMatrix(true);
                var desired=routed.incoming.Select((it,i)=>(id:it.identifier,page:wanted[i%kinds],layer:expectedLayers[i%kinds].ToString())).ToArray();
                var after=Grid(routed.board,routed.incoming);
                nativeUnits+=native.accepted;matrixUnits+=routed.accepted;
                if(routed.accepted<native.accepted)less++;
                if(routed.accepted<routed.incoming.Length)miss++;
                if(native.accepted<native.incoming.Length)legacyMiss++;
                if(routed.status=="cancelled")cancelled++;
                crossed+=routed.crossedHere;
                var differences=new List<string>();
                for(int i=0;i<desired.Length;i++)
                {
                    var target=desired[i];char layer=target.layer[0];
                    var stat=layers.GetValueOrDefault(layer);
                    bool accurate=target.page==routed.actual[i];
                    layers[layer]=(stat.Good+(accurate?1:0),stat.Total+1);
                    if(!accurate)differences.Add($"{i}:{target.id}/{target.layer} expected={target.page} actual={routed.actual[i]}");
                }
                bool changed=native.actual.Zip(routed.actual,(before,now)=>now>0&&now!=before).Any(x=>x);
                if(changed)changedPrompt++;
                bool promptOk=changed?routed.prompt=="routed":routed.prompt==(routed.accepted==0?"native-failure":"none");
                bool undoOk;
                if(routed.accepted!=0)
                {
                    bool offered=ArrangeUndo.StartLatest();DrainJobs();
                    undoOk=offered&&Snapshot(routed.board)==routed.baseline;
                }
                else undoOk=!ArrangeUndo.StartLatest()&&Snapshot(routed.board)==routed.baseline;
                if(undoOk)undoPass++;
                matrix.Add(JsonConvert.SerializeObject(new{caseId=k+1,pages,facility,dense,items=count,kinds,toggleArrange=(k&2)!=0,waitForClose=(k&4)!=0,
                    density=routed.density,expected=desired,actual=routed.actual,nativeActual=native.actual,routed.accepted,nativeAccepted=native.accepted,
                    routed.profile.Frames,wall=routed.total,main=routed.profile.MaxSlice,baselineWall=native.total,baselineMain=native.profile.MaxSlice,
                    routed.phase,routed.status,routed.prompt,promptOk,undoOk,crossed=routed.crossedHere,routed.before,after,differences}));
            }
            if(Environment.GetEnvironmentVariable("SIA_ROUTE_MATRIX_OUTPUT") is {} matrixOut)File.WriteAllLines(matrixOut,matrix);
            string byLayer=string.Join(" ",layers.OrderBy(x=>x.Key).Select(x=>$"{x.Key}={x.Value.Good}/{x.Value.Total}"));
            Console.WriteLine($"ROUTE_MATRIX cases={matrix.Count} {byLayer} accepted={matrixUnits}/{nativeUnits} miss={miss}/{legacyMiss} less={less} crossed={crossed} cancelled={cancelled} undo={undoPass}/{matrix.Count} changedPrompt={changedPrompt}");
            Need(layers.Values.All(x=>x.Good==x.Total)&&matrix.Count==undoPass&&less<=3&&matrixUnits>=nativeUnits&&miss<=legacyMiss&&crossed==0&&cancelled==0,
                "matrix authored destinations, quality and undo");
            Need(matrix.All(row=>Newtonsoft.Json.Linq.JObject.Parse(row).Value<bool>("promptOk")),"matrix prompt exactly matches vanilla change");
            var single=new List<string>();
            for(int k=0;k<24;k++)
            {
                (double elapsed,double main,string stages) Single(bool enabled)
                {
                    var inv=Setup(k%2==0,2,12,8);
                    GameItem.RouteFixtureSortSearch=true;
                    for(int tab=0;tab<2;tab++)
                        for(int pos=0;pos<50;pos++)
                            inv.Pages[tab].Add(Item(tab==1&&pos==0?"single":"other-"+pos,tab==1?"FOOD":"JUNK",(95-pos)%12,(95-pos)/12));
                    var subject=Item("single","FOOD");inv.Source.Add(subject);
                    SettingsRuntime.SetRouteByContents(enabled);
                    long start=Stopwatch.GetTimestamp();Drop(inv,subject);
                    double input=(Stopwatch.GetTimestamp()-start)*1000d/Stopwatch.Frequency;
                    var profile=RunPending();
                    double elapsed=(Stopwatch.GetTimestamp()-start)*1000d/Stopwatch.Frequency;
                    Need(Landed(inv,subject)==(enabled?2:1),"single timing during complete native deposit");
                    return (elapsed,Math.Max(input,profile.MaxSlice),enabled?"routed":"native");
                }
                (double elapsed,double main,string stages) legacyResult,candidateResult;
                if(k%2==0){legacyResult=Single(false);candidateResult=Single(true);}
                else{candidateResult=Single(true);legacyResult=Single(false);}
                single.Add(JsonConvert.SerializeObject(new{round=k,facility=k%2==0,
                    legacy=new{legacyResult.elapsed,legacyResult.main,legacyResult.stages},
                    candidate=new{candidateResult.elapsed,candidateResult.main,candidateResult.stages}}));
            }
            if(Environment.GetEnvironmentVariable("SIA_ROUTE_SINGLE_OUTPUT") is {} singleOut)File.WriteAllLines(singleOut,single);
            var perf=new List<(int Frames,double Total,double MaxSlice)>();
            for(int round=0;round<11;round++)
            {
                var w=Setup(round%2==0,20,16,30,selected:19);
                for(int tab=0;tab<w.Pages.Length;tab++)
                    for(int i=0;i<150;i++)w.Pages[tab].Add(Item(tab==0&&i==0?"marker":"resident-"+i,"MATERIAL+BASIC_MATERIAL",i%16,i/16));
                var insert=Item("marker","MATERIAL");w.Source.Add(insert);
                var begin=Stopwatch.GetTimestamp();Drop(w,insert);
                var sample=RunPending();
                var elapsed=(Stopwatch.GetTimestamp()-begin)*1000d/Stopwatch.Frequency;
                Need(Landed(w,insert)==1,"20 × 480 × 150 deterministic route without making room");
                perf.Add((sample.Frames,elapsed,sample.MaxSlice));
            }
            var totals=perf.Select(x=>Math.Max(x.Total,x.Frames*(1000d/60))).OrderBy(x=>x).ToArray();
            double median=totals[totals.Length/2],peak=totals[^1];
            Console.WriteLine($"ROUTE_EXTREME tabs=20 cells=480 each=150 runs={totals.Length} monoLoopMs={perf.Select(x=>x.Total).OrderBy(x=>x).ElementAt(perf.Count/2):F3} maxLoopMs={perf.Max(x=>x.Total):F3} preferredFrames60HzMedianMs={median:F3} maxMs={peak:F3} maxMainSliceMs={perf.Max(x=>x.MaxSlice):F3} frames={string.Join("/",perf.Select(x=>x.Frames))} nativeDoubles=True UnityGameLaunched=False");
            Need(median<=100&&peak<=300,"extreme route latency gates in offline fixture");
            mod.OnDisable();
            Console.WriteLine($"CONTENT_ROUTING PASS manualGold={gold}/{gold} checks={checks}/{checks} UnityGameLaunched=False");
            return 0;
        }
        catch(Exception e){Console.Error.WriteLine(e);return 1;}
    }
}