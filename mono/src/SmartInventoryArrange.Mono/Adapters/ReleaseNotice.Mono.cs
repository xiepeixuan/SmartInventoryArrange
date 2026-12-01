using UnityEngine;
namespace SmartInventoryArrange;

internal static class ReleaseNotice
{
    internal const string MarkerFile="release-notice-cross-tab-31773-v1.txt";
    private const double ReadThreshold=5,HoverSeconds=2,MaxLifetime=60;
    private static bool _loaded,_seen,_pending,_active,_painted,_mousePressed,_replay,_markerAttempted;
    private static double _duration,_remaining,_visible,_deadline,_lastNow=-1;
    private static double _movedAt=double.NegativeInfinity,_touchedAt=double.NegativeInfinity;
    private static Vector2 _pointer;
    private static int? _finger;
    private static Rect _panel,_close;
    private static int _width,_height,_blockedFrame=-1,_lastPaintFrame=-1;

    private static bool Surface=>(_replay||_loaded&&SettingsRuntime.ShowReleaseNotices)&&OrientationIntro.SurfaceAvailable&&
        ItemMultiSelectHandler.current?.IsGroupDragging!=true&&PostInsertArrange.PendingCount==0&&!PostInsertArrange.Active&&
        ArrangeFeedback.CurrentNotice?.Outcome!=ArrangeOutcome.Running;
    internal static float RemainingFraction=>_active?(float)Math.Clamp(_remaining/_duration,0,1):0;
    internal static void GameLoaded()=>_loaded=true;
    internal static void SceneChanged(){_loaded=false;FocusChanged();Cancel();}
    internal static void Initialize(){_seen=false;SceneChanged();}
    internal static void ManualArrangementFinished(ArrangeOutcome outcome)
    {
        if(_loaded&&SettingsRuntime.ShowReleaseNotices&&!_seen&&!_active&&outcome is ArrangeOutcome.Applied or ArrangeOutcome.Unchanged)_pending=true;
    }
    internal static void Replay(){Cancel();_pending=_replay=true;}
    internal static double DisplaySeconds(string text,bool chinese)
    {
        int count=0;
        foreach(char c in text)
            if(chinese?c is >= (char)0x3400 and <= (char)0x9fff or >= (char)0xf900 and <= (char)0xfaff:char.IsLetter(c))count++;
        return Math.Max(12,count/(chinese?8d:15d));
    }

    internal static string TryGetText(double now)
    {
        if(Expire(now)||!Surface||!_active&&!_pending)return "";
        if(_active)return Text();
        _pending=false;
        if(!_replay)
        {
            try{if(_seen||ModHelper.ModDataFileExists(MonoDiagnostics.ModId,MarkerFile)){_seen=true;return "";}}
            catch(Exception ex){MonoLog.Warning("Release notice marker: "+ex.GetType().Name);return "";}
        }
        var text=Text();
        _active=true;_markerAttempted=false;_visible=0;_remaining=_duration=DisplaySeconds(text,GameLanguage.Chinese);_lastNow=now;
        _deadline=now+MaxLifetime;_pointer=Mouse();_movedAt=_touchedAt=double.NegativeInfinity;
        return text;
    }

    private static string Text()=>GameLanguage.Russian?"Новая функция: распределение между вкладками.\nПо умолчанию выключено. Её можно включить в F6 → Автоматические функции → «Выбирать вкладку по содержимому». При помещении предметов в хранилище функция при необходимости освобождает место на подходящей вкладке, переносит несколько предметов на более подходящие вкладки и объединяет одинаковые стопки с разных вкладок. За одно перемещение переносится не более 3 предметов; действие можно отменить.\nФункция пока экспериментальная. Если возникнут проблемы, напишите в комментариях.":
            GameLanguage.Chinese?"新实验功能：跨页归类（默认关闭）。\n可在 F6 → 自动功能 →「放入仓库时按内容选页」下开启。放入仓库时，必要时会在同类页里腾位，或把放错页的少量物品挪到更合适的页，并合并散落的同种堆叠。每次最多挪 3 件，可以撤销。\n功能还在实验中，遇到问题欢迎留言反馈。":
            "New experiment: Sort across tabs.\nOff by default. Enable it in F6 → Automatic features → “Choose storage tabs by contents”. When you drop items into storage, it can make room on a matching tab, move a few misplaced items to more suitable tabs, and merge matching stacks scattered across tabs. It moves at most 3 items per drop and can be undone.\nThis feature is still experimental: if you run into issues, please leave a comment.";

