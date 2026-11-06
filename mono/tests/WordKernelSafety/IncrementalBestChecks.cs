using System.Reflection;
using SmartInventoryArrange.Core;

public static class IncrementalBestChecks
{
    public static int Run()
    {
        int checks=0;void Check(bool ok,string label){checks++;if(!ok)throw new Exception("incremental best: "+label);}
        var flags=BindingFlags.NonPublic|BindingFlags.Instance;
        var best=typeof(Native34Solver).GetMethod("BestValueThenKey",flags)!;
        var original=typeof(Native34Solver).GetMethod("BestValueThenKeyOriginal",flags)!;
        var add=typeof(Native34Solver).GetMethod("Add",flags)!;
        var retain=typeof(Native34Solver).GetMethod("RankAndRetain",flags)!;
        var pruned=typeof(Native34Solver).GetField("_bestValuePruned",flags)!;
        var pending=typeof(Native34Solver).GetField("_bestValuePending",flags)!;
        var enabled=typeof(Native34Solver).GetField("_incrementalBestEnabled",flags)!;
        var mask=new ShapeMask(new[]{new Cell(0,0)});
        var usable=new bool[33,1];for(int x=0;x<33;x++)usable[x,0]=true;
        var items=Enumerable.Range(0,2).Select(i=>new LayoutItem{StableId="incremental"+i,ItemId="incremental-type"+i,PrimaryCategory="MATERIAL",Categories=new[]{"MATERIAL"},OriginalX=i,OriginalMask=mask,Orientations=new[]{new Orientation(0,mask,false)}}).ToArray();
        var p=new LayoutProblem{Width=33,Height=1,Usable=usable,Items=items,CategoryOrder=new Dictionary<string,int>{{"MATERIAL",0}}};
        var solver=new Native34Solver{DefaultOrientationVisuals=true};using var session=solver.CreateSession(p);
        string Key(object value)=>(string)value.GetType().GetField("Key")!.GetValue(value)!;
        void Compare(string label)=>Check(Key(best.Invoke(solver,null)!)==Key(original.Invoke(solver,null)!),label);
        for(int n=0;n<300;n++)
        {
            int a=n%33,b=(a+1+n/33)%33;
            Placement[] q={new(items[0].StableId,a,0,0,mask,"MATERIAL",false),new(items[1].StableId,b,0,0,mask,"MATERIAL",false)};
            add.Invoke(solver,new object?[]{q,"oracle:"+n,null});
            if(n%17==0){Compare("growing pool");add.Invoke(solver,new object?[]{q,"duplicate:"+n,null});Compare("duplicate retains rank");}
        }
        Compare("before prune");retain.Invoke(solver,null);
        Check((bool)pruned.GetValue(solver)!,"prune enters original-scan mode");
        Check(pending.GetValue(solver)==null,"prune releases pending list");Compare("after prune");
        Placement[] extra={new(items[0].StableId,0,0,0,mask,"MATERIAL",false),new(items[1].StableId,17,0,0,mask,"MATERIAL",false)};
        add.Invoke(solver,new object?[]{extra,"reinsert-after-prune",null});Compare("free-slot reinsert");
        enabled.SetValue(solver,false);Compare("private rollback switch");enabled.SetValue(solver,true);
        using var next=solver.CreateSession(p);
        Check(!(bool)pruned.GetValue(solver)!&&pending.GetValue(solver)==null,"session reset");
        Console.WriteLine("INCREMENTAL_BEST PASS checks="+checks+" originalOracle=True duplicate=True pruneAndReinsert=True sessionReset=True rollback=True");return checks;
    }
}
