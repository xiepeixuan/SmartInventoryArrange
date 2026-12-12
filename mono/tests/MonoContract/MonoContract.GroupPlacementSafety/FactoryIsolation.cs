#if GROUP_CANDIDATE
using SmartInventoryArrange;
using Il2Cpp;

// Same linked verifier, optional missing-member variants in an isolated test assembly.
public static class FactoryIsolation
{
    private static int _serial=9000;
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


    public static int Run()
    {
        var mod=new SmartArrangeMonoMod();
        try
        {
            mod.Init(new());mod.OnEnable();
            string expected=Environment.GetEnvironmentVariable("SIA_MATRIX_CASE")??"normal";
            int refused=0;
            foreach(string level in new[]{"LOW","MID","HIGH","CRITICAL"})
            {
                var x=Item("sample");
                MarkContraband(x,level);
                var s=new GameGridInventory(4,3);
                var g=new GameGridInventory(4,3){identifier="backInv"};
                s.Add(x);
                var guard=NativeTransferContent.Capture(new[]{s,g},new GameItem[]{x})!;
                var before=guard.Before(x).Raw;
                NativeTransferContent.Assert(x,before,guard);
                s.Expel(x);g.Add(x);AddNativeMarkup(x);
                bool accepted=true;
                try{NativeTransferContent.Assert(x,before,guard,new NativeTransferContent.Landing(g));}
                catch(InvalidOperationException ex) when(ex.Message.StartsWith("Transfer changed native"))
                {accepted=false;refused++;}
                if(accepted&&expected.Contains(level)||!accepted&&expected=="normal")
                    throw new Exception("factory check "+level+" expected "+expected);
                x.itemFeatures.Clear();
                NativeTransferContent.Assert(x,before,guard,new NativeTransferContent.Landing(g));
                Console.WriteLine($"guard {level} accepted={accepted} unchanged=True");
            }
            Console.WriteLine("FACTORY PASS "+expected+" refused="+refused);return 0;
        }
        catch(Exception ex){Console.WriteLine(ex);return 1;}
        finally{mod.OnDisable();}
    }
}
#endif