    internal static void Painted(Rect panel,Rect close){_painted=true;_lastPaintFrame=Time.frameCount;_panel=panel;_close=close;_width=Screen.width;_height=Screen.height;}
    internal static void FocusChanged(){_blockedFrame=-1;_finger=null;_mousePressed=false;Suspend();}
    internal static void Suspend(){_lastNow=-1;_lastPaintFrame=-1;_painted=false;_movedAt=double.NegativeInfinity;}
    private static Vector2 TopLeft(float x,float y)=>new(x,Screen.height-y);
    private static Vector2 Mouse(){var p=Input.mousePosition;return TopLeft(p.x,p.y);}
    private static bool CanInteract=>_active&&Surface&&_width==Screen.width&&_height==Screen.height&&_panel.width>0&&
        _lastPaintFrame>=0&&Time.frameCount-_lastPaintFrame<=2;
    private static bool Hit(Vector2 point)=>_panel.Contains(point)||_close.Contains(point);
    internal static bool BlocksPointerTail=>SmartArrangeMod.Lifecycle.Enabled&&Application.isFocused&&
        (_blockedFrame==Time.frameCount||_mousePressed||_finger.HasValue);
    internal static bool BlocksPointer
    {
        get
        {
            if(BlocksPointerTail)return true;
            if(!CanInteract)return false;
            for(int i=0;i<Input.touchCount;i++)
            {
                var touch=Input.GetTouch(i);
                if(touch.phase==TouchPhase.Began&&Hit(TopLeft(touch.position.x,touch.position.y)))return true;
            }
            return Input.GetMouseButtonDown(0)&&Hit(Mouse());
        }
    }
    internal static void Update(double now)
    {
        if(!_active&&!_mousePressed&&!_finger.HasValue)return;
        var pointer=Mouse();
        int touchCount=Input.touchCount;
        if(touchCount>0)_touchedAt=now;
        if(_active)
        {
            // Only pause the portion of this interval that followed actual motion.
            // A stationary synthesized mouse pointer cannot renew its hover lease.
            double since=_lastNow;
            bool canMeasure=Surface&&_painted&&CanInteract&&since>=0;
            if(canMeasure)
            {
                double elapsed=Math.Max(0,now-since);
                _visible+=elapsed;
                bool touch=touchCount>0||now-_touchedAt<HoverSeconds;
                double paused=!touch&&_panel.Contains(_pointer)&&_panel.Contains(pointer)
                    ?Math.Clamp(_movedAt+HoverSeconds-since,0,elapsed):0;
                _remaining-=elapsed-paused;
                if(_visible>=ReadThreshold)MarkSeen();
            }
            if(!Surface)Suspend();
            else
            {
                _lastNow=now;_painted=false;
                if(since>=0&&(pointer.x!=_pointer.x||pointer.y!=_pointer.y)&&touchCount==0)_movedAt=now;
            }
            _pointer=pointer;
        }

        bool trackingTouch=_finger.HasValue,found=false;
        for(int i=0;i<touchCount;i++)
        {
            var touch=Input.GetTouch(i);
            var point=TopLeft(touch.position.x,touch.position.y);
            if(!_finger.HasValue&&!trackingTouch&&!_mousePressed&&touch.phase==TouchPhase.Began&&CanInteract&&Hit(point))
                _finger=touch.fingerId;
            if(_finger!=touch.fingerId)continue;
            trackingTouch=found=true;
            _blockedFrame=Time.frameCount;
            if(touch.phase is TouchPhase.Ended or TouchPhase.Canceled)
            {
                _finger=null;
                if(touch.phase==TouchPhase.Ended&&CanInteract&&Hit(point))Close();
            }
        }
        if(_finger.HasValue&&!found){_finger=null;_blockedFrame=Time.frameCount;}
        if(_mousePressed)
        {
            _blockedFrame=Time.frameCount;
            if(Input.GetMouseButtonUp(0))
            {
                _mousePressed=false;
                if(CanInteract&&Hit(pointer))Close();
            }
            else if(!Input.GetMouseButton(0)&&!Input.GetMouseButtonDown(0))_mousePressed=false;
        }
        else if(!trackingTouch&&touchCount==0&&Input.GetMouseButtonDown(0)&&CanInteract&&Hit(pointer))
        {_mousePressed=true;_blockedFrame=Time.frameCount;}
        if(!Expire(now)&&_active&&_remaining<=0)Close();
    }
    private static bool Expire(double now)
    {
        if(!_active||now<_deadline)return false;
        Close();return true;
    }
    private static void Close(){MarkSeen();Cancel();}
    private static void MarkSeen()
    {
        if(_seen||_markerAttempted)return;
        _markerAttempted=true;
        try
        {
            if(!ModHelper.ModDataFileExists(MonoDiagnostics.ModId,MarkerFile))
                ModHelper.WriteModDataFileText(MonoDiagnostics.ModId,MarkerFile,"seen");
            _seen=ModHelper.ModDataFileExists(MonoDiagnostics.ModId,MarkerFile);
        }
        catch(Exception ex){MonoLog.Warning("Release notice marker: "+ex.GetType().Name);}
    }
    internal static void Cancel()
    {
        Suspend();
        _pending=_active=_replay=false;_remaining=_visible=0;_panel=_close=default;
    }
}
