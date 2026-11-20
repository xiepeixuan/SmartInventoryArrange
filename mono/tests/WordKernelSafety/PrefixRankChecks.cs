using System.Reflection;
using SmartInventoryArrange.Core;

public static class PrefixRankChecks
{
    public static int Run()
    {
        int checks=0,saved=0;
        void Check(bool value,string message){checks++;if(!value)throw new Exception(message);}
        var flags=BindingFlags.Instance|BindingFlags.NonPublic;
        var add=typeof(Native34Solver).GetMethod("Add",flags)!;var rank=typeof(Native34Solver).GetMethod("Rank",flags)!;
        var full=typeof(Native34Solver).GetMethod("RankAndRetainFull",flags)!;var prefix=typeof(Native34Solver).GetMethod("RankAndRetain",flags)!;
        var pool=typeof(Native34Solver).GetField("_pool",flags)!;var rankCache=typeof(Native34Solver).GetField("_rankCache",flags)!;
        var mask=new ShapeMask(new[]{new Cell(0,0)});var items=Enumerable.Range(0,3).Select(k=>new LayoutItem{StableId="p"+k,ItemId=k<2?"a":"b",PrimaryCategory="MATERIAL",Categories=new[]{"MATERIAL"},OriginalX=k,OriginalY=0,OriginalMask=mask,Orientations=new[]{new Orientation(0,mask,false)}}).ToArray();
        var usable=new bool[4,4];for(int y=0;y<4;y++)for(int x=0;x<4;x++)usable[x,y]=true;
        var problem=new LayoutProblem{Width=4,Height=4,Usable=usable,Items=items};
        var fixedUsable=new bool[4,5];for(int y=0;y<5;y++)for(int x=0;x<4;x++)fixedUsable[x,y]=true;
        var withFixed=new LayoutProblem{Width=4,Height=5,Usable=fixedUsable,Items=items,
            Fixed=new[]{new Placement("fixed",0,4,0,mask,"MATERIAL",false)}};
        foreach(int scenario in Enumerable.Range(0,6))
        {
            var a=new Native34Solver{DefaultOrientationVisuals=true};var b=new Native34Solver{DefaultOrientationVisuals=true};var c=new Native34Solver{DefaultOrientationVisuals=true};var d=new Native34Solver{DefaultOrientationVisuals=true};
            using var sa=a.CreateSession(withFixed);using var sb=b.CreateSession(withFixed);
            using var sc=c.CreateSession(problem);using var sd=d.CreateSession(problem);
            var candidates=(from first in Enumerable.Range(0,16) from second in Enumerable.Range(0,16) where first!=second from third in Enumerable.Range(0,16) where third!=first&&third!=second select new[]{first,second,third}).Take(600).ToArray();
            for(int k=0;k<candidates.Length;k++)
            {
                var positions=candidates[k];var q=items.Select((item,i)=>new Placement(item.StableId,positions[i]%4,positions[i]/4,0,mask,"MATERIAL",false)).ToArray();
                foreach(var owner in new[]{a,b,c,d})
                {
                    string key=Native34Solver.Key(q);add.Invoke(owner,new object?[]{q,"prefix-fixture",key});var r=rank.Invoke(owner,new object[]{key})!;
                    double value=scenario switch{0=>0,1=>k,2=>k<300?0:1,3=>k<128?0:k<256?1:2,4=>k<254?0:1,_=>k%2==0?-0.0:0.0};
                    r.GetType().GetField("Value")!.SetValue(r,value);
                }
            }
            var allowed=typeof(Native34Solver).GetMethod("CanRankPrefix",flags)!;
            Check((bool)allowed.Invoke(b,null)!,"bounded normal domain uses exact prefix selection");
            var owned=(LayoutProblem)typeof(Native34Solver).GetField("_p",flags)!.GetValue(b)!;
            typeof(LayoutProblem).GetProperty("Width")!.SetValue(owned,int.MaxValue);
            Check(!(bool)allowed.Invoke(b,null)!,"overflow-prone normalization domain uses original complete sort");
            typeof(LayoutProblem).GetProperty("Width")!.SetValue(owned,4);
            var firstItem=owned.Items[0];string category=firstItem.PrimaryCategory;
            typeof(LayoutItem).GetProperty("PrimaryCategory")!.SetValue(firstItem,null);
            Check(!(bool)allowed.Invoke(b,null)!,"out-of-contract null category retains original complete validation path");
            typeof(LayoutItem).GetProperty("PrimaryCategory")!.SetValue(firstItem,category);
            var bestMethod=typeof(Native34Solver).GetMethod("BestValueThenKey",flags)!;
            var entries=((System.Collections.IDictionary)rankCache.GetValue(b)!).Values.Cast<object>().ToArray();
            var originalBest=entries.OrderBy(r=>(double)r.GetType().GetField("Value")!.GetValue(r)!).ThenBy(r=>(string)r.GetType().GetField("Key")!.GetValue(r)!,StringComparer.Ordinal).First();
            var selected=bestMethod.Invoke(b,null)!;
            Check(StringComparer.Ordinal.Equals((string)originalBest.GetType().GetField("Key")!.GetValue(originalBest)!,(string)selected.GetType().GetField("Key")!.GetValue(selected)!),"visual refinement Value-then-Key selector exact, without preference");
            var fullRanks=((System.Collections.IEnumerable)full.Invoke(a,null)!).Cast<object>().ToArray();
            var expected=fullRanks.Take(256).ToArray();var actual=((System.Collections.IEnumerable)prefix.Invoke(b,null)!).Cast<object>().Take(256).ToArray();
            string Key(object r)=>(string)r.GetType().GetField("Key")!.GetValue(r)!;
            Check(expected.Select(Key).SequenceEqual(actual.Select(Key)),"exact full-sort top256 across value/tie boundaries");
            var compactRanks=((System.Collections.IEnumerable)prefix.Invoke(c,null)!).Cast<object>().ToArray();
            var compactOracle=((System.Collections.IEnumerable)full.Invoke(d,null)!).Cast<object>().ToArray();
            Check(compactOracle.Length==600&&compactRanks.Select(Key).SequenceEqual(compactOracle.Select(Key)),"compact main session provides the full ordered candidate pool");
            var ap=(System.Collections.IDictionary)pool.GetValue(a)!;var bp=(System.Collections.IDictionary)pool.GetValue(b)!;
            Check(ap.Count==256&&bp.Count==256&&ap.Keys.Cast<string>().ToHashSet().SetEquals(bp.Keys.Cast<string>()),"exact retained candidate set");
            int Computed(Native34Solver owner)=>((System.Collections.IDictionary)rankCache.GetValue(owner)!).Values.Cast<object>().Count(r=>r.GetType().GetField("Preference")!.GetValue(r)!=null);
            int old=Computed(a),now=Computed(b);Check(now<=old,"partial rank never adds preference work in fixtures");saved+=old-now;
            if(scenario==2||scenario==3)Check(now<old,"discarded tie blocks avoid irrelevant secondary scoring");
        }
        Check(saved>0,"exact prefix ordering has measured secondary-work reduction");
        Console.WriteLine($"PREFIX_RANK_SAFETY PASS checks={checks} scenarios=6 candidatesEach=600 exactTop256=True fullBoundaryTies=True preferencesAvoided={saved} exit=0");return checks;
    }
}
