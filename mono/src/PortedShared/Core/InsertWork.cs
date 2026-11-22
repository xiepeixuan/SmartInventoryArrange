namespace SmartInventoryArrange.Core;

// Nanosecond tariffs are deterministic charges, NOT a stopwatch deadline.
// One ledger is created per drag and shared by the lightweight/local and global
// passes, even when the page changes. The older uncapped planner is an oracle.
internal sealed class InsertWork
{
    internal enum Stage { Direct, LocalSetup, LocalProbe, GlobalSetup, Seed, Route, Node, Score, Output, Template, TemplatePacking, ShelfProbe, RouteChoices }
    private readonly long[] _debits=new long[(int)Stage.RouteChoices+1];
    internal long Limit {get;}
    internal long Used {get;private set;}
    internal bool Proof {get;}
    internal bool BudgetStopped {get;private set;}
    internal long FirstUnpaidNs {get;private set;}=long.MaxValue;
    internal int EarlyStops {get;private set;}
    internal void NoteEarlyStop()=>EarlyStops++;
    internal long Remaining=>Limit-Used;
    internal IReadOnlyList<long> Debits=>_debits;

    internal InsertWork(int equivalentMs):this(equivalentMs,true){}
    internal InsertWork(int equivalentMs,bool proof):this(equivalentMs*1_000_000L,proof){}
    internal InsertWork(long exactNs,bool proof)
    {
        Proof=proof;
        if(exactNs<0)throw new ArgumentOutOfRangeException(nameof(exactNs));
        Limit=exactNs;
    }
    internal Page For(LayoutProblem board,int incoming,long reserveNs=0)
        =>new(this,(long)board.Width*board.Height,board.Items.Count+board.Fixed.Count+incoming,
             Math.Max(Used,Limit-Math.Max(0,reserveNs)));

    internal sealed class Page
    {
        private readonly InsertWork _owner;
        private readonly long _ceiling,_cells,_items;
        internal bool Stopped {get;private set;}
        internal bool Proof=>_owner.Proof;
        internal void NoteEarlyStop()=>_owner.NoteEarlyStop();
        internal Page(InsertWork owner,long cells,long items,long ceiling)
        {_owner=owner;_ceiling=ceiling;_cells=cells;_items=items;}

        internal bool Try(Stage stage,int units=0)
        {
            // The page size and resident population are separate predictors;
            // the local probes also account for the actual footprint visited.
            long ns=stage switch
            {
                Stage.Direct=>240+units*45L,
                Stage.LocalSetup=>9_000+_cells*70+_items*240,
                Stage.LocalProbe=>1_300+_cells*4+units*78L,
                Stage.GlobalSetup=>145_000+_cells*1_350+_items*10_000,
                Stage.Seed=>82_000+_cells*240+_items*1_700,
                Stage.Route=>108_000+_cells*650+_items*8_500,
                Stage.Node=>6_900+_cells*55+_items*200,
                Stage.Score=>182_000+_cells*4_300+_items*29_000,
                Stage.Output=>115_000+_cells*1_400+_items*14_000,
                Stage.Template=>2_000+_cells*3+units*900L,
                Stage.TemplatePacking=>2_800+units*(430+_cells/4),
                Stage.ShelfProbe=>1_350+units*30L,
                Stage.RouteChoices=>280+units*100L,
                _=>throw new ArgumentOutOfRangeException(nameof(stage))
            };
            if(Stopped)return false;
            if(ns>_ceiling-_owner.Used)
            {
                Stopped=true;_owner.BudgetStopped=true;
                _owner.FirstUnpaidNs=Math.Min(_owner.FirstUnpaidNs,_owner.Used+ns);
                return false;
            }
            _owner.Used+=ns;_owner._debits[(int)stage]+=ns;
            return true;
        }
    }
}
