using System.Diagnostics;

namespace SmartInventoryArrange.Core;

/// <summary>Default-orientation policy only; native application remains transactional.</summary>
public sealed class BlockSegmentArrangeController : IDisposable
{
    public sealed record Outcome(Placement[] Placements, BlockSegmentChecks.Counts Counts, string Path, bool Accepted,
        bool Restarted, bool ResultCacheHit, string Reason, int Layer, int CandidateCount,
        GunUnlockBound.Proof GunBound, DefaultBlockSegmentGenerator.SearchResult? Search,
        string RankOnlyKey, double GenerationMs,double Tier1Ms,double Tier2Ms,double ReferenceMs,double TotalMs,
        Canonical63Bridge.Result? Reference, bool Applicable, BudgetPlan Budget)
    {
        public string SafetyNetVisualIssue { get; init; } = "";
        public GenerationWork.Trace? SharedWork {get;init;}
        public int UsableCells {get;init;}
        public int AttemptedLayer {get;init;}
        public double Legacy63Ms {get;init;}
        public double? Legacy63SeedMs {get;init;}
        public double? Legacy63SolveMs {get;init;}
        public string? Legacy63SeedKind {get;init;}
        public double CacheLookupMs {get;init;}
    }
    public const int Direct63UsableCellLimit=300;
    public static int UsableCells(LayoutProblem p){int n=0;foreach(bool usable in p.Usable)if(usable)n++;return n;}
    private readonly GlobalArrangeController _nonDefault=new();
    private readonly FinalLayoutCache? _sessionResults;
    public BlockSegmentArrangeController(FinalLayoutCache? sessionResults=null)=>_sessionResults=sessionResults;
    public static int LowerBound(LayoutProblem p)
    {
        int area=p.Items.Sum(i=>i.Orientations.Min(o=>o.Mask.Area))+p.Fixed.Sum(a=>a.Mask.Area);
        int available=0,h=0;
        while(h<p.Height&&available<area){for(int x=0;x<p.Width;x++)if(p.Usable[x,h])available++;h++;}
        return p.Fixed.Count==0?h:Math.Max(h,p.Fixed.Max(a=>a.Y+a.Mask.Height));
    }
    public Outcome Arrange(LayoutProblem input,IReadOnlyList<Placement> original,string context,bool defaultOrientation,
        BudgetPlan? work=null,CancellationToken cancel=default,bool cache=true,bool routeGunsToCanonical63=false)
    {
        bool directGun=defaultOrientation&&routeGunsToCanonical63&&GunUnlockBound.HasMovableGun(input);
        // Non-default, startup JIT, and explicit laboratory budgets never fill or read the game FIFO.
        if(!defaultOrientation||!cache||work!=null||_sessionResults==null)
            return ArrangeCore(input,original,context,defaultOrientation,work,cancel,directGun);
        cancel.ThrowIfCancellationRequested();
        var watch=Stopwatch.StartNew();
        string key=FinalLayoutCache.Key(input,defaultOrientation,directGun?FinalLayoutCache.AlgorithmVersion+"/direct-gun-63":FinalLayoutCache.AlgorithmVersion);
        bool hit=_sessionResults.TryGet(key,out long epoch,out var entry);
        double lookup=watch.Elapsed.TotalMilliseconds;
        if(hit)
        {
            var q=FinalLayoutCache.Detach(entry.Placements);
            int usable=UsableCells(input);
            return new(q,entry.Counts,entry.Path,entry.Accepted,false,true,entry.Reason,entry.Layer,
                entry.Candidates,entry.GunBound,null,entry.RankOnlyKey,0,0,0,0,watch.Elapsed.TotalMilliseconds,null,true,BudgetPlan.Zero)
            {UsableCells=usable,SafetyNetVisualIssue=entry.SafetyNetVisualIssue,Legacy63SeedKind=entry.SeedKind,
             AttemptedLayer=entry.AttemptedLayer,CacheLookupMs=lookup};
        }
        var result=ArrangeCore(input,original,context,true,null,cancel,directGun);
        cancel.ThrowIfCancellationRequested();
        _sessionResults.Publish(key,epoch,result);
        return result with{TotalMs=watch.Elapsed.TotalMilliseconds,CacheLookupMs=lookup};
    }
    private Outcome ArrangeCore(LayoutProblem input,IReadOnlyList<Placement> original,string context,bool defaultOrientation,
        BudgetPlan? work,CancellationToken cancel,bool directGun)
    {
        var clock=Stopwatch.StartNew();
        var budget=work??BudgetPlan.Research(input);
        if(budget.RootSlice<1||budget.MaxRootSlice<budget.RootSlice||budget.Slab<0||budget.Columns<0||
            budget.Compatibility<0||budget.CompatibilityExtension<0||budget.CertifiedColumns<0)
            throw new ArgumentOutOfRangeException(nameof(work));
        if(!defaultOrientation)
        {
            var request=_nonDefault.Begin(input,original,context,false);
            try
            {
                var progress=request.Session.Advance(request.NodeBudget,request.SolutionBatch,cancel);
                if(!progress.Result.Complete)throw new InvalidOperationException("Incomplete non-default result");
                var q=progress.Result.Placements.ToArray();_nonDefault.Complete(request,input,q);
                return new(q,BlockSegmentChecks.Measure(input,q),"legacy-non-default",false,request.Restarted,false,
                    progress.Reason,0,0,new(0,0,0,"off",false),null,"",0,0,0,0,clock.Elapsed.TotalMilliseconds,null,true,budget);
            }
            catch{_nonDefault.Reset();throw;}
        }
        cancel.ThrowIfCancellationRequested();
        int cells=UsableCells(input);
        if(directGun||cells<=Direct63UsableCellLimit)
        {
            var a=Canonical63Bridge.Run(input,cancel);
            string invalid=BlockSegmentChecks.Validate(input,a.Placements,false);
            var counts=BlockSegmentChecks.Measure(input,a.Placements);
            double total=clock.Elapsed.TotalMilliseconds;
            return new(a.Placements,counts,"direct-31763",false,a.Restarted,false,
                invalid.Length==0?a.Reason:"invalid-direct-31763:"+invalid,0,0,new(0,0,0,"not-run",false),
                null,"",0,0,0,0,total,null,invalid.Length==0,budget)
            {UsableCells=cells,Legacy63Ms=total,Legacy63SeedMs=a.SeedMs,Legacy63SolveMs=a.SolveMs,Legacy63SeedKind=a.SeedKind};
        }

        var ledger=new GenerationWork(input.Usable.Length);
        LayoutProblem? normalized=null;
        LayoutProblem Problem()=>normalized??=CanonicalLegacy.Normalize(input);
        GunUnlockBound.Proof gun=new(0,0,0,"not-completed",true);
        int hmin=0,heightLimit=input.Height,attemptedLayer=0;
        Canonical63Bridge.Result? reference=null;
        BlockSegmentChecks.Counts? oldCounts=null;
        double refMs=0,tier1Ms=0,tier2Ms=0;
        DefaultBlockSegmentGenerator.SearchResult? search=null;
        int count=0;
        bool Certificate(DefaultBlockSegmentGenerator.Candidate c)=>GunUnlockBound.Certifies(c.Counts,hmin,gun.Value);
        bool Pass(DefaultBlockSegmentGenerator.Candidate c)=>oldCounts is { } b&&c.Counts.H<=b.H&&c.Counts.B<=b.B&&c.Counts.E<=b.E&&c.Counts.GunUnlock<=b.GunUnlock;
        void GetReference()
        {
            if(reference!=null)return;
            ledger.Pause();
            var watch=Stopwatch.StartNew();reference=Canonical63Bridge.Run(input,cancel);
            oldCounts=BlockSegmentChecks.Measure(Problem(),reference.Placements);
            heightLimit=Math.Min(heightLimit,oldCounts.H);refMs=watch.Elapsed.TotalMilliseconds;
        }
        Outcome Save(Placement[] q,BlockSegmentChecks.Counts c,string path,bool accepted,string reason,int layer,string rankOnlyKey)
        {
            var p=Problem();
            string rejection=accepted?"":BlockSegmentChecks.Validate(p,q,requireConnected:false);
            bool applicable=rejection=="";
            // A geometrically legal canonical 3.17.63 fallback is still applied.
            // Visual issues are telemetry, not admission rules for this path.
            string aesthetic="";
            if(!accepted&&applicable)
            {
                aesthetic=BlockSegmentChecks.Validate(p,q);
                if(!c.AllFreeBottomConnected)
                    aesthetic+=(aesthetic.Length==0?"":";")+"free-space-not-bottom-connected";
            }
            if(!applicable)reason+=";invalid-safety-net:"+rejection;
            var trace=ledger.GetTrace();
            double ms=clock.Elapsed.TotalMilliseconds;
            var result=new Outcome(q,c,path,accepted,true,false,reason,layer,count,gun,search,rankOnlyKey,
                ms-refMs,tier1Ms,tier2Ms,refMs,ms,reference,applicable,budget)
                {SafetyNetVisualIssue=aesthetic,SharedWork=trace,UsableCells=cells,AttemptedLayer=attemptedLayer,
                 Legacy63Ms=refMs,Legacy63SeedMs=reference?.SeedMs,Legacy63SolveMs=reference?.SolveMs,Legacy63SeedKind=reference?.SeedKind};
            return result;
        }
        Outcome? Admit(DefaultBlockSegmentGenerator.Candidate[] candidates,int layer)
        {
            // Each captured witness prepaid ranking/admission; finish checking
            // fully captured candidates even if a later search step was denied.
            ledger.Mark(WorkStage.Admission);
            count+=candidates.Length;
            var qualified=candidates.Where(Certificate).ToArray();
            string path="skip-reference",reason="all-hard-lower-bounds";
            if(qualified.Length==0)
            {
                if(candidates.Length==0)return null;
                GetReference();
                qualified=candidates.Where(Pass).ToArray();
                if(qualified.Length==0)return null;
                path="compute-reference";reason="passed-canonical-31763";
            }
            else if(reference!=null)
            {
                // A prior height/stage might already have paid for a reference.
                path="compute-reference";reason="all-hard-lower-bounds-after-reference";
            }
            ledger.Mark(WorkStage.Admission);
            // Search returns H-first order. Keep a parallel R2-only selection
            // from exactly the same admitted pool for the height-priority audit.
            var best=qualified[0];var rankOnly=best;
            foreach(var candidate in qualified.Skip(1))
            {
                int cmp=BlockSegmentChecks.Compare(candidate.Counts,rankOnly.Counts,true);
                if(cmp<0||cmp==0&&StringComparer.Ordinal.Compare(candidate.Key,rankOnly.Key)<0)rankOnly=candidate;
            }
            return Save(best.Placements,best.Counts,path,true,reason,layer,rankOnly.Key);
        }
        try
        {
            long setup=50_000+60L*input.Usable.Length+1000L*(input.Items.Count+input.Fixed.Count);
            foreach(var item in input.Items)foreach(var o in item.Orientations)setup+=220L*o.Mask.Area+800;
            ledger.Debit(WorkStage.Setup,setup);
            var p=Problem();
            ledger.Debit(WorkStage.Admission,50_000+350L*p.Usable.Length+650L*(p.Items.Count+p.Fixed.Count));
            ledger.Debit(WorkStage.Proof,250L*p.Usable.Length+250L*p.Items.Count);
            hmin=LowerBound(p);gun=GunUnlockBound.Analyze(p,ledger);
            if(budget.MaxHeights>0&&(budget.Slab>0||budget.Columns>0))
            {
            var stage=Stopwatch.StartNew();
            attemptedLayer=1;
            var generator=new DefaultBlockSegmentGenerator(p,budget,cancel,ledger);
            tier1Ms=stage.Elapsed.TotalMilliseconds;
            long irregular=p.Items.Where(i=>i.Orientations[0].Mask.Area!=i.Orientations[0].Mask.Width*i.Orientations[0].Mask.Height)
                .Sum(i=>(long)i.Area);
            long material=Math.Max(1,p.Items.Sum(i=>(long)i.Area));
            long slabPercent=Math.Max(8,44-76*irregular/material);
            long slabLeft=budget.Slab,columnLeft=budget.Columns,lastWork=0;
            for(int h=hmin;h<=heightLimit&&h-hmin<budget.MaxHeights;h++)
            {
                cancel.ThrowIfCancellationRequested();
                // Leave some work for a taller H only while it can still pass.
                // Shape order within each height is unchanged; the ledger, not
                // milliseconds elapsed, supplies both layers and all roots.
                long start=ledger.Used;
                long heightShare=h<heightLimit&&h-hmin+1<budget.MaxHeights?ledger.Remaining*88/100:ledger.Remaining;
                long slabShare=columnLeft<=0?heightShare:heightShare*slabPercent/100;
                // At the smallest height, give both layers first refusal. There
                // is never a taller-tier-1 result ahead of a shorter-tier-2 trial.
                if(slabLeft>0)
                {
                    attemptedLayer=1;
                    stage.Restart();
                    search=generator.Search(h,slabLeft,false,Certificate,quotaNs:slabShare);
                    tier1Ms+=stage.Elapsed.TotalMilliseconds;
                    slabLeft-=search.Work-lastWork;lastWork=search.Work;
                    var result=Admit(search.Candidates,1);if(result!=null)return result;
                    if(ledger.Exhausted)break;
                    generator.Retain(_=>false);
                }
                if(columnLeft>0&&h<=heightLimit)
                {
                    attemptedLayer=2;
                    stage.Restart();generator.Expand();
                    long spent=ledger.Used-start;
                    long left=Math.Max(0,(h>=heightLimit?ledger.Remaining:heightShare-spent));
                    search=generator.Search(h,columnLeft,true,Certificate,quotaNs:left);
                    tier2Ms+=stage.Elapsed.TotalMilliseconds;
                    columnLeft-=search.Work-lastWork;lastWork=search.Work;
                    var result=Admit(search.Candidates,2);if(result!=null)return result;
                    if(ledger.Exhausted)break;
                    generator.Retain(_=>false);
                    // Expansion only widens layer 2. Restore the same mini-review
                    // library before layer 1 of a subsequent height.
                    generator.ReturnToSlabs();
                }
                if(slabLeft<=0&&columnLeft<=0)break;
            }
            }
        }
        catch(GenerationWork.Exhaustion){/* No partially built object or witness is applied. */}
        GetReference();
        ledger.Mark(WorkStage.Admission);
        return Save(reference!.Placements.ToArray(),oldCounts!,"fallback-31763",false,
            ledger.Exhausted?"shared-work-limit":count>0?"hard-conditions-failed":search==null?"zero-generator-allowance":
                search.BudgetHit||search.WorkLimitHit?"search-slice-limit":"no-complete-witness",0,"");
    }
    public void Dispose()=>_nonDefault.Dispose();
}

