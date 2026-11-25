using UnityEngine;
namespace SmartInventoryArrange;

// Exactly one bundled current announcement. Give a materially new announcement
// a new ID; a rebuild or copy edit must not reset the player's seen marker.
internal static class ReleaseNotice
{
    internal const string MarkerFile="release-notice-cross-tab-31773-v1.txt";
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
        return GameLanguage.Russian?"Новая функция: распределение между вкладками.\nПо умолчанию выключено. Её можно включить в F6 → Автоматические функции → «Выбирать вкладку по содержимому». При помещении предметов в хранилище функция при необходимости освобождает место на подходящей вкладке, переносит несколько предметов на более подходящие вкладки и объединяет одинаковые стопки с разных вкладок. За одно перемещение переносится не более 3 предметов; действие можно отменить.\nФункция пока экспериментальная. Если возникнут проблемы, напишите в комментариях.":
            GameLanguage.Chinese?"新实验功能：跨页归类（默认关闭）。\n可在 F6 → 自动功能 →「放入仓库时按内容选页」下开启。放入仓库时，必要时会在同类页里腾位，或把放错页的少量物品挪到更合适的页，并合并散落的同种堆叠。每次最多挪 3 件，可以撤销。\n功能还在实验中，遇到问题欢迎留言反馈。":
            "New experiment: Sort across tabs.\nOff by default. Enable it in F6 → Automatic features → “Choose storage tabs by contents”. When you drop items into storage, it can make room on a matching tab, move a few misplaced items to more suitable tabs, and merge matching stacks scattered across tabs. It moves at most 3 items per drop and can be undone.\nThis feature is still experimental: if you run into issues, please leave a comment.";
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
