namespace SmartInventoryArrange.Core;

// Nanosecond tariffs are deterministic charges, NOT a stopwatch deadline.
// One ledger is created per drag and shared by the lightweight/local and global
// passes, even when the page changes. The older uncapped planner is an oracle.
internal sealed class InsertWork
{
    internal enum Stage
    {
        Direct, LocalSetup, LocalProbe, GlobalSetup, Seed, Route, Node, Score, Output, Template, TemplatePacking, ShelfProbe, RouteChoices,
        Input, Feasibility, Subsets, TemplateOrder, InterlockProbe, UnitTail, ChoiceOrder, CandidateKey, RankCandidate, PagePrelude, LandingProbe
    }
    private readonly long[] _debits=new long[(int)Stage.LandingProbe+1];
    internal long Limit {get;private set;}
    internal long Used {get;private set;}
    internal bool Proof {get;}
    internal bool FastShelf {get;}
    internal bool BudgetStopped {get;private set;}
    internal long FirstUnpaidNs {get;private set;}=long.MaxValue;
    internal int EarlyStops {get;private set;}
    internal void NoteEarlyStop()=>EarlyStops++;
    internal long Remaining=>Limit-Used;
    internal IReadOnlyList<long> Debits=>_debits;

    internal InsertWork(int equivalentMs):this(equivalentMs,true){}
    internal InsertWork(int equivalentMs,bool proof):this(equivalentMs*1_000_000L,proof){}
    internal InsertWork(long exactNs,bool proof):this(exactNs,proof,true){}
    // Used by the offline oracle to hold work limits and ordering constant
    // while comparing the old cell-membership check to the dense board.
    internal InsertWork(long exactNs,bool proof,bool fastShelf)
    {
        Proof=proof;FastShelf=fastShelf;
        if(exactNs<0)throw new ArgumentOutOfRangeException(nameof(exactNs));
        Limit=exactNs;
    }
    internal void ExtendTo(int equivalentMs)
    {
        long ns=equivalentMs*1_000_000L;
        if(ns<Used)throw new ArgumentOutOfRangeException(nameof(equivalentMs));
        Limit=ns;
    }
    internal Page For(LayoutProblem board,int incoming,long reserveNs=0)
        =>For((long)board.Width*board.Height,board.Items.Count+board.Fixed.Count+incoming,reserveNs);
    internal Page For(long cells,int items,long reserveNs=0)
        =>new(this,cells,items,Math.Max(Used,Limit-Math.Max(0,reserveNs)));

    internal sealed class Page
    {
        private readonly InsertWork _owner;
        private readonly long _ceiling,_cells,_items;
        internal bool Stopped {get;private set;}
        internal bool Proof=>_owner.Proof;
        internal bool FastShelf=>_owner.FastShelf;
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
                Stage.GlobalSetup=>160_000+_cells*1_350+_items*12_000+units*6_000L,
                Stage.Seed=>82_000+_cells*480+_items*2_200,
                Stage.Route=>108_000+_cells*1_400+_items*8_500,
                Stage.Node=>6_900+_cells*55+_items*200,
                Stage.Score=>55_000+_cells*400+_items*1_700,
                // Reserve final validations/metrics before exploring a batch.
                // Old retained candidates can be visited again on resume.
                Stage.Output=>130_000+_cells*1_500+_items*8_000+units*(24_000+_items*80),
                Stage.Template=>2_000+_cells*3+units*740L,
                Stage.TemplatePacking=>2_800+units*(420+_cells/4),
                Stage.ShelfProbe=>480+units*24L,
                Stage.RouteChoices=>280+units*100L,
                Stage.Input=>21_000+_cells*190+_items*2_700+units*240L,
                Stage.Feasibility=>17_000+_cells*54+units*550L,
                Stage.Subsets=>9_000+_items*210+units*340L,
                Stage.TemplateOrder=>2_600+units*1_800L,
                Stage.InterlockProbe=>340+units*48L,
                Stage.UnitTail=>22_000+_cells*250+units*1_900L,
                Stage.ChoiceOrder=>1_500+units*400L,
                Stage.CandidateKey=>11_000+_items*440,
                // Rank/measurement of a newly retained candidate is paid
                // before admitting it. Metering Add alone used to miss Rank.
                Stage.RankCandidate=>140_000+_cells*2_600+_items*13_000,
                Stage.PagePrelude=>11_000+_cells*75+units*940L,
                Stage.LandingProbe=>200+units*40L,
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
