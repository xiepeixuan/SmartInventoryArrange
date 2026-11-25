using UnityEngine;
namespace SmartInventoryArrange;

// Exactly one bundled current announcement. Give a materially new announcement
// a new ID; a rebuild or copy edit must not reset the player's seen marker.
internal static class ReleaseNotice
{
    internal const string MarkerFile="release-notice-tab-names-31772-v1.txt";
    private const double Duration=8;
    private static bool _loaded,_checked,_pending,_active,_painted,_pressed;
    private static double _remaining,_lastNow=-1;
    private static Rect _close;
    private static int _width,_height,_blockedFrame=-1,_lastPaintFrame=-1;

    private static bool Surface=>_loaded&&SettingsRuntime.ShowReleaseNotices&&OrientationIntro.SurfaceAvailable&&
        ItemMultiSelectHandler.current?.IsGroupDragging!=true&&PostInsertArrange.PendingCount==0&&!PostInsertArrange.Active&&
        ArrangeFeedback.CurrentNotice?.Outcome!=ArrangeOutcome.Running;
    internal static float RemainingFraction=>_active?(float)Math.Clamp(_remaining/Duration,0,1):0;
    internal static void GameLoaded()=>_loaded=true;
    internal static void SceneChanged(){_loaded=false;Cancel();}
    internal static void Initialize(){_checked=false;SceneChanged();}

    // All version notices share this trigger for either manual mod arrange mode.
    internal static void ManualArrangementFinished(ArrangeOutcome outcome)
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
        return GameLanguage.Russian?"Новое: выбор вкладки по её названию\nНазовите вкладку «Еда» или «Боеприпасы», и игра сначала попробует поместить подходящие предметы туда. По умолчанию выключено: F6 → Автоматические функции → «Выбирать вкладку по содержимому» → «Учитывать названия вкладок».\nФункция только появилась, и некоторые названия могут распознаваться неточно. Если предмет попал не туда, напишите название вкладки и предмета!":
            GameLanguage.Chinese?"新功能：放入仓库时可参考标签页名字\n把页命名为「食物」或「弹药」，拖入对应物品时就会优先尝试放进那一页。默认关闭，可在 F6 → 自动功能 →「放入仓库时按内容选页」下开启「参考标签页名字」。\n功能刚上线，个别页名可能识别不准。遇到放错页，欢迎留言告诉我页名和物品名！":
            "New: Use tab names when dropping items into storage\nName a tab “Food” or “Ammo” and matching items will try that tab first. Off by default. Enable “Use tab names” under F6 → Automatic features → “Choose storage tabs by contents”.\nThis feature is new, and some names may not be recognized correctly. If an item lands on the wrong tab, please tell me the tab name and item name!";
    }

    internal static void Painted(Rect close){_painted=true;_lastPaintFrame=Time.frameCount;_close=close;_width=Screen.width;_height=Screen.height;}
    internal static void FocusChanged(){_lastNow=-1;_painted=false;_blockedFrame=_lastPaintFrame=-1;_pressed=false;}
    private static Vector2 Mouse(){var p=Input.mousePosition;return new(p.x,Screen.height-p.y);}
    private static bool CanClose=>_active&&Surface&&_width==Screen.width&&_height==Screen.height&&_close.width>0&&_lastPaintFrame>=0&&Time.frameCount-_lastPaintFrame<=2;
    internal static bool BlocksPointerTail=>SmartArrangeMod.Lifecycle.Enabled&&Application.isFocused&&_blockedFrame==Time.frameCount;
    internal static bool BlocksPointer=>BlocksPointerTail||CanClose&&_close.Contains(Mouse());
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
        if(Input.GetMouseButtonDown(0))
        {_pressed=_close.Contains(Mouse());if(_pressed)_blockedFrame=Time.frameCount;}
        else if(!Input.GetMouseButton(0)&&!Input.GetMouseButtonUp(0))_pressed=false;
        if(Input.GetMouseButtonUp(0)&&_pressed)
        {
            _pressed=false;
            if(_close.Contains(Mouse())){_blockedFrame=Time.frameCount;Preempt();}
        }
    }
    internal static void Preempt()
    {
        _active=_painted=_pressed=false;_remaining=0;_lastNow=-1;_lastPaintFrame=-1;_close=default;
    }
}
