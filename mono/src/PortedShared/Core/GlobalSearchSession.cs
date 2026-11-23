using System.Diagnostics;
using System.Numerics;
using System.Threading;
namespace SmartInventoryArrange.Core;

public sealed partial class Native34Solver
{
    private SearchSession? _activeSession;
    internal bool UseCompactDefaultLayout { get; init; } = true;
    // Internal children may borrow ONLY this solver's already detached snapshot.
    // Public sessions still deep-copy every external array and mask. Neither the
    // parent nor a child mutates LayoutItem/ShapeMask payloads during a solve.
    private bool _borrowOwnedSnapshot;
    private bool _reuseOwnedChildSnapshots=true;
    private readonly HashSet<string> _interlockAnchors = new(StringComparer.Ordinal);
    private readonly Dictionary<LayoutPoolKey, Ranked> _rankCache = new();
    private sealed class Ranked
    {
        public LayoutPoolKey Key = null!; public Placement[] Q = Array.Empty<Placement>();
        public Metrics M = null!; public double Value; public double? Preference; public string? Signature;
    }
    private Ranked Rank(LayoutPoolKey key)
    {
        if (_rankCache.TryGetValue(key, out var r)) return r;
        var q = _pool[key].Q; var m = Measure(q,key);
        double value=_defaultVisualActive?DefaultVisualValue(q,m):Value(m);
        if(_obstacleVisualActive&&!_defaultVisualActive){var board=ScoreBoard(q);value+=ObstaclePreference(board,board.FreeGeometry(),m.Middle);}
        r = new() { Key = key, Q = q, M = m, Value = value }; _rankCache[key] = r; return r;
    }
    private int CompareRank(Ranked a, Ranked b)
    {
        int c = a.Value.CompareTo(b.Value); if (c != 0) return c;
        a.Preference ??= _model.Value(_wordRefill||_defaultVisualActive?RankFeaturesKnown(a.Q,a.M):FeatureVector(a.Q)); b.Preference ??= _model.Value(_wordRefill||_defaultVisualActive?RankFeaturesKnown(b.Q,b.M):FeatureVector(b.Q));
        c = b.Preference.Value.CompareTo(a.Preference.Value); if (c != 0) return c;
        c = a.M.Priority.CompareTo(b.M.Priority); return c != 0 ? c : LayoutPoolKey.Ordinal.Compare(a.Key,b.Key);
    }
    private Family[] OrderedFamilies(string order, bool unitTail = false)
    {
        var q = _families.OrderBy(g => unitTail && g.Items[0].Area == 1).ThenBy(g => !g.Items.Any(Anchor));
        int Height(Family g) => Options(g.Items[0], "portrait")[0].Mask.Height;
        int Width(Family g) => Options(g.Items[0], "portrait")[0].Mask.Width;
        q = order switch
        {
            "height" => q.ThenByDescending(Height).ThenByDescending(g => g.Items.Sum(i => i.Area)),
            "width" => q.ThenByDescending(Width).ThenByDescending(Height),
            "cohort" => q.ThenBy(g => g.Items[0].PrimaryCategory, StringComparer.Ordinal).ThenByDescending(Height).ThenByDescending(Width),
            "category" => q.ThenBy(g => g.Items[0].PrimaryCategory, StringComparer.Ordinal).ThenByDescending(g => g.Items.Sum(i => i.Area)),
            "constrained" => q.ThenBy(g => g.Items[0].Orientations.Count).ThenByDescending(g => g.Items.Sum(i => i.Area)),
            "small" => q.ThenBy(g => g.Items.Max(i => i.Area)).ThenByDescending(Height),
            "family-area" => q.ThenByDescending(g => g.Items.Sum(i => i.Area)),
            _ => q.ThenByDescending(g => g.Items.Max(i => i.Area)).ThenByDescending(g => g.Items.Sum(i => i.Area))
        };
        return q.ThenBy(g => g.Key, StringComparer.Ordinal).ToArray();
    }
    public SearchSession CreateSession(LayoutProblem p, IReadOnlyList<Placement>? original = null)
    {
        return CreateSessionCore(p, original, false);
    }
    internal SearchSession CreateFixedPlacementSession(LayoutProblem p)=>CreateSessionCore(p,Array.Empty<Placement>(),false,true);
    private SearchSession CreateSessionCore(LayoutProblem p, IReadOnlyList<Placement>? original, bool insertion,bool requireFresh=false)
    {
        DeterministicSolver.ValidateProblem(p);
        _defaultVisualActive = DefaultOrientationVisuals && !insertion;
        if(!insertion&&!requireFresh)
            _runtimeTarget=UseCompactDefaultLayout&&_defaultVisualActive&&p.Fixed.Count==0;
        if (_defaultVisualActive && p.Items.Any(i => !i.Categories.Contains("FIREARM", StringComparer.Ordinal) && i.Orientations.Any(o => o.GameOrientation != 0)))
            throw new ArgumentException("Default visual policy requires captured default-only ordinary item poses.");
        if (NodeLimit < 1 || MaxPasses < 1) throw new ArgumentException("Positive deterministic budgets required.");
        _activeSession?.Dispose();
        // Own a deep managed snapshot. No Unity/IL2CPP reference enters the session.
        ShapeMask Mask(ShapeMask m) => _borrowOwnedSnapshot?m:new(m.Cells);
        var items = p.Items.OrderBy(i => i.StableId, StringComparer.Ordinal).Select(i => _borrowOwnedSnapshot?i:new LayoutItem {
            StableId=i.StableId,ItemId=i.ItemId,PrimaryCategory=i.PrimaryCategory,Categories=i.Categories.ToArray(),VisualPriority=i.VisualPriority,
            OriginalX=i.OriginalX,OriginalY=i.OriginalY,OriginalOrientation=i.OriginalOrientation,OriginalMask=i.OriginalMask == null ? null : Mask(i.OriginalMask),
            Orientations=i.Orientations.Select(o => new Orientation(o.GameOrientation,Mask(o.Mask),o.Rotated)).ToArray() }).ToArray();
        _p = new() { Width=p.Width,Height=p.Height,Usable=(bool[,])p.Usable.Clone(),Items=items,
            Fixed=p.Fixed.Select(q => q with { Mask=Mask(q.Mask) }).ToArray(),CategoryOrder=new Dictionary<string,int>(p.CategoryOrder,StringComparer.Ordinal) };
        _gameTelemetryOff=_runtimeTarget&&CanOmitPrivateChildScore(_p);
        if(_gameTelemetryOff)Diagnostic="";
        _childSummaryOnly=_resultOnlyChild&&_wordRefill&&insertion&&CanOmitPrivateChildScore(_p);
        _model=FrozenPreferenceModel.LoadEmbedded(); _docs=items.ToDictionary(i=>i.StableId,StringComparer.Ordinal);
        _templates.Clear();_templateLookup=null;_runs.Clear();_metricCache.Clear();_interlockCache.Clear();_optionCache.Clear();_packed.Clear();_performance.Clear();_legalOrientations.Clear();_rankCache.Clear();_pool.Clear();_pass=0;
        _keyText=null;_monoGunIds=null;_uniformMixEligible=null;_candidateValidation=null;_currentOrientations.Clear();_defaultScoreBoard=null;_fastMetricWorkspace=null;_defaultVisualWorkspace=null;_regularRowProbe=null;_rankGroups=null;_rankBoard=null;_v7ShelfCache=null;_deferredShelfCache=null;_wordMaskCache=null;_wordShiftWords=_wordVisited=0;
        _anchors.Clear();_shapeKeys.Clear();_minimumWidths.Clear();
        _bestValuePending=null;_bestValueCursor=0;_bestValueCached=null;_bestValuePruned=false;
        _metrics=new MetricWorkspace(_p.Width,_p.Height);
        _totalArea=items.Sum(i=>i.Area);_fixedArea=_p.Fixed.Sum(q=>q.Mask.Area);_usableCount=0;
        foreach(bool usable in _p.Usable)if(usable)_usableCount++;
        // An insertion or V7 refill child must keep its existing score even
        // when its temporary packing problem has fixed placements.
        _obstacleVisualActive=!insertion&&(_p.Fixed.Count!=0||_usableCount!=(long)_p.Width*_p.Height);
        foreach(var i in items)_minimumWidths.Add(i,i.Orientations.Min(o=>o.Mask.Width));
        foreach(var i in items) _legalOrientations[i.StableId]=i.Orientations.GroupBy(o=>o.Mask.Signature,StringComparer.Ordinal).ToDictionary(g=>g.Key,g=>g.OrderBy(o=>o.GameOrientation).First(),StringComparer.Ordinal);
        _families=items.GroupBy(i=>Type(i)+"\u001e"+ShapeKey(i),StringComparer.Ordinal).OrderBy(g=>g.Key,StringComparer.Ordinal).Select(g=>new Family(g.Key,g.ToArray())).ToList();
        _interlockAnchors.Clear();foreach(var family in _families)if(family.Items.Length>1&&family.Items.Any(Anchor)&&Interlocking(family.Items[0]))foreach(var i in family.Items)_interlockAnchors.Add(i.StableId);
        var incoming=(original ?? items.Select(i=>At(i,i.OriginalX,i.OriginalY,i.OriginalMask!=null?new(i.OriginalOrientation,i.OriginalMask,false):i.Orientations.First(o=>o.GameOrientation==i.OriginalOrientation))).ToArray())
            .Select(q=>q with { Mask=Mask(q.Mask) }).OrderBy(q=>q.StableId,StringComparer.Ordinal).ToArray();
        if(!insertion&&!requireFresh&&!ValidateLayout(_p,incoming))throw new ArgumentException("Complete valid original snapshot required for rollback only.");
        _activeSession=new(this,incoming,insertion||requireFresh);return _activeSession;
    }
    public sealed record SearchProgress(LayoutResult Result,int Batch,long NewNodes,long TotalNodes,int NewCandidates,int TotalCandidates,
        int RawSolutions,bool Improved,bool Exhausted,bool CanContinue,string Reason);
    private sealed record SearchTick(Placement[]? Solution);
    private sealed class Route
    {
        public string Id="";public IEnumerator<SearchTick> Iterator=null!;public bool Done,Started;public long Nodes;
    }
    public sealed class SearchSession : IDisposable
    {
        private readonly object _gate=new();
        private readonly Native34Solver _owner;
        private readonly Placement[] _rollback;
        private CompactMemo? _compactMemo;
        internal bool FreshOnly=>_requireFresh;
        private readonly bool _requireFresh;
        private readonly HashSet<LayoutPoolKey> _seen=new();
        private readonly List<Route> _routes=new();
        private bool _seeded,_disposed,_candidateCap;private int _route,_batch,_raw,_quantumUsed,_unfinishedRoutes;
        private LayoutPoolKey? _bestKey;
        public long TotalNodes { get; private set; }
        private Placement[]? _compactContinuationInput;

