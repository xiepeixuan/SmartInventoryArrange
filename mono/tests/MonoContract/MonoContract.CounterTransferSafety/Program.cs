using HarmonyLib;
using Il2Cpp;
using MelonLoader;
using SmartInventoryArrange;
using UnityEngine;

public static class CounterTransferChecks
{
    private static int _serial=480000,_checks;
    private static void Check(bool ok,string label)
    {
        _checks++;
        if(!ok)throw new InvalidOperationException(label+" | "+string.Join(" | ",MelonLogger.Lines.TakeLast(8)));
    }

    private static GameItemElement Item(string identifier,int w=1,int h=1,int x=0,int y=0,int count=1)
        =>new(){identifier=identifier,Name=identifier,uniqueId=++_serial,unitCount=count,
            modifiedShape=GridShape.Rect(w,h,x,y),itemTypes=new(){"MATERIAL"}};

    private static void MarkContraband(GameItem item,string level="LOW")
    {
        item.state.dict["CONTRABAND_ITEM_TAG"]=new(){identifier="CONTRABAND_ITEM_TAG"};
        item.state.dict["CONTRABAND_LEVEL"]=new(){identifier="CONTRABAND_LEVEL",internalValueString="CONTRABAND_LEVEL_"+level};
    }

    private static void AddNativeMarkup(GameItem item)
    {
        if(!item.IsTag("CONTRABAND_ITEM_TAG")||item.itemFeatures.Any(f=>f.category=="contrabandMarkUp"))return;
        var feature=item.state.dict["CONTRABAND_LEVEL"].valueString switch
        {
            "CONTRABAND_LEVEL_LOW"=>ItemFeatureList.ContrabandLowMarkUp(),
            "CONTRABAND_LEVEL_MID"=>ItemFeatureList.ContrabandMidMarkUp(),
            "CONTRABAND_LEVEL_HIGH"=>ItemFeatureList.ContrabandHighMarkUp(),
            _=>ItemFeatureList.ContrabandCriticalMarkUp()
        };
        feature.parentItemUniqueId=item.uniqueId;
        item.itemFeatures.Add(feature);
    }

    private static void RemoveNativeMarkup(GameItem item)=>item.itemFeatures.RemoveAll(f=>f.category=="contrabandMarkUp");

    private static void PriceCallbacks(GameGridInventory grid)
    {
        grid.AfterAccept=AddNativeMarkup;
        grid.AfterExpel=RemoveNativeMarkup;
    }

    private static GameGridInventory Counter(int w=6,int h=4)
    {
        var result=new GameGridInventory(w,h){identifier="backInv"};
        PriceCallbacks(result);
        return result;
    }

    private static bool Markup(GameItem item)=>item.itemFeatures.Any(f=>f.category=="contrabandMarkUp");
    private static string State(params GameGridInventory[] grids)=>string.Join("/",grids.Select(g=>
        string.Join("|",g.childItems.OrderBy(i=>i.uniqueId).Select(i=>
            $"{i.uniqueId},{i.identifier},{i.unitCount},{UndoInventory.Geometry(i.modifiedShape)},{string.Join(",",i.itemFeatures.Select(f=>f.identifier))}"))));

    private static void Reset(params GameGridInventory[] open)
    {
        Time.frameCount++;Time.unscaledDeltaTime=.016f;
        SmartInsertController.Cancel();ArrangeUndo.Clear();ArrangeFeedback.ResetTransient();MelonLogger.Lines.Clear();
        WindowsHandler.current=new();
        foreach(var grid in open)WindowsHandler.current.visibleWindows.Add(new PixelWindow{Visible=true,childElement=grid});
        ItemMouseDragHandler.current=null;ItemMultiSelectHandler.current=null;MachineryTabs.DropTarget=null;
        RenderHandler.RaycastItem=null;RenderHandler.RaycastInventory=null;Input.Frame(Array.Empty<KeyCode>());
        SettingsRuntime.SetAutoInsert(true);SettingsRuntime.SetIncludeHiddenPages(true);
        SettingsRuntime.SetFixedPlacement(true);SettingsRuntime.SetShortcutPreserve(false);SettingsRuntime.SetDefaultOrientation(false);
        SettingsRuntime.SetRouteByContents(false);
        DirectoryMaster.Factory=id=>Item(id);
    }

    private static (GameGridInventory[] Pages,MachineryTabs Tabs) Hidden(GameItem cabinet)
    {
        var pages=new[]{new GameGridInventory(4,2){Owner=cabinet},new GameGridInventory(4,2){Owner=cabinet}};
        var tabs=new MachineryTabs{selected=0};tabs.Tabs.AddRange(pages);
        var row=new MachineryPanelRow();row.Panels["storage"]=new MachineryPanel("storage",tabs);
        var window=new PixelWindow{Visible=false,childElement=row};
        cabinet.children.Add(window);cabinet.contentWindow=window;
        return (pages,tabs);
    }

