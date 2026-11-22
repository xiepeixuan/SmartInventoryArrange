namespace SmartInventoryArrange.Core;

// Lookup uses ONLY usable cells on the first ranked reflow page and the
// number of available target pages. Time, frame rate and item types cannot
// change a row or budget. The calibration tables live with the replay report.
internal static class InsertBudgetTable
{
    internal readonly record struct Rule(int EquivalentMs,int LocalPages,bool Extra);
    internal static int Usable(bool[,] board)
    {
        int usable=0;
        foreach(bool cell in board)if(cell)usable++;
        return usable;
    }
    internal static int Tier(int usable)=>usable<=100?0:usable<=300?1:2;
    internal static string Label(int tier)=>tier==0?"le100":tier==1?"101to300":"gt300";
    internal const int MinimumEquivalentMs=100;
    internal static int TargetMs(int tier,int lightPages)=>Math.Min(800,(tier==0?150:tier==1?300:600)+50*Math.Max(0,lightPages-1));
    // Largest tested F=2.0 budgets that passed the solver-only per-request estimate.
    // Closed columns are physical target pages 2, 3, 4, and 5-or-more.
    private static readonly Rule[] Single={new(275,1,false),new(700,1,false),new(700,1,false)};
    private static readonly Rule[,] Hidden=
    {
        {new(700,2,false),new(700,3,true),new(700,2,false),new(700,1,false)},
        {new(700,2,true),new(700,3,true),new(700,2,false),new(700,5,true)},
        {new(700,2,true),new(700,3,true),new(700,4,true),new(700,5,true)},
    };
    internal static Rule Get(int usable,int pages)
    {
        int tier=Tier(usable);
        return pages<=1?Single[tier]:Hidden[tier,Math.Min(5,pages)-2];
    }
}
