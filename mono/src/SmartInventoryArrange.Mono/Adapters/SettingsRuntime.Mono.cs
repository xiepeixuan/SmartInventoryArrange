using HarmonyLib;
using UnityEngine;
namespace SmartInventoryArrange;

internal static class SettingsRuntime
{
    internal static UnifiedSettingsGui? Gui {get;private set;}
    internal static ModConfig? Config {get;private set;}
    private static ConfigEntry<bool>? _batch,_preserve,_menuTop,_notifications,_defaultOrientation,_autoInsert,_insertStatus;
    private static ConfigEntry<string>? _scope,_mode;
    internal static bool ShortcutPreserve=>_mode?.Value=="Preserve";
    internal static ArrangeShortcutScope ShortcutScope=>_scope?.Value=="UnderMouse"?ArrangeShortcutScope.UnderMouse:ArrangeShortcutScope.AllOpen;
    internal static bool ShowSmartInsertStatus=>_insertStatus?.Value??true;
    internal static void SetInsertStatus(bool value)=>_insertStatus!.Set(value);
    internal static bool AutoInsert=>_autoInsert?.Value??false;
    internal static void SetAutoInsert(bool value){try{_autoInsert!.Set(value);}finally{SmartInsertController.Cancel("auto-insert-option-changed");}}
    internal static bool DefaultOrientation=>_defaultOrientation?.Value??false;
    internal static bool MenuOnTop=>_menuTop?.Value??false;
    internal static bool ArrangeHotkeyEnabled=>_batch?.Value??false;
    internal static bool PreserveMenuEnabled=>_preserve?.Value??true;
    internal static bool ShowArrangeNotifications=>_notifications?.Value??false;
    // Called just before the original KeepContainers bool definition. Register
    // only loads saved raw values; it does not save. Its original bool replaces
    // this temporary string probe before anything can persist settings.
    // KeepContainers exists in valid native profiles predating orientation mode.
    // Use public native APIs so detecting an old profile adds no file permission.
    internal static bool FirstProfile(ModConfig config)
    {
        try
        {
            if(ModHelper.ModDataFileExists(MonoDiagnostics.ModId,AutoInsertMigrationFile)||
                ModHelper.ModDataFileExists(MonoDiagnostics.ModId,OrientationIntro.MarkerFile))return false;
            const string missing="__SIA_UNCONFIGURED_PROFILE__";
            return config.Define("KeepContainers",missing,"Arrangement",()=>"KeepContainers",null,null,false).Value==missing;
        }
        catch(Exception ex){MonoLog.Warning("Orientation initial-default detection failed; retaining legacy default: "+ex.GetType().Name);return false;}
    }
    internal static void Initialize(ModConfig config,bool firstProfile=false)
    {
        Config=config;
        _insertStatus=config.Define("ShowSmartInsertStatus",true,"Arrangement",()=>GameLanguage.Text("腾位时显示提示","Show prompts when making room"),()=>GameLanguage.Text("显示腾位过程及结果提示，独立于整理提示。","Shows room-making progress and results, independently of arrange prompts."),false);
        _autoInsert=config.Define("ExperimentalSmartInsert",false,"Arrangement",()=>GameLanguage.Text("实验性：拖入放不下时自动腾位","Experimental: Make room if dropped items don't fit"),()=>GameLanguage.Text("仅处理明确拖入的已打开容器；尽量装入，剩余留在原处。自动转移暂不提供撤销。","Open grid containers only. Makes room on demand; leftovers stay at the source. Transfers have no undo."),false);
        _mode=config.Define("ArrangeShortcutMode","Smart","Shortcuts",()=>GameLanguage.Text("整理方式","Arrange mode"),new[]{"Smart","Preserve"},null,false);
        _defaultOrientation=config.Define("ExperimentalDefaultOrientation",firstProfile,"Arrangement",()=>GameLanguage.Text("实验性：整理时物品不旋转（保持原版摆放方向）","Experimental: Do not rotate items when arranging (vanilla orientation)"),()=>GameLanguage.Text("仅影响可移动物品；枪械可旋转以竖向互锁，其他物品使用默认朝向。无可用布局时保持原样。","Movable items only. Firearms may rotate for vertical interlocking; other items use their default orientation. Preserves layout if no candidate fits."),false);
        _notifications=config.Define("ShowArrangeNotifications",false,"Arrangement",()=>GameLanguage.Text("整理时显示提示","Show arrange prompts"),()=>GameLanguage.Text("默认关闭。控制进行中、忙碌、队列和全部结果通知；错误日志不受影响。","Default off. Controls all arrangement notifications; errors remain logged."),false);
        ArrangeFeedback.ClearOverlay();
        _scope=config.Define("ArrangeShortcutScope","AllOpen","Shortcuts",()=>GameLanguage.Text("整理快捷键作用范围","Arrangement shortcut scope"),new[]{"AllOpen","UnderMouse"},()=>GameLanguage.Text("所有打开的容器 / 鼠标所在容器；默认保持批量行为。","All open / under mouse; default keeps batch behavior."),false);
        if(_scope.Value is not ("AllOpen" or "UnderMouse"))MonoLog.Warning("Unknown arrangement shortcut scope; using AllOpen until explicitly changed.");
        _menuTop=config.Define("ArrangeMenuOnTop",false,"Arrangement",()=>GameLanguage.Text("将模组排列功能放在菜单顶部","Place mod actions at the top"),()=>GameLanguage.Text("关闭时保留原有菜单顺序。","Off preserves the original menu order."),false);
        _batch=config.Define("ArrangeHotkeyEnabled",false,"Shortcuts",()=>GameLanguage.Text("启用批量智能整理快捷键","Enable arrangement shortcut"),()=>GameLanguage.Text("整理所有当前打开且可整理的网格容器。","Arranges currently open eligible grid inventories."),false);
        _preserve=config.Define("PreserveContainersMenuEnabled",true,"Arrangement",()=>GameLanguage.Text("显示“保留容器和机器排列”","Show “Keep Containers & Machines”"),()=>GameLanguage.Text("关闭后右键只增加智能排列。","Off adds only Smart Arrange to the context menu."),false);
        MigrateAutoInsertOptIn(config);
    }
    // Native mod-data marker, not a visible setting. Never rerun after the user opts in.
    internal const string AutoInsertMigrationFile="settings-auto-insert-opt-in-v1.txt";
    private static void MigrateAutoInsertOptIn(ModConfig config)
    {
        bool completed=false;
        try
        {
            completed=ModHelper.ModDataFileExists(MonoDiagnostics.ModId,AutoInsertMigrationFile)&&
                ModHelper.ReadModDataFileText(MonoDiagnostics.ModId,AutoInsertMigrationFile)=="completed";
        }
        catch(Exception ex){MonoLog.Warning("Auto-insert migration marker read failed: "+ex.Message);}
        if(completed)return;
        try
        {
            // Save the disabled option before recording completion; preserve every other setting.
            SetAutoInsert(false);
            config.Save();
            ModHelper.WriteModDataFileText(MonoDiagnostics.ModId,AutoInsertMigrationFile,"completed");
            MonoLog.Msg("Auto-insert opt-in migration completed; automatic insertion disabled once.");
        }
        catch(Exception ex){MonoLog.Warning("Auto-insert opt-in migration could not be persisted; retry on next initialization: "+ex.Message);}
    }
    internal static void Enable(){if(Config==null)throw new InvalidOperationException("Settings config missing.");GameLanguage.Reset();Gui=new UnifiedSettingsGui(Config);OrientationIntro.Initialize();}
    internal static void Disable(){OrientationIntro.ResetTransient();SmartInsertController.Cancel("mod-disabled");Gui?.Dispose();Gui=null;GameLanguage.Reset();OpenInventoryBatch.Clear();ArrangeUndo.Clear();ArrangeFeedback.ResetTransient();SmartInsertFeedback.Cancel();SmartInsertStatusGui.Reset();}
    internal static void SceneChanged(){OrientationIntro.ResetTransient();SmartInsertController.Cancel("scene-changed");Gui?.SceneChanged();OpenInventoryBatch.Clear();ArrangeUndo.Clear();ArrangeFeedback.ResetTransient();SmartInsertFeedback.Cancel();SmartInsertStatusGui.Reset();}
    internal static void SetDefaultOrientation(bool value)
    {
        bool changed=DefaultOrientation!=value;
        try{_defaultOrientation!.Set(value);}
        finally{if(value)OrientationIntro.Acknowledge();if(changed){OpenInventoryBatch.Clear();SmartArrangeMod.Invalidate();}}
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
        try {GameLanguage.Tick();SettingsRuntime.Gui?.Update();SmartInsertController.Tick();OpenInventoryBatch.Tick();OrientationIntro.Update(SmartInsertFeedback.Now);}
        catch(Exception ex){OpenInventoryBatch.Clear();SortErrorRecord.External("settings-batch-update",ex);}
    }
    private void OnGUI(){SettingsRuntime.Gui?.Draw();SmartInsertStatusGui.Draw();}
    private void OnApplicationFocus(bool focused)=>OrientationIntro.FocusChanged(focused);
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
    private static bool Prefix()=>!((SettingsRuntime.Gui?.BlocksPointer??false)||OrientationIntro.BlocksPointer);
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
