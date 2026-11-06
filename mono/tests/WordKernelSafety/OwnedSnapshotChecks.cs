using System.Reflection;
using Newtonsoft.Json;
using SmartInventoryArrange.Core;

public static class OwnedSnapshotChecks
{
    public static int Run()
    {
        int checks=0;void Check(bool ok,string name){checks++;if(!ok)throw new Exception("owned snapshot: "+name);}
        var flags=BindingFlags.NonPublic|BindingFlags.Instance;
        var problemField=typeof(Native34Solver).GetField("_p",flags)!;
        var borrowField=typeof(Native34Solver).GetField("_borrowOwnedSnapshot",flags)!;
        var wordField=typeof(Native34Solver).GetField("_wordRefill",flags)!;
        var usable=new bool[8,6];for(int y=0;y<6;y++)for(int x=0;x<8;x++)usable[x,y]=true;
        var mask=new ShapeMask(new[]{new Cell(0,0),new Cell(1,0)});
        string[] categories={"MATERIAL"};
        var items=Enumerable.Range(0,6).Select(i=>new LayoutItem{StableId="owned"+i,ItemId="owned-type"+(i%2),PrimaryCategory="MATERIAL",Categories=categories,OriginalX=i%4*2,OriginalY=i/4,OriginalMask=mask,Orientations=new[]{new Orientation(0,mask,false)}}).ToArray();
        var problem=new LayoutProblem{Width=8,Height=6,Usable=usable,Items=items,CategoryOrder=new Dictionary<string,int>{{"MATERIAL",0}}};
        var parent=new Native34Solver();using var parentSession=parent.CreateSession(problem);
        var owned=(LayoutProblem)problemField.GetValue(parent)!;
        Check(!ReferenceEquals(owned.Items[0],items[0]),"public item detached");
        Check(!ReferenceEquals(owned.Items[0].Orientations[0].Mask,mask),"public mask detached");
        Check(!ReferenceEquals(owned.Items[0].Categories,categories),"public category array detached");
        Check(!ReferenceEquals(owned.Usable,usable),"public usable grid detached");
        ((Cell[])mask.Cells)[0]=new Cell(99,99);categories[0]="EXTERNAL_MUTATION";usable[0,0]=false;
        Check(owned.Items[0].Orientations[0].Mask.Cells[0]==new Cell(0,0),"external mask mutation isolated");
        Check(owned.Items[0].Categories[0]=="MATERIAL"&&owned.Usable[0,0],"external metadata/grid mutation isolated");
        var slow=new Native34Solver();var fast=new Native34Solver();borrowField.SetValue(fast,true);wordField.SetValue(slow,true);wordField.SetValue(fast,true);
        string[] ids=owned.Items.Select(i=>i.StableId).ToArray();
        using var a=slow.CreateInsertionSession(owned,Array.Empty<Placement>(),ids);
        using var b=fast.CreateInsertionSession(owned,Array.Empty<Placement>(),ids);
        var borrowed=(LayoutProblem)problemField.GetValue(fast)!;
        Check(ReferenceEquals(borrowed.Items[0],owned.Items[0]),"internal item borrowed");
        Check(ReferenceEquals(borrowed.Items[0].Orientations[0].Mask,owned.Items[0].Orientations[0].Mask),"internal mask borrowed");
        Check(!ReferenceEquals(borrowed.Usable,owned.Usable),"internal usable grid remains isolated");
        Check(!ReferenceEquals(borrowed.CategoryOrder,owned.CategoryOrder),"internal category dictionary remains isolated");
        foreach(int budget in new[]{1,7,128,1024,4096})
        {
            var x=a.Advance(budget,16);var y=b.Advance(budget,16);
            Check(x.TotalNodes==y.TotalNodes&&x.NewNodes==y.NewNodes&&x.TotalCandidates==y.TotalCandidates&&x.RawSolutions==y.RawSolutions,"identical work prefix");
            Check(x.Result.Complete==y.Result.Complete&&JsonConvert.SerializeObject(x.Result.Placements)==JsonConvert.SerializeObject(y.Result.Placements),"identical full placement fields");
            Check(x.Result.Score==y.Result.Score&&x.Result.Holes==y.Result.Holes&&x.Result.NarrowFragments==y.Result.NarrowFragments,"identical final score fields");
            Check(JsonConvert.SerializeObject(slow.CandidateRecords)==JsonConvert.SerializeObject(fast.CandidateRecords),"identical ranked trace");
            Check(slow.Diagnostic==fast.Diagnostic&&x.Reason==y.Reason&&x.CanContinue==y.CanContinue&&x.Exhausted==y.Exhausted,"identical continuation/diagnostic");
            if(y.Result.Complete)Check(MetricRecordChecks.Equal(slow,fast,y.Result.Placements),"all metrics double bits identical");
        }
        borrowed.Usable[0,0]=false;Check(owned.Usable[0,0],"child grid mutation isolated from parent");
        Console.WriteLine("OWNED_SNAPSHOT PASS checks="+checks+" publicBoundaryDetached=True internalReuse=True oracle=True");return checks;
    }
}
