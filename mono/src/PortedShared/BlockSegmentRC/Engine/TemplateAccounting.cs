using CoreTemplate = SiaTemplate63.Core;
using Local = SmartInventoryArrange.Core;

namespace SmartInventoryArrange.Core
{
    internal static class TemplateAccounting
    {
        internal sealed record Result(long TotalNodes,Placement[][] Layouts);
        internal static Result Run(LayoutProblem sub,GenerationWork? work,CancellationToken cancel)
        {
            // The instrumented clone is only for gun templates. Do not add a
            // per-iteration hook/dispatch cost to the canonical comparison or rotation.
            work?.Debit(WorkStage.Template,8000+2400L*sub.Items.Count+50L*sub.Usable.Length);
            var p=new CoreTemplate.LayoutProblem
            {
                Width=sub.Width,Height=sub.Height,Usable=sub.Usable,CategoryOrder=sub.CategoryOrder,
                Items=sub.Items.Select(i=>new CoreTemplate.LayoutItem
                {
                    StableId=i.StableId,ItemId=i.ItemId,PrimaryCategory=i.PrimaryCategory,Categories=i.Categories,
                    VisualPriority=i.VisualPriority,Orientations=i.Orientations.Select(o=>new CoreTemplate.Orientation(o.GameOrientation,
                        new CoreTemplate.ShapeMask(o.Mask.Cells.Select(c=>new CoreTemplate.Cell(c.X,c.Y))),o.Rotated)).ToArray(),
                }).ToArray()
            };
            var outer=CoreTemplate.TemplateAccounting.Active;
            try
            {
                CoreTemplate.TemplateAccounting.Active=work;
                var core=new CoreTemplate.Native34Solver{DefaultOrientationVisuals=true};
                var layouts=core.PackBlockTemplates(p,cancel);
                work?.Debit(WorkStage.Template,2800+1300L*p.Items.Count*layouts.Length);
                var q=layouts.Select(a=>a.Select(z=>new Placement(z.StableId,z.X,z.Y,z.GameOrientation,
                    new ShapeMask(z.Mask.Cells.Select(c=>new Cell(c.X,c.Y))),z.Category,z.Rotated)).ToArray()).ToArray();
                return new(0,q);
            }
            finally{CoreTemplate.TemplateAccounting.Active=outer;}
        }
    }
}

namespace SiaTemplate63.Core
{
    internal static class TemplateAccounting
    {
        [ThreadStatic] internal static Local.GenerationWork? Active;
        internal static void Step(long ns)=>Active?.Debit(Local.WorkStage.Template,ns);
    }

    public sealed partial class Native34Solver
    {
        // Use .63's already existing template and shelf kernels on the same
        // detached widths. A block subproblem does not need continuation,
        // whole-inventory refill DFS or the UI/session acceptance pipeline.
        internal Placement[][] PackBlockTemplates(LayoutProblem p,CancellationToken cancel)
        {
            using var detached=CreateFixedPlacementSession(p);
            if(_families.Count==1)
            {
                var templates=Templates(_families[0].Items,"portrait");
                foreach(var t in templates)
                {
                    cancel.ThrowIfCancellationRequested();
                    Add(t.Items,"block-kernel:family");
                }
            }
            foreach(var order in new[]{"height","item-area","constrained"})
            {
                cancel.ThrowIfCancellationRequested();
                RunStage("block-kernel:"+order,()=>Shelf(order,"portrait","compact"));
            }
            if(_families.Count>1)
            {
                RunStage("block-kernel:merge",()=>DefaultVisualShelf(OrderedFamilies("height"),true,0,_p.Width,false));
                RunStage("block-kernel:repair",DefaultGunRepairSeeds);
            }
            TemplateAccounting.Step(2500+2600L*_pool.Count);
            return RankAndRetain().Take(4).Select(x=>x.Q).ToArray();
        }
    }
}
