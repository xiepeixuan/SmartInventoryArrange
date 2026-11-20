namespace SmartInventoryArrange.Core;

public sealed partial class DefaultBlockSegmentGenerator
{
    private int _rootYields,_completedRoots;

    /// <summary>Take one bounded turn for each live root before increasing any turn.</summary>
    private void Fair<T>(List<T> roots,long end,WorkStage stage,Func<Candidate,bool> good,Action<T> visit,Action clear,
        Func<T,long,long>? turn=null)
    {
        _scheduledRoots+=roots.Count;
        long balance=_ledger?.SliceRemaining??12_000_000;
        long quantum=Math.Max(400_000,Math.Min(3_000_000,balance/Math.Max(1,roots.Count*2L)));
        long nodeQuantum=Math.Max(64,_budget.RootSlice);
        while(roots.Count>0&&_work<end&&(_ledger==null||_ledger.SliceRemaining>=1000))
        {
            _rounds++;
            Charge(stage,200+25L*roots.Count);
            bool yielded=false;
            long roundStart=_ledger?.Used??_work;
            for(int i=0;i<roots.Count&&_work<end;)
            {
                if(_ledger!=null&&_ledger.SliceRemaining<1000)break;
                _limit=Math.Min(end,_work+nodeQuantum);
                long saved=_ledger?.SetSlice(turn?.Invoke(roots[i],quantum)??quantum)??0;
                _hit=false;
                try {visit(roots[i]);}
                catch(GenerationWork.SliceYield){_hit=true;}
                finally {clear();_ledger?.RestoreSlice(saved);}
                if(_candidates.Count>=WitnessLimit)return;
                if(_hit){_rootYields++;yielded=true;i++;}
                else {_completedRoots++;roots.RemoveAt(i);}
            }
            if(_candidates.Values.Any(good)){_hit=false;return;}
            long remaining=_ledger?.SliceRemaining??0;
            if(!yielded||_work>=end||(_ledger!=null&&remaining<1000))break;
            if(_ledger!=null&&quantum>=remaining&&_ledger.Used==roundStart)break;
            quantum=Math.Min(GenerationWork.AllowanceNs,quantum*4);
            nodeQuantum=Math.Min(WorkLimit,nodeQuantum*4);
        }
        _hit=roots.Count>0;
    }
}
