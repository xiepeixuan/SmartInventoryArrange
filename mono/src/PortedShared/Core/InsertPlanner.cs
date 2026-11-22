using System.Diagnostics;
namespace SmartInventoryArrange.Core;

public sealed partial class Native34Solver
{
    // Separate boundary. The existing manual CreateSession still demands a
    // complete valid rollback snapshot and follows its original path unchanged.
    public SearchSession CreateInsertionSession(LayoutProblem union,IReadOnlyList<Placement> residentOriginals,IReadOnlyCollection<string> incomingIds)
    {
        var ids=new HashSet<string>(incomingIds,StringComparer.Ordinal);
        // Only the private owned-child boundary uses the linear membership table.
        // External insertion keeps its original validation/exception order.
        var members=_borrowOwnedSnapshot?union.Items.Select(i=>i.StableId).ToHashSet(StringComparer.Ordinal):null;
        if(ids.Count==0||ids.Count!=incomingIds.Count||ids.Any(id=>members!=null?!members.Contains(id):!union.Items.Any(i=>i.StableId==id)))throw new ArgumentException("Insertion identities must be unique members of the union.");
        var residents=new LayoutProblem{Width=union.Width,Height=union.Height,Usable=union.Usable,Fixed=union.Fixed,Items=union.Items.Where(i=>!ids.Contains(i.StableId)).ToArray(),CategoryOrder=union.CategoryOrder};
        if(!ValidateLayout(residents,residentOriginals))throw new ArgumentException("Valid complete resident snapshot required for insertion.");
        return CreateSessionCore(union,residentOriginals,true);
    }

    internal SearchSession? StartBudgetedInsert(LayoutProblem p,IReadOnlyList<Placement> originals,string[] incoming,InsertWork.Page? work)
    {
        _insertionWork=work;
        try{return CreateInsertionSession(p,originals,incoming);}
        catch(InsertWorkExhausted) when(work!=null){return null;}
        finally{_insertionWork=null;}
    }
}

public sealed record InsertPlan(LayoutProblem Problem,IReadOnlyList<Placement> Placements,string[] IncomingIds,bool Complete,bool Direct,long Nodes,int Attempts,double SearchMs)
{
    public int LocalMoves {get;internal init;}
    public int LocalProbes {get;internal init;}
    public bool LocalBudgetLimited {get;internal init;}
    public string SearchStop {get;internal init;}="";
    internal int MaxByArea {get;init;}
}

// Pure detached data only. No native object, Unity call or transfer is allowed.
public static class InsertPlanner
{
    public static InsertPlan Plan(LayoutProblem residents,IReadOnlyList<Placement> originals,IReadOnlyList<LayoutItem> incoming,Func<bool> cancelled,int nodeBudget=250000)
        =>Plan(residents,originals,incoming,cancelled,nodeBudget,null);

    internal enum Pass { Combined, LocalOnly, GlobalOnly }

    private static (LayoutItem[] Sorted,int Fit) AreaBound(IReadOnlyList<LayoutItem> incoming,int free)
    {
        var small=incoming.OrderBy(i=>i.Area).ThenBy(i=>i.StableId,StringComparer.Ordinal).ToArray();
        int area=0,fit=0;
        foreach(var item in small){if(area+item.Area>free)break;area+=item.Area;fit++;}
        return (small,fit);
    }
    private static LayoutItem[][] CandidateSubsets(IReadOnlyList<LayoutItem> incoming,LayoutItem[] small,int fit,int free,int betterThan)
        =>new[]{incoming.Count,fit,Math.Max(1,fit/2),1}.Distinct().Where(n=>n>betterThan&&n<=incoming.Count)
            .Select(size=>size==incoming.Count?incoming.ToArray():small.Take(size).ToArray())
            .Where(extra=>extra.Sum(i=>i.Area)<=free).ToArray();

