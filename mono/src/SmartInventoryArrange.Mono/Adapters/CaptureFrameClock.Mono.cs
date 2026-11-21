using UnityEngine;

namespace SmartInventoryArrange;

// A frame sample is the completed Unity frame, not an individual arrange operation.
internal static class CaptureFrameClock
{
    private static readonly double[] Idle=new double[21],Scratch=new double[21];
    private static int _frame=int.MinValue,_lastIdle=int.MinValue,_count,_next;
    private static double _last;
    internal static bool Valid(double value)=>value>0&&!double.IsNaN(value)&&!double.IsInfinity(value);
    internal static double Delta()
    {
        int frame=Time.frameCount;
        if(_frame!=frame){_frame=frame;_last=Time.unscaledDeltaTime*1000d;}
        return _last;
    }
    internal static void SampleIdle()
    {
        if(SmartArrangeMod.Busy||PostInsertArrange.Active||ArrangeUndo.Running||ArrangeUndo.NativeSorting||!Application.isFocused)return;
        var d=Delta();
        if(_lastIdle==_frame||!Valid(d))return;
        _lastIdle=_frame;Idle[_next]=d;_next=(_next+1)%Idle.Length;
        if(_count<Idle.Length)_count++;
    }
    internal static double Baseline()
    {
        Array.Copy(Idle,Scratch,_count);
        return Median(Scratch,_count);
    }
    internal static double Median(double[] buffer,int count)
    {
        if(count==0)return 0;
        Array.Sort(buffer,0,count);
        return (buffer[(count-1)/2]+buffer[count/2])/2;
    }
    internal static void Reset()
    {_lastIdle=_frame=int.MinValue;_count=_next=0;_last=0;}
}
