using UnityEngine.Localization.Settings;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine;
namespace SmartInventoryArrange;
// Use public async selection only. Never synchronously wait, release game-owned
// handles, request full initialization, set a locale, or create default settings.
internal static class GameLanguage
{
    private static string? _code;
    internal static string? LocaleCode=>_code;
    private static int _nextFrame;
    internal static bool Chinese => _code is string code
        ? code.Equals("zh",StringComparison.OrdinalIgnoreCase)||code.StartsWith("zh-",StringComparison.OrdinalIgnoreCase)||code.StartsWith("zh_",StringComparison.OrdinalIgnoreCase)
        : Application.systemLanguage is SystemLanguage.Chinese or SystemLanguage.ChineseSimplified or SystemLanguage.ChineseTraditional;
    internal static bool Russian=>_code is string code
        ? code.Equals("ru",StringComparison.OrdinalIgnoreCase)||code.StartsWith("ru-",StringComparison.OrdinalIgnoreCase)||code.StartsWith("ru_",StringComparison.OrdinalIgnoreCase)
        : Application.systemLanguage.ToString()=="Russian";
    internal static string Text(string chinese,string english)=>Russian?RussianText.Translate(english):Chinese?chinese:english;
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
            // HasSettings may discover an existing settings object, but never
            // creates a default. The public async getter can initiate locale
            // selection when absent; reading IsDone/Status never waits for it.
            if(!LocalizationSettings.HasSettings)return;
            var handle=LocalizationSettings.SelectedLocaleAsync;
            if(!handle.IsValid()||!handle.IsDone||handle.Status!=AsyncOperationStatus.Succeeded)return;
            var locale=handle.Result;
            if(locale==null)return;
            var code=locale.Identifier.Code;
            if(!string.IsNullOrWhiteSpace(code))_code=code;
        }
        catch { /* Keep last good language. Never wait, release, or repair game operations. */ }
    }
}
