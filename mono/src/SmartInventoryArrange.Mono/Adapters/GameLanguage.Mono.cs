using System.Reflection;
using UnityEngine;
namespace SmartInventoryArrange;
// Observe existing state only: never call SelectedLocale or InitializationOperation.
internal static class GameLanguage
{
    private static string? _code;
    private static int _nextFrame;
    private static FieldInfo? _instanceField,_localeField;
    internal static bool Chinese => _code is string code
        ? code.Equals("zh",StringComparison.OrdinalIgnoreCase)||code.StartsWith("zh-",StringComparison.OrdinalIgnoreCase)||code.StartsWith("zh_",StringComparison.OrdinalIgnoreCase)
        : Application.systemLanguage is SystemLanguage.Chinese or SystemLanguage.ChineseSimplified or SystemLanguage.ChineseTraditional;
    internal static string Text(string chinese,string english)=>Chinese?chinese:english;
    internal static void Reset(){_code=null;_nextFrame=0;}
    internal static void Tick()
    {
        if(Time.frameCount<_nextFrame)return;
        _nextFrame=Time.frameCount+30;
        Refresh();
    }
    internal static void Refresh()
    {
        try
        {
            if(_instanceField==null)
            {
                var type=AppDomain.CurrentDomain.GetAssemblies().Select(x=>x.GetType("UnityEngine.Localization.Settings.LocalizationSettings",false)).FirstOrDefault(x=>x!=null);
                if(type==null)return;
                _instanceField=type.GetField("s_Instance",BindingFlags.Static|BindingFlags.NonPublic);
                _localeField=type.GetField("m_SelectedLocaleAsync",BindingFlags.Instance|BindingFlags.NonPublic);
            }
            var instance=_instanceField?.GetValue(null);
            if(instance==null||_localeField==null)return;
            var handle=_localeField.GetValue(instance);
            if(handle==null)return;
            var ht=handle.GetType();
            if(!(ht.GetMethod("IsValid",Type.EmptyTypes)?.Invoke(handle,null) is true))return;
            if(!(ht.GetProperty("IsDone")?.GetValue(handle) is true))return;
            if(ht.GetProperty("Status")?.GetValue(handle)?.ToString()!="Succeeded")return;
            var locale=ht.GetProperty("Result")?.GetValue(handle);
            var identifier=locale?.GetType().GetProperty("Identifier")?.GetValue(locale);
            var code=identifier?.GetType().GetProperty("Code")?.GetValue(identifier) as string;
            if(!string.IsNullOrWhiteSpace(code))_code=code;
        }
        catch { /* Keep last good language. Never start, wait, release, or repair game operations. */ }
    }
}
