using System.Numerics;
using System.Diagnostics;
using System.Runtime.CompilerServices;
namespace SmartInventoryArrange.Core;

/// <summary>Whole ItemId blocks; full-width slab seeds followed by bitboard exact packing.</summary>
public sealed partial class DefaultBlockSegmentGenerator
{
    public const long WorkLimit=2000000;
    public const int WitnessLimit=64;
    public sealed record Candidate(Placement[] Placements,BlockSegmentChecks.Counts Counts,string Key);
    public sealed record SearchResult(Candidate[] Candidates,long Work,long Nodes,bool BudgetHit,bool Exhausted,int Templates,long TemplateNodes)
    {
        public long BandWork{get;init;} public long ExactWork{get;init;}
        public double SearchMs{get;init;} public double ExactMs{get;init;} public double CaptureMs{get;init;}
        public int CaptureCalls{get;init;} public int DuplicateWitnesses{get;init;} public int RejectedWitnesses{get;init;}
        public int LegacyTemplateCalls{get;init;} public int LegacyTemplateBudgetHits{get;init;}
        public int SidebarPlans{get;init;}
        public long BandMemoHits{get;init;} public long SubsetAreaRejects{get;init;}
        public bool LibraryCacheHit{get;init;} public int GraphCacheHits{get;init;} public int GraphBuilds{get;init;}
        public double GraphBuildMs{get;init;} public int CoverCalls{get;init;}
        public int ColumnBands{get;init;} public string FirstBands{get;init;}="";
        public long MatrixWords{get;init;}
        public int CoverDeadHits{get;init;}
        public int GunTemplateCacheHits{get;init;} public int GunTemplateCacheMisses{get;init;}
        public long FirstSolutionWork{get;init;} public long BestSolutionWork{get;init;}
        public bool WorkLimitHit{get;init;}
        public bool WitnessLimitHit=>Candidates.Length>=WitnessLimit;
        public int ScheduledRoots{get;init;} public int RootRounds{get;init;}
        public string RootHeights{get;init;}="";
        public long CompatibilityWork{get;init;}
        public int SlabBands{get;init;} public int SlabResiduals{get;init;}
        public int ColumnResidualsCompleted{get;init;} public int ColumnResidualWitnessed{get;init;}
        public int Prechecks{get;init;} public int NoRowGroup{get;init;} public int Uncoverable{get;init;}
        public int ComponentCapacity{get;init;} public int NoVoid{get;init;}
        public int DomainsBuilt{get;init;} public int DomainHits{get;init;}
        public int RootYields{get;init;} public int CompletedRoots{get;init;}
    }
    private sealed record Block(int Id,BigInteger Groups,Placement[] Slots,int Width,int Height,int PivotX,BigInteger Bits,bool Rectangle,int Area,BigInteger GunBits,bool Regular);
    private readonly LayoutProblem _p;
    private readonly LayoutItem[][] _groups;
    private readonly Dictionary<string,int> _groupIndex;
    private readonly List<Block> _blocks=new();
    private readonly HashSet<string> _templateKeys=new(StringComparer.Ordinal);
    private readonly HashSet<string> _gunIds;
    private Block[] _ordered=Array.Empty<Block>();
    private readonly Dictionary<string,Candidate> _candidates=new(StringComparer.Ordinal);
    private long _work,_nodes,_limit,_templateNodes;
    private Func<Candidate,bool>? _certificate;
    private long _extraCertified;
    private long _compatExtension;
    private bool _certFound;
    private long _bandWork,_exactWork,_exactTicks,_captureTicks;
    private int _captureCalls,_duplicates,_rejected,_legacyTemplateCalls,_legacyTemplateBudgetHits,_sidebarPlans;
    private double _searchMs;
    private long _bandMemoHits,_subsetAreaRejects;
    private readonly Dictionary<BigInteger,BigInteger> _areaSubsets=new();
    private bool _hit;
    private int _height;
    private BigInteger _all,_blocked,_available,_allGroups;
    private readonly List<Placement> _placed=new();
    private readonly GenerationWork? _ledger;
    private readonly int _wide;
    private readonly long _occupiedArea;
    private readonly int[] _groupAreas;
    private readonly int[] _minimumAreas;
    private readonly int _itemArea;
    private int _slabBands,_slabResiduals,_columnResidualsCompleted,_columnResidualWitnessed;
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private void Charge(WorkStage stage,long ns)=>_ledger?.Debit(stage,ns);

