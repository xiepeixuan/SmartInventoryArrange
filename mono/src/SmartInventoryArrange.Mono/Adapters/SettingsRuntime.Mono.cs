using HarmonyLib;
using UnityEngine;
namespace SmartInventoryArrange;

internal static class SettingsRuntime
{
    internal static UnifiedSettingsGui? Gui {get;private set;}
    internal static ModConfig? Config {get;private set;}
    private static ConfigEntry<bool>? _batch,_preserve,_menuTop,_notifications,_defaultOrientation;
    private static ConfigEntry<string>? _scope,_mode;
    internal static bool ShortcutPreserve=>_mode?.Value=="Preserve";
    internal static ArrangeShortcutScope ShortcutScope=>_scope?.Value=="UnderMouse"?ArrangeShortcutScope.UnderMouse:ArrangeShortcutScope.AllOpen;
    internal static bool DefaultOrientation=>_defaultOrientation?.Value??false;
    internal static bool MenuOnTop=>_menuTop?.Value??false;
    internal static bool ArrangeHotkeyEnabled=>_batch?.Value??false;
    internal static bool PreserveMenuEnabled=>_preserve?.Value??true;
    internal static bool ShowArrangeNotifications=>_notifications?.Value??false;
    internal static void Initialize(ModConfig config)
    {
        Config=config;
        _mode=config.Define("ArrangeShortcutMode","Smart","Shortcuts",()=>GameLanguage.Text("整理方式","Arrange mode"),new[]{"Smart","Preserve"},null,false);
        _defaultOrientation=config.Define("ExperimentalDefaultOrientation",false,"Arrangement",()=>GameLanguage.Text("实验性：使用物品原版默认朝向","Experimental: native default orientation"),()=>GameLanguage.Text("仅影响可移动物品；未找到符合朝向的新布局时保持原样。","Movable items only; preserves layout if no matching candidate is found."),false);
        _notifications=config.Define("ShowArrangeNotifications",false,"Arrangement",()=>GameLanguage.Text("显示整理通知","Show arrangement notifications"),()=>GameLanguage.Text("默认关闭。控制进行中、忙碌、队列和全部结果通知；错误日志不受影响。","Default off. Controls all arrangement notifications; errors remain logged."),false);
        ArrangeFeedback.ClearOverlay();
        _scope=config.Define("ArrangeShortcutScope","AllOpen","Shortcuts",()=>GameLanguage.Text("整理快捷键作用范围","Arrangement shortcut scope"),new[]{"AllOpen","UnderMouse"},()=>GameLanguage.Text("所有打开的容器 / 鼠标所在容器；默认保持批量行为。","All open / under mouse; default keeps batch behavior."),false);
        if(_scope.Value is not ("AllOpen" or "UnderMouse"))MonoLog.Warning("Unknown arrangement shortcut scope; using AllOpen until explicitly changed.");
        _menuTop=config.Define("ArrangeMenuOnTop",false,"Arrangement",()=>GameLanguage.Text("将模组排列功能放在菜单顶部","Place mod actions at the top"),()=>GameLanguage.Text("关闭时保留原有菜单顺序。","Off preserves the original menu order."),false);
        _batch=config.Define("ArrangeHotkeyEnabled",false,"Shortcuts",()=>GameLanguage.Text("启用批量智能整理快捷键","Enable arrangement shortcut"),()=>GameLanguage.Text("整理所有当前打开且可整理的网格容器。","Arranges currently open eligible grid inventories."),false);
        _preserve=config.Define("PreserveContainersMenuEnabled",true,"Arrangement",()=>GameLanguage.Text("启用保留容器排列菜单","Show Preserve Containers action"),()=>GameLanguage.Text("关闭后右键只增加智能排列。","Off adds only Smart Arrange to the context menu."),false);
    }
    internal static void Enable(){if(Config==null)throw new InvalidOperationException("Settings config missing.");GameLanguage.Reset();Gui=new UnifiedSettingsGui(Config);}
    internal static void Disable(){Gui?.Dispose();Gui=null;GameLanguage.Reset();OpenInventoryBatch.Clear();ArrangeUndo.Clear();ArrangeFeedback.ResetTransient();}
    internal static void SceneChanged(){Gui?.SceneChanged();OpenInventoryBatch.Clear();ArrangeUndo.Clear();ArrangeFeedback.ResetTransient();}
    internal static void SetDefaultOrientation(bool value)
    {
        bool changed=DefaultOrientation!=value;
        try{_defaultOrientation!.Set(value);}
        finally{if(changed){OpenInventoryBatch.Clear();SmartArrangeMod.Invalidate();}}
    }
    internal static void SetMenuTop(bool value){try{_menuTop!.Set(value);}finally{RefreshMenu();}}
    internal static void SetNotifications(bool value)
    {try{_notifications!.Set(value);}finally{if(!value){ArrangeFeedback.ClearOverlay();Gui?.ClearArrangeStatus();}}}
    internal static void SetShortcutPreserve(bool value)
    {bool changed=ShortcutPreserve!=value;try{_mode!.Set(value?"Preserve":"Smart");}finally{if(changed)OpenInventoryBatch.Clear();}}
    internal static void SetScope(ArrangeShortcutScope value)
    {
        if(value is not (ArrangeShortcutScope.AllOpen or ArrangeShortcutScope.UnderMouse))throw new ArgumentOutOfRangeException(nameof(value));
        bool changed=ShortcutScope!=value;
        try{_scope!.Set(value==ArrangeShortcutScope.UnderMouse?"UnderMouse":"AllOpen");}
        finally{if(changed)OpenInventoryBatch.Clear();}
    }
    internal static void Status(string text){if(ShowArrangeNotifications)Gui?.SetStatus(text);}
    internal static void SetBatch(bool value){try{_batch!.Set(value);}finally{if(!value)OpenInventoryBatch.Clear();}}
    internal static void SetPreserve(bool value)
    {
        try{_preserve!.Set(value);}finally{RefreshMenu();}
    }
    internal static void RefreshMenu()
    {
        NativeSmartMenu.Restore();
        if(ItemContextHandler.current!=null)NativeSmartMenu.TryOpen(ItemContextHandler.current);
    }
}

