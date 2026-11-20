namespace SmartInventoryArrange.Core;

public sealed partial class Native34Solver
{
    private const int CompactChildNodes=250000;
    private readonly record struct VirtualKey(int Height,int Unlock,int NodeBudget);
    private readonly record struct ColumnKey(string ItemId,string UsableOverlay,int NodeBudget);
    private sealed record ColumnOutcome(Placement[]? Q);

    // Owned by one SearchSession and one detached immutable problem. Negative
    // results from real attempts and proofs are safe to reuse here, not across inventories.
    private sealed class CompactMemo
    {
        internal readonly LayoutProblem Problem;
        internal readonly Dictionary<(int Height,int Unlock),RowLayout?> Rows=new();
        internal readonly Dictionary<string,(Placement[] Q,SpaceGateCounts? Counts)> WholeColumns=new(StringComparer.Ordinal);
        internal readonly Dictionary<VirtualKey,Placement[]?> Virtual=new();
        internal readonly Dictionary<ColumnKey,ColumnOutcome> Columns=new();
        private readonly Queue<VirtualKey> _virtualFifo=new();
        private readonly Queue<ColumnKey> _columnFifo=new();
        internal HeightFeasibility? Heights;
        internal CompactMemo(LayoutProblem problem)=>Problem=problem;
        internal void SaveVirtual(VirtualKey key,Placement[]? q)
        {
            if(Virtual.ContainsKey(key))return;
            if(Virtual.Count>=32)Virtual.Remove(_virtualFifo.Dequeue());
            Virtual.Add(key,q);_virtualFifo.Enqueue(key);
        }
        internal void SaveColumn(ColumnKey key,ColumnOutcome q)
        {
            if(Columns.ContainsKey(key))return;
            if(Columns.Count==64)Columns.Remove(_columnFifo.Dequeue());
            Columns.Add(key,q);_columnFifo.Enqueue(key);
        }
        internal void Clear()
        {
            Rows.Clear();WholeColumns.Clear();Virtual.Clear();Columns.Clear();
            _virtualFifo.Clear();_columnFifo.Clear();Heights=null;
        }
    }
    private sealed class CompactClick
    {
        internal readonly CompactMemo Memo;
        internal readonly Dictionary<(Placement[] Candidate,bool Detailed),SpaceGateCounts> Counts=new();
        internal int ColumnCold,ColumnDenied;
        internal CompactClick(CompactMemo memo)=>Memo=memo;
    }
    private CompactClick? _compactClick;

    private Placement[] SelectMemoizedWholeColumn(Placement[] trigger,SpaceGateCounts counts,
        CancellationToken token,out SpaceGateCounts? selectedCounts)
    {
        token.ThrowIfCancellationRequested();
        var ctx=_compactClick!;
        var memory=ctx.Memo.WholeColumns;
        string key=UseBoundedCopyFastPaths&&UnsignedRankText(_p)?PoolKey(trigger):Key(trigger);
        if(memory.TryGetValue(key,out var previous))
        {
            selectedCounts=previous.Counts;
            return previous.Q;
        }
        int denied=ctx.ColumnDenied;
        var chosen=SelectWholeColumn(trigger,counts,token,out selectedCounts);
        if(ctx.ColumnDenied==denied)memory.Add(key,(chosen,selectedCounts));
        return chosen;
    }

    private static string ColumnOverlay(Placement[] pins)=>string.Join(";",CellsOriginal(pins).OrderBy(c=>c.Y)
        .ThenBy(c=>c.X).Select(c=>$"{c.X},{c.Y}"));

