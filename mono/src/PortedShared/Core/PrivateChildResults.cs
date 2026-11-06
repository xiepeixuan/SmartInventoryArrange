namespace SmartInventoryArrange.Core;

public sealed partial class Native34Solver
{
    private bool _resultOnlyRefillsEnabled=true;
    private bool _resultOnlyChild,_childSummaryOnly;
    // Only DefaultGunRepairSeeds/DefaultRectangularRecovery construct these
    // private children. Their consumers read placements/completeness, logical
    // progress and captured M/Value, never LayoutScore, trace or diagnostics.
    // Public/manual/InsertPlanner sessions always retain full results.
    private static bool CanOmitPrivateChildScore(LayoutProblem p)
    {
        long cells=(long)p.Width*p.Height,count=(long)p.Items.Count+p.Fixed.Count;
        // Score's checked Sum and pair counters cannot overflow this domain.
        // Non-null category lookups and complete validated geometry make the
        // omitted LayoutScore pure arithmetic/formatting, not a validation.
        // Unusual domains keep the exact original Evaluate/trace path.
        return cells<=32768&&count<=32768&&cells*count<=int.MaxValue&&count*count<=int.MaxValue
            &&p.Items.All(i=>i.PrimaryCategory!=null)&&p.Fixed.All(q=>q.Category!=null);
    }
    private static LayoutScore ValidatePrivateChildProblem(LayoutProblem p)
    {
        // Evaluate's explicit validation stays at the same result boundary.
        // EvaluateSpaceMetrics also remains UNCHANGED: its BuildOccupied has
        // independent bounds/disabled/overlap checks that must not be skipped.
        DeterministicSolver.ValidateProblem(p);
        return default;
    }
}