    private static void Drop(GameGridInventory? target,GameItemElement item,GameItemElement? owner=null,int amount=-1)
    {
        ItemMouseDragHandler.current=new(){currentItem=item,lastInventory=target,lastItem=owner,
            currentRemove=amount<0?item.unitCount:amount,IsDraggingItem=true};
        ItemMouseDragHandler.current.EndDrag();
        SmartInsertController.Tick();MelonCoroutines.Drain();
    }

    private static void Undo(string label)
    {
        Check(ArrangeUndo.StartLatest(),label+" recorded undo");
        MelonCoroutines.Drain();
    }

    private static void BasicPaths()
    {
        foreach(string level in new[]{"LOW","MID","HIGH","CRITICAL"})
        foreach(bool enter in new[]{true,false})
        {
            var counter=Counter(4,2);
            var storage=new GameGridInventory(4,2);
            var source=enter?storage:counter;var target=enter?counter:storage;
            Reset(counter,storage);
            var item=Item("fixture_trade_item",2,2);MarkContraband(item,level);source.Add(item);
            if(!enter)AddNativeMarkup(item);
            target.Add(Item("bar",2,1,1,0));target.Add(Item("bar",2,1,1,1));
            string before=State(source,target);
            Drop(target,item);
            Check(SmartInsertController.LastOutcome=="inserted"&&item.parentInventory==target&&Markup(item)==enter,
                $"Make room {level} {(enter?"enter":"exit")}");
            Undo("make room");
            Check(State(source,target)==before&&item.parentInventory==source&&Markup(item)!=enter,"Make room exact undo");
        }

        foreach(bool enter in new[]{true,false})
        {
            var counter=Counter();var storage=new GameGridInventory(6,4);
            var source=enter?storage:counter;var target=enter?counter:storage;
            Reset(counter,storage);
            var item=Item("fixture_trade_item",2,2);MarkContraband(item);source.Add(item);
            if(!enter)AddNativeMarkup(item);
            var obstacle=Item("blocker",1,1,2,1);target.Add(obstacle);
            string before=State(source,target);
            item.Preview=GridShape.Rect(2,2,2,1);
            RenderHandler.RaycastInventory=target;RenderHandler.RaycastItem=obstacle;
            Input.Frame(new[]{KeyCode.LeftAlt});
            ItemMouseDragHandler.current=new(){currentItem=item,lastInventory=target,lastItem=obstacle,currentRemove=1,IsDraggingItem=true};
            ItemMouseDragHandler.current.EndDrag();MelonCoroutines.Drain();Input.Frame(Array.Empty<KeyCode>());
            Check(item.parentInventory==target&&Markup(item)==enter,"Alt real drag + counter crossing");
            Check(item.modifiedShape.minX==2&&item.modifiedShape.minY==1,"Alt exact destination");
            Undo("Alt");
            Check(State(source,target)==before&&item.parentInventory==source&&Markup(item)!=enter,"Alt exact undo");
        }

        foreach(bool enter in new[]{true,false})
        {
            var counter=Counter(8,8);var storage=new GameGridInventory(8,8);
            var source=enter?storage:counter;
            var cabinet=Item("cabinet",1,1,7,7);(enter?counter:storage).Add(cabinet);
            var (pages,_)=Hidden(cabinet);
            if(enter)foreach(var page in pages)PriceCallbacks(page);
            var target=pages[1];
            Reset(source);
            var item=Item("fixture_trade_item",2,2);MarkContraband(item);source.Add(item);
            if(!enter)AddNativeMarkup(item);
            target.Add(Item("bar",2,1,1));target.Add(Item("bar",2,1,1,1));
            string before=State(source,pages[0],target);
            MachineryTabs.DropTarget=target;
            Drop(null,item);
            Check(item.parentInventory==target&&Markup(item)==enter,"Hidden-tab real drag + counter ancestry");
            Undo("hidden tab");
            Check(State(source,pages[0],target)==before&&item.parentInventory==source&&Markup(item)!=enter,"Hidden-tab exact undo");
        }
    }

