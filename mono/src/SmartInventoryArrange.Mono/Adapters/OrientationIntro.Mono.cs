using UnityEngine;
namespace SmartInventoryArrange;

// Global mod data, never a save-slot/config/algorithm-version flag. Acknowledge
// before painting: persistence failure suppresses the optional tip, not sorting.
internal static class OrientationIntro
{
    internal const string MarkerFile="default-orientation-intro-seen.txt";
    private const double Duration=8;
    internal static float RemainingFraction=>_active?(float)Math.Max(0,Math.Min(1,_remaining/Duration)):0;
    private static bool _initialized,_seen,_blocked,_pending,_active,_painted,_closePressed;
    private static double _remaining,_lastNow=-1;
    private static Rect _closeBounds;
    private static int _closeWidth,_closeHeight,_blockedPointerFrame=-1,_lastPaintFrame=-1;
    private const string ChineseText="你知道吗：除枪械外，所有物品（比如肉块、针剂）都可以按原版方向摆放，不会被转成竖放。这次更新还大幅优化了这种排列方式的效果。\n按 {0} 打开设置，勾选\"物品不旋转，保持原版方向\"即可开启。\n这条提示只出现一次。\n这个功能还在完善中，欢迎试用并留言反馈，谢谢！";
    private const string EnglishText="Did you know? Except for firearms, all items (such as meat and syringes) can keep their vanilla orientation instead of being turned upright. This update greatly improves the results of this arrangement mode.\nPress {0} to open settings and enable \"Do not rotate items; keep vanilla orientation\".\nThis tip appears only once. This feature is still being improved. Please try it and leave your feedback. Thank you!";
    private static bool WorkActive=>SmartArrangeMod.Busy||SmartInsertController.PendingCount>0||OpenInventoryBatch.PendingCount>0||ArrangeUndo.Running||ArrangeUndo.NativeSorting;
    internal static bool SurfaceAvailable=>SmartArrangeMod.Lifecycle.Enabled&&Application.isFocused&&SettingsRuntime.Gui?.Model.IsOpen!=true&&!WorkActive&&!(ItemMouseDragHandler.current?.IsDraggingItem??false);

    internal static void Initialize()
    {
        ResetTransient();_initialized=true;
        if(!_seen&&!_blocked)
        {
            try{_seen=ModHelper.ModDataFileExists(MonoDiagnostics.ModId,MarkerFile);}
            catch(Exception ex){Block(ex);}
        }
        if(SettingsRuntime.DefaultOrientation)Acknowledge();
    }
    private static void Block(Exception error)
    {
        _seen=_blocked=true;
        MonoLog.Warning("Orientation introduction suppressed: persistent marker unavailable ("+error.GetType().Name+").");
    }
    private static bool Consume()
    {
        if(_seen||_blocked)return false;
        _seen=true; // Also prevents repeated attempts/reentrant display this session.
        try
        {
            if(ModHelper.ModDataFileExists(MonoDiagnostics.ModId,MarkerFile))return false;
            ModHelper.WriteModDataFileText(MonoDiagnostics.ModId,MarkerFile,"seen");
            if(!ModHelper.ModDataFileExists(MonoDiagnostics.ModId,MarkerFile)||ModHelper.ReadModDataFileText(MonoDiagnostics.ModId,MarkerFile)!="seen")
                throw new IOException("Introduction marker was not confirmed.");
            return true;
        }
        catch(Exception ex){Block(ex);return false;}
    }
    internal static void Acknowledge()
    {
        ResetTransient();
        if(_initialized)Consume();
    }
    internal static void ArrangementFinished(bool defaultOrientation,ArrangeOutcome outcome)
    {
        if(!_initialized)return;
        if(defaultOrientation||SettingsRuntime.DefaultOrientation){Acknowledge();return;}
        if(outcome is not (ArrangeOutcome.Applied or ArrangeOutcome.Unchanged)){_pending=false;return;}
        if(!_seen&&!_blocked)_pending=true;
    }
    internal static void Preempt(){if(_active)ResetTransient();}
    internal static string TryGetText(double now)
    {
        if(!_initialized||_blocked||(!_active&&(!_pending||_seen))||!SurfaceAvailable)return "";
        if(SettingsRuntime.DefaultOrientation){Acknowledge();return "";}
        if(!_active)
        {
            if(!_pending||!Consume()){_pending=false;return "";}
            _pending=false;_active=true;_painted=false;_remaining=Duration;_lastNow=now;
        }
        string key=SettingsRuntime.Gui?.Model.Open.ToString()??"F6";
        return string.Format(GameLanguage.Text(ChineseText,EnglishText),key);
    }
    internal static void Painted(Rect closeBounds)
    {
        if(!_active)return;
        _painted=true;_lastPaintFrame=Time.frameCount;_closeBounds=closeBounds;_closeWidth=Screen.width;_closeHeight=Screen.height;
    }
    internal static void FocusChanged(bool focused)
    {
        _lastNow=-1;_painted=false;_lastPaintFrame=_blockedPointerFrame=-1;
        _closePressed=false;
    }
    private static Vector2 Mouse(){var p=Input.mousePosition;return new(p.x,Screen.height-p.y);}
    private static bool CloseAvailable=>_active&&SurfaceAvailable&&_closeWidth==Screen.width&&_closeHeight==Screen.height&&_closeBounds.width>0&&_lastPaintFrame>=0&&Time.frameCount-_lastPaintFrame<=2;
    internal static bool BlocksPointerTail=>SmartArrangeMod.Lifecycle.Enabled&&Application.isFocused&&_blockedPointerFrame==Time.frameCount;
    internal static bool BlocksPointer=>BlocksPointerTail||CloseAvailable&&_closeBounds.Contains(Mouse());
    internal static void Update(double now)
    {
        if(!_initialized)return;
        double elapsed=_lastNow<0?0:Math.Max(0,now-_lastNow);_lastNow=now;
        if(!_seen&&SettingsRuntime.DefaultOrientation){Acknowledge();return;}
        if(!_active)return;
        if(!SmartArrangeMod.Lifecycle.Enabled||SettingsRuntime.Gui?.Model.IsOpen==true||WorkActive||(ItemMouseDragHandler.current?.IsDraggingItem??false))
        {ResetTransient();return;}
        if(!Application.isFocused){_painted=false;_closePressed=false;return;}
        if(_painted)_remaining-=elapsed;
        _painted=false;
        if(_remaining<=0){ResetTransient();return;}
        if(!CloseAvailable){_closePressed=false;return;}
        if(Input.GetMouseButtonDown(0))
        {_closePressed=_closeBounds.Contains(Mouse());if(_closePressed)_blockedPointerFrame=Time.frameCount;}
        else if(!Input.GetMouseButton(0)&&!Input.GetMouseButtonUp(0))_closePressed=false;
        if(Input.GetMouseButtonUp(0)&&_closePressed)
        {
            bool close=_closeBounds.Contains(Mouse());_closePressed=false;
            if(close){_blockedPointerFrame=Time.frameCount;ResetTransient();}
        }
    }
    internal static void ResetTransient()
    {
        _pending=_active=_painted=_closePressed=false;_remaining=0;_lastNow=-1;_lastPaintFrame=-1;_closeBounds=default;
        // _seen/_blocked intentionally survive scenes, disabling, and defaults.
    }
}
