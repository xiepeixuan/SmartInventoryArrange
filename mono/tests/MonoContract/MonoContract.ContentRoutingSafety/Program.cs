using System.Diagnostics;
using HarmonyLib;
using Il2Cpp;
using MelonLoader;
using SmartInventoryArrange;
using SmartInventoryArrange.Core;
using UnityEngine;

public static class ContentRoutingChecks
{
    private sealed record Board(GameItem Owner,GameGridInventory Source,GameGridInventory[] Pages,MachineryTabs Tabs,MachineryPanelRow Row);
    public static int Run()
    {
        var harmony=new Harmony("sia.storage-routing.contract");
        var mod=new SmartArrangeMonoMod();
        try
        {
            mod.Init(new());mod.OnEnable();
            foreach(var t in new[]{typeof(PageRouteSingleDrop),typeof(PageRouteGroupDrop),typeof(PageRouteNativeSlot),typeof(SmartInsertSingleDrop),
                typeof(SmartInsertGroupDrop),typeof(FacilityDropPreview),typeof(SmartInsertSplitBegin),typeof(SmartInsertSplitCreated),
                typeof(NativeInsertUndoCapture),typeof(UnifiedUndoPatch)})
                harmony.CreateClassProcessor(t).Patch();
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
                ItemMouseDragHandler.current=null;ItemMultiSelectHandler.current=null;RenderHandler.RaycastInventory=null;
                RenderHandler.RaycastItem=null;MachineryTabs.DropTarget=null;MelonLogger.Lines.Clear();Application.isFocused=true;
                ModHelper.Data.Clear();Time.frameCount++;Time.unscaledDeltaTime=1f/60;
                var source=new GameGridInventory(12,8);
                var owner=Item(facility?"hypertech_bay":"storage","STORAGE",11,7);source.Add(owner);
                var pages=Enumerable.Range(0,count).Select(_=>new GameGridInventory(w,h){Owner=owner}).ToArray();
                var tabs=new MachineryTabs{selected=selected};tabs.Tabs.AddRange(pages);
                var row=new MachineryPanelRow{searchUsingPriority=facility};row.Panels["storage"]=new MachineryPanel("storage",tabs);
                owner.contentWindow=new PixelWindow{Visible=false,childElement=row};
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
                long start=Stopwatch.GetTimestamp();double max=0;int frames=0;
                SmartInsertController.Tick();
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
            string Csv()=>ModHelper.Data.Single(p=>p.Key.Contains("/Timing/route-",StringComparison.Ordinal)).Value.Split('\n')[1];
            string Snapshot(Board s)=>string.Join(";",s.Pages.Prepend(s.Source).Select(g=>string.Join("|",g.childItems.OrderBy(i=>i.uniqueId)
                .Select(i=>i.uniqueId+":"+i.unitCount+":"+UndoInventory.Geometry(i.modifiedShape)))));
            int Landed(Board b,GameItem i)=>Array.FindIndex(b.Pages,p=>ReferenceEquals(i.parentInventory,p))+1;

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
                        Need(Landed(b,incoming)==want&&Csv().Split(',')[3].StartsWith(fixture.Layer+":"+want+":",StringComparison.Ordinal),
                            $"manual golden {fixture.Id}/{facility}/{selected}/{fixture.Layer}/{want}");
                        var expectedPrompt=want!=selected+1;
                        Need(Csv().EndsWith(expectedPrompt?",routed":",none",StringComparison.Ordinal),"golden feedback only on a changed destination");
                        gold++;
                    }

            var merge=Setup(selected:0);var stack=Item("stack","MATERIAL",units:3);stack.StackLimit=8;merge.Pages[1].Add(stack);
            var extra=Item("stack","MATERIAL",units:4);extra.StackLimit=8;merge.Source.Add(extra);Drop(merge,extra);RunPending();
            Need(stack.unitCount==7&&merge.Pages[1].childItems.Count==1&&Csv().Contains("S:2:direct"),"whole stack merges before trying empty space");
            Need(ArrangeUndo.StartLatest(),"merged whole stack produces an undo");MelonCoroutines.Drain();Need(stack.unitCount==3&&extra.unitCount==4&&ReferenceEquals(extra.parentInventory,merge.Source),"merged stack restores to source");

            var partial=Setup(selected:0);var near=Item("stack","MATERIAL",units:7);near.StackLimit=8;partial.Pages[1].Add(near);
            var entire=Item("stack","MATERIAL",units:4);entire.StackLimit=8;partial.Source.Add(entire);Drop(partial,entire);RunPending();
            Need(near.unitCount==7&&entire.unitCount==4&&Landed(partial,entire)==2,"when one merge cannot fit, S does not fracture the stack");

            var unrelated=Setup(selected:0);var resident=Item("kit","MATERIAL");unrelated.Pages[1].Add(resident);
            var child=Item("bottle","HOUSEHOLD_GOOD");resident.children.Add(child);
            var bottle=Item("bottle","HOUSEHOLD_GOOD");unrelated.Source.Add(bottle);Drop(unrelated,bottle);RunPending();
            Need(Landed(unrelated,bottle)==1&&Csv().Contains("N:1:native"),"nested children do not affect S or the C profile");

            var restricted=Setup(selected:0);restricted.Pages[1].Add(Item("rat","FOOD"));restricted.Pages[1].Admit=i=>i.identifier!="rat";
            restricted.Pages[2].Add(Item("morsel","FOOD"));var rat=Item("rat","FOOD");restricted.Source.Add(rat);
            Drop(restricted,rat);RunPending();
            Need(Landed(restricted,rat)==3&&Csv().Contains("C:3:direct"),"native category restriction beats exact matching");

            var multi=Setup(selected:0);multi.Pages[1].Add(Item("mush","FOOD"));multi.Pages[2].Add(Item("bar","MATERIAL"));
            var m=Item("mush","FOOD",0,0,1,1);var bar=Item("bar","MATERIAL",3,0,3,2);multi.Source.Add(m);multi.Source.Add(bar);
            string before=Snapshot(multi);Group(multi,m,bar);RunPending();
            Need(Landed(multi,bar)==3&&Landed(multi,m)==2&&Csv().Split(',')[3]=="S:3:direct;S:2:direct","group order is decreasing occupied area independent of selection");
            Need(ArrangeUndo.StartLatest(),"one batch undo");MelonCoroutines.Drain();Need(Snapshot(multi)==before&&!ArrangeUndo.StartLatest(),"combined undo restores all receiving pages and source once");

            var local=Setup(true,2,4,2,0);SettingsRuntime.SetAutoInsert(true);SettingsRuntime.SetIncludeHiddenPages(true);
            local.Pages[1].Add(Item("pistol","FIREARM",1,0,2,1));local.Pages[1].Add(Item("bar","MATERIAL",1,1,2,1));
            var pistol=Item("pistol","FIREARM",0,0,2,2);
            pistol.modifiedShape.DefaultCells=new[]{(0,0),(1,0),(0,1)};local.Source.Add(pistol);
            ItemMouseDragHandler.current=new(){lastItem=local.Owner,currentItem=pistol,IsDraggingItem=true,currentRemove=1};
            Need(RichTextGenerator.InsertItemInOtherItem(pistol,local.Owner,false)==null&&RichTextGenerator.FailureCalls==0,
                "neutral preview while a recognized facility may still fit");
            string residentPose=UndoInventory.Geometry(local.Pages[1].childItems[1].modifiedShape);
            Drop(local,pistol);RunPending();Need(Landed(local,pistol)==1&&Csv().Contains("N:1:native")&&RichTextGenerator.FailureCalls==0,
                "S never makes room when the whole item can land on the native page");
            Need(Csv().Split(',')[5]=="0"&&Csv().Split(',')[6]=="0"&&
                UndoInventory.Geometry(local.Pages[1].childItems[1].modifiedShape)==residentPose,"direct-only preference never moves existing matching-page residents");

            var full=Setup(true,2,3,2);foreach(var page in full.Pages)page.Add(Item("block","MATERIAL",0,0,3,2));
            var stuck=Item("stuck","DOCUMENT");full.Source.Add(stuck);before=Snapshot(full);Drop(full,stuck);RunPending();
            Need(Snapshot(full)==before&&RichTextGenerator.FailureCalls==1&&Csv().EndsWith(",native-failure",StringComparison.Ordinal),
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
                Console.WriteLine("EXTREME_ROUTE_CSV "+Csv());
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