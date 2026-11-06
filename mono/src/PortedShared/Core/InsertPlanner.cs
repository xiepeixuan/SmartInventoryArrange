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
}

public sealed record InsertPlan(LayoutProblem Problem,IReadOnlyList<Placement> Placements,string[] IncomingIds,bool Complete,bool Direct,long Nodes,int Attempts,double SearchMs);

// Pure detached data only. No native object, Unity call or transfer is allowed.
public static class InsertPlanner
{
    public static InsertPlan Plan(LayoutProblem residents,IReadOnlyList<Placement> originals,IReadOnlyList<LayoutItem> incoming,Func<bool> cancelled,int nodeBudget=250000)
    {
        if(!Native34Solver.ValidateLayout(residents,originals))throw new ArgumentException("Resident snapshot must be complete and legal.");
        if(nodeBudget<1||incoming.Count==0)throw new ArgumentException("Incoming items and positive shared budget required.");
        var watch=Stopwatch.StartNew();long nodes=0;int attempts=0;
        var categoryOrder=new Dictionary<string,int>(residents.CategoryOrder,StringComparer.Ordinal);
        foreach(var c in incoming.Select(i=>i.PrimaryCategory).Distinct(StringComparer.Ordinal).OrderBy(x=>x,StringComparer.Ordinal))if(!categoryOrder.ContainsKey(c))categoryOrder[c]=categoryOrder.Count;
        LayoutProblem Union(LayoutItem[] extra)=>new(){Width=residents.Width,Height=residents.Height,Usable=residents.Usable,Fixed=residents.Fixed,Items=residents.Items.Concat(extra).ToArray(),CategoryOrder=categoryOrder};
        InsertPlan Done(LayoutProblem p,IReadOnlyList<Placement> q,LayoutItem[] extra,bool direct)=>new(p,q,extra.Select(i=>i.StableId).ToArray(),true,direct,nodes,attempts,watch.Elapsed.TotalMilliseconds);
        void Check(){if(cancelled())throw new OperationCanceledException("Insertion request superseded or cancelled.");}
        // Direct-space search preserves EVERY original position, even if it
        // does not match a currently enabled fresh-layout orientation policy.
        var used=new bool[residents.Width,residents.Height];
        foreach(var q in residents.Fixed.Concat(originals))foreach(var c in q.Mask.Cells)used[q.X+c.X,q.Y+c.Y]=true;
        var placed=originals.ToList();bool direct=true;
        foreach(var item in incoming)
        {
            Check();Placement? found=null;
            foreach(var o in item.Orientations)
            {
                for(int y=0;y+o.Mask.Height<=residents.Height&&found==null;y++)for(int x=0;x+o.Mask.Width<=residents.Width&&found==null;x++)
                {
                    if((x&31)==0)Check();
                    if(o.Mask.Cells.All(c=>residents.Usable[x+c.X,y+c.Y]&&!used[x+c.X,y+c.Y]))found=new(item.StableId,x,y,o.GameOrientation,o.Mask,item.PrimaryCategory,o.Rotated);
                }
                if(found!=null)break;
            }
            if(found==null){direct=false;break;}
            placed.Add(found);foreach(var c in found.Mask.Cells)used[found.X+c.X,found.Y+c.Y]=true;
        }
        if(direct){var p=Union(incoming.ToArray());if(!Native34Solver.ValidateLayout(p,placed))throw new InvalidOperationException("Direct insertion geometry invalid.");return Done(p,placed,incoming.ToArray(),true);}
        int free=0;foreach(bool u in residents.Usable)if(u)free++;
        free-=originals.Sum(q=>q.Mask.Area)+residents.Fixed.Sum(q=>q.Mask.Area);
        var small=incoming.OrderBy(i=>i.Area).ThenBy(i=>i.StableId,StringComparer.Ordinal).ToArray();int area=0,fit=0;
        foreach(var item in small){if(area+item.Area>free)break;area+=item.Area;fit++;}
        // Bounded subset choices, not a claim of maximum-cardinality packing.
        var sizes=new[]{incoming.Count,fit,Math.Max(1,fit/2),1}.Distinct().Where(n=>n>0&&n<=incoming.Count);
        foreach(int size in sizes)
        {
            Check();var extra=size==incoming.Count?incoming.ToArray():small.Take(size).ToArray();
            if(extra.Sum(i=>i.Area)>free)continue;
            var p=Union(extra);attempts++;
            using var session=new Native34Solver().CreateInsertionSession(p,originals,extra.Select(i=>i.StableId).ToArray());
            // Share the SAME finite node budget between subset attempts. Reserve
            // work for later subsets instead of spending everything on all-items.
            int allowance=Math.Min(nodeBudget-(int)nodes,Math.Max(1,nodeBudget/4));int spent=0;
            while(spent<allowance)
            {
                Check();var progress=session.Advance(Math.Min(25000,allowance-spent),16);spent+=(int)progress.NewNodes;nodes+=progress.NewNodes;
                if(progress.Result.Complete)return Done(p,progress.Result.Placements,extra,false);
                if(!progress.CanContinue||progress.NewNodes==0)break;
            }
            if(nodes>=nodeBudget)break;
        }
        return new(residents,Array.Empty<Placement>(),Array.Empty<string>(),false,false,nodes,attempts,watch.Elapsed.TotalMilliseconds);
    }
}
