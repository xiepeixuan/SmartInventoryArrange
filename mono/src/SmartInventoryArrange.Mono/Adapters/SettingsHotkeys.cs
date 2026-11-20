using UnityEngine;
namespace SmartInventoryArrange;

internal readonly record struct SettingsHotkey(KeyCode Key, bool Ctrl=false, bool Alt=false, bool Shift=false)
{
    internal static SettingsHotkey DefaultOpen => new(KeyCode.F6);
    internal static SettingsHotkey DefaultSaveInventory => new(KeyCode.F8,Ctrl:true,Shift:true);
    internal static SettingsHotkey None => new(KeyCode.None);
    internal bool Bound => Key != KeyCode.None;
    internal static bool Modifier(KeyCode k) => k is KeyCode.LeftControl or KeyCode.RightControl or KeyCode.LeftAlt or KeyCode.RightAlt or KeyCode.LeftShift or KeyCode.RightShift or KeyCode.LeftCommand or KeyCode.RightCommand or KeyCode.AltGr;
    internal static bool Valid(KeyCode k) => Enum.IsDefined(typeof(KeyCode),k) && k!=KeyCode.None && k!=KeyCode.Escape && !Modifier(k) && ((int)k<(int)KeyCode.Mouse0 || k is KeyCode.Mouse3 or KeyCode.Mouse4);
    public override string ToString() => !Bound ? "None" : (Ctrl?"Ctrl+":"")+(Alt?"Alt+":"")+(Shift?"Shift+":"")+Key;
    internal static bool TryParse(string? text,out SettingsHotkey result)
    {
        result=None;
        if(string.IsNullOrWhiteSpace(text)||text.Trim().Equals("None",StringComparison.OrdinalIgnoreCase))return true;
        bool c=false,a=false,s=false; KeyCode key=KeyCode.None;
        foreach(var raw in text.Split('+'))
        {
            var part=raw.Trim();
            if(part.Equals("Ctrl",StringComparison.OrdinalIgnoreCase)){if(c)return false;c=true;continue;}
            if(part.Equals("Alt",StringComparison.OrdinalIgnoreCase)){if(a)return false;a=true;continue;}
            if(part.Equals("Shift",StringComparison.OrdinalIgnoreCase)){if(s)return false;s=true;continue;}
            if(key!=KeyCode.None||!Enum.TryParse(part,true,out key)||!Valid(key))return false;
        }
        if(key==KeyCode.None)return false;
        result=new(key,c,a,s); return true;
    }
}

internal enum SettingsBinding { None, Open, Arrange, Undo, SaveInventory }
internal sealed class SettingsHotkeys
{
    internal SettingsHotkey Open {get;private set;}=SettingsHotkey.DefaultOpen;
    internal SettingsHotkey Arrange {get;private set;}=SettingsHotkey.None;
    internal SettingsHotkey Undo {get;private set;}=SettingsHotkey.None;
    internal SettingsHotkey SaveInventory {get;private set;}=SettingsHotkey.None;
    internal SettingsBinding Capture;
    internal bool IsOpen;
    internal bool TrySet(SettingsBinding target,SettingsHotkey key,out string error)
    {
        error="";
        if(target is not (SettingsBinding.Open or SettingsBinding.Arrange or SettingsBinding.Undo or SettingsBinding.SaveInventory)){error="请选择快捷键。";return false;}
        if(target==SettingsBinding.Open&&!key.Bound){error="设置窗口必须保留一个快捷键。";return false;}
        if(key.Bound&&!SettingsHotkey.Valid(key.Key)){error="请选择键盘按键，Esc 用于取消。";return false;}
        if(key.Bound&&((target!=SettingsBinding.Open&&key==Open)||(target!=SettingsBinding.Arrange&&key==Arrange)||(target!=SettingsBinding.Undo&&key==Undo)||(target!=SettingsBinding.SaveInventory&&key==SaveInventory))){error="快捷键重复，请选择其他按键或组合。";return false;}
        if(target==SettingsBinding.Open)Open=key;else if(target==SettingsBinding.Arrange)Arrange=key;else if(target==SettingsBinding.Undo)Undo=key;else SaveInventory=key;
        Capture=SettingsBinding.None;return true;
    }
    internal void Reset(){Open=SettingsHotkey.DefaultOpen;Arrange=SettingsHotkey.None;Undo=SettingsHotkey.None;SaveInventory=SettingsHotkey.DefaultSaveInventory;Capture=SettingsBinding.None;}
}
