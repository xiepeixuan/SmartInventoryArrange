using System.Diagnostics;

namespace SmartInventoryArrange.Core;

public sealed partial class Native34Solver
{
    private sealed record RefillProposal(string Key,Placement[] Q,string[] Generators,Metrics M,double Value,string? Signature);
    private sealed record RefillPrefix(RefillProposal[] Proposals,int References);

    // The same ranking and trace path serves fresh and replayed proposals. A
    // geometry-equivalent refill must NEVER reuse a winner: fixed item types,
    // categories and their order may change the exact preference tie-break.
    private List<Ranked> RankAndRetain()
    {
        // Only these first 256 ranks are observable by either caller. All
        // proposals and primary values still exist. Sort every primary-value
        // tie block intersecting that prefix IN FULL, including its losers.
        // Never split a tie at 256, and never approximate its preference.
        if((_activeSession?.FreshOnly!=true&&_defaultVisualActive&&_p.Fixed.Count==0)||!CanRankPrefix())
            return RankAndRetainFull();
        var ranks=_pool.Keys.Select(Rank).ToList();
        ranks.Sort(static (a,b)=>a.Value.CompareTo(b.Value));
        var comparer=Comparer<Ranked>.Create(CompareRank);
        for(int start=0;start<Math.Min(256,ranks.Count);)
        {
            int end=start+1;while(end<ranks.Count&&ranks[end].Value.CompareTo(ranks[start].Value)==0)end++;
            if(end-start>1)ranks.Sort(start,end-start,comparer);start=end;
        }
        if(_defaultVisualActive&&ranks.Count>256)InvalidateBestAfterPrune();
        foreach(var excess in ranks.Skip(256))_pool.Remove(excess.Key);
        return ranks;
    }
    private bool CanRankPrefix()
    {
        // Valid immutable layouts in this bounded numeric domain have finite
        // values for all 25 feature formulas. Unusual/overflow-prone domains
        // retain the original complete sort and its exact validation behavior.
        long n=Math.Max(1L,(long)_p.Items.Count+_p.Fixed.Count);
        return _defaultVisualActive&&_pool.Count>256&&(long)_p.Width*n<=int.MaxValue
            &&2L*_p.Width*_p.Height<=int.MaxValue
            &&_p.Items.All(i=>i.PrimaryCategory!=null)&&_p.Fixed.All(q=>q.Category!=null);
    }
    private List<Ranked> RankAndRetainFull()
    {
        var ranks=_pool.Keys.Select(Rank).ToList();ranks.Sort(CompareRank);
        if(_defaultVisualActive&&ranks.Count>256)InvalidateBestAfterPrune();
        foreach(var excess in ranks.Skip(256))_pool.Remove(excess.Key);
        return ranks;
    }
    private void TraceRetained(List<Ranked> ranks,Ranked? best)
    {
        if(!_wordRefill&&!_defaultVisualActive)
        {
            CandidateRecords=ranks.Take(256).Select(r=>new CandidateTrace(Hash(r.Key),_pool[r.Key].Generators.ToArray(),true,r==best?"":"ranked-lower",Summary(r.M),r==best)).ToArray();
            return;
        }
        // The immutable key alone determines this diagnostic SHA-256. Keep
        // tags/selection and culture-sensitive metric formatting fresh. A
        // replay may share the digest, never a rank or fixed-world preference.
        using var hasher=System.Security.Cryptography.SHA256.Create();
        CandidateRecords=ranks.Take(256).Select(r=>new CandidateTrace(
            r.Signature??=SmartInventoryArrange.Migration.Compatibility.FingerprintHashCompat.UpperHex(hasher.ComputeHash(System.Text.Encoding.UTF8.GetBytes(r.Key))),
            _pool[r.Key].Generators.ToArray(),true,r==best?"":"ranked-lower",Summary(r.M),r==best)).ToArray();
    }

    // Immutable legal item templates depend only on this call's unchanged
    // items, masks, dimensions and style. Each child still owns its problem,
    // validation, rank/metric/feature caches and actual fixed snapshot.
    private void ReuseRefillTemplates(Native34Solver? previous)
    {
        if(previous==null)return;
        _templateLookup=null;
        foreach(var row in previous._templates)_templates[row.Key]=row.Value;
        foreach(var row in previous._packed)_packed[row.Key]=row.Value;
        foreach(var row in previous._interlockCache)_interlockCache[row.Key]=row.Value;
        foreach(var row in previous._optionCache)_optionCache[row.Key]=row.Value;
        // Same packed template + board width gives the same unshifted words.
        // Share only that immutable payload. Each child owns Shifted, its
        // 32768-word alignment budget and its original warmup node counter.
        if(_deferMaterializationEnabled&&previous._p.Width==_p.Width&&previous._wordMaskCache!=null)
        {
            _wordMaskCache=new(SmartInventoryArrange.Migration.Compatibility.ManagedReferenceComparer<PackedTemplate>.Instance);
            foreach(var row in previous._wordMaskCache)_wordMaskCache.Add(row.Key,new(row.Value.Words));
        }
    }

    private RefillPrefix? CaptureRefillPrefix(SearchProgress progress,int remaining)
    {
        // Advance retains at most 256 candidates. Only an UNTRIMMED complete
        // generation prefix is reusable, including a bounded empty prefix.
        if(progress.TotalCandidates!=_pool.Count||_pool.Count>256)return null;
        int count=0;
        foreach(var record in _pool.Values){count+=record.Q.Length;if(count>remaining)return null;}
        return new(_pool.Select(r=>new RefillProposal(r.Key,r.Value.Q,r.Value.Generators.ToArray(),_rankCache[r.Key].M,_rankCache[r.Key].Value,_rankCache[r.Key].Signature)).ToArray(),count);
    }
    private LayoutResult ReplayRefillPrefix(RefillPrefix prefix)
    {
        var watch=Stopwatch.StartNew();
        // A fresh CreateInsertionSession has already validated this actual
        // fixed snapshot, identities and allowed orientations. Add rechecks
        // every proposal under that world before the unchanged full ranking.
        foreach(var record in prefix.Proposals)
        {
            foreach(var generator in record.Generators)Add(record.Q,generator,record.Key);
            // Explicit geometry metrics depend on the unchanged moving items
            // and exact fixed occupancy, NOT on fixed labels/order/partition.
            // The preference is deliberately left null and recomputed in full.
            _metricCache[record.Key]=record.M;
            _rankCache[record.Key]=new(){Key=record.Key,Q=_pool[record.Key].Q,M=record.M,Value=record.Value,Signature=record.Signature};
        }
        var ranks=RankAndRetain();var best=ranks.FirstOrDefault();
        if(best==null)return new(false,Array.Empty<Placement>(),default,false,false,watch.Elapsed,0,0);
        var output=best.Q.ToArray();
        if(!ValidateLayout(_p,output))throw new InvalidOperationException("Final immutable geometry validation failed.");
        if(!_childSummaryOnly&&!_gameTelemetryOff)TraceRetained(ranks,best);
        var score=_childSummaryOnly||_gameTelemetryOff?ValidatePrivateChildProblem(_p):DeterministicSolver.Evaluate(_p,output);var space=DeterministicSolver.EvaluateSpaceMetrics(_p,output);
        return new(true,output,score,false,false,watch.Elapsed,space.holes,space.narrow);
    }
}
