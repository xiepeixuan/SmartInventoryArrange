using System.Diagnostics;
namespace SmartInventoryArrange;

// Cooperative scheduling, never a hard deadline: a single native callback and
// the final atomic validation can exceed the budget. No background native reads.
internal sealed class CaptureFrameBudget
{
    private readonly Stopwatch _slice=new();
    private double _budgetMs;
    private int _deferred;
    internal int Slices {get;private set;}
    internal int PausedFrames {get;private set;}
    internal double ActiveMs {get;private set;}
    internal double MaxSliceMs {get;private set;}
    internal double BudgetMs=>_budgetMs;
    internal bool BeginFrame(double previousFrameMs,bool dragging,bool scrolling)
    {
        // Never capture through an active item drag. Scroll/slow-frame deferrals
        // are bounded so a sustained low frame rate cannot starve the operation.
        if(dragging||((scrolling||previousFrameMs>=25)&&_deferred++<3))
        {PausedFrames++;return false;}
        _deferred=0;
        _budgetMs=scrolling||previousFrameMs>=20?1:previousFrameMs>=15?2:3;
        _slice.Restart();return true;
    }
    internal bool CanContinue()=>_slice.Elapsed.TotalMilliseconds<_budgetMs;
    internal void EndFrame()
    {
        _slice.Stop();double ms=_slice.Elapsed.TotalMilliseconds;
        Slices++;ActiveMs+=ms;MaxSliceMs=Math.Max(MaxSliceMs,ms);
    }
}