[DefaultExecutionOrder(-32000)]
public sealed class SmartSettingsDriver : MonoBehaviour
{
    private void Update()
    {
        if(!SmartArrangeMod.Lifecycle.Enabled)return;
        try {GameLanguage.Tick();SettingsRuntime.Gui?.Update();OpenInventoryBatch.Tick();}
        catch(Exception ex){OpenInventoryBatch.Clear();SortErrorRecord.External("settings-batch-update",ex);}
    }
    private void OnGUI(){SettingsRuntime.Gui?.Draw();ArrangeFeedback.Draw();}
}

// IMGUI is draw-only. Guard native pointer handlers so a settings click cannot
// also act on a container behind it, including the release frame that closes it.
[HarmonyPatch]
internal static class SettingsPointerGuard
{
    private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
    {
        var names=new HashSet<string>(new[]{"OnPointerClick","OnPointerDoubleClick","OnPointerDown","OnPointerUp","OnInitializePotentialDrag","OnBeginDrag","OnDrag","OnEndDrag","OnDrop","OnScroll"},StringComparer.Ordinal);
        return typeof(TreeNodeRender).GetMethods(System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.DeclaredOnly).Where(m=>names.Contains(m.Name));
    }
    private static bool Prefix()=>!(SettingsRuntime.Gui?.BlocksPointer??false);
}
[HarmonyPatch(typeof(WindowsHandler),nameof(WindowsHandler.Cancel))]
internal static class SettingsEscapeGuard
{
    private static bool Prefix(ref bool __result)
    {
        if(!(SettingsRuntime.Gui?.BlocksCancel??false))return true;
        __result=true;return false;
    }
}
