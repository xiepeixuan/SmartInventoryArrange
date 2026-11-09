using UnityEngine;
namespace SmartInventoryArrange;

// Exactly one bundled current announcement. Give a materially new announcement
// a new ID; a rebuild or copy edit must not reset the player's seen marker.
internal static class ReleaseNotice
{
    internal const string MarkerFile="release-notice-alt-placement-v1.txt";
    private const double Duration=8;
    private static bool _loaded,_checked,_pending,_active,_painted,_pressed;
    private static double _remaining,_lastNow=-1;
    private static Rect _close;
    private static int _width,_height,_blockedFrame=-1;

    private static bool Surface=>_loaded&&SettingsRuntime.ShowReleaseNotices&&OrientationIntro.SurfaceAvailable&&
        ItemMultiSelectHandler.current?.IsGroupDragging!=true&&PostInsertArrange.PendingCount==0&&!PostInsertArrange.Active&&
        ArrangeFeedback.CurrentNotice?.Outcome!=ArrangeOutcome.Running;
    internal static float RemainingFraction=>_active?(float)Math.Clamp(_remaining/Duration,0,1):0;
    internal static void GameLoaded()=>_loaded=true;
    internal static void SceneChanged(){_loaded=false;Cancel();}
    internal static void Initialize(){_checked=false;SceneChanged();}

    internal static void SmartArrangementFinished(ArrangeOutcome outcome)
    {
        if(_loaded&&SettingsRuntime.ShowReleaseNotices&&!_checked&&outcome is ArrangeOutcome.Applied or ArrangeOutcome.Unchanged)_pending=true;
    }
    internal static void Cancel(){_pending=false;Preempt();}

    internal static string TryGetText(double now)
    {
        if(!Surface||(!_active&&(!_pending||_checked)))return "";
        if(!_active)
        {
            _pending=false;_checked=true;
            try
            {
                if(ModHelper.ModDataFileExists(MonoDiagnostics.ModId,MarkerFile))return "";
                ModHelper.WriteModDataFileText(MonoDiagnostics.ModId,MarkerFile,"seen");
                if(ModHelper.ReadModDataFileText(MonoDiagnostics.ModId,MarkerFile)!="seen")return "";
            }
            catch(Exception ex){MonoLog.Warning("Release notice suppressed: "+ex.GetType().Name);return "";}
            _active=true;_remaining=Duration;_lastNow=now;
        }
        return GameLanguage.Text("新功能：按住 Alt 强制放置","New: Hold Alt to force placement")+"\n"+
            GameLanguage.Text("想把物品放到指定位置？拖动时按住 Alt 再松手，挡路的物品会自动让开；实在放不下，东西就保持原样。","Want to place an item exactly where you want it? Hold Alt while dropping it to move blocking items out of the way. If it still does not fit, nothing moves.")+"\n"+
            GameLanguage.Text("按 F6 打开设置，勾选「按住 Alt 强制放置」即可试用。","Press F6 to open the settings and enable “Hold Alt to force placement” to try it.");
    }

    internal static void Painted(Rect close){_painted=true;_close=close;_width=Screen.width;_height=Screen.height;}
    internal static void FocusChanged(){_lastNow=-1;_painted=false;_pressed=false;}
    private static Vector2 Mouse(){var p=Input.mousePosition;return new(p.x,Screen.height-p.y);}
    private static bool CanClose=>_active&&Surface&&_width==Screen.width&&_height==Screen.height&&_close.width>0;
    internal static bool BlocksPointer=>_blockedFrame==Time.frameCount||CanClose&&(_pressed||_close.Contains(Mouse()));
    internal static void Update(double now)
    {
        if(!_active)return;
        double elapsed=_lastNow<0?0:Math.Max(0,now-_lastNow);_lastNow=now;
        if(!Application.isFocused){_painted=false;_pressed=false;return;}
        if(!Surface){Preempt();return;}
        if(_painted)_remaining-=elapsed;
        _painted=false;
        if(_remaining<=0){Preempt();return;}
        if(!CanClose){_pressed=false;return;}
        if(Input.GetMouseButtonDown(0)&&_close.Contains(Mouse()))_pressed=true;
        if(_pressed)_blockedFrame=Time.frameCount;
        if(Input.GetMouseButtonUp(0)&&_pressed)
        {
            _pressed=false;
            if(_close.Contains(Mouse()))Preempt();
        }
    }
    internal static void Preempt()
    {
        if(_pressed)_blockedFrame=Time.frameCount;
        _active=_painted=_pressed=false;_remaining=0;_lastNow=-1;_close=default;
    }
}
