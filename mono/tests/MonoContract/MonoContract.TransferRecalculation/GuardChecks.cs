using Il2Cpp;
using SmartInventoryArrange;

public static class TransferGuardChecks
{
    private static int checks;
    private static void Check(bool ok,string label)
    {
        if(!ok)throw new Exception(label);
        Console.WriteLine("PASS "+label);
        checks++;
    }

    private static GameItemElement Item()=>new(){uniqueId=9010,identifier="sale_test",Name="sale",itemTypes=new(){"FOOD"}};

    private static void TagCases()
    {
        foreach(string key in new[]{"BOUGHT_PRICE_TAG","FISH_AGE_TAG","MAX_USE_COUNT_INT","dynamic_test_tag"})
        {
            var src=new GameGridInventory(2,2){identifier="backInv"};
            var item=Item();
            src.Add(item);
            var before=new NativeTransferContent.State(item);
            item.InspectFixtureTag(key);
            var after=new NativeTransferContent.State(item);
            Check(before.IsOriginal(item),"lazy create "+key);
            item.RecomputeFixture();
            Check(after.IsOriginal(item),"recompute "+key);
        }
        foreach(string field in new[]{"int","long","float","double","bool","string","enabled","name","identifier","base","null"})
        {
            var item=Item();
            const string key="BOUGHT_PRICE_TAG";
            var before=new NativeTransferContent.State(item);
            item.InspectFixtureTag(key);
            var tag=item.modifiedState.dict[key];
            switch(field)
            {
                case "int":tag.valueInt=1;break;
                case "long":tag.valueLong=1;break;
                case "float":tag.valueFloat=1;break;
                case "double":tag.valueDouble=1;break;
                case "bool":tag.valueBool=true;break;
                case "string":tag.internalValueString="real";break;
                case "enabled":tag.valueEnabled=true;break;
                case "identifier":tag.identifier="other";break;
                case "name":tag.identifierName="not native";break;
                case "base":item.state.dict[key]=tag;break;
                case "null":item.modifiedState.dict[key]=null!;break;
            }
            Check(field=="base"?!before.IsOriginal(item)&&before.Difference(item).Contains(key):before.IsOriginal(item),
                "raw state "+field);
        }
        var persistent=Item();
        persistent.InspectFixtureTag("real");
        persistent.state.dict.Add("real",persistent.modifiedState.dict["real"]);
        var guard=new NativeTransferContent.State(persistent);
        persistent.modifiedState.dict.Remove("real");
        Check(guard.IsOriginal(persistent)&&persistent.state.dict.ContainsKey("real"),"base key intact");
    }

    private static void Features()
    {
        foreach(string mode in new[]{"enter","exit","all","both","duplicate","bad-price","bad-owner","other","resident","child-grid"})
        {
            var item=Item();
            var surface=new GameGridInventory(4,4){identifier="backInv"};
            var nested=Item();nested.uniqueId++;surface.Add(nested);
            var storage=new GameGridInventory(4,4);
            var source=mode=="exit"?surface:storage;
            var dest=mode=="exit"?storage:mode=="child-grid"?new GameGridInventory(4,4){Owner=nested}:surface;
            if(mode=="both")
            {
                item.state.dict["CONTRABAND_ITEM_TAG"]=new(){identifier="CONTRABAND_ITEM_TAG"};
                item.state.dict["CONTRABAND_LEVEL"]=new(){identifier="CONTRABAND_LEVEL",internalValueString="CONTRABAND_LEVEL_LOW"};
            }
            source.Add(item);
            if(mode=="exit")item.FixtureRetail(true);
            var guard=NativeTransferContent.Capture(new[]{source,dest},new GameItem[]{item})!;
            if(mode!="resident"){source.Expel(item);dest.UncheckedAccept(item);}
            item.FixtureRetail(mode!="exit");
            if(mode=="duplicate")item.FixtureRetail(true);
            if(mode=="bad-price")item.itemFeatures[0].PreExposePrice++;
            if(mode=="bad-owner")item.itemFeatures[0].parentItemUniqueId++;
            if(mode=="other")item.itemFeatures.Add(new(){identifier="unknown",featureType=5});
            void Add(ItemFeature f){f.parentItemUniqueId=item.uniqueId;item.itemFeatures.Add(f);}
            if(mode=="both")Add(ItemFeatureList.ContrabandLowMarkUp());
            if(mode=="all")
            {
                Add(ItemFeatureList.NeuroActivePerfumeSelling());
                Add(ItemFeatureList.AddictionSellPenalty());
                Add(ItemFeatureList.AwfulNegotiatorSellPenalty());
                Add(ItemFeatureList.Pourboire());
            }
            bool accepted=true;
            try {NativeTransferContent.Assert(item,guard.Before(item).Raw,guard,new(dest));}
            catch(InvalidOperationException ex) when(ex.Message.Contains("field=itemFeatures")){accepted=false;}
            Check(accepted&&item.parentInventory==(mode=="resident"?source:dest),"feature "+mode);
        }
    }

    private static void Admission()
    {
        var surface=new GameGridInventory(4,4){identifier="backInv"};
        var source=new GameGridInventory(4,4);
        var x=Item();source.Add(x);
        PlayerStore.Fixture.currentClientInstance=new();
        var client=PlayerStore.Fixture.currentClientInstance.Blueprint;
        bool Ready()=>NativeTransferContent.CanStage(x,source,surface);
        Check(Ready(),"known sale");
        client.onItemAddedToWeighted=_=>throw new Exception("must not invoke");
        Check(Ready(),"custom callback not vetoed");
        client.onItemAddedToWeighted=null;
        client.clientItemFeatureBuying.Add("extra");
        Check(Ready(),"client price not vetoed");
        client.clientItemFeatureBuying.Clear();
        StoreStation.Fixture.storeEventManager.FixtureEvents.Add(new());
        Check(Ready(),"event not vetoed");
        StoreStation.Fixture.storeEventManager.FixtureEvents.Clear();
        x.itemFeatures.Add(new(){isExposable=true,useCondition=true});
        Check(Ready(),"appraisal not vetoed");
        x.itemFeatures.Clear();x.itemTypes.Add("RESTRICTED_2");
        Check(Ready(),"restricted item not vetoed");
        Check(NativeTransferContent.CanStage(x,source,new GameGridInventory(4,4)),"ordinary unaffected");
        x.itemTypes.Clear();
        Check(Ready()&&ReferenceEquals(x.parentInventory,source)&&source.childItems.Count==1&&surface.childItems.Count==0,"no preflight writes");
        PlayerStore.Fixture.currentClientInstance=null;
    }

    public static int Run()
    {
        try
        {
            NativeIdentity.Initialize();TagCases();Features();Admission();
            Console.WriteLine("TRANSFER_GUARDS PASS "+checks);
            return 0;
        }
        catch(Exception e){Console.WriteLine(e);return 1;}
    }
}
