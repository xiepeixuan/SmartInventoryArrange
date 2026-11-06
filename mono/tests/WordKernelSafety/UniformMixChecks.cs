using System.Reflection;
using SmartInventoryArrange.Core;

public static class UniformMixChecks
{
    public static int Run()
    {
        int checks=0,layouts=0,positive=0;
        void Check(bool value,string label){checks++;if(!value)throw new Exception(label);}
        var flags=BindingFlags.NonPublic|BindingFlags.Instance;
        var original=typeof(Native34Solver).GetMethod("DefaultUniformMixDebtOriginal",flags)!;
        var optimized=typeof(Native34Solver).GetMethod("DefaultUniformMixDebt",flags)!;
        var cache=typeof(Native34Solver).GetField("_uniformMixEligible",flags)!;
        var owner=new Native34Solver();
        void Compare(LayoutProblem p,Placement[] q)
        {
            Check(Native34Solver.ValidateLayout(p,q),"uniform oracle source legal");
            using var session=owner.CreateSession(p,q);
            Check(cache.GetValue(owner)==null,"new immutable snapshot resets uniform metadata");
            foreach(var a in new[]{q,q.Reverse().ToArray(),q.OrderBy(x=>x.X).ThenByDescending(x=>x.Y).ToArray(),q.Take(q.Length/2).ToArray()})
            {
                double x=(double)original.Invoke(owner,new object[]{a})!,y=(double)optimized.Invoke(owner,new object[]{a})!;
                Check(BitConverter.DoubleToInt64Bits(x)==BitConverter.DoubleToInt64Bits(y),"uniform mix formula exact bits, including partial diagnostic fallback");
                if(x>0)positive++;layouts++;
            }
        }
        foreach(int number in Enumerable.Range(201,96)){var input=GeneratedInputs.Create(number);Compare(input.P,input.Q);}
        foreach(int sample in Enumerable.Range(0,160))
        {
            int mw=1+sample%3,mh=1+(sample/3)%2,w=12,h=sample%7==0?4:14;
            var mask=new ShapeMask(from y in Enumerable.Range(0,mh) from x in Enumerable.Range(0,mw) select new Cell(x,y));
            var usable=new bool[w,h];for(int y=0;y<h;y++)for(int x=0;x<w;x++)usable[x,y]=true;
            var items=new List<LayoutItem>();var q=new List<Placement>();var fixedItems=new List<Placement>();
            int per=w/mw,count=Math.Min(per*(h/mh),12+sample%26);
            for(int k=0;k<count;k++)
            {
                int x=k%per*mw,y=k/per*mh;string id="uniform-"+k.ToString("D3"),type=new[]{"中","Карточка","~empty","item3","item4"}[(k*3+sample)%5],cat=sample%11==0&&k==0?"FIREARM":"MATERIAL";
                if(sample%13==0&&k==0){fixedItems.Add(new(id,x,y,0,mask,"~fixed",false));continue;}
                var poses=sample%17==0&&k==0?new[]{new Orientation(0,mask,false),new Orientation(7,mask,false)}:new[]{new Orientation(0,mask,false)};
                items.Add(new(){StableId=id,ItemId=type,OriginalX=x,OriginalY=y,OriginalMask=mask,PrimaryCategory=cat,Categories=new[]{cat},Orientations=poses});
                q.Add(new(id,x,y,0,mask,cat,false));
            }
            if(sample%19==0&&count<per*(h/mh))usable[w-1,h-1]=false;
            Compare(new(){Width=w,Height=h,Usable=usable,Items=items,Fixed=fixedItems},q.ToArray());
        }
        Check(positive>0,"nonzero mix debt was exercised");
        Console.WriteLine($"UNIFORM_MIX_SAFETY PASS checks={checks} layouts={layouts} positive={positive} originalFormulaBits=True metadataReset=True partialFallback=True exit=0");
        return checks;
    }
}
