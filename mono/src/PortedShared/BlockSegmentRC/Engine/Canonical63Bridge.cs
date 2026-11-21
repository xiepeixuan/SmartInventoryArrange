using Core63 = SiaCanon63.Core;

namespace SmartInventoryArrange.Core;

/// <summary>Namespace-isolated, source-verified .63; .58 remains the primary engine in this assembly.</summary>
public static class Canonical63Bridge
{
    public sealed record Result(Placement[] Placements,double SeedMs,double SolveMs,string SeedKind,string Reason,bool Restarted);
    private static Core63.ShapeMask Mask(ShapeMask m)=>new(m.Cells.Select(c=>new Core63.Cell(c.X,c.Y)));
    internal static Result Run(LayoutProblem p,CancellationToken cancel)
    {
        // The blind arm's Normalize/greedy/fresh-only calls, not a seed from R2 or the caller.
        var foreign=new Core63.LayoutProblem
        {
            Width=p.Width,Height=p.Height,Usable=p.Usable,CategoryOrder=p.CategoryOrder,
            Items=p.Items.Select(i=>new Core63.LayoutItem
            {
                StableId=i.StableId,ItemId=i.ItemId,PrimaryCategory=i.PrimaryCategory,
                Categories=i.Categories,VisualPriority=i.VisualPriority,
                Orientations=i.Orientations.Select(o=>new Core63.Orientation(o.GameOrientation,Mask(o.Mask),o.Rotated)).ToArray()
            }).ToArray(),
            Fixed=p.Fixed.Select(z=>new Core63.Placement(z.StableId,z.X,z.Y,z.GameOrientation,Mask(z.Mask),z.Category,z.Rotated)).ToArray()
        };
        var z=Core63.CanonicalLegacy.Cold(foreign,cancel:cancel);
        var q=z.Placements.Select(a=>new Placement(a.StableId,a.X,a.Y,a.GameOrientation,
            new ShapeMask(a.Mask.Cells.Select(c=>new Cell(c.X,c.Y))),a.Category,a.Rotated)).ToArray();
        return new(q,z.BootstrapMs,z.ReferenceMs,z.SeedKind,z.Reason,z.Restarted);
    }
}
