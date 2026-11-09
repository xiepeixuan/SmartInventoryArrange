using SmartInventoryArrange.Core;
namespace SmartInventoryArrange;

internal sealed partial class InventoryTransaction
{
    internal sealed record FixedPlacementTarget(GameItem Item,GridShape TargetShape,FixedPlacementSearch Search,CapturedInputContext TargetInput,
        IReadOnlyList<(GameItem Item,string Geometry)> OtherFixed);

    internal FixedPlacementTarget? PrepareFixedPlacement(GameItem item,GridShape target)
    {
        NativeIdentity.AssertMainThread();
        if(!FixedPlacementController.EligibleItem(item)||!ReferenceEquals(item.parentInventory,_inventory))return null;
        var member=_capturedModels.SingleOrDefault(m=>ReferenceEquals(m.Item,item));
        if(member.Model==null)return null;
        var id=member.Model.StableId;
        var original=member.Movable?OriginalPlacements.Single(p=>p.StableId==id) with{Category="~fixed"}:
            Problem.Fixed.Single(p=>p.StableId==id);
        // Some machines expose a native machine type but no storage window.
        // Pin only this explicitly dragged instance for this operation; the
        // ordinary preserve-mode capture and all other fixed items are unchanged.
        var source=member.Movable?new LayoutProblem{Width=Width,Height=Height,Usable=Problem.Usable,
            Fixed=Problem.Fixed.Append(original).ToArray(),Items=Problem.Items.Where(i=>i.StableId!=id).ToArray(),
            CategoryOrder=Problem.CategoryOrder}:Problem;
        var residents=member.Movable?OriginalPlacements.Where(p=>p.StableId!=id).ToArray():OriginalPlacements;
        var native=ReadNativeMask(target);
        var requested=original with{X=target.minX+native.OffsetX-_originX,Y=target.minY+native.OffsetY-_originY,
            GameOrientation=target.orientation,Mask=native.Mask,Rotated=native.Mask.Width>native.Mask.Height};
        var search=FixedPlacementSearch.Create(source,residents,requested);
        if(search==null)return null;
        var other=_capturedModels.Where(m=>!m.Movable&&!ReferenceEquals(m.Item,item)).Select(m=>
            (m.Item,UndoInventory.Geometry(m.Item.modifiedShape))).ToArray();
        return new(item,target.Clone(),search,InputContext(item,target),other);
    }

    internal InsertUndo CreateAltPlacementUndo()
    {
        var undo=new InsertUndo{AltPlacement=true};
        foreach(var (item,shape) in _allOriginal)
            if(UndoInventory.Geometry(item.modifiedShape)!=UndoInventory.Geometry(shape))
                undo.Note(item,InsertUndo.Pose.Original(_inventory,item.unitCount,shape),InsertUndo.Pose.Read(item));
        return undo;
    }

    internal FixedPlacementPlan? PlanFixedPlacement(FixedPlacementSearch search,System.Threading.CancellationToken token)
        =>search.Solve(_defaultOrientation,token,result=>OrderInstances(result,search.Problem));

    internal void ApplyFixedPlacement(FixedPlacementTarget target,FixedPlacementPlan plan)
    {
        if(!Native34Solver.ValidateLayout(target.Search.Problem,plan.Movables))
            throw new InvalidOperationException("Fixed placement did not contain a complete legal layout.");
        ApplyCore(plan.Movables,plan.LocalMoves,target,plan.KeepResidentPoses);
    }
}