    private static void Stacks()
    {
        foreach(bool enter in new[]{true,false})
        {
            var counter=Counter(4,3);var storage=new GameGridInventory(4,3);
            var source=enter?storage:counter;var target=enter?counter:storage;
            Reset(counter,storage);
            var item=Item("stackable",count:2);item.StackLimit=8;MarkContraband(item);source.Add(item);
            var receiver=Item("stackable",x:2,count:3);receiver.StackLimit=8;MarkContraband(receiver);target.Add(receiver);
            AddNativeMarkup(enter?receiver:item);
            string before=State(source,target);
            var incoming=SmartInsertController.Capture(target,new[]{((GameItem)item,2)})!;
            var captures=new[]{new InsertInventorySnapshot(source),new InsertInventorySnapshot(target)};
            foreach(var s in captures)foreach(var _ in s.Capture()){}
            Check(SmartInsertStacks.Try(incoming,captures,()=>true)==2,"Native stacking accepted quantity");
            Check(item.parentInventory==null&&item.unitCount==0&&receiver.unitCount==5&&!Markup(item)&&Markup(receiver)==enter,
                "Native stack changes source scope only when the original is consumed; stationary receiver retains original price");
            incoming.Undo.Publish();
            Undo("stack");
            Check(State(source,target)==before&&item.parentInventory==source,"Stack exact count, instance and markup undo");
        }

        // Partial merge and then native placement of the original remainder:
        // the entering markup belongs only to the actual instance that enters.
        var counter2=Counter(4,3);var storage2=new GameGridInventory(5,3);
        Reset(counter2,storage2);
        var remainder=Item("stack_and_drop",count:4);remainder.StackLimit=8;MarkContraband(remainder);storage2.Add(remainder);
        var nearlyFull=Item("stack_and_drop",x:2,count:7);nearlyFull.StackLimit=8;MarkContraband(nearlyFull);counter2.Add(nearlyFull);AddNativeMarkup(nearlyFull);
        string initial=State(storage2,counter2);
        Drop(counter2,remainder);
        Time.frameCount++;SmartInsertController.Tick();MelonCoroutines.Drain();
        Check(remainder.parentInventory==counter2&&remainder.unitCount==3&&nearlyFull.unitCount==8&&Markup(remainder)&&Markup(nearlyFull),
            "Stack plus actual placement adds only the moved remainder markup");
        Undo("stack + placement");
        Check(State(storage2,counter2)==initial,"Stack plus placement undo");
    }

    private static void Split()
    {
        foreach(bool reject in new[]{false,true})
        {
            var counter=Counter(4,2);var storage=new GameGridInventory(4,2);
            Reset(storage,counter);
            var source=Item("partial_transfer",2,2,count:3);storage.Add(source);MarkContraband(source);
            counter.Add(Item("bar",2,1,1,0));counter.Add(Item("bar",2,1,1,1));
            GameItemElement? split=null;
            DirectoryMaster.Factory=id=>
            {
                split=Item(id,2,2);MarkContraband(split);return split;
            };
            if(reject)counter.SlotAllows=(i,_)=>!ReferenceEquals(i,split);
            string before=State(storage,counter);
            Drop(counter,source,amount:2);
            Check(split!=null&&split.uniqueId!=source.uniqueId,"Native split actually minted the journaled instance");
            if(reject)
                Check(State(storage,counter)==before&&split!.parentInventory==null&&split.unitCount==0&&
                    MelonLogger.Lines.Any(l=>l.Contains("rollback=restored-verified")),"Native split rejection restores source without accepting missing content");
            else
            {
                Check(source.unitCount==1&&source.parentInventory==storage&&!Markup(source)&&split!.parentInventory==counter&&Markup(split),
                    "Markup applied only to the native split instance that actually crossed");
                Undo("split");
                Check(State(storage,counter)==before&&split!.unitCount==0&&split.parentInventory==null,"Split exact undo");
            }
        }
    }

