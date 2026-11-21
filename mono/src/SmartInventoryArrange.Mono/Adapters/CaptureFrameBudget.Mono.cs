using System.Diagnostics;
namespace SmartInventoryArrange;

// Cooperative scheduling, never a hard deadline: a single native callback and
// the final atomic validation can exceed the budget. No background native reads.
internal sealed class CaptureFrameBudget
{
    private readonly Stopwatch _slice=new();
    private double _budgetMs;
    private int _deferred;
    private readonly bool _adaptive;
    internal CaptureFrameBudget(bool adaptive=false)=>_adaptive=adaptive;
    internal double BudgetMs=>_budgetMs;
    internal bool BeginFrame(double previousFrameMs,bool dragging,bool scrolling)
    {
        if(_adaptive)
        {
            // Only the completed frame's delta affects the live slice; there is
            // no idle sampler, baseline, frame history, or profiling output.
            if(dragging)return false;
            _budgetMs=previousFrameMs>=28?1:previousFrameMs>=20?2:4;
            _slice.Restart();return true;
        }
        // Never capture through an active item drag. Scroll/slow-frame deferrals
        // are bounded so a sustained low frame rate cannot starve the operation.
        if(dragging||((scrolling||previousFrameMs>=25)&&_deferred++<3))
        {return false;}
        _deferred=0;
        _budgetMs=scrolling||previousFrameMs>=20?1:previousFrameMs>=15?2:3;
        _slice.Restart();return true;
    }
    internal bool RunSlice(IEnumerator<int> steps)
    {
        bool done;
        do{done=!steps.MoveNext();}while(!done&&steps.Current!=1&&CanContinue());
        return done;
    }
    internal bool CanContinue()=>_slice.Elapsed.TotalMilliseconds<_budgetMs;
    internal void EndFrame()
    {
        _slice.Stop();
    }
}
