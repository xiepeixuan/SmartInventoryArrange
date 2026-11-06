using System.Collections;
using System.Globalization;
using System.Reflection;
using Newtonsoft.Json;
using SmartInventoryArrange.Core;

public static class DeferredMaterializationChecks
{
    public static int Run()
    {
        int checks=0;void Check(bool ok,string label){checks++;if(!ok)throw new Exception("deferred materialization: "+label);}
        var flags=BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Instance;
        var owner=typeof(Native34Solver);var template=owner.GetNestedType("Template",BindingFlags.NonPublic)!;
        var choice=owner.GetNestedType("DeferredShelfChoice",BindingFlags.NonPublic)!;
        var tc=template.GetConstructor(flags,null,new[]{typeof(Placement[]),typeof(int),typeof(int),typeof(int),typeof(int)},null)!;
        var cc=choice.GetConstructor(flags,null,new[]{template,typeof(int),typeof(int)},null)!;
        var compare=owner.GetMethod("CompareDeferredShelf",flags)!;var take=owner.GetMethod("TakeInterlockRowsDeferred",flags)!;
        var listType=typeof(List<>).MakeGenericType(template);var solver=new Native34Solver();
        var unit=new ShapeMask(new[]{new Cell(0,0)});var prior=CultureInfo.CurrentCulture;
        try
        {
            foreach(string culture in new[]{"","tr-TR","ar-SA","fa-IR"})
            {
                CultureInfo.CurrentCulture=CultureInfo.GetCultureInfo(culture);
                foreach(int seed in Enumerable.Range(0,64))
                {
                    var random=new Random(seed);var choices=new List<object>();var templates=new List<object>();
                    var tuples=new List<(int Rows,int Penalty,int Y,int X,int H,int W,Placement[] Q,int Index)>();
                    var widths=new List<int>();var heights=new List<int>();var raw=new List<Placement[]>();
                    int count=2+seed%19;
                    for(int n=0;n<count;n++)
                    {
                        int w=1+random.Next(4),h=1+random.Next(4),rows=1+random.Next(2),landscape=random.Next(2),x=random.Next(14)-3,y=random.Next(4)-1;
                        var q=Enumerable.Range(0,1+n%3).Select(k=>new Placement("ID|,:/"+k,k%2,k/2,n%4==0?-2:n%4,unit,n%2==0?"MATERIAL":"AMMO",n%2==0)).ToArray();
                        // Equal full keys with different payload metadata must
                        // keep the first original entry, not an unstable tie.
                        if(n<2){w=h=rows=1;landscape=x=y=0;q=new[]{new Placement("same",0,0,0,unit,n==0?"FIRST":"SECOND",n!=0)};}
                        var t=tc.Invoke(new object[]{q,w,h,rows,landscape});templates.Add(t);raw.Add(q);widths.Add(w);heights.Add(h);
                        choices.Add(cc.Invoke(new object[]{t,x,y}));
                        tuples.Add((rows,landscape,y,x,h,w,q.Select(p=>p with{X=p.X+x,Y=p.Y+y}).ToArray(),n));
                    }
                    int expected=tuples.OrderBy(t=>t.Rows).ThenBy(t=>t.Penalty).ThenBy(t=>t.Y).ThenBy(t=>t.X).ThenBy(t=>t.H).ThenBy(t=>t.W).ThenBy(t=>Native34Solver.Key(t.Q),StringComparer.Ordinal).First().Index;
                    int best=0;for(int i=1;i<count;i++)if((int)compare.Invoke(solver,new[]{choices[i],choices[best]})!<0)best=i;
                    Check(best==expected,"shelf exact seven-field/stable-key argmin");
                    foreach(int beam in new[]{-1,0,1,3,6,40})
                    {
                        var list=(IList)Activator.CreateInstance(listType)!;foreach(var t in templates)list.Add(t);
                        var wanted=Enumerable.Range(0,count).OrderBy(i=>widths[i]).ThenBy(i=>heights[i]).ThenBy(i=>Native34Solver.Key(raw[i]),StringComparer.Ordinal).Take(beam).Select(i=>templates[i]).ToArray();
                        var actual=((IEnumerable)take.Invoke(solver,new object[]{list,beam})!).Cast<object>().ToArray();
                        Check(wanted.Length==actual.Length&&wanted.Zip(actual,(a,b)=>ReferenceEquals(a,b)).All(v=>v),"interlock full stable sequence including duplicate keys");
                    }
                }
            }
        }
        finally{CultureInfo.CurrentCulture=prior;}
        var enabled=owner.GetField("_deferMaterializationEnabled",flags)!;var word=owner.GetField("_wordRefill",flags)!;
        var shelf=owner.GetMethod("Shelf",flags)!;var pool=owner.GetField("_pool",flags)!;var runs=owner.GetField("_runs",flags)!;
        var cache=owner.GetField("_wordMaskCache",flags)!;var reuse=owner.GetMethod("ReuseRefillTemplates",flags)!;
        foreach(int n in new[]{201,202,207,214,221,224})
        {
            var input=GeneratedInputs.Create(n).P;
            var p=new LayoutProblem{Width=input.Width,Height=input.Height,Usable=input.Usable,Fixed=input.Fixed,CategoryOrder=input.CategoryOrder,
                Items=input.Items.Select(i=>new LayoutItem{StableId=i.StableId,ItemId=i.ItemId,PrimaryCategory=i.PrimaryCategory,Categories=i.Categories,VisualPriority=i.VisualPriority,
                    OriginalX=i.OriginalX,OriginalY=i.OriginalY,OriginalOrientation=i.OriginalOrientation,OriginalMask=i.OriginalMask,Orientations=new[]{new Orientation(0,i.Orientations[0].Mask,false)}}).ToArray()};
            var slow=new Native34Solver();var fast=new Native34Solver();enabled.SetValue(slow,false);word.SetValue(slow,true);word.SetValue(fast,true);
            var ids=p.Items.Select(i=>i.StableId).ToArray();using var a=slow.CreateInsertionSession(p,Array.Empty<Placement>(),ids);using var b=fast.CreateInsertionSession(p,Array.Empty<Placement>(),ids);
            foreach(string layout in new[]{"shelf","compact","unit-tail"})foreach(string order in new[]{"item-area","family-area","height","width","cohort","category","constrained","small"})
            {
                shelf.Invoke(slow,new object[]{order,"portrait",layout});shelf.Invoke(fast,new object[]{order,"portrait",layout});
                Check(JsonConvert.SerializeObject(pool.GetValue(slow))==JsonConvert.SerializeObject(pool.GetValue(fast)),"all shelf candidates/full fields and insertion order");
                Check(JsonConvert.SerializeObject(runs.GetValue(slow))==JsonConvert.SerializeObject(runs.GetValue(fast)),"all shelf run/generator names preserved");
            }
            var x=a.Advance(4096,64);var y=b.Advance(4096,64);
            Check(x.TotalNodes==y.TotalNodes&&x.TotalCandidates==y.TotalCandidates&&x.RawSolutions==y.RawSolutions,"same refill traversal prefix");
            Check(JsonConvert.SerializeObject(x.Result.Placements)==JsonConvert.SerializeObject(y.Result.Placements),"same refill result full fields");
            if(cache.GetValue(fast) is IDictionary previous)
            {
                var next=new Native34Solver();word.SetValue(next,true);using var session=next.CreateInsertionSession(p,Array.Empty<Placement>(),ids);reuse.Invoke(next,new object[]{fast});
                var current=(IDictionary)cache.GetValue(next)!;
                Check(!ReferenceEquals(current,previous)&&current.Count==previous.Count,"word cache container local");
                foreach(object key in previous.Keys)
                {
                    var old=previous[key]!;var now=current[key]!;var type=old.GetType();
                    Check(!ReferenceEquals(old,now),"word mask wrapper local");
                    Check(ReferenceEquals(type.GetField("Words",flags)!.GetValue(old),type.GetField("Words",flags)!.GetValue(now)),"unshifted immutable words shared");
                    Check(type.GetField("Shifted",flags)!.GetValue(now)==null,"shifted alignment payload never shared");
                }
                Check((int)owner.GetField("_wordShiftWords",flags)!.GetValue(next)! == 0&&(int)owner.GetField("_wordVisited",flags)!.GetValue(next)! == 0,"alignment cap and warmup counters reset");
            }
        }
        Console.WriteLine("DEFERRED_MATERIALIZATION PASS checks="+checks+" originalShelfOracle=True originalInterlockOracle=True cultures=4 stableTies=True generators=True privateShiftedCache=True");return checks;
    }
}
