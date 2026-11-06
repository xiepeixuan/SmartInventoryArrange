using System.Reflection;
using SmartInventoryArrange.Core;

public static class RankRowChecks
{
    public static int Run()
    {
        int checks=0,layouts=0;
        void Check(bool value,string label){checks++;if(!value)throw new Exception(label);}
        var flags=BindingFlags.NonPublic|BindingFlags.Instance;
        var fast=typeof(Native34Solver).GetMethod("RankFeatures",flags)!;
        var word=typeof(Native34Solver).GetField("_wordRefill",flags)!;
        void Compare(LayoutProblem p,Placement[] q)
        {
            Check(Native34Solver.ValidateLayout(p,q),"row feature input legal");
            var owner=new Native34Solver();word.SetValue(owner,true);using var session=owner.CreateSession(p,q);
            foreach(var layout in new[]{q,q.Reverse().ToArray(),q.OrderBy(x=>x.Y).ThenByDescending(x=>x.X).ToArray()})
            {
                var expected=owner.FeatureVector(layout);
                var actual=(IReadOnlyDictionary<string,double>)fast.Invoke(owner,new object[]{layout})!;
                Check(expected.Count==25&&expected.Keys.SequenceEqual(actual.Keys),"all 25 original feature names/order");
                foreach(var row in expected)Check(BitConverter.DoubleToInt64Bits(row.Value)==BitConverter.DoubleToInt64Bits(actual[row.Key]),"row/contact original feature bits "+row.Key);
                layouts++;
            }
        }
        foreach(int number in Enumerable.Range(201,96)){var input=GeneratedInputs.Create(number);Compare(input.P,input.Q);}
        var unit=new ShapeMask(new[]{new Cell(0,0)});var random=new Random(20261104);
        string[] categories={"MODULE","MATERIAL","FOOD","~fixed","~unknown"};
        foreach(int number in Enumerable.Range(0,96))
        {
            int w=new[]{5,8,13,16,33}[number%5],h=new[]{5,7,14,20}[number%4];
            var usable=new bool[w,h];for(int y=0;y<h;y++)for(int x=0;x<w;x++)usable[x,y]=true;
            var items=new List<LayoutItem>();var q=new List<Placement>();var fixedItems=new List<Placement>();
            for(int y=0;y<h;y++)for(int x=0;x<w;x++)
            {
                int draw=random.Next(100);
                if(draw>66){if(draw>90)usable[x,y]=false;continue;}
                string id="item-"+y+"-"+x,category=categories[random.Next(categories.Length)];
                if(draw<6){fixedItems.Add(new("f"+fixedItems.Count,x,y,0,unit,category,false));continue;}
                // Include the exact empty sentinel spelling and possible
                // movable/fixed type aliases, not just ordinary type names.
                string type=random.Next(7) switch{0=>"~empty",1=>"~fixed:f0",_=>"type"+random.Next(9)};
                items.Add(new(){StableId=id,ItemId=type,PrimaryCategory=category,Categories=new[]{category},OriginalX=x,OriginalY=y,OriginalMask=unit,VisualPriority=random.Next(150),Orientations=new[]{new Orientation(0,unit,false)}});
                q.Add(new(id,x,y,0,unit,category,draw%2==0));
            }
            Compare(new(){Width=w,Height=h,Usable=usable,Fixed=fixedItems,Items=items},q.ToArray());
        }
        Console.WriteLine($"RANK_ROW_SAFETY PASS checks={checks} layouts={layouts} features=25 allDoubleBitsExact=True typeEmptyAliases=True fixedTypes=True irregularMasks=True inputOrder=True exit=0");
        return checks;
    }
}