    private static void Rejections()
    {
        foreach(string kind in new[]{"same-zone","wrong-level","other-feature","non-contraband","other-item","nested-item",
            "private-price","wrong-direction","parent-id","extra-tag","ownership","native-slot","recovery-fails"})
        {
            var outside=new GameGridInventory(4,2);
            var target=kind=="same-zone"?new GameGridInventory(4,2):Counter(4,2);
            Reset(outside,target);
            var item=Item("fixture_trade_item",2,2);
            if(kind!="non-contraband")MarkContraband(item);
            // A generic feature is deliberately absent from the legacy ordering projection.
            var detail=new ItemFeature{identifier="own_other_feature",category="generic_test",featureType=5,PreExposePrice=0};
            item.itemFeatures.Add(detail);
            var resident=Item("bar",2,1,1,0);
            var residentDetail=new ItemFeature{identifier="resident_generic",category="generic_test",featureType=5,PreExposePrice=0};
            resident.itemFeatures.Add(residentDetail);
            target.Add(resident);target.Add(Item("bar",2,1,1,1));outside.Add(item);
            var child=Item("nested",x:0);var pocket=new GameGridInventory(1,1){Owner=item};pocket.Add(child);
            if(kind=="nested-item")
            {
                MarkContraband(child);
                item.contentWindow=new PixelWindow{childElement=pocket};item.children.Add(item.contentWindow);
            }
            if(kind=="wrong-direction")AddNativeMarkup(item);
            string before=State(outside,target);
            int calls=0;target.AfterAccept=i=>
            {
                if(!ReferenceEquals(i,item))return;
                calls++;
                AddNativeMarkup(i);
                if(kind=="wrong-level"||kind=="non-contraband")
                {
                    RemoveNativeMarkup(i);
                    var f=ItemFeatureList.ContrabandMidMarkUp();f.parentItemUniqueId=i.uniqueId;i.itemFeatures.Add(f);
                }
                if(kind=="other-feature")detail.PreExposePrice=3;
                if(kind=="other-item")residentDetail.PreExposePrice=4;
                if(kind=="nested-item")AddNativeMarkup(child);
                if(kind=="extra-tag")i.state.dict["UNRELATED"]=new(){identifier="UNRELATED"};
                if(kind=="ownership")i.FixtureOwned=false;
                if(kind=="private-price")i.itemFeatures.Last().PreExposePrice+=5;
                if(kind=="parent-id")i.itemFeatures.Last().parentItemUniqueId++;
                if(kind=="wrong-direction")RemoveNativeMarkup(i);
            };
            target.AfterExpel=i=>
            {
                RemoveNativeMarkup(i);
                if(kind=="wrong-direction")AddNativeMarkup(i);
                if(kind=="other-feature")detail.PreExposePrice=0;
                if(kind=="other-item")residentDetail.PreExposePrice=0;
                if(kind=="nested-item")RemoveNativeMarkup(child);
                if(kind=="extra-tag")i.state.dict.Remove("UNRELATED");
                if(kind=="ownership")i.FixtureOwned=true;
            };
            if(kind=="native-slot"||kind=="recovery-fails")target.SlotAllows=(i,_)=>!ReferenceEquals(i,item);
            if(kind=="recovery-fails")outside.RejectAccept=true;
            Drop(target,item);
            if(kind is "other-feature" or "other-item" or "nested-item")
            {
                Check(calls==1&&item.parentInventory==target&&Markup(item)&&
                    detail.PreExposePrice==(kind=="other-feature"?3:0)&&residentDetail.PreExposePrice==(kind=="other-item"?4:0)&&
                    Markup(child)==(kind=="nested-item")&&ArrangeUndo.StartLatest(),"Raw transfer projection: "+kind);
                MelonCoroutines.Drain();
                Check(State(outside,target)==before&&item.parentInventory==outside&&!Markup(child)&&
                    residentDetail.PreExposePrice==0&&detail.PreExposePrice==0&&!ArrangeUndo.StartLatest(),"Undo raw projection: "+kind);
                continue;
            }
            Check(calls==1&&SmartInsertController.LastOutcome=="failed"&&!ArrangeUndo.StartLatest(),"Rejected without publishing undo: "+kind);
            if(kind=="recovery-fails")
                Check(MelonLogger.Lines.Any(l=>l.Contains("rollback=failed")),"Failed rollback not reported as restored");
            else
                Check(State(outside,target)==before&&item.parentInventory==outside&&residentDetail.PreExposePrice==0&&
                    detail.PreExposePrice==0&&!Markup(child)&&!item.state.dict.ContainsKey("UNRELATED")&&item.FixtureOwned,
                    "Rejected and restored exact original: "+kind);
        }
    }

    public static int Run()
    {
        var harmony=new Harmony("sia.counter-transfer.contract");
        try
        {
            var mod=new SmartArrangeMonoMod();mod.Init(new());mod.OnEnable();
            foreach(var patch in new[]{typeof(FixedPlacementDrop),typeof(SmartInsertSingleDrop),typeof(SmartInsertGroupDrop),
                typeof(SmartInsertDragStart),typeof(SmartInsertSplitBegin),typeof(SmartInsertSplitCreated),
                typeof(NativeInsertUndoCapture),typeof(UnifiedUndoPatch)})
                harmony.CreateClassProcessor(patch).Patch();
            BasicPaths();Stacks();Split();Rejections();
            mod.OnDisable();
            Console.WriteLine($"COUNTER_TRANSFER PASS {_checks}/{_checks} linkedProduction=True nativeLikeDoubles=True UnityGameLaunched=False");
            return 0;
        }
        catch(Exception error){Console.WriteLine(error);return 1;}
        finally{harmony.UnpatchAll(harmony.Id);}
    }
}
