using UnityEngine;
namespace SmartInventoryArrange;

internal static class ReleaseNotice
{
    internal const string MarkerFile="release-notice-f6-31781-v1.txt";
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

    private static string Text()=>GameLanguage.Russian?"Обновили окно настроек (F6).\nТеперь в нём три раздела: «Сортировка», «При переносе» и «Окно и подсказки». У каждой настройки есть краткое пояснение, а связанные опции находятся под основной настройкой.\nВаши настройки сохранены. Горячая клавиша сортировки и параметры контекстного меню теперь в разделе «Сортировка». На экранах 2K и 4K окно увеличивается.":
            GameLanguage.Chinese?"设置页（F6）重新排版了。\n分成「整理」「放入物品时」「窗口与提示」三组，每个选项后面都有一句说明，相关选项挂在主选项下面。\n你原来的设置全部原样保留；整理快捷键和右键菜单移到了「整理」组。2K、4K 屏幕下窗口会跟着放大。":
            "F6 settings have a new layout.\nOptions are grouped under “Arrange”, “When placing items”, and “Window and prompts”. Each option has a short description, and related options sit under their main setting.\nYour settings are unchanged. The arrange shortcut and right-click menu settings are now under “Arrange”. On 2K and 4K screens, the window scales up.";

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
