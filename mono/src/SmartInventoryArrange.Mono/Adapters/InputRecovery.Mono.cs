using UnityEngine;

namespace SmartInventoryArrange;

[Flags]
internal enum InputModifier
{
    None=0, LeftCtrl=1, RightCtrl=2, LeftAlt=4, RightAlt=8, LeftShift=16, RightShift=32, LeftWin=64, RightWin=128,
    Ctrl=LeftCtrl|RightCtrl, Alt=LeftAlt|RightAlt, Shift=LeftShift|RightShift, Win=LeftWin|RightWin
}

internal readonly record struct InputModifiers(InputModifier Raw,InputModifier Unconfirmed)
{
    internal InputModifier Active=>Raw&~Unconfirmed;
    internal bool Ctrl=>(Active&InputModifier.Ctrl)!=0;
    internal bool Alt=>(Active&InputModifier.Alt)!=0;
    internal bool Shift=>(Active&InputModifier.Shift)!=0;
    internal bool Matches(SettingsHotkey key)=>key.Ctrl==Ctrl&&key.Alt==Alt&&key.Shift==Shift;
}

internal static class InputRecovery
{
    private const double LogCooldown=60, HintDuration=4;
    private static readonly (KeyCode Key,InputModifier Flag)[] Keys=
    {
        (KeyCode.LeftControl,InputModifier.LeftCtrl),(KeyCode.RightControl,InputModifier.RightCtrl),
        (KeyCode.LeftAlt,InputModifier.LeftAlt),(KeyCode.RightAlt,InputModifier.RightAlt),
        (KeyCode.LeftShift,InputModifier.LeftShift),(KeyCode.RightShift,InputModifier.RightShift),
        (KeyCode.LeftWindows,InputModifier.LeftWin),(KeyCode.RightWindows,InputModifier.RightWin)
    };
    private static InputModifiers _sample;
    private static int _sampleFrame=-1;
    private static bool _needBaseline=true;
    private static readonly Dictionary<string,double> LastLog=new(StringComparer.Ordinal);
    private static readonly HashSet<string> Faults=new(StringComparer.Ordinal);
    private static (string Cn,string En,string Ru) _hint;
    private static double _hintUntil;

    internal static InputModifiers RawForDiagnostics()
    {
        InputModifier raw=0;
        foreach(var (key,flag) in Keys)if(Input.GetKey(key))raw|=flag;
        return new(raw,raw);
    }

    internal static void FocusChanged()
    {_sampleFrame=-1;_needBaseline=true;_sample=default;_hintUntil=0;}

    internal static InputModifiers Read()
    {
        if(!Application.isFocused){FocusChanged();return default;}
        if(_sampleFrame==Time.frameCount)return _sample;
        InputModifier raw=0,downs=0;
        foreach(var (key,flag) in Keys)
        {
            if(Input.GetKey(key))raw|=flag;
            if(Input.GetKeyDown(key))downs|=flag;
        }
        // Trust a continuous hold only if a Unity down edge was seen in this
        // focus session. A raw hold with no edge (e.g. after an overlay) is
        // not evidence of a chord, even if the overlay did not signal blur.
        var trusted=(_needBaseline?0:_sample.Active)|downs;
        _sample=new(raw,raw&~trusted);
        _sampleFrame=Time.frameCount;_needBaseline=false;
        return _sample;
    }

    internal static void Ignored(string command,SettingsHotkey key,string reason,InputModifiers state,bool show=true)
    {
        double now=SmartInsertFeedback.Now;
        if(LastLog.TryGetValue(reason,out var previous)&&now-previous<LogCooldown)return;
        LastLog[reason]=now;
        try
        {
            MonoLog.Warning($"SIA_INPUT_STATE action={command} shortcut={key} reason={reason} focused={Application.isFocused} raw={state.Raw} accepted={state.Active} unconfirmed={state.Unconfirmed}");
        }
        catch(Exception){/* The log sink must not interrupt the input loop. */}
        if(!show)return;
        if(reason=="modifiers-mismatch")
        {
            var expected=(key.Ctrl?InputModifier.Ctrl:0)|(key.Alt?InputModifier.Alt:0)|(key.Shift?InputModifier.Shift:0);
            var extra=state.Raw&~expected&(InputModifier.Ctrl|InputModifier.Alt|InputModifier.Shift);
            var unconfirmed=state.Unconfirmed&expected;
            string names=ModifierNames(extra|unconfirmed);
            _hint=names.Length>0?($"请重新按一下 {names}，再试快捷键。",$"Tap {names}, then try the shortcut again.",$"Нажмите {names} ещё раз и повторите сочетание."):
                ($"此快捷键设为 {key}。",$"This shortcut is set to {key}.",$"Для этого действия назначено {key}.");
        }
        else _hint=reason switch
        {
            "typing"=>("请先退出文字输入，再试快捷键。","Finish typing, then try the shortcut again.","Завершите ввод текста и повторите сочетание."),
            "settings-window"=>("请先关闭设置，再试快捷键。","Close settings, then try the shortcut again.","Закройте настройки и повторите сочетание."),
            "rebinding"=>("正在修改快捷键；Esc 取消。","Changing a shortcut; press Esc to cancel.","Назначение клавиши: Esc отменяет."),
            "waiting-release"=>("请松开快捷键，然后再按一次。","Release the shortcut, then press it again.","Отпустите клавишу и нажмите её снова."),
            "no-undo"=>("没有可撤销的整理。","There is no arrangement to undo.","Нет сортировки, которую можно отменить."),
            _=>("已有整理任务正在执行。","An arrangement is already running.","Сортировка уже выполняется.")
        };
        _hintUntil=now+HintDuration;
    }

    private static string ModifierNames(InputModifier value)
    {
        var parts=new List<string>(3);
        if((value&InputModifier.Ctrl)!=0)parts.Add("Ctrl");
        if((value&InputModifier.Alt)!=0)parts.Add("Alt");
        if((value&InputModifier.Shift)!=0)parts.Add("Shift");
        return string.Join(" / ",parts);
    }

    internal static void ClearHint()=>_hintUntil=0;
    internal static string Hint(double now)
        =>now>=_hintUntil?"":FixedRules.L(_hint.Cn,_hint.En,_hint.Ru);

    // Called only from the mod's main-thread input boundaries. Never suppress
    // a native/third-party exception or let our own logger throw to the game.
    internal static void PatchFault(string source,Exception error)
    {
        try
        {
            if(Faults.Add(source))
                MonoLog.Warning($"SIA_INPUT_PATCH_ERROR source={source} exception={error.GetType().Name} message={error.Message.Replace('\r',' ').Replace('\n',' ')}");
        }
        catch(Exception){ }
    }
}