    // The adapter uses this BEFORE paying for full capture. Resident allowed
    // poses are not known here: test the incoming subset restriction only.
    internal static bool MightImprove(LayoutProblem page,IReadOnlyList<Placement> before,IReadOnlyList<LayoutItem> incoming,int betterThan)
    {
        return MightImproveCore(page,before,incoming,betterThan,null);
    }

    internal static bool MightImproveCore(LayoutProblem page,IReadOnlyList<Placement> before,IReadOnlyList<LayoutItem> incoming,
        int betterThan,InsertWork.Page? work)
    {
        if(work?.Try(InsertWork.Stage.Feasibility,FeasibilityUnits(page,incoming))==false)return false;
        var proof=new InsertFeasibility(page,before);
        var (small,fit)=AreaBound(incoming,proof.FreeAfterResidents);
        return work?.Proof==false||CandidateSubsets(incoming,small,fit,proof.FreeAfterResidents,betterThan).Any(proof.CouldPlace);
    }

    private static int FeasibilityUnits(LayoutProblem page,IEnumerable<LayoutItem> items)
    {
        // Each real mask has at most height bit-row shifts per occupied cell.
        // Wide grids use the explicit x/y fallback instead.
        long poses=0;
        foreach(var item in items)foreach(var o in item.Orientations)
            poses+=(long)o.Mask.Area*Math.Max(0,page.Height-o.Mask.Height+1)*
                (page.Width<=64?1:Math.Max(0,page.Width-o.Mask.Width+1));
        return (int)Math.Min(int.MaxValue,poses/8);
    }

