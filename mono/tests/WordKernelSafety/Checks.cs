using System.Numerics;
using System.Reflection;
using Newtonsoft.Json;
using SmartInventoryArrange.Core;

public static class WordKernelChecks
{
    public static int Run()
    {
        int checks=0,ticks=0,solutions=0;
        void Check(bool value,string label){checks++;if(!value)throw new Exception(label);}
        var flags=BindingFlags.Instance|BindingFlags.NonPublic;
        var field=typeof(Native34Solver).GetField("_wordRefill",flags)!;
        LayoutProblem Strict(LayoutProblem p)=>new(){Width=p.Width,Height=p.Height,Usable=p.Usable,Fixed=p.Fixed,CategoryOrder=p.CategoryOrder,Items=p.Items.Select(i=>new LayoutItem{StableId=i.StableId,ItemId=i.ItemId,PrimaryCategory=i.PrimaryCategory,Categories=i.Categories,VisualPriority=i.VisualPriority,OriginalMask=i.OriginalMask,OriginalX=i.OriginalX,OriginalY=i.OriginalY,OriginalOrientation=i.OriginalOrientation,Orientations=new[]{new Orientation(0,i.Orientations[0].Mask,false)}}).ToArray()};
        (Native34Solver Slow,Native34Solver Fast,Native34Solver.SearchSession A,Native34Solver.SearchSession B) Pair(LayoutProblem p)
        {
            var slow=new Native34Solver();var fast=new Native34Solver();field.SetValue(fast,true);
            var ids=p.Items.Select(i=>i.StableId).ToArray();
            return (slow,fast,slow.CreateInsertionSession(p,Array.Empty<Placement>(),ids),fast.CreateInsertionSession(p,Array.Empty<Placement>(),ids));
        }
        var problems=Enumerable.Range(201,24).Select(n=>Strict(GeneratedInputs.Create(n).P)).ToList();
        foreach(int w in new[]{5,7,8,9,15,16,17,31,32,33,63,64,65,127,128,129})
        {
            var usable=new bool[w,4];for(int y=0;y<4;y++)for(int x=0;x<w;x++)usable[x,y]=true;
            for(int x=0;x<w-2;x++)usable[x,0]=false;
            var unit=new ShapeMask(new[]{new Cell(0,0)});var bar=new ShapeMask(new[]{new Cell(0,0),new Cell(1,0)});var ell=new ShapeMask(new[]{new Cell(0,0),new Cell(1,0),new Cell(1,1)});
            var items=Enumerable.Range(0,6).Select(k=>new LayoutItem{StableId="boundary"+k,ItemId="type"+(k<2?0:k<3?1:2),PrimaryCategory="MATERIAL",Categories=new[]{"MATERIAL"},OriginalMask=k<2?bar:k<3?ell:unit,Orientations=new[]{new Orientation(0,k<2?bar:k<3?ell:unit,false)}}).ToArray();
            problems.Add(new(){Width=w,Height=4,Usable=usable,Items=items,Fixed=new[]{new Placement("blocked",w-1,3,0,unit,"~fixed",false)}});
        }
        foreach(int w in new[]{8,65})
        {
            var usable=new bool[w,5];for(int y=0;y<5;y++)for(int x=0;x<w;x++)usable[x,y]=true;
            usable[w-2,1]=false;var disconnected=new ShapeMask(new[]{new Cell(0,0),new Cell(2,1)});var unit=new ShapeMask(new[]{new Cell(0,0)});
            var items=Enumerable.Range(0,5).Select(k=>new LayoutItem{StableId="disconnected"+k,ItemId="disconnected"+(k%2),PrimaryCategory="MATERIAL",Categories=new[]{"MATERIAL"},OriginalMask=disconnected,Orientations=new[]{new Orientation(0,disconnected,false),new Orientation(1,disconnected.Rotate90(),true),new Orientation(2,disconnected.Rotate90().Rotate90(),true)}}).ToArray();
            problems.Add(new(){Width=w,Height=5,Usable=usable,Items=items,Fixed=new[]{new Placement("disconnected-fixed",w-1,4,0,unit,"~fixed",false)}});
        }
        foreach(int count in new[]{64,65})
        {
            var usable=new bool[17,5];for(int y=0;y<5;y++)for(int x=0;x<17;x++)usable[x,y]=true;
            var mask=new ShapeMask(new[]{new Cell(0,0)});
            var items=Enumerable.Range(0,count).Select(k=>new LayoutItem{StableId="wide-count"+k.ToString("D3"),ItemId="wide-count"+k.ToString("D3"),PrimaryCategory="MATERIAL",Categories=new[]{"MATERIAL"},OriginalMask=mask,Orientations=new[]{new Orientation(0,mask,false)}}).ToArray();
            problems.Add(new(){Width=17,Height=5,Usable=usable,Items=items});
        }
        foreach(var p in problems)
        {
            var pair=Pair(p);using var a=pair.A;using var b=pair.B;
            foreach(int budget in new[]{1,7,128,1024,4096})
            {
                var x=a.Advance(budget,16);var y=b.Advance(budget,16);
                Check(x.TotalNodes==y.TotalNodes&&x.RawSolutions==y.RawSolutions&&x.TotalCandidates==y.TotalCandidates,"same exact tick/solution/candidate counts");
                Check(x.Result.Complete==y.Result.Complete&&Native34Solver.SameLayout(x.Result.Placements,y.Result.Placements),"same layout or failure");
                Check(JsonConvert.SerializeObject(pair.Slow.CandidateRecords)==JsonConvert.SerializeObject(pair.Fast.CandidateRecords),"same complete ranked candidate trace");
                Check(x.Exhausted==y.Exhausted&&x.CanContinue==y.CanContinue&&x.Reason==y.Reason,"same continuation state");
                if(y.Result.Complete)
                {
                    Check(Native34Solver.ValidateLayout(p,y.Result.Placements),"full geometry validation");
                    Check(MetricRecordChecks.Equal(pair.Slow,pair.Fast,y.Result.Placements),"all metric record fields and double bits exact");
                    var expected=pair.Slow.FeatureVector(x.Result.Placements);
                    var actual=(IReadOnlyDictionary<string,double>)typeof(Native34Solver).GetMethod("RankFeatures",flags)!.Invoke(pair.Fast,new object[]{y.Result.Placements})!;
                    foreach(var row in expected)Check(BitConverter.DoubleToInt64Bits(row.Value)==BitConverter.DoubleToInt64Bits(actual[row.Key]),"exact feature bits "+row.Key);
                }
            }
        }
        // Compare every emitted node/solution, not only the final best candidate.
        var enumerate=typeof(Native34Solver).GetMethod("EnumerateFresh",flags)!;
        foreach(int n in new[]{201,202,207,214,221,224})foreach(string order in new[]{"item-area","height","constrained","small"})foreach(bool whole in new[]{true,false})
        {
            var pair=Pair(Strict(GeneratedInputs.Create(n).P));using var a=pair.A;using var b=pair.B;
            var slow=((System.Collections.IEnumerable)enumerate.Invoke(pair.Slow,new object[]{order,whole})!).GetEnumerator();var fast=((System.Collections.IEnumerable)enumerate.Invoke(pair.Fast,new object[]{order,whole})!).GetEnumerator();
            try
            {
                for(int i=0;i<2000;i++)
                {
                    bool x=slow.MoveNext(),y=fast.MoveNext();Check(x==y,"raw traversal length");if(!x)break;ticks++;
                    var property=slow.Current!.GetType().GetProperty("Solution")!;var old=(Placement[]?)property.GetValue(slow.Current);var current=(Placement[]?)property.GetValue(fast.Current);
                    Check((old==null)==(current==null),"raw traversal tick kind");
                    if(old!=null){solutions++;Check(Native34Solver.SameLayout(old,current!),"raw solution sequence identity");}
                }
            }
            finally{(slow as IDisposable)?.Dispose();(fast as IDisposable)?.Dispose();}
        }
        checks+=RefillPrefixChecks.Run(problems);
        checks+=RegularRowChecks.Run();
        checks+=RouteProgressChecks.Run();
        checks+=WordOrdinalChecks.Run();
        checks+=PrefixRankChecks.Run();
        checks+=CandidateValidationChecks.Run();
        checks+=RankRowChecks.Run();
        checks+=RegularPathChecks.Run();
        checks+=UniformMixChecks.Run();
        checks+=KeyWorkspaceChecks.Run();
        checks+=RankGroupChecks.Run();
        checks+=WordMemoChecks.Run();
        checks+=ShortNumberChecks.Run();
        checks+=TemplateIndexChecks.Run();
        checks+=OwnedSnapshotChecks.Run();
        checks+=IncrementalBestChecks.Run();
        checks+=DeferredMaterializationChecks.Run();
        checks+=PrivateChildResultChecks.Run();
        checks+=WordComparerReuseChecks.Run();
        // Forced hash collisions must still compare all occupied words and counts.
        var state=typeof(Native34Solver).GetNestedType("WordRefillState",BindingFlags.NonPublic)!;
        var ctor=state.GetConstructor(flags|BindingFlags.Public,null,new[]{typeof(ulong[]),typeof(BigInteger),typeof(int)},null)!;
        object Make(ulong[] words,int remaining)=>ctor.Invoke(new object[]{words,new BigInteger(remaining),0});
        var x0=Make(new ulong[]{1,2,3},4);var x1=Make(new ulong[]{1,2,3},4);var x2=Make(new ulong[]{1,2,4},4);var x3=Make(new ulong[]{1,2,3},5);
        var setType=typeof(HashSet<>).MakeGenericType(state);var set=Activator.CreateInstance(setType)!;var add=setType.GetMethod("Add")!;var has=setType.GetMethod("Contains")!;
        Check((bool)add.Invoke(set,new[]{x0})!,"memo first insert");Check((bool)has.Invoke(set,new[]{x1})!,"memo equal cloned words");Check(!(bool)has.Invoke(set,new[]{x2})!,"memo collision distinct words");Check(!(bool)has.Invoke(set,new[]{x3})!,"memo collision distinct remaining");
        Check((bool)add.Invoke(set,new[]{x2})!&&(bool)has.Invoke(set,new[]{x0})!,"memo collision both retained");
        var smallState=typeof(Native34Solver).GetNestedType("WordSmallState",BindingFlags.NonPublic)!;
        var smallCtor=smallState.GetConstructor(flags|BindingFlags.Public,null,new[]{typeof(ulong[]),typeof(ulong),typeof(int)},null)!;
        object Small(ulong[] words,ulong remaining)=>smallCtor.Invoke(new object[]{words,remaining,0});
        var smallSetType=typeof(HashSet<>).MakeGenericType(smallState);var smallSet=Activator.CreateInstance(smallSetType)!;var smallAdd=smallSetType.GetMethod("Add")!;var smallHas=smallSetType.GetMethod("Contains")!;
        Check((bool)smallAdd.Invoke(smallSet,new[]{Small(new ulong[]{1,2,3},ulong.MaxValue)})!,"small count max insert");
        Check((bool)smallHas.Invoke(smallSet,new[]{Small(new ulong[]{1,2,3},ulong.MaxValue)})!,"small count exact ulong max equality");
        Check(!(bool)smallHas.Invoke(smallSet,new[]{Small(new ulong[]{1,2,4},ulong.MaxValue)})!,"small count occupied collision rejected");
        Check(!(bool)smallHas.Invoke(smallSet,new[]{Small(new ulong[]{1,2,3},ulong.MaxValue-1)})!,"small count remaining collision rejected");
        string output=Environment.GetEnvironmentVariable("SIA_MONO_TEST_OUTPUT")??"word-kernel-safety.json";
        File.WriteAllText(output,JsonConvert.SerializeObject(new{checks,problems=problems.Count,ticks,solutions,exactSequence=true,boundaries=true,collisionEquality=true,defaultRouteUnchanged=true}));
        Console.WriteLine($"WORD_KERNEL_SAFETY PASS checks={checks} problems={problems.Count} exactTicks={ticks} exactSolutions={solutions} wordBoundaries=True hashCollisions=True continuation=True exit=0");return 0;
    }
}
