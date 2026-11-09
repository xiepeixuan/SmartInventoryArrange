using System.Threading;

namespace SmartInventoryArrange.Core;

// The exact requested anchor is part of immutable geometry, not a score.
internal sealed record FixedPlacementPlan(IReadOnlyList<Placement> Movables,int LocalMoves,bool KeepResidentPoses=false);
internal sealed class FixedPlacementSearch
{
    private readonly LayoutProblem _withoutAnchor;
    private readonly IReadOnlyList<Placement> _originals;
    internal LayoutProblem Problem {get;}
    internal Placement Anchor {get;}
    private FixedPlacementSearch(LayoutProblem before,LayoutProblem after,IReadOnlyList<Placement> originals,Placement anchor)
    { _withoutAnchor=before;Problem=after;_originals=originals;Anchor=anchor; }

    internal static FixedPlacementSearch? Create(LayoutProblem source,IReadOnlyList<Placement> originals,Placement exact)
    {
        var old=source.Fixed.SingleOrDefault(p=>p.StableId==exact.StableId);
        if(old==null||old.Mask.Area!=exact.Mask.Area||!Native34Solver.ValidateLayout(source,originals))return null;
        var other=source.Fixed.Where(p=>p.StableId!=exact.StableId).ToArray();
        var fixedAtTarget=other.Append(exact).ToArray();
        LayoutProblem With(IReadOnlyList<Placement> fixedItems,IReadOnlyList<LayoutItem> items)
            =>new(){Width=source.Width,Height=source.Height,Usable=source.Usable,Fixed=fixedItems,Items=items,CategoryOrder=source.CategoryOrder};
        if(!Native34Solver.ValidateLayout(With(fixedAtTarget,Array.Empty<LayoutItem>()),Array.Empty<Placement>()))return null;
        return new(With(other,source.Items),With(fixedAtTarget,source.Items),originals,exact);
    }

    internal static FixedPlacementSearch? Incoming(LayoutProblem source,IReadOnlyList<Placement> originals,Placement exact)
    {
        if(!Native34Solver.ValidateLayout(source,originals))return null;
        var target=new LayoutProblem{Width=source.Width,Height=source.Height,Usable=source.Usable,
            Fixed=source.Fixed.Append(exact).ToArray(),Items=source.Items,CategoryOrder=source.CategoryOrder};
        var fixedOnly=new LayoutProblem{Width=target.Width,Height=target.Height,Usable=target.Usable,Fixed=target.Fixed};
        return Native34Solver.ValidateLayout(fixedOnly,Array.Empty<Placement>())?new(source,target,originals,exact):null;
    }

    internal FixedPlacementPlan? Solve(bool vanillaOrientation,CancellationToken token,Func<LayoutResult,LayoutResult>? order=null)
    {
        token.ThrowIfCancellationRequested();
        if(Native34Solver.ValidateLayout(Problem,_originals))return new(_originals,0,true);
        var anchor=new LayoutItem{StableId=Anchor.StableId,PrimaryCategory=Anchor.Category,
            Orientations=new[]{new Orientation(Anchor.GameOrientation,Anchor.Mask,Anchor.Rotated)}};
        var local=new LocalInsertPlanner(_withoutAnchor,_originals,new[]{anchor},new(Anchor.X,Anchor.Y),
            ()=>token.IsCancellationRequested,exactDrop:true);
        if(local.Find(Array.Empty<Placement>(),1) is {} result&&result.Length==_originals.Count+1&&
            result[^1]==Anchor&&local.Moves>0)
        {
            var others=result.Take(_originals.Count).ToArray();
            if(Native34Solver.ValidateLayout(Problem,others))return new(others,local.Moves);
        }
        using var session=new Native34Solver{DefaultOrientationVisuals=vanillaOrientation}.CreateFixedPlacementSession(Problem);
        var solved=session.Advance(250000,64,token).Result;
        if(!solved.Complete)return null;
        solved=order?.Invoke(solved)??solved;
        token.ThrowIfCancellationRequested();
        if(!Native34Solver.ValidateLayout(Problem,solved.Placements))
            throw new InvalidOperationException("Fixed placement produced an invalid complete layout.");
        return new(solved.Placements,0);
    }
}