    internal static InsertPlan Plan(LayoutProblem residents,IReadOnlyList<Placement> originals,IReadOnlyList<LayoutItem> incoming,Func<bool> cancelled,int nodeBudget,Cell? drop,Pass pass=Pass.Combined,InsertWork.Page? work=null,int betterThan=0)
    {
        if(nodeBudget<1||incoming.Count==0)throw new ArgumentException("Incoming items and positive shared budget required.");
        // Input, board construction, category preparation and final local
        // validation are paid before admitting any candidate.
        if(work?.Try(InsertWork.Stage.Input,incoming.Count)==false)return new(residents,Array.Empty<Placement>(),Array.Empty<string>(),false,false,0,0,0){SearchStop="input-budget"};
        if(!Native34Solver.ValidateLayout(residents,originals))throw new ArgumentException("Resident snapshot must be complete and legal.");
        long nodes=0;int attempts=0;
        var categoryOrder=new Dictionary<string,int>(residents.CategoryOrder,StringComparer.Ordinal);
        foreach(var c in incoming.Select(i=>i.PrimaryCategory).Distinct(StringComparer.Ordinal).OrderBy(x=>x,StringComparer.Ordinal))if(!categoryOrder.ContainsKey(c))categoryOrder[c]=categoryOrder.Count;
        LayoutProblem Union(LayoutItem[] extra)=>new(){Width=residents.Width,Height=residents.Height,Usable=residents.Usable,Fixed=residents.Fixed,Items=residents.Items.Concat(extra).ToArray(),CategoryOrder=categoryOrder};
        InsertPlan Done(LayoutProblem p,IReadOnlyList<Placement> q,LayoutItem[] extra,bool direct)=>new(p,q,extra.Select(i=>i.StableId).ToArray(),true,direct,nodes,attempts,0);
        bool localCapped=false;
        void Check(){if(cancelled())throw new OperationCanceledException("Insertion request superseded or cancelled.");}
        // Direct-space search preserves EVERY original position, even if it
        // does not match a currently enabled fresh-layout orientation policy.
        var used=new bool[residents.Width,residents.Height];
        foreach(var q in residents.Fixed.Concat(originals))foreach(var c in q.Mask.Cells)used[q.X+c.X,q.Y+c.Y]=true;
        var placed=originals.ToList();bool direct=pass!=Pass.GlobalOnly;
        foreach(var item in incoming)
        {
            if(pass==Pass.GlobalOnly)break;
            Check();Placement? found=null;
            foreach(var o in item.Orientations)
            {
                for(int y=0;y+o.Mask.Height<=residents.Height&&found==null&&!localCapped;y++)for(int x=0;x+o.Mask.Width<=residents.Width&&found==null;x++)
                {
                    if((x&31)==0)Check();
                    if(work?.Try(InsertWork.Stage.Direct,o.Mask.Area)==false){localCapped=true;break;}
                    bool fits=true;
                    foreach(var c in o.Mask.RawCells)if(!residents.Usable[x+c.X,y+c.Y]||used[x+c.X,y+c.Y]){fits=false;break;}
                    if(fits)found=new(item.StableId,x,y,o.GameOrientation,o.Mask,item.PrimaryCategory,o.Rotated);
                }
                if(found!=null||localCapped)break;
            }
            if(found==null){direct=false;break;}
            placed.Add(found);foreach(var c in found.Mask.Cells)used[found.X+c.X,found.Y+c.Y]=true;
        }
        if(direct){var p=Union(incoming.ToArray());if(!Native34Solver.ValidateLayout(p,placed))throw new InvalidOperationException("Direct insertion geometry invalid.");return Done(p,placed,incoming.ToArray(),true) with{SearchStop="direct",MaxByArea=incoming.Count};}
        int free=0;foreach(bool u in residents.Usable)if(u)free++;
        free-=originals.Sum(q=>q.Mask.Area)+residents.Fixed.Sum(q=>q.Mask.Area);
        var (small,fit)=AreaBound(incoming,free);
        InsertFeasibility? proof=null;
        if(work!=null&&!work.Stopped&&placed.Count==originals.Count&&pass!=Pass.GlobalOnly&&
            work.Try(InsertWork.Stage.Feasibility,FeasibilityUnits(residents,incoming)))
        {
            Check();proof=new InsertFeasibility(residents,originals);
            if(work.Proof&&!proof.AnyIncoming(incoming))
            {
                work.NoteEarlyStop();
                return new(residents,Array.Empty<Placement>(),Array.Empty<string>(),false,false,0,0,0)
                    {SearchStop="necessary-local",MaxByArea=0};
            }
        }
        int localProbes=0;bool localBudgetLimited=localCapped,globalBudgetLimited=false;
        Placement[]? localCandidate=null;LayoutItem[] localExtra=Array.Empty<LayoutItem>();int localMoves=0;
        if(pass!=Pass.GlobalOnly&&fit>0&&(originals.Count>0||incoming.Count>1))
        {
            Check();
            if(placed.Count-originals.Count==fit)
                localCandidate=placed.ToArray();
            else
            {
                if(work?.Try(InsertWork.Stage.LocalSetup)!=false)
                {
                    var local=new LocalInsertPlanner(residents,originals,incoming,drop,cancelled,work:work);
                    localCandidate=local.Find(placed,fit);localProbes=local.Probes;localBudgetLimited=local.BudgetLimited||work?.Stopped==true;localMoves=local.Moves;
                }
                else
                {
                    localBudgetLimited=true;
                    if(placed.Count>originals.Count)localCandidate=placed.ToArray();
                }
            }
            if(localCandidate!=null)
            {
                var ids=new HashSet<string>(localCandidate.Skip(originals.Count).Select(p=>p.StableId),StringComparer.Ordinal);
                localExtra=incoming.Where(i=>ids.Contains(i.StableId)).ToArray();
                if(localExtra.Length==fit)return LocalResult();
            }
        }
        InsertPlan LocalResult()
        {
            var p=Union(localExtra);
            if(!Native34Solver.ValidateLayout(p,localCandidate!))throw new InvalidOperationException("Local insertion geometry invalid.");
            return Done(p,localCandidate!,localExtra,localMoves==0) with
            {LocalMoves=localMoves,LocalProbes=localProbes,LocalBudgetLimited=localBudgetLimited,MaxByArea=fit,SearchStop=localExtra.Length==incoming.Count?"local":"local-partial"};
        }
        if(pass==Pass.LocalOnly)return localCandidate==null?new(residents,Array.Empty<Placement>(),Array.Empty<string>(),false,false,0,0,0)
            {LocalProbes=localProbes,LocalBudgetLimited=localBudgetLimited,MaxByArea=fit,SearchStop="local-exhausted"}:LocalResult();

        // Bounded subset choices, not a claim of maximum-cardinality packing.
        Check();
        if(work?.Try(InsertWork.Stage.Subsets,incoming.Count*4)==false)
            return localCandidate!=null?LocalResult():new(residents,Array.Empty<Placement>(),Array.Empty<string>(),false,false,0,0,0){SearchStop="subset-budget",MaxByArea=fit};
        var subsets=CandidateSubsets(incoming,small,fit,free,Math.Max(localExtra.Length,betterThan));
        // Retain the ENTIRE old subset list if there is any candidate.
        // Skipping single failed subsets would change the per-subset budget
        // slices and could change the outcome even with a sound geometry test.
        if(subsets.Length>0&&work!=null&&work.Try(InsertWork.Stage.Feasibility,
                (int)Math.Min(int.MaxValue,(long)subsets.Length*FeasibilityUnits(residents,residents.Items.Concat(incoming)))))
        {
            proof??=new InsertFeasibility(residents,originals);
            if(work.Proof&&!subsets.Any(extra=>proof.CouldPlace(residents.Items.Concat(extra).ToArray())))
            {
                work.NoteEarlyStop();
                if(localCandidate!=null)return LocalResult();
                return new(residents,Array.Empty<Placement>(),Array.Empty<string>(),false,false,0,0,0)
                    {SearchStop="necessary-global",MaxByArea=fit};
            }
        }
        for(int i=0;i<subsets.Length;i++)
        {
            Check();var extra=subsets[i];
            if(work?.Try(InsertWork.Stage.GlobalSetup,residents.Items.Count+extra.Length)==false){globalBudgetLimited=true;break;}
            var p=Union(extra);attempts++;
            using var session=new Native34Solver().StartBudgetedInsert(p,originals,extra.Select(i=>i.StableId).ToArray(),work);
            if(session==null){globalBudgetLimited=true;break;}
            // Reserve nodes only for real remaining attempts; unused nodes from
            // exhausted searches and integer remainders pass to later subsets.
            int allowance=Math.Max(1,(nodeBudget-(int)nodes)/(subsets.Length-i));int spent=0;
            bool canContinue=true;
            while(spent<allowance)
            {
                Check();var progress=session.Advance(Math.Min(25000,allowance-spent),16,CancellationToken.None,work);spent+=(int)progress.NewNodes;nodes+=progress.NewNodes;
                if(progress.Result.Complete)return Done(p,progress.Result.Placements,extra,false) with{LocalProbes=localProbes,LocalBudgetLimited=localBudgetLimited,MaxByArea=fit,SearchStop="global"};
                canContinue=progress.CanContinue;
                if(!progress.CanContinue||progress.NewNodes==0||work?.Stopped==true)break;
            }
            globalBudgetLimited|=canContinue&&spent>=allowance||work?.Stopped==true;
            if(nodes>=nodeBudget||work?.Stopped==true)break;
        }
        if(localCandidate!=null)return LocalResult();
        return new(residents,Array.Empty<Placement>(),Array.Empty<string>(),false,false,nodes,attempts,0)
        {LocalProbes=localProbes,LocalBudgetLimited=localBudgetLimited,MaxByArea=fit,SearchStop=subsets.Length==0?"insufficient-area":globalBudgetLimited?"global-budget":"routes-exhausted"};
    }
}