        internal void SetCompactContinuationInput(IReadOnlyList<Placement>? previous)
        {
            _compactContinuationInput=_owner._runtimeTarget&&!_requireFresh?previous?.ToArray():null;
        }
        public int UniqueCandidates => _seen.Count;
        public string Diagnostic => _owner.Diagnostic;
        public bool CollectsDiagnostics => !_owner._gameTelemetryOff;
        public bool Exhausted => _seeded && _routes.All(r=>r.Done);
        public bool CanContinue => !_disposed && !_candidateCap && !Exhausted;
        internal SearchSession(Native34Solver owner,Placement[] rollback,bool requireFresh){_owner=owner;_rollback=rollback;_requireFresh=requireFresh;}
        private void Seeds(CancellationToken cancellation,InsertWork.Page? work)
        {
            if(_seeded)return;
            try
            {
                foreach(var layout in new[]{"shelf","compact","unit-tail"})
                foreach(var order in new[]{"item-area","family-area","height","width","cohort","category","constrained","small"})
                {
                    cancellation.ThrowIfCancellationRequested();
                    if(work?.Try(InsertWork.Stage.Seed)==false)throw new InsertWorkExhausted();
                    _owner.RunStage($"fresh:{layout}:{order}",()=>_owner.Shelf(order,"portrait",layout));
                }
            }
            catch(InsertWorkExhausted) when (work!=null)
            { /* Complete candidates from earlier seeds are still eligible. */ }
            if(_owner._defaultVisualActive) _owner.RunStage("default-visual-seeds", _owner.DefaultVisualSeeds);
            if(_owner._p.Items.Count==0)_owner.Add(Array.Empty<Placement>(),"fresh:empty");
            foreach(var key in _owner._pool.Keys)_seen.Add(key);
            foreach(var order in new[]{"item-area","height","constrained","small"})foreach(bool whole in new[]{true,false})
            {
                string id=$"resume:{order}:{(whole?"whole":"flexible")}";
                _routes.Add(new(){Id=id,Iterator=(_owner._wordRefill||_owner._defaultVisualActive?_owner.EnumerateWordRefill(order,whole):_owner.EnumerateFresh(order,whole)).GetEnumerator()});
            }
            _unfinishedRoutes=_routes.Count;_seeded=true;
        }
        public SearchProgress Advance(int nodeBudget=25000,int solutionBatch=64)
        {
            return Advance(nodeBudget,solutionBatch,CancellationToken.None);
        }
        internal SearchProgress Advance(int nodeBudget,int solutionBatch,CancellationToken cancellation,InsertWork.Page? insertionWork=null,bool cancelDetachedRefills=false)
        {
            lock(_gate)
            {
                _owner._insertionWork=insertionWork;
                try{return AdvanceCore(nodeBudget,solutionBatch,cancellation,insertionWork,cancelDetachedRefills);}
                finally{_owner._insertionWork=null;}
            }
        }
        private SearchProgress AdvanceCore(int nodeBudget,int solutionBatch,CancellationToken cancellation,InsertWork.Page? insertionWork,bool cancelDetachedRefills)
        {
            if(nodeBudget<1||solutionBatch<1)throw new ArgumentException("Positive work and solution batches required.");
            if(_disposed)throw new ObjectDisposedException(nameof(SearchSession));
            long nodesBefore=TotalNodes;int uniqueBefore=_seen.Count,rawBefore=_raw;
            cancellation.ThrowIfCancellationRequested();
            if(insertionWork!=null)
            {
                if(!_requireFresh)throw new InvalidOperationException("Insertion work is not a manual-sort budget.");
                if(!insertionWork.Try(InsertWork.Stage.Output,_owner._pool.Count))
                    return new(new(false,Array.Empty<Placement>(),default,false,false,TimeSpan.Zero,0,0),_batch++,0,TotalNodes,0,_seen.Count,0,false,Exhausted,false,"insert-work");
            }
            Seeds(cancellation,insertionWork);
            while(TotalNodes-nodesBefore<nodeBudget && _raw-rawBefore<solutionBatch && !_candidateCap && _unfinishedRoutes>0)
            {
                if(_quantumUsed==0)cancellation.ThrowIfCancellationRequested();
                var route=_routes[_route];
                if(route.Done){_route=(_route+1)%_routes.Count;_quantumUsed=0;continue;}
                if(insertionWork!=null)
                {
                    if(!route.Started&&!insertionWork.Try(InsertWork.Stage.Route))break;
                    route.Started=true;
                    if(!insertionWork.Try(InsertWork.Stage.Node))break;
                }
                try
                {
                    if(!route.Iterator.MoveNext())
                    {route.Done=true;_unfinishedRoutes--;route.Iterator.Dispose();_route=(_route+1)%_routes.Count;_quantumUsed=0;continue;}
                    _quantumUsed++;var tick=route.Iterator.Current;
                    if(tick.Solution==null){TotalNodes++;route.Nodes++;}
                    else
                    {
                        _raw++;_owner.ChargeInsert(InsertWork.Stage.CandidateKey,tick.Solution.Length);
                        var key=_owner.MakeLayoutKey(tick.Solution);
                        if(_seen.Add(key))_owner.Add(tick.Solution,route.Id,key);
                        else if(_owner._pool.ContainsKey(key))_owner.Add(tick.Solution,route.Id,key);
                        if(_seen.Count>=4096)_candidateCap=true;
                    }
                }
                catch(InsertWorkExhausted) when (insertionWork!=null){break;}
                if(_quantumUsed==128){_route=(_route+1)%_routes.Count;_quantumUsed=0;}
            }
            if(_owner._defaultVisualActive && !_candidateCap)
            {
                cancellation.ThrowIfCancellationRequested();
                if(cancelDetachedRefills)_owner.RunStage("default-rectangle-recovery",()=>_owner.DefaultRectangularRecovery(cancellation));
                else _owner.RunStage("default-rectangle-recovery",_owner.DefaultRectangularRecovery);
                _owner.RunStage("default-uniform-rows", _owner.DefaultUniformRows);
                _owner.RunStage("default-regular-groups", _owner.DefaultRegularGroupSeeds);
                cancellation.ThrowIfCancellationRequested();
                if(cancelDetachedRefills)_owner.RunStage("default-gun-repair",()=>_owner.DefaultGunRepairSeeds(cancellation));
                else _owner.RunStage("default-gun-repair",_owner.DefaultGunRepairSeeds);
                cancellation.ThrowIfCancellationRequested();
                _owner.RunStage("default-interlock-refine", _owner.RefineDefaultInterlocks);
                _owner.RunStage("default-band-order-refine", _owner.RefineDefaultBandOrder);
                _owner.RunStage("default-tail-refine", _owner.RefineDefaultTail);
                _owner.RunStage("default-left-group-refine", _owner.RefineDefaultLeftGroups);
                _owner.RunStage("default-upper-pocket-refine", _owner.RefineDefaultUpperPockets);
                _owner.RunStage("default-left-row-refine", _owner.RefineDefaultLeftRows);
                foreach(var key in _owner._pool.Keys)_seen.Add(key);
                if(_seen.Count>=4096)_candidateCap=true;
            }
            cancellation.ThrowIfCancellationRequested();
            // Mandatory ranking/validation was prepaid before accepting each candidate.
            // Do not stop halfway through validating an already accepted prefix.
            if(insertionWork!=null)_owner._insertionWork=null;
            var ranks=_owner.RankAndRetain();
            Ranked? best=ranks.FirstOrDefault();
            if(_owner._obstacleVisualActive&&_owner._p.Fixed.Count>=2&&best!=null)best=_owner.ChooseObstacleRoom(ranks,best);

            var previous=_compactContinuationInput;
            _compactContinuationInput=null;
            var polished=best?.Q;
            bool heldReference=false,adoptedBands=false;
            if(_owner._runtimeTarget&&!_requireFresh&&best!=null)
            {
                var first=best;
                _owner._compactClick=new(_compactMemo??=new(_owner._p));
                try
                {
                    best=_owner.SelectSpaceCandidate(ranks,first,cancellation,out var counts);
                    polished=best.Q;
                    if(counts.A>0)
                    {
                        polished=_owner.SelectMemoizedWholeColumn(polished,counts,cancellation,out var afterColumn);
                        counts=afterColumn??counts;
                    }
                    if(counts.Enclosed>0)
                    {
                        var board=_owner._spaceGateBoard!;
                        counts=_owner.MeasureSpaceGate(board,polished,restoreBoard:true);
                        polished=_owner.MoveEnclosedWholeGroups(polished,counts,cancellation);
                    }
                    var beforeC1=polished;
                    if(previous!=null&&ValidateLayout(_owner._p,previous))
                    {
                        var board=_owner._spaceGateBoard!;
                        bool mayContinue=SpaceGateBoard.Passes(_owner.MeasureSpaceGate(board,previous),
                            _owner.MeasureSpaceGate(board,polished),true);
                        if(!mayContinue||LayoutHeight(polished)>=LayoutHeight(previous))polished=previous;
                    }
                    polished=_owner.SelectFinalCompact(ranks,first,polished,previous,beforeC1,cancellation,out heldReference);
                    var beforeRows=polished;
                    polished=_owner.ChooseFinalRows(polished,cancellation);
                    adoptedBands=!ReferenceEquals(beforeRows,polished);
                }
                finally { _owner._compactClick=null; }
            }
            if(_owner._obstacleVisualActive&&_owner._p.Fixed.Count>0&&best!=null)
            {
                polished=_owner.PolishObstacleLayout(best.Q);
                polished=_owner.SelectLessFragmented(ranks,best,polished);
                polished=_owner.PolishObstacleLayout(polished,2);
                polished=_owner.TranslateObstacleBands(polished);
            }
            cancellation.ThrowIfCancellationRequested();
            var selectedKey=ReferenceEquals(polished,best?.Q)?best?.Key:_owner.MakeLayoutKey(polished!);
            bool improved=selectedKey!=null&&!selectedKey.Equals(_bestKey);_bestKey=selectedKey;
            // Insertion has no complete original union: never manufacture a
            // rollback layout containing items still in another inventory.
            if(best==null&&_requireFresh)
            {

                var missing=new LayoutResult(false,Array.Empty<Placement>(),default,false,false,TimeSpan.Zero,0,0);
                return new(missing,_batch++,TotalNodes-nodesBefore,TotalNodes,_seen.Count-uniqueBefore,_seen.Count,_raw-rawBefore,false,Exhausted,CanContinue,_owner._obstacleVisualActive?"no-complete-fixed-placement-layout":"no-complete-insertion-layout");
            }
            var output=(polished??_rollback).ToArray();
            if(!ValidateLayout(_owner._p,output))throw new InvalidOperationException("Final immutable geometry validation failed.");
            // The private insertion adapter consumes the placement result,
            // never a diagnostic digest for each discarded candidate.
            if(insertionWork==null&&!_owner._childSummaryOnly&&!_owner._gameTelemetryOff)_owner.TraceRetained(ranks,best);
            // The final Measure is intentionally retained. It populates the
            // same persistent cache before the next Advance. Only formatting
            // it is pure telemetry. Keep both explicit validation passes.
            var m=ReferenceEquals(polished,best?.Q)?best?.M??_owner.Measure(output):_owner.Measure(output);
            var score=_owner._childSummaryOnly||_owner._gameTelemetryOff?ValidatePrivateChildProblem(_owner._p):DeterministicSolver.Evaluate(_owner._p,output);
            var space=DeterministicSolver.EvaluateSpaceMetrics(_owner._p,output);
            bool noNewResult=heldReference&&!adoptedBands;
            string reason=noNewResult?"n7-held-reference":adoptedBands?"n7-row-bands-selected":best==null?"no-fresh-complete-layout":_candidateCap?"candidate-memory-cap":Exhausted?"generated-search-space-exhausted":improved?"fresh-best-selected":"no-better-candidate-this-batch";

            if(insertionWork==null&&!_owner._childSummaryOnly&&!_owner._gameTelemetryOff)_owner.Diagnostic=$"engine=global313-session, batch={_batch}, newNodes={TotalNodes-nodesBefore}, totalNodes={TotalNodes}, unique={_seen.Count}, retained={_owner._pool.Count}, rawSolutions={_raw}, source=fresh-only, reason={reason}, after=[{Summary(m)}], routes=[{string.Join(';',_routes.Select(r=>$"{r.Id}:nodes={r.Nodes}:done={r.Done}"))}]";
            var result=new LayoutResult(true,output,score,best==null||noNewResult,false,TimeSpan.Zero,space.holes,space.narrow);
            return new(result,_batch++,TotalNodes-nodesBefore,TotalNodes,_seen.Count-uniqueBefore,_seen.Count,_raw-rawBefore,improved,Exhausted,CanContinue,reason);
        }
        public void Dispose()
        {
            lock(_gate)
            {
                if(_disposed)return;
                foreach(var r in _routes)r.Iterator.Dispose();
                _routes.Clear();_compactMemo?.Clear();_owner._compactClick=null;_disposed=true;
            }
        }
    }
    private IEnumerable<SearchTick> EnumerateFresh(string order,bool whole)
    {
        if(_budgetedInsertWords){foreach(var tick in EnumerateInsertWords(order,whole))yield return tick;yield break;}
        if(_wordRefill||_defaultVisualActive){foreach(var tick in EnumerateWordRefill(order,whole))yield return tick;yield break;}
        int W=_p.Width,H=_p.Height;BigInteger full=(BigInteger.One<<checked(W*H))-1,initial=0;
        for(int y=0;y<H;y++)for(int x=0;x<W;x++)if(!_p.Usable[x,y])initial|=BigInteger.One<<(y*W+x);
        foreach(var c in Cells(_p.Fixed))initial|=BigInteger.One<<(c.Y*W+c.X);
        var groups=OrderedFamilies(order);var counts=groups.Select(g=>g.Items.Length).ToArray();var patterns=new List<(int Count,PackedTemplate P)>[groups.Length];
        var radix=new BigInteger[groups.Length];BigInteger multiplier=1,code=0;
        for(int gi=0;gi<groups.Length;gi++)
        {
            radix[gi]=multiplier;code+=multiplier*counts[gi];multiplier*=counts[gi]+1;patterns[gi]=new();
            foreach(int count in whole?new[]{counts[gi]}:Enumerable.Range(1,counts[gi]).Reverse())
                foreach(var t in Templates(groups[gi].Items.Take(count).ToArray(),"portrait"))
                {
                    if(_insertionWork!=null)ChargeInsert(InsertWork.Stage.TemplatePacking,t.Items.Sum(x=>x.Mask.Area));
                    patterns[gi].Add((count,Pack(t)));
                }
            ChargeInsert(InsertWork.Stage.TemplateOrder,patterns[gi].Count);
            patterns[gi]=patterns[gi].OrderByDescending(t=>t.Count).ThenBy(t=>t.P.T.Rows).ThenBy(t=>t.P.T.Landscape).ThenBy(t=>t.P.T.Height).ThenBy(t=>t.P.T.Width).ToList();
        }
        var anchors=groups.Select(g=>g.Items.Any(Anchor)?0:1).ToArray();var path=new List<SearchChoice>();
        var dead=new HashSet<SearchState>();long solutions=0;
        Placement[] Materialize(SearchChoice c)
        {
            var qs=c.Pattern.T.Items;var q=new Placement[qs.Length];for(int i=0;i<qs.Length;i++){var item=groups![c.Gi].Items[c.Offset+i];q[i]=At(item,qs[i].X+c.X,qs[i].Y+c.Y,_legalOrientations[item.StableId][qs[i].Mask.Signature]);}return q;
        }
        string ChoiceKey(SearchChoice choice)
        {
            // groups.Items inherits CreateSession's ordinal StableId order.
            // Exactly the same identity/orientation mapping as Materialize, but
            // no throwaway Placement[] or Placement records just for comparison.
            var text=new System.Text.StringBuilder();var qs=choice.Pattern.T.Items;
            for(int i=0;i<qs.Length;i++)
            {
                if(i!=0)text.Append('|');
                var item=groups![choice.Gi].Items[choice.Offset+i];
                var direction=_legalOrientations[item.StableId][qs[i].Mask.Signature];
                AppendKey(text,item.StableId,qs[i].X+choice.X,qs[i].Y+choice.Y,direction.GameOrientation,direction.Mask.Signature);
            }
            return text.ToString();
        }
        int Compare(SearchChoice a,SearchChoice b)
        {
            int c=a.Continuation.CompareTo(b.Continuation);if(c!=0)return c;c=a.Anchor.CompareTo(b.Anchor);if(c!=0)return c;
            c=b.Count.CompareTo(a.Count);if(c!=0)return c;c=a.Pattern.T.Rows.CompareTo(b.Pattern.T.Rows);if(c!=0)return c;
            c=a.Pattern.T.Landscape.CompareTo(b.Pattern.T.Landscape);if(c!=0)return c;c=a.Gi.CompareTo(b.Gi);if(c!=0)return c;
            c=StringComparer.Ordinal.Compare(a.TieKey??=ChoiceKey(a),b.TieKey??=ChoiceKey(b));return c!=0?c:a.Sequence.CompareTo(b.Sequence);
        }
        IEnumerable<SearchTick> Dfs(BigInteger occupied,BigInteger remainingCode,int area,int holes,int last)
        {
            yield return new(null); // A real suspension point, counted once across all calls.
            if(area==0)
            {
                ChargeInsert(InsertWork.Stage.CandidateKey,_p.Items.Count);
                solutions++;yield return new(path.SelectMany(Materialize).ToArray());yield break;
            }
            var state=new SearchState(occupied,remainingCode);if(dead.Contains(state))yield break;
            var free=full^occupied;if(free.IsZero)yield break;int first=LowestBit(free),fx=first%W,fy=first/W;
            long priorSolutions=solutions;var choices=new List<SearchChoice>();
            for(int gi=0;gi<groups.Length;gi++)if(counts[gi]>0)
            {
                if(_insertionWork!=null)ChargeInsert(InsertWork.Stage.RouteChoices,patterns[gi].Count);
                foreach(var entry in patterns[gi])
                {
                    if(entry.Count>counts[gi])continue;var packed=entry.P;var t=packed.T;int x=fx-packed.First.X,y=fy-packed.First.Y;
                    if(x<0||y<0||x+t.Width>W||y+t.Height>H)continue;var bits=packed.Bits<<(y*W+x);if((bits&occupied)!=0)continue;
                    choices.Add(new(){Gi=gi,Count=entry.Count,X=x,Y=y,Offset=groups[gi].Items.Length-counts[gi],Pattern=packed,Bits=bits,Anchor=anchors[gi],Continuation=gi==last?0:1,Sequence=choices.Count});
                }
            }
            ChargeInsert(InsertWork.Stage.ChoiceOrder,choices.Count);
            choices.Sort(Compare);
            foreach(var c in choices)
            {
                counts[c.Gi]-=c.Count;path.Add(c);
                foreach(var tick in Dfs(occupied|c.Bits,remainingCode-radix[c.Gi]*c.Count,area-groups[c.Gi].Items[0].Area*c.Count,holes,c.Gi))yield return tick;
                path.RemoveAt(path.Count-1);counts[c.Gi]+=c.Count;
            }
            if(holes>0)foreach(var tick in Dfs(occupied|(BigInteger.One<<first),remainingCode,area,holes-1,last))yield return tick;
            // Only fully explored IMPOSSIBLE subtrees are memoized. Memoizing a
            // viable occupancy state would hide alternative typed arrangements.
            if(priorSolutions==solutions && dead.Count<60000)dead.Add(state);
        }
        int leftArea=groups.Sum(g=>g.Items.Sum(i=>i.Area)),holes=W*H-CountBits(initial)-leftArea;
        if(holes>=0)foreach(var tick in Dfs(initial,code,leftArea,holes,-1))yield return tick;
    }
}
