namespace SmartInventoryArrange.Core;

/// <summary>Deterministic, measured work allowances, never wall-clock cutoffs.</summary>
public readonly record struct BudgetPlan(long Compatibility,long Slab,long Columns,long RootSlice,long MaxRootSlice,int MaxHeights,long CertifiedColumns=0,long CompatibilityExtension=0)
{
    public static BudgetPlan Research(LayoutProblem p)
    {
        // Fixed deployment profile. Capacity bins follow the click threshold;
        // measured work/time rates and reserve derivation are in TIMING.md.
        // No ID, baseline layout, prior pose, cache state, or elapsed time is a key.
        int cells=0;foreach(bool usable in p.Usable)if(usable)cells++;
        bool guns=p.Items.Any(i=>i.Categories.Contains("FIREARM",StringComparer.Ordinal));
        return (cells,guns) switch
        {
            (<=100,true) => new(800,1600,2500,160,600,3),
            (<=300,true) => new(1800,4200,6000,250,1000,3,2000),
            (_,true) => new(0,500000,500000,700,35000,4),
            (<=100,false) => new(26000,30000,6500,350,2000,3,6500),
            (<=300,false) => new(100000,118000,16000,1500,9000,4,24000),
            _ => new(0,500000,500000,1000,35000,4)
        };
    }
    public static BudgetPlan Zero => new(0,0,0,1,1,0);
}
