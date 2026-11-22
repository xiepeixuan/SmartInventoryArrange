namespace SmartInventoryArrange.Core;

// The geometry decision remains detached from native admissions. Each ticket is
// consumed once in ranked order; a partial result never spends extra work or
// releases any of the attempted page's reservations.
internal static class ClosedInsertSelection
{
    internal const int LocalPages=5;
    internal const int PrimaryGlobalNodes=250000;
    internal const int SecondaryGlobalNodes=125000;

    internal sealed record Trial(int Rank, InsertPlanner.Pass Pass, int Nodes);
    internal sealed record Candidate(int Rank, InsertPlan Plan, int Units, int Moved);

    internal static IEnumerable<int> NativeTabOrder(int count,int selected)
    {
        if(selected>=0&&selected<count)yield return selected;
        for(int i=count-1;i>=0;i--)if(i!=selected)yield return i;
    }

    internal static IEnumerable<Trial> Trials(int rankedCount)
    {
        for(int i=0;i<Math.Min(rankedCount,LocalPages);i++)yield return new(i,InsertPlanner.Pass.LocalOnly,0);
        if(rankedCount>0)yield return new(0,InsertPlanner.Pass.GlobalOnly,PrimaryGlobalNodes);
        if(rankedCount>1)yield return new(1,InsertPlanner.Pass.GlobalOnly,SecondaryGlobalNodes);
    }

    // A coroutine can capture each ticket on the main thread and submit just
    // its detached result back into this state machine. No speculative tickets.
    internal sealed class Decision
    {
        private readonly Trial[] _trials;
        private readonly int _required;
        private int _next;
        private Trial? _pending;
        internal Candidate? Best { get; private set; }
        internal bool Complete => Best?.Plan.IncomingIds.Length==_required;

        internal Decision(int rankedCount,int required)
        {
            if(required<1)throw new ArgumentOutOfRangeException(nameof(required));
            _trials=Trials(rankedCount).ToArray();_required=required;
        }

        internal Trial? Take()
        {
            if(_pending!=null)throw new InvalidOperationException("Closed insertion ticket is already pending.");
            return Complete||_next==_trials.Length?null:_pending=_trials[_next++];
        }

        internal void Offer(Trial trial,Candidate? candidate)
        {
            if(!ReferenceEquals(_pending,trial)||candidate!=null&&
                (candidate.Rank!=trial.Rank||candidate.Plan.IncomingIds.Length>_required||candidate.Plan.Nodes>trial.Nodes||
                 trial.Pass==InsertPlanner.Pass.LocalOnly&&candidate.Plan.LocalProbes>LocalInsertPlanner.ProbeLimit))
                throw new InvalidOperationException("Closed insertion result did not match its budgeted ticket.");
            _pending=null;Best=Choose(Best,candidate);
        }
    }

    internal static Candidate? Choose(Candidate? previous,Candidate? next)
    {
        if(next==null||next.Plan.IncomingIds.Length==0)return previous;
        if(previous==null)return next;
        int c=next.Plan.IncomingIds.Length.CompareTo(previous.Plan.IncomingIds.Length);
        if(c==0)c=next.Units.CompareTo(previous.Units);
        if(c==0)c=previous.Moved.CompareTo(next.Moved);
        if(c==0)c=previous.Rank.CompareTo(next.Rank);
        return c>0?next:previous;
    }

    internal static Candidate? Run(Trial trial,LayoutProblem problem,Placement[] original,LayoutItem[] incoming,
        IReadOnlyDictionary<string,int> units,Func<bool> cancelled)
    {
        var plan=InsertPlanner.Plan(problem,original,incoming,cancelled,Math.Max(1,trial.Nodes),null,trial.Pass);
        if(!plan.Complete)return null;
        var positions=original.ToDictionary(p=>p.StableId,StringComparer.Ordinal);
        int moved=plan.Placements.Count(p=>positions.TryGetValue(p.StableId,out var old)&&
            (p.X!=old.X||p.Y!=old.Y||p.GameOrientation!=old.GameOrientation||p.Mask.Signature!=old.Mask.Signature));
        return new(trial.Rank,plan,plan.IncomingIds.Sum(id=>units[id]),moved);
    }
}