    private readonly Dictionary<string,LayoutItem> _docs;
    public DefaultBlockSegmentGenerator(LayoutProblem input,BudgetPlan budget,CancellationToken cancel=default)
        :this(input,budget,cancel,null){}
    internal DefaultBlockSegmentGenerator(LayoutProblem input,BudgetPlan budget,CancellationToken cancel,GenerationWork? ledger)
    {
        _p=input;_budget=budget;_cancel=cancel;_ledger=ledger;
        _wide=input.Usable.Length<=512?1:Math.Max(2,(input.Usable.Length+255)/256);
        Charge(WorkStage.Library,50_000+1400L*input.Items.Count+200L*input.Usable.Length);
        _occupiedArea=input.Items.Sum(i=>(long)i.Area)+input.Fixed.Sum(z=>(long)z.Mask.Area);
        _docs=_p.Items.ToDictionary(i=>i.StableId,StringComparer.Ordinal);
        _gunIds=_p.Items.Where(i=>i.Categories.Contains("FIREARM",StringComparer.Ordinal)).Select(i=>i.StableId).ToHashSet(StringComparer.Ordinal);
        _groups=_p.Items.GroupBy(i=>i.ItemId,StringComparer.Ordinal).OrderBy(g=>g.Key,StringComparer.Ordinal)
            .Select(g=>g.OrderBy(i=>i.StableId,StringComparer.Ordinal).ToArray()).ToArray();
        _groupIndex=_groups.Select((g,i)=>(g[0].ItemId,i)).ToDictionary(a=>a.ItemId,a=>a.i,StringComparer.Ordinal);
        _groupAreas=_groups.Select(g=>g.Sum(i=>i.Area)).ToArray();
        _minimumAreas=_groups.Select(g=>g.Sum(i=>i.Orientations.Min(o=>o.Mask.Area))).ToArray();
        _itemArea=_groupAreas.Sum();
        _allGroups=(BigInteger.One<<_groups.Length)-1;
        LoadLibrary();
    }
    private void Add(IEnumerable<Placement> placements)
    {
        var q=placements.ToArray();if(q.Length==0)return;
        Charge(WorkStage.Library,4300+1050L*q.Length);
        int x0=q.Min(a=>a.X),y0=q.Min(a=>a.Y);
        q=q.Select(a=>a with {X=a.X-x0,Y=a.Y-y0}).OrderBy(a=>a.StableId,StringComparer.Ordinal).ToArray();
        int w=q.Max(a=>a.X+a.Mask.Width),h=q.Max(a=>a.Y+a.Mask.Height);
        if(w>_p.Width||h>_p.Height)return;
        string key=Native34Solver.Key(q);if(!_templateKeys.Add(key))return;
        Charge(WorkStage.Library,420L*_wide*q.Sum(a=>(long)a.Mask.Area)+1500L*q.Length);
        BigInteger groups=0,bits=0;
        var byGroup=q.GroupBy(a=>_docs[a.StableId].ItemId,StringComparer.Ordinal).ToArray();
        foreach(var g in byGroup)
        {
            int j=_groupIndex[g.Key];if(g.Count()!=_groups[j].Length)return;
            groups|=BigInteger.One<<j;
        }
        foreach(var a in q)foreach(var c in a.Mask.Cells)
        {
            var bit=BigInteger.One<<((a.Y+c.Y)*_p.Width+a.X+c.X);
            if((bits&bit)!=0)return;bits|=bit;
        }
        foreach(var g in byGroup)
            if(BlockSegmentChecks.Parts(g.SelectMany(a=>a.Mask.Cells.Select(c=>new Cell(a.X+c.X,a.Y+c.Y))).ToHashSet()).Count!=1)return;
        int pivot=q.SelectMany(a=>a.Mask.Cells.Select(c=>new Cell(a.X+c.X,a.Y+c.Y))).Where(c=>c.Y==0).Min(c=>c.X);
        int area=q.Sum(a=>a.Mask.Area);BigInteger gunBits=0;
        foreach(var a in q)if(_gunIds.Contains(a.StableId))for(int row=0;row<a.Mask.Height;row++)
            gunBits|=((BigInteger.One<<a.Mask.Width)-1)<<((a.Y+row)*_p.Width+a.X);
        bool regular=q.All(a=>a.GameOrientation==0&&a.Mask.Area==a.Mask.Width*a.Mask.Height);
        _blocks.Add(new(_blocks.Count,groups,q,w,h,pivot,bits,area==w*h,area,gunBits,regular));
    }
    private Placement At(LayoutItem i,int x,int y,Orientation o)=>new(i.StableId,x,y,o.GameOrientation,o.Mask,i.PrimaryCategory,o.Rotated);
    // Produced only by the two regular L1 grid loops below: each slot is a
    // whole equal rectangle, and the slot grid itself is connected/disjoint.
    private void AddRegular(LayoutItem[] g,Orientation o,Placement[] q,int w,int h)
    {
        Charge(WorkStage.Library,2800+650L*q.Length+70L*_wide*o.Mask.Height*q.Length);
        if(!_templateKeys.Add(Native34Solver.Key(q)))return;
        BigInteger bits=0,guns=0;
        foreach(var a in q)
        {
            var block=Rectangle(o.Mask.Width,o.Mask.Height,a.X,a.Y);
            bits|=block;if(_gunIds.Contains(a.StableId))guns|=block;
        }
        int area=q.Length*o.Mask.Area;
        _blocks.Add(new(_blocks.Count,BigInteger.One<<_groupIndex[g[0].ItemId],q,w,h,0,bits,area==w*h,area,guns,o.GameOrientation==0));
    }
    private void BuildL1AndIrregular()
    {
        foreach(var g in _groups)
        {
            Charge(WorkStage.Library,1000+90L*g.Length);
            var o=g[0].Orientations.FirstOrDefault(a=>a.GameOrientation==0)??g[0].Orientations[0];
            int n=g.Length,w=o.Mask.Width,h=o.Mask.Height;
            bool rectangle=o.Mask.Area==w*h;
            for(int c=1;c<=n&&c*w<=_p.Width;c++)
            {
                Charge(WorkStage.Library,100L+120L*n);
                int r=(n+c-1)/c;if(r*h>_p.Height)continue;
                var q=g.Select((i,k)=>At(i,(k%c)*w,(k/c)*h,o)).ToArray();
                if(rectangle)AddRegular(g,o,q,c*w,r*h);else Add(q);
            }
            for(int r=1;r<=n&&r*h<=_p.Height;r++)
            {
                Charge(WorkStage.Library,100L+250L*n);
                int c=(n+r-1)/r;if(c*w>_p.Width)continue;
                var slots=Enumerable.Range(0,n).Select(k=>(x:(k/r)*w,y:(k%r)*h)).OrderBy(a=>a.y).ThenBy(a=>a.x).ToArray();
                var q=g.Select((i,k)=>At(i,slots[k].x,slots[k].y,o)).ToArray();
                if(rectangle)AddRegular(g,o,q,c*w,(n<=r?n:r)*h);else Add(q);
            }
            if(o.Mask.Area==w*h)continue;
            foreach(var pattern in IrregularPatterns(g,false))Add(pattern);
        }
    }
    public void AddReferencePatterns(IReadOnlyList<Placement> reference)
    {
        var docs=_p.Items.ToDictionary(i=>i.StableId,StringComparer.Ordinal);
        var guns=reference.Where(a=>docs[a.StableId].Categories.Contains("FIREARM",StringComparer.Ordinal)).ToArray();
        if(guns.Select(a=>docs[a.StableId].ItemId).Distinct(StringComparer.Ordinal).Count()>1)Add(guns);
    }
    public void Retain(Func<Candidate,bool> predicate)
    {
        Charge(WorkStage.Admission,300L+450L*_candidates.Count);
        foreach(var key in _candidates.Where(p=>!predicate(p.Value)).Select(p=>p.Key).ToArray())_candidates.Remove(key);
    }
    private bool Spend(bool band=false)
    {
        if(_candidates.Count>=WitnessLimit){_hit=true;return false;}
        if(_work>=_limit&&_compatExtension>0){if(!_certFound)_limit+=_compatExtension;_compatExtension=0;}
        if(_work>=_limit){_hit=true;return false;}
        if((_work&1023)==0)_cancel.ThrowIfCancellationRequested();
        _work++;if(band)_bandWork++;else _exactWork++;return true;
    }
    private static int First(BigInteger bits)
    {
        var bytes=bits.ToByteArray();for(int i=0;i<bytes.Length;i++)if(bytes[i]!=0)
            for(int j=0;j<8;j++)if((bytes[i]&(1<<j))!=0)return i*8+j;
        return -1;
    }
    private bool Place(Block b,int x,int y,BigInteger used,out BigInteger bits)
    {
        bits=0;if(x<0||y<0||x+b.Width>_p.Width||y+b.Height>_height)return false;
        bits=b.Bits<<(y*_p.Width+x);return (bits&used)==0;
    }
    private BigInteger GunBox(Block b,int x,int y)
    {
        return b.GunBits<<(y*_p.Width+x);
    }
    private bool AreaPossible(BigInteger groups,int left)
    {
        Charge(WorkStage.Slab,110*_wide);
        if(!_areaSubsets.TryGetValue(groups,out var sums))
        {
            Charge(WorkStage.Slab,250L+150L*_wide*_groups.Length);
            sums=BigInteger.One;
            for(int i=0;i<_groups.Length;i++)if((groups&(BigInteger.One<<i))==0)sums|=sums<<_groupAreas[i];
            if(_areaSubsets.Count<200000)_areaSubsets.Add(groups,sums);
        }
        bool possible=left>=0&&((sums>>left)&BigInteger.One)!=0;
        if(!possible)_subsetAreaRejects++;return possible;
    }
    private bool Capture()
    {
        long tick=Stopwatch.GetTimestamp();_captureCalls++;
        try
        {
            Charge(WorkStage.Witness,3400+500L*_placed.Count);
            var q=_placed.OrderBy(a=>a.StableId,StringComparer.Ordinal).ToArray();
            string key=Native34Solver.Key(q);
            // Exact string identity on the same immutable problem, not a hash shortcut.
            if(_candidates.ContainsKey(key)){_duplicates++;return true;}
            Charge(WorkStage.Witness,28_000+1400L*_placed.Count+280L*_p.Usable.Length+
                100L*_occupiedArea+20L*_gunIds.Count*_gunIds.Count);
            if(BlockSegmentChecks.Validate(_p,q)!=""){_rejected++;return false;}
            var counts=BlockSegmentChecks.Measure(_p,q);if(!counts.AllFreeBottomConnected){_rejected++;return false;}
            // Prepay sorting, final proof/gates/selection even if the next operation is denied.
            Charge(WorkStage.Admission,5500);
            var candidate=new Candidate(q,counts,key);_candidates.Add(key,candidate);
            if(!_certFound&&(_extraCertified>0||_compatExtension>0)&&_certificate!(candidate))
            {
                _certFound=true;
                _limit+=_extraCertified;_extraCertified=0;
            }
            if(_firstSolutionWork<0)_firstSolutionWork=_work;
            if(_bestSeen==null||new CandidateComparer(true).Compare(candidate,_bestSeen)<0){_bestSeen=candidate;_bestSolutionWork=_work;}
            return true;
        }
        finally{_captureTicks+=Stopwatch.GetTimestamp()-tick;}
    }
    public SearchResult Search(int height,long additionalWork,bool columns,Func<Candidate,bool> alreadyGood,bool optional=true,long quotaNs=long.MaxValue)
    {
        var watch=Stopwatch.StartNew();
        _height=Math.Min(height,_p.Height);_limit=_work+additionalWork;_hit=false;_placed.Clear();
        long end=_limit;_certificate=alreadyGood;_compatExtension=0;_certFound=false;_extraCertified=columns&&optional?_budget.CertifiedColumns:0;
        var saved=_ledger!=null&&quotaNs<_ledger.SliceRemaining?_ledger.SetSlice(quotaNs):GenerationWork.AllowanceNs;
        try
        {
        Charge(columns?WorkStage.Columns:WorkStage.Slab,3500+500L*_blocks.Count+180L*_wide*_p.Usable.Length);
        _ordered=_blocks.OrderByDescending(b=>b.Area).ThenBy(b=>Math.Abs(b.Width-b.Height)).ThenByDescending(b=>b.Width).ThenBy(b=>b.Id).ToArray();
        _all=(BigInteger.One<<checked(_p.Width*_p.Height))-1;_blocked=0;
        for(int y=0;y<_p.Height;y++)for(int x=0;x<_p.Width;x++)if(y>=_height||!_p.Usable[x,y])_blocked|=BigInteger.One<<(y*_p.Width+x);
        foreach(var f in _p.Fixed)foreach(var c in f.Mask.Cells)_blocked|=BigInteger.One<<((f.Y+c.Y)*_p.Width+f.X+c.X);
        _available=_all&~_blocked;
        if(additionalWork>0)
        {
            if(columns)SearchColumnsAndCovers(end,alreadyGood);else SearchMini(end,alreadyGood);
        }
        }
        catch(GenerationWork.Exhaustion){_hit=true;}
        catch(GenerationWork.SliceYield){_hit=true;}
        finally{_ledger?.RestoreSlice(saved);_placed.Clear();_columnPicks.Clear();_slabPicks.Clear();}
        _ledger?.Mark(WorkStage.Admission);
        var candidates=_candidates.Values.OrderBy(c=>c,new CandidateComparer(true)).ToArray();
        _searchMs+=watch.Elapsed.TotalMilliseconds;
        return new(candidates,_work,_nodes,_hit,!_hit,_blocks.Count,_templateNodes)
        {BandWork=_bandWork,ExactWork=_exactWork,SearchMs=_searchMs,ExactMs=_exactTicks*1000.0/Stopwatch.Frequency,
            CaptureMs=_captureTicks*1000.0/Stopwatch.Frequency,CaptureCalls=_captureCalls,DuplicateWitnesses=_duplicates,RejectedWitnesses=_rejected,
            LegacyTemplateCalls=_legacyTemplateCalls,LegacyTemplateBudgetHits=_legacyTemplateBudgetHits,SidebarPlans=_sidebarPlans,
            BandMemoHits=_bandMemoHits,SubsetAreaRejects=_subsetAreaRejects,
            GraphCacheHits=_graphCacheHits,GraphBuilds=_graphBuilds,GraphBuildMs=_graphBuildMs,
            MatrixWords=_matrixWords,CoverCalls=_coverCalls,CoverDeadHits=_coverDeadHits,ColumnBands=_columnBands,FirstBands=string.Join(";",_firstBands),
            GunTemplateCacheHits=_gunTemplateCacheHits,GunTemplateCacheMisses=_gunTemplateCacheMisses,FirstSolutionWork=_firstSolutionWork,BestSolutionWork=_bestSolutionWork,
            ScheduledRoots=_scheduledRoots,RootRounds=_rounds,RootHeights=string.Join(",",_rootHeights),CompatibilityWork=_compatWork,
            WorkLimitHit=_work>=Math.Max(end,_limit),
            SlabBands=_slabBands,SlabResiduals=_slabResiduals,ColumnResidualsCompleted=_columnResidualsCompleted,
            ColumnResidualWitnessed=_columnResidualWitnessed,Prechecks=_precheckCalls,NoRowGroup=_precheckNoGroup,
            Uncoverable=_precheckUncoverable,ComponentCapacity=_precheckComponents,NoVoid=_precheckNoVoid,
            DomainsBuilt=_domainBuilds,DomainHits=_domainHits,RootYields=_rootYields,CompletedRoots=_completedRoots};
    }
    public sealed class CandidateComparer:IComparer<Candidate>
    {
        private readonly bool _readingOrder;
        public CandidateComparer(bool readingOrder=true)=>_readingOrder=readingOrder;
        public int Compare(Candidate? a,Candidate? b)
        {if(a==null)return b==null?0:1;if(b==null)return -1;int c=a.Counts.H.CompareTo(b.Counts.H);if(c==0)c=BlockSegmentChecks.Compare(a.Counts,b.Counts,_readingOrder);return c!=0?c:StringComparer.Ordinal.Compare(a.Key,b.Key);}
    }
}