    // This one-cold-attempt cap is shared with the baseline whole-column pass.
    // A denial is not a failed solve and is never stored as a negative entry.
    private ColumnOutcome? SolveColumnRemainder(WholeColumnPlan plan,string? overlay,LayoutItem[] remaining,
        CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var ctx=_compactClick!;
        var memo=ctx.Memo;
        if(!ReferenceEquals(_p,memo.Problem))throw new InvalidOperationException("Column memo scope.");
        var key=new ColumnKey(plan.ItemId,overlay??ColumnOverlay(plan.Pins),CompactChildNodes);
        if(memo.Columns.TryGetValue(key,out var prior))return prior;
        if(ctx.ColumnCold>=1){ctx.ColumnDenied++;return null;}

        var usable=(bool[,])_p.Usable.Clone();
        foreach(var c in Cells(plan.Pins))usable[c.X,c.Y]=false;
        var used=remaining.SelectMany(i=>i.Categories).ToHashSet(StringComparer.Ordinal);
        var order=_p.CategoryOrder.Where(k=>k.Key!="~unknown"&&used.Contains(k.Key)).OrderBy(k=>k.Value)
            .ThenBy(k=>k.Key,StringComparer.Ordinal).Select((k,j)=>(k.Key,j))
            .ToDictionary(k=>k.Key,k=>k.j,StringComparer.Ordinal);
        if(used.Contains("~unknown")&&_p.CategoryOrder.ContainsKey("~unknown"))
            order=_p.CategoryOrder.Where(k=>used.Contains(k.Key)).OrderBy(k=>k.Value)
                .ThenBy(k=>k.Key,StringComparer.Ordinal).Select((k,j)=>(k.Key,j))
                .ToDictionary(k=>k.Key,k=>k.j,StringComparer.Ordinal);
        if(!order.ContainsKey("~unknown"))order["~unknown"]=order.Count;
        var problem=new LayoutProblem{Width=_p.Width,Height=_p.Height,Usable=usable,Items=remaining,CategoryOrder=order};
        var kernel=new Native34Solver{DefaultOrientationVisuals=true,_runtimeTarget=_runtimeTarget};
        using var child=kernel.CreateFixedPlacementSession(problem);
        var progress=child.Advance(CompactChildNodes,64,token);
        var a=new ColumnOutcome(progress.Result.Complete&&!progress.Result.UsedFallback?
            progress.Result.Placements.ToArray():null);
        ctx.ColumnCold++;
        memo.SaveColumn(key,a);
        return a;
    }

    private Placement[]? SolveVirtualHeight(int height,int unlock,CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        var memo=_compactClick!.Memo;
        if(!ReferenceEquals(_p,memo.Problem))throw new InvalidOperationException("Virtual memo scope.");
        var key=new VirtualKey(height,unlock,CompactChildNodes);
        bool hit=memo.Virtual.TryGetValue(key,out var q);
        bool cannotFit=(memo.Heights??=new HeightFeasibility(_p)).CannotFit(height);
        if(!hit)
        {
            if(!cannotFit)
            {
                var usable=(bool[,])_p.Usable.Clone();
                for(int y=height;y<_p.Height;y++)for(int x=0;x<_p.Width;x++)usable[x,y]=false;
                var problem=new LayoutProblem{Width=_p.Width,Height=_p.Height,Usable=usable,Items=_p.Items,CategoryOrder=_p.CategoryOrder};
                var kernel=new Native34Solver{DefaultOrientationVisuals=true,_runtimeTarget=_runtimeTarget};
                using var child=kernel.CreateFixedPlacementSession(problem);
                var progress=child.Advance(CompactChildNodes,64,token);
                q=progress.Result.Complete&&!progress.Result.UsedFallback?progress.Result.Placements.ToArray():null;
                if(q!=null&&(!ValidateLayout(problem,q)||!ValidateLayout(_p,q)))
                    throw new InvalidOperationException("Invalid virtual candidate.");
            }
            memo.SaveVirtual(key,q);
        }
        if(cannotFit&&q!=null)throw new InvalidOperationException("Height proof conflicted with a live memo witness.");
        if(q!=null&&(LayoutHeight(q)>height||!ValidateLayout(_p,q)))
            throw new InvalidOperationException("Invalid memo/virtual candidate.");
        return q;
    }
}
