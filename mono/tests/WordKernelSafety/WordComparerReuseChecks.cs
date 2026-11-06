using System.Collections;
using System.Globalization;
using System.Reflection;
using SmartInventoryArrange.Core;

public static class WordComparerReuseChecks
{
    public static int Run()
    {
        int checks=0,ticks=0,solutions=0;void Check(bool ok,string name){checks++;if(!ok)throw new Exception("word comparer reuse: "+name);}
        var flags=BindingFlags.Instance|BindingFlags.NonPublic;var type=typeof(Native34Solver);
        var word=type.GetField("_wordRefill",flags)!;var enabled=type.GetField("_reuseWordComparer",flags)!;
        var enumerate=type.GetMethod("EnumerateWordRefill",flags)!;
        var problems=new List<LayoutProblem>();
        foreach(int n in new[]{201,202,207,214,221,224})
        {
            var p=GeneratedInputs.Create(n).P;
            problems.Add(new(){Width=p.Width,Height=p.Height,Usable=p.Usable,Fixed=p.Fixed,CategoryOrder=p.CategoryOrder,
                Items=p.Items.Select(i=>new LayoutItem{StableId=i.StableId,ItemId=i.ItemId,PrimaryCategory=i.PrimaryCategory,Categories=i.Categories,VisualPriority=i.VisualPriority,
                    OriginalX=i.OriginalX,OriginalY=i.OriginalY,OriginalOrientation=i.OriginalOrientation,OriginalMask=i.OriginalMask,Orientations=new[]{new Orientation(0,i.Orientations[0].Mask,false)}}).ToArray()});
        }
        var aMask=new ShapeMask(new[]{new Cell(0,0),new Cell(1,0),new Cell(0,1)});
        var bMask=new ShapeMask(new[]{new Cell(0,0),new Cell(1,0),new Cell(1,1)});
        var usable=new bool[8,8];for(int y=0;y<8;y++)for(int x=0;x<8;x++)usable[x,y]=true;
        // Same family and mask set, but per-instance mask->orientation mappings
        // differ. This is precisely the state that forbids a naive static order.
        problems.Add(new(){Width=8,Height=8,Usable=usable,CategoryOrder=new Dictionary<string,int>{{"FIREARM",0}},
            Items=Enumerable.Range(0,6).Select(i=>new LayoutItem{StableId="swap:"+i,ItemId="same-swap-family",PrimaryCategory="FIREARM",Categories=new[]{"FIREARM"},OriginalMask=aMask,OriginalOrientation=i%2==0?-2:1,
                Orientations=new[]{new Orientation(i%2==0?-2:1,aMask,false),new Orientation(i%2==0?1:-2,bMask,true)}}).ToArray()});
        bool Poses(Placement[] x,Placement[] y)
        {
            if(x.Length!=y.Length)return false;
            for(int i=0;i<x.Length;i++)if(x[i].StableId!=y[i].StableId||x[i].X!=y[i].X||x[i].Y!=y[i].Y||x[i].GameOrientation!=y[i].GameOrientation
                ||x[i].Category!=y[i].Category||x[i].Rotated!=y[i].Rotated||x[i].Mask.Signature!=y[i].Mask.Signature||!x[i].Mask.Cells.SequenceEqual(y[i].Mask.Cells))return false;
            return true;
        }
        var prior=CultureInfo.CurrentCulture;
        try
        {
            foreach(bool mutable in new[]{false,true})
            {
                CultureInfo.CurrentCulture=mutable?(CultureInfo)CultureInfo.InvariantCulture.Clone():CultureInfo.GetCultureInfo("ar-SA");
                foreach(var problem in problems)foreach(string order in new[]{"item-area","height","constrained","small"})foreach(bool whole in new[]{true,false})
                {
                    if(mutable)CultureInfo.CurrentCulture.NumberFormat.NegativeSign="-";
                    var slow=new Native34Solver();var fast=new Native34Solver();word.SetValue(slow,true);word.SetValue(fast,true);enabled.SetValue(slow,false);
                    var ids=problem.Items.Select(i=>i.StableId).ToArray();using var sa=slow.CreateInsertionSession(problem,Array.Empty<Placement>(),ids);using var sb=fast.CreateInsertionSession(problem,Array.Empty<Placement>(),ids);
                    var a=((IEnumerable)enumerate.Invoke(slow,new object[]{order,whole})!).GetEnumerator();var b=((IEnumerable)enumerate.Invoke(fast,new object[]{order,whole})!).GetEnumerator();
                    try
                    {
                        for(int i=0;i<2000;i++)
                        {
                            if(mutable&&i==17)CultureInfo.CurrentCulture.NumberFormat.NegativeSign=":|/";
                            bool x=a.MoveNext(),y=b.MoveNext();Check(x==y,"same exact traversal length");if(!x)break;ticks++;
                            var solution=a.Current!.GetType().GetProperty("Solution")!;var q=(Placement[]?)solution.GetValue(a.Current);var r=(Placement[]?)solution.GetValue(b.Current);
                            Check((q==null)==(r==null),"same exact node/solution tick");
                            if(q!=null){solutions++;Check(Poses(q,r!),"same complete solution sequence/metadata/mask");}
                        }
                    }
                    finally{(a as IDisposable)?.Dispose();(b as IDisposable)?.Dispose();}
                }
            }
        }
        finally{CultureInfo.CurrentCulture=prior;}
        Console.WriteLine("WORD_COMPARER_REUSE PASS checks="+checks+" exactTicks="+ticks+" exactSolutions="+solutions+" legacySortOracle=True nonuniformOrientationMap=True mutableCulture=True originalDynamicOffset=True");return checks;
    }
}
