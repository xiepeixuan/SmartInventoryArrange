using UnityEngine;
namespace SmartInventoryArrange;

// Independent from the orientation tip and from resettable player settings.
internal static class SettingsIntro
{
    internal const string MarkerFile="settings-intro-seen.txt";
    internal const string EnglishText="Did you know?\nPress {0} to open this mod's settings.\nBesides Smart Arrange in the right-click menu, you can bind shortcuts for one-key arranging and undo, keep items in their vanilla orientation, and use Keep-in-Place Arrange.\nThis tip appears only once.";
    private const string ChineseText="你知道吗\n按 {0} 打开本模组设置。\n除了右键智能排列，还可以绑定一键整理和撤销快捷键、让物品按原版方向摆放、使用“保留原位排列”。\n这条提示只出现一次。";
    private const double Duration=8;
    private static bool _initialized,_seen,_pending,_active,_painted,_pressed;
    private static double _remaining,_lastNow=-1;
    private static Rect _close;
    private static int _width,_height,_blockedFrame=-1,_lastPaintFrame=-1;
    private static bool SurfaceAvailable=>OrientationIntro.SurfaceAvailable&&ArrangeFeedback.CurrentNotice?.Outcome!=ArrangeOutcome.Running;
    internal static float RemainingFraction=>_active?(float)Math.Clamp(_remaining/Duration,0,1):0;

    internal static void Initialize(SettingsHotkeys keys)
    {
        ResetTransient();
        _initialized=true;
        try
        {
            _seen=ModHelper.ModDataFileExists(MonoDiagnostics.ModId,MarkerFile);
            // The model only contains valid, accepted saved bindings at initialization.
            if(keys.Open!=SettingsHotkey.DefaultOpen||keys.Arrange.Bound||keys.Undo.Bound)Consume();
        }
        catch(Exception ex){Suppress(ex);}
    }

    private static void Suppress(Exception ex)
    {
        _seen=true;
        MonoLog.Warning("Settings introduction suppressed: persistent marker unavailable ("+ex.GetType().Name+").");
    }

    private static bool Consume()
    {
        if(_seen)return false;
        _seen=true;
        try
        {
            if(ModHelper.ModDataFileExists(MonoDiagnostics.ModId,MarkerFile))return false;
            ModHelper.WriteModDataFileText(MonoDiagnostics.ModId,MarkerFile,"seen");
            if(ModHelper.ReadModDataFileText(MonoDiagnostics.ModId,MarkerFile)!="seen")
                throw new IOException("Settings introduction marker was not confirmed.");
            return true;
        }
        catch(Exception ex){Suppress(ex);return false;}
    }

    internal static void SettingsOpened()
    {
        ResetTransient();
        if(_initialized)Consume();
    }

    internal static void ArrangementFinished(ArrangeOutcome outcome)
    {
        if(_initialized&&!_seen&&outcome is ArrangeOutcome.Applied or ArrangeOutcome.Unchanged)_pending=true;
    }

    internal static string TryGetText(double now)
    {
        if(!_initialized||(!_active&&(!_pending||_seen))||!SurfaceAvailable)return "";
        if(!_active)
        {
            _pending=false;
            if(!Consume())return "";
            _active=true;_remaining=Duration;_lastNow=now;
            // Do not show a second introduction for the same arrangement.
            // An unconsumed orientation tip can be offered by a later success.
            OrientationIntro.ResetTransient();
        }
        return string.Format(GameLanguage.Text(ChineseText,EnglishText),SettingsRuntime.Gui?.Model.Open.ToString()??"F6");
    }

    internal static void Painted(Rect close)
    {
        _painted=true;_lastPaintFrame=Time.frameCount;_close=close;_width=Screen.width;_height=Screen.height;
    }

    internal static void Preempt(){if(_active)ResetTransient();}
    internal static void FocusChanged(){_lastNow=-1;_painted=false;_blockedFrame=_lastPaintFrame=-1;_pressed=false;}
    private static Vector2 Mouse(){var p=Input.mousePosition;return new(p.x,Screen.height-p.y);}
    private static bool CloseAvailable=>_active&&SurfaceAvailable&&_width==Screen.width&&_height==Screen.height&&_close.width>0&&_lastPaintFrame>=0&&Time.frameCount-_lastPaintFrame<=2;
    internal static bool BlocksPointerTail=>SmartArrangeMod.Lifecycle.Enabled&&Application.isFocused&&_blockedFrame==Time.frameCount;
    internal static bool BlocksPointer=>BlocksPointerTail||CloseAvailable&&_close.Contains(Mouse());

    internal static void Update(double now)
    {
        if(!_active)return;
        double elapsed=_lastNow<0?0:Math.Max(0,now-_lastNow);_lastNow=now;
        if(!Application.isFocused){_painted=false;_pressed=false;return;}
        if(!SurfaceAvailable){ResetTransient();return;}
        if(_painted)_remaining-=elapsed;
        _painted=false;
        if(_remaining<=0){ResetTransient();return;}
        if(!CloseAvailable){_pressed=false;return;}
        if(Input.GetMouseButtonDown(0))
        {_pressed=_close.Contains(Mouse());if(_pressed)_blockedFrame=Time.frameCount;}
        else if(!Input.GetMouseButton(0)&&!Input.GetMouseButtonUp(0))_pressed=false;
        if(Input.GetMouseButtonUp(0)&&_pressed)
        {
            _pressed=false;
            if(_close.Contains(Mouse())){_blockedFrame=Time.frameCount;ResetTransient();}
        }
    }

    internal static void ResetTransient()
    {
        _pending=_active=_painted=_pressed=false;_remaining=0;_lastNow=-1;_lastPaintFrame=-1;_close=default;
    }
}
