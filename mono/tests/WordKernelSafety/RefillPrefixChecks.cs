using System.Reflection;
using Newtonsoft.Json;
using SmartInventoryArrange.Core;

public static class RefillPrefixChecks
{
    public static int Run(IReadOnlyList<LayoutProblem> problems)
    {
        int checks=0,successful=0,changedFeatures=0,changedWinners=0;
        void Check(bool value,string message){checks++;if(!value)throw new Exception(message);}
        var flags=BindingFlags.Instance|BindingFlags.NonPublic;
        var capture=typeof(Native34Solver).GetMethod("CaptureRefillPrefix",flags)!;
        var replay=typeof(Native34Solver).GetMethod("ReplayRefillPrefix",flags)!;
        var templates=typeof(Native34Solver).GetMethod("ReuseRefillTemplates",flags)!;
        var rankCache=typeof(Native34Solver).GetField("_rankCache",flags)!;
        var word=typeof(Native34Solver).GetField("_wordRefill",flags)!;
        Native34Solver Child(){var result=new Native34Solver();word.SetValue(result,true);return result;}
        var unit=new ShapeMask(new[]{new Cell(0,0)});
        foreach(var input in problems)
        {
            var fixedA=input.Fixed;
            // Add a synthetic blocker when the input has no fixed component.
            // Original placements are intentionally irrelevant to insertion.
            if(fixedA.Count==0)
            {
                var cell=Enumerable.Range(0,input.Width*input.Height).Reverse().FirstOrDefault(n=>input.Usable[n%input.Width,n/input.Width]);
                fixedA=new[]{new Placement("prefix-fixed",cell%input.Width,cell/input.Width,0,unit,"MATERIAL",false)};
            }
            var aProblem=new LayoutProblem{Width=input.Width,Height=input.Height,Usable=input.Usable,Items=input.Items,Fixed=fixedA,CategoryOrder=input.CategoryOrder};
            var source=Child();var ids=input.Items.Select(i=>i.StableId).ToArray();
            using var a=source.CreateInsertionSession(aProblem,Array.Empty<Placement>(),ids);
            var old=a.Advance(4096,64);
            var prefix=capture.Invoke(source,new object[]{old,32768});
            Check(prefix!=null,"untrimmed bounded prefix captured");
            Check(capture.Invoke(source,new object[]{old with {TotalCandidates=old.TotalCandidates+1},32768})==null,"trimmed generation never captured");
            if(old.TotalCandidates>0)Check(capture.Invoke(source,new object[]{old,0})==null,"reference capacity never truncates proposals");
            foreach(int variant in new[]{0,1,2})
            {
                // Same occupied cells, with different identity, fixed partition,
                // category and array order. This changes ranking input, not seeds.
                var bFixed=variant==0?fixedA.Select((q,k)=>q with {StableId="prefix-world-b"+k,Category=k%2==0?"AMMO":"OTHER"}).Reverse().ToArray()
                    :fixedA.SelectMany(q=>q.Mask.Cells.Select(c=>new Cell(q.X+c.X,q.Y+c.Y))).Select((c,k)=>new Placement("prefix-world-c"+k,c.X,c.Y,0,unit,variant==1?"MATERIAL":"OTHER",false)).Reverse().ToArray();
                var bProblem=new LayoutProblem{Width=input.Width,Height=input.Height,Usable=input.Usable,Items=input.Items,Fixed=bFixed,CategoryOrder=input.CategoryOrder};
                var fresh=Child();var cached=Child();
                using var freshSession=fresh.CreateInsertionSession(bProblem,Array.Empty<Placement>(),ids);
                using var cacheSession=cached.CreateInsertionSession(bProblem,Array.Empty<Placement>(),ids);
                var expected=freshSession.Advance(4096,64).Result;
                var actual=(LayoutResult)replay.Invoke(cached,new[]{prefix})!;
                Check(actual.Complete==expected.Complete&&Native34Solver.SameLayout(actual.Placements,expected.Placements),"replay reranked under actual fixed world");
                Check(actual.Score==expected.Score&&actual.UsedFallback==expected.UsedFallback&&actual.TimedOut==expected.TimedOut&&actual.Holes==expected.Holes&&actual.NarrowFragments==expected.NarrowFragments,"replay final score and layout metrics exact");
                Check(JsonConvert.SerializeObject(cached.CandidateRecords)==JsonConvert.SerializeObject(fresh.CandidateRecords),"all reranked retained candidates and tags exact");
                var expectedRanks=(System.Collections.IDictionary)rankCache.GetValue(fresh)!;
                var actualRanks=(System.Collections.IDictionary)rankCache.GetValue(cached)!;
                foreach(System.Collections.DictionaryEntry entry in expectedRanks)
                {
                    var expectedRank=entry.Value!;var actualRank=actualRanks[entry.Key]!;var type=expectedRank.GetType();
                    Check(BitConverter.DoubleToInt64Bits((double)type.GetField("Value")!.GetValue(expectedRank)!)==BitConverter.DoubleToInt64Bits((double)type.GetField("Value")!.GetValue(actualRank)!),"reused explicit geometry value bit exact");
                    Check(JsonConvert.SerializeObject(type.GetField("M")!.GetValue(expectedRank))==JsonConvert.SerializeObject(type.GetField("M")!.GetValue(actualRank)),"reused full metric record exact");
                }
                var reused=Child();using var reusedSession=reused.CreateInsertionSession(bProblem,Array.Empty<Placement>(),ids);
                templates.Invoke(reused,new object[]{source});var generated=reusedSession.Advance(4096,64);
                Check(generated.Result.Complete==expected.Complete&&Native34Solver.SameLayout(generated.Result.Placements,expected.Placements),"immutable template reuse preserves actual-world result");
                Check(JsonConvert.SerializeObject(reused.CandidateRecords)==JsonConvert.SerializeObject(fresh.CandidateRecords),"immutable template reuse preserves all candidate records");
                if(!actual.Complete)continue;successful++;
                Check(Native34Solver.ValidateLayout(bProblem,actual.Placements),"replayed layout full validation");
                var expectedFeatures=fresh.FeatureVector(expected.Placements);var actualFeatures=cached.FeatureVector(actual.Placements);
                foreach(var row in expectedFeatures)Check(BitConverter.DoubleToInt64Bits(row.Value)==BitConverter.DoubleToInt64Bits(actualFeatures[row.Key]),"all reranked features exact "+row.Key);
                if(old.Result.Complete)
                {
                    if(!Native34Solver.SameLayout(old.Result.Placements,actual.Placements))changedWinners++;
                    var fromA=source.FeatureVector(actual.Placements);
                    if(expectedFeatures.Any(r=>BitConverter.DoubleToInt64Bits(r.Value)!=BitConverter.DoubleToInt64Bits(fromA[r.Key])))changedFeatures++;
                }
            }
        }
        Check(successful>0&&changedFeatures>0,"metadata-sensitive successful reranking was exercised");
        Console.WriteLine($"REFILL_PREFIX_SAFETY PASS checks={checks} successfulWorlds={successful} metadataFeatureChanges={changedFeatures} differentWinners={changedWinners} allValidation=True capacityGuard=True exit=0");
        return checks;
    }
}
