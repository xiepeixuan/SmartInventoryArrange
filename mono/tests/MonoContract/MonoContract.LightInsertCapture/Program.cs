using System.Diagnostics;
using Il2Cpp;
using SmartInventoryArrange;
using SmartInventoryArrange.Core;
using InventoryPage = SmartInventoryArrange.InventoryTransaction.LightInsertPage;

public static class LightInsertCaptureChecks
{
    public static int Run()
    {
        int checks=0;
        void Check(bool ok,string label){checks++;if(!ok)throw new InvalidOperationException(label);}
        try
        {
            NativeIdentity.Initialize();
            var mod=new SmartArrangeMonoMod();mod.Init(new());mod.OnEnable();
            int serial=0;
            GameItem Item(string id,GridShape mask,string kind="MATERIAL")=>new(){identifier=id,uniqueId=++serial,Name=id,modifiedShape=mask,itemTypes=new(){kind}};
            InventoryPage Light(GameGridInventory page,bool preserve)
            {
                InventoryPage? result=null;
                foreach(var _ in InventoryPage.Steps(page,preserve,v=>result=v)){}
                return result!;
            }
            bool Rejects(InventoryPage page){try{page.AssertCurrent();return false;}catch(OperationCanceledException){return true;}}
            string Key(IEnumerable<Placement> poses)=>string.Join("|",poses.Select(p=>$"{p.StableId}:{p.X},{p.Y},{p.GameOrientation},{p.Mask.Signature}"));
            var dst=new GameGridInventory(6,4);
            dst.inventoryShape.Disabled.Add((0,0));
            var odd=GridShape.Rect(3,2,1,1,1);odd.DefaultCells=new[]{(0,0),(2,0),(0,1)};odd.flipped=true;
            var gun=Item("irregular-weapon",odd,"FIREARM");
            var battery=Item("test-battery",GridShape.Rect(1,2,4,1),"ENERGY_CELL");
            var pinned=Item("test-pin",GridShape.Rect(1,1,5,1));pinned.Pinned=true;
            var backpack=Item("backpack_large",GridShape.Rect(1,1,5,2),"MATERIAL");
            var host=Item("expanded_storage_save_bag_24x10",GridShape.Rect(1,1,0,0));host.modifiedShape.DefaultCells=Array.Empty<(int,int)>();
            foreach(var item in new[]{gun,battery,pinned,backpack,host})dst.Add(item);
            foreach(bool preserve in new[]{false,true})
            {
                var full=InventoryTransaction.Capture(dst,preserve);
                int names=GameItem.DisplayNameReads, windows=GameItem.WindowReads;
                var light=Light(dst,preserve);
                light.AssertCurrent();
                Check(GameItem.DisplayNameReads==names&&GameItem.WindowReads==windows,"No name/catalogue window reads");
                Check(light.Problem.Width==6&&light.Problem.Height==4&&!light.Problem.Usable[0,0],"Board geometry / disabled cell");
                Check(Key(light.Problem.Fixed)==Key(full.Problem.Fixed),"Fixed exact stable IDs and native poses");
                Check(Key(light.Originals)==Key(full.OriginalPlacements),"Movable exact stable IDs and irregular flipped pose");
                Check(light.NativeReads.GridCells==24&&light.NativeReads.MaskCells==11,"Exact cell scan count (board+resident bounds)");
                Check(light.NativeReads.Anchored==4&&light.NativeReads.Removable==3&&light.NativeReads.ItemTypes==(preserve?3:0),"Rule read counts");
                var geom=InventoryTransaction.CaptureInsertGeometryModel(gun,"i",true);
                var richer=InventoryTransaction.CaptureInsertModel(gun,"i",true);
                Check(geom.Orientations.Select(o=>(o.GameOrientation,o.Mask.Signature)).SequenceEqual(richer.Orientations.Select(o=>(o.GameOrientation,o.Mask.Signature))),"Gun incoming orientations identical");
                battery.unitCount++;Check(Rejects(light),"Detect new quantity");battery.unitCount--;
                gun.modifiedShape.flipped=false;Check(Rejects(light),"Detect flipped gun");gun.modifiedShape.flipped=true;
                dst.inventoryShape.Disabled.Add((0,1));Check(Rejects(light),"Detect changed disabled cells");dst.inventoryShape.Disabled.Remove((0,1));
                pinned.Pinned=false;Check(Rejects(light),"Detect removed instance lock");pinned.Pinned=true;
            }
            var raw=Item("unknown-zero-item",GridShape.Rect(1,1));raw.modifiedShape.DefaultCells=Array.Empty<(int,int)>();dst.Add(raw);
            try{Light(dst,false);throw new Exception("Unknown zero item should fail");}catch(InvalidOperationException){checks++;}

            foreach(int numberGuns in new[]{0,40})
            {
                var big=new GameGridInventory(16,30);
                for(int j=0;j<numberGuns;j++)
                {
                    var irregular=GridShape.Rect(2,3,j%8*2,j/8*3);
                    irregular.DefaultCells=new[]{(0,0),(0,1),(0,2),(1,2)};
                    big.Add(Item("test-gun-"+j,irregular,"FIREARM"));
                }
                for(int j=0;j<130-numberGuns;j++)big.Add(Item("test-resident-"+j,GridShape.Rect(1,1,j%16,j/16+15)));
                var sample=Light(big,true);
                for(int i=0;i<5;i++){_ = Light(big,true);_ = InventoryTransaction.Capture(big,true);}
                var lite=new List<double>();var full=new List<double>();
                void Time(Action action,List<double> values){long t=Stopwatch.GetTimestamp();action();values.Add((Stopwatch.GetTimestamp()-t)*1000d/Stopwatch.Frequency);}
                for(int i=0;i<32;i++)
                {
                    if(i%2==0){Time(()=>Light(big,true),lite);Time(()=>InventoryTransaction.Capture(big,true),full);}
                    else{Time(()=>InventoryTransaction.Capture(big,true),full);Time(()=>Light(big,true),lite);}
                }
                lite.Sort();full.Sort();
                Console.WriteLine(FormattableString.Invariant($"LIGHT_CAPTURE_PROFILE guns={numberGuns} items=130 width=16 height=30 boardGet={sample.NativeReads.GridCells} maskGet={sample.NativeReads.MaskCells} anchored={sample.NativeReads.Anchored} mayRemove={sample.NativeReads.Removable} type={sample.NativeReads.ItemTypes} clones=0 orientationBuilds=0 nameWindowsState=0 lightMed={lite[15]:0.000} lightP95={lite[30]:0.000} lightMax={lite[31]:0.000} fullMed={full[15]:0.000} fullP95={full[30]:0.000} fullMax={full[31]:0.000}"));
            }
            Console.WriteLine($"LIGHT_CAPTURE_CONTRACT PASS {checks}/{checks}");
            return 0;
        }
        catch(Exception ex){Console.WriteLine(ex);return 1;}
    }
}
