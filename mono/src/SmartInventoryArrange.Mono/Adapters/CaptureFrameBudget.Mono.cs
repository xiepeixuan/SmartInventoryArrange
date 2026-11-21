using System.Diagnostics;
namespace SmartInventoryArrange;

// Cooperative scheduling, never a hard deadline: a single native callback and
// the final atomic validation can exceed the budget. No background native reads.
internal sealed class CaptureFrameBudget
{
    private readonly Stopwatch _slice=new();
    private double _budgetMs;
    private int _deferred;
    private readonly double _baseline;
    private readonly double[]? _recent;
    private int _count;
    private double _feedbackBudget=4;
    // Other inventory operations and the A arm deliberately retain test.2.
    internal CaptureFrameBudget(){}
    internal CaptureFrameBudget(double baseline)
    {_baseline=baseline;_recent=new double[9];}
    internal int Slices {get;private set;}
    internal int PausedFrames {get;private set;}
    internal double ActiveMs {get;private set;}
    internal double MaxSliceMs {get;private set;}
    internal double BudgetMs=>_budgetMs;
    internal bool BeginFrame(double previousFrameMs,bool dragging,bool scrolling)
    {
        if(_recent!=null)
        {
            if(dragging){PausedFrames++;return false;}
            if(PlayerFrameClock.Valid(previousFrameMs))
            {
                _recent[_count++]=previousFrameMs;
                if(_count==_recent.Length)
                {
                    if(_baseline>0&&PlayerFrameClock.Median(_recent,_count)>1.2*_baseline)
                        _feedbackBudget=Math.Max(1,_feedbackBudget/2);
                    _count=0;
                }
            }
            _budgetMs=_feedbackBudget;_slice.Restart();return true;
        }
        // Never capture through an active item drag. Scroll/slow-frame deferrals
        // are bounded so a sustained low frame rate cannot starve the operation.
        if(dragging||((scrolling||previousFrameMs>=25)&&_deferred++<3))
        {PausedFrames++;return false;}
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
        _slice.Stop();double ms=_slice.Elapsed.TotalMilliseconds;
        Slices++;ActiveMs+=ms;MaxSliceMs=Math.Max(MaxSliceMs,ms);
    }
}
