using System.Reflection;
using SmartInventoryArrange.Core;

public static class RankGroupChecks
{
    public static int Run()
    {
        int checks=0,layouts=0;
        void Check(bool value,string label){checks++;if(!value)throw new Exception(label);}
        var flags=BindingFlags.NonPublic|BindingFlags.Instance;
        var old=typeof(Native34Solver).GetMethod("RankFeaturesKnownOriginal",flags)!;
        var current=typeof(Native34Solver).GetMethod("RankFeaturesKnown",flags)!;
        var measure=typeof(Native34Solver).GetMethod("Measure",flags)!;
        var word=typeof(Native34Solver).GetField("_wordRefill",flags)!;
        var groupField=typeof(Native34Solver).GetField("_rankGroups",flags)!;
        var owner=new Native34Solver();word.SetValue(owner,true);
        void Compare(LayoutProblem p,Placement[] q)
        {
            Check(Native34Solver.ValidateLayout(p,q),"group source legal");
            using var session=owner.CreateSession(p,q);
            Check(groupField.GetValue(owner)==null,"new snapshot clears grouping workspace");
            foreach(var a in new[]{q,q.Reverse().ToArray(),q.OrderBy(x=>x.X).ThenByDescending(x=>x.Y).ToArray(),q.OrderBy(x=>x.Category,StringComparer.Ordinal).ToArray(),q})
            {
                var m=measure.Invoke(owner,new object?[]{a,null})!;
                var expected=(IReadOnlyDictionary<string,double>)old.Invoke(owner,new[]{(object)a,m})!;
                var actual=(IReadOnlyDictionary<string,double>)current.Invoke(owner,new[]{(object)a,m})!;
                Check(expected.Count==25&&expected.Keys.SequenceEqual(actual.Keys),"same 25 feature names/order");
                foreach(var row in expected)Check(BitConverter.DoubleToInt64Bits(row.Value)==BitConverter.DoubleToInt64Bits(actual[row.Key]),"all original known-feature bits "+row.Key);
                layouts++;
            }
        }
        foreach(int number in Enumerable.Range(201,144)){var input=GeneratedInputs.Create(number);Compare(input.P,input.Q);}
        var unit=new ShapeMask(new[]{new Cell(0,0)});var random=new Random(20261105);
        foreach(int number in Enumerable.Range(0,96))
        {
            int w=9+number%9,h=7+number%8;var usable=new bool[w,h];
            for(int y=0;y<h;y++)for(int x=0;x<w;x++)usable[x,y]=true;
            var items=new List<LayoutItem>();var q=new List<Placement>();var fixedItems=new List<Placement>();
            for(int y=1;y<h;y++)for(int x=1;x<w;x++)
            {
                int draw=random.Next(100);if(draw>65){if(draw>94)usable[x,y]=false;continue;}
                string category=new[]{"MODULE","material","food","~fixed"}[random.Next(4)];
                if(draw<8){fixedItems.Add(new("f"+fixedItems.Count,x,y,0,unit,category,false));continue;}
                string id="id"+y+"-"+x,type=new[]{"~empty","~fixed:f0","中","Карточка","type4"}[random.Next(5)];
                items.Add(new(){StableId=id,ItemId=type,PrimaryCategory=category,Categories=new[]{category},OriginalX=x,OriginalY=y,OriginalMask=unit,Orientations=new[]{new Orientation(0,unit,false)},VisualPriority=draw%3==0?0:100});
                q.Add(new(id,x,y,0,unit,category,false));
            }
            Compare(new(){Width=w,Height=h,Usable=usable,Items=items,Fixed=fixedItems},q.ToArray());
        }
        var emptyUsable=new bool[5,5];for(int y=0;y<5;y++)for(int x=0;x<5;x++)emptyUsable[x,y]=true;
        Compare(new(){Width=5,Height=5,Usable=emptyUsable},Array.Empty<Placement>());
        // Null is a legal GroupBy key. Keep it until the same original
        // expression would dereference it; equal-type isolated units avoid that.
        // A null moving PrimaryCategory is rejected earlier by the existing
        // Anchor boundary, so exercise an admissible null FIXED category.
        var nullableItems=Enumerable.Range(0,3).Select(k=>new LayoutItem{StableId="null"+k,ItemId="same",PrimaryCategory="MATERIAL",OriginalX=k*2,OriginalY=2,OriginalMask=unit,Orientations=new[]{new Orientation(0,unit,false)}}).ToArray();
        var nullableQ=nullableItems.Select(i=>new Placement(i.StableId,i.OriginalX,i.OriginalY,0,unit,"MATERIAL",false)).ToArray();
        Compare(new(){Width=5,Height=5,Usable=emptyUsable,Items=nullableItems,Fixed=new[]{new Placement("nullable-fixed",0,4,0,unit,null!,false)}},nullableQ);
        Console.WriteLine($"RANK_GROUP_SAFETY PASS checks={checks} layouts={layouts} all25DoubleBits=True originalKnownOracle=True firstAppearanceOrder=True aliases=True reset=True nullCategory=True exit=0");return checks;
    }
}
