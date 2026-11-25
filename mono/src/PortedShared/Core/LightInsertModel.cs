namespace SmartInventoryArrange.Core;

// Geometry-only construction shared by live capture and synthetic startup warm-up.
internal static class LightInsertModel
{
    internal static (LayoutProblem Problem,Placement[] Originals) Build(int width,int height,bool[,] usable,
        List<(LayoutItem Model,Placement Pose)> movable,List<Placement> fixedItems)
    {
        // Keep stable ordinal ordering even for duplicate native serials.
        movable.Sort((a,b)=>string.CompareOrdinal(a.Model.StableId,b.Model.StableId));
        fixedItems.Sort((a,b)=>string.CompareOrdinal(a.StableId,b.StableId));
        var model=new LayoutProblem{Width=width,Height=height,Usable=usable,Items=movable.Select(m=>m.Model).ToArray(),Fixed=fixedItems};
        var originals=movable.Select(m=>m.Pose).ToArray();
        DeterministicSolver.ValidateProblem(model);
        if(!Native34Solver.ValidateLayout(model,originals))
            throw new InvalidOperationException("Lightweight inventory geometry is not a legal original layout.");
        return (model,originals);
    }
}
