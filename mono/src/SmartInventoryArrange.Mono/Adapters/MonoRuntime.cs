using SmartInventoryArrange.Migration.Runtime;
namespace SmartInventoryArrange;
internal static class NativeIdentity
{
    private static ManagedObjectIdentityRegistry? _registry;
    private static MainThreadGuard? _thread;
    internal static void Initialize() { _thread ??= new MainThreadGuard(); _registry ??= new ManagedObjectIdentityRegistry(); _thread.AssertCurrent(); }
    internal static void AssertMainThread() { if (_thread==null) throw new InvalidOperationException("Mono host is not initialized."); _thread.AssertCurrent(); }
    internal static IntPtr Of(object? instance) { AssertMainThread(); return _registry!.IdentityOf(instance); }
}
internal static class MonoLog
{
    internal static ModLog? Logger;
    internal static void Msg(string text)=>Logger?.Log(text);
    internal static void Warning(string text)=>Logger?.Warning(text);
    internal static void Error(string text)=>Logger?.Error(text);
}
internal static class MonoDiagnostics
{
    internal const string ModId="smart_inventory_arrange";
    private static ConfigEntry<bool>? _detailed,_timings;
    private static int _nextSlot;
    private static bool _warned;
    internal static bool DetailedEnabled=>_detailed?.Value??false;
    internal static bool TimingsEnabled=>_timings?.Value??false;
    internal static void Initialize(ModConfig config)
    {
        _detailed=config.Define("DetailedDiagnostics",false,"Diagnostics",()=>GameLanguage.Text("详细整理诊断导出","Detailed arrangement exports"),()=>GameLanguage.Text("仅供排障，保存八组有容量限制的输入和日志；默认关闭，不控制屏幕通知。","Troubleshooting only. Eight bounded input/log slots; default off; does not control screen notifications."),false);
        _timings=config.Define("MeasureArrangeTimings",false,"Diagnostics",()=>GameLanguage.Text("记录整理阶段耗时","Measure arrangement phases"),()=>GameLanguage.Text("在测试版的专用计时表中加记采集、求解、导出、提交阶段；默认关闭，不控制屏幕通知。","Add capture, solve, export and commit timings to the test build's dedicated CSV. Default off; independent of screen notifications."),false);
        _nextSlot=0;_warned=false;
    }
    internal static DetailedExport? CreateExport()
    {
        NativeIdentity.AssertMainThread();
        if(!DetailedEnabled)return null;
        int slot=_nextSlot;_nextSlot=(_nextSlot+1)%DetailedExport.SlotCount;
        return new DetailedExport(slot);
    }
    internal static void Write(string path,string text) { NativeIdentity.AssertMainThread(); ModHelper.WriteModDataFileText(ModId,path,text); }
    internal static void TryExport(Action action)
    {
        try {NativeIdentity.AssertMainThread();action();}
        catch(Exception ex){Warn("Detailed export skipped; arrangement is unaffected: "+ex.Message);SortErrorRecord.External("diagnostic-export",ex,true);}
    }
    internal static void Warn(string text)
    {
        if(_warned)return;_warned=true;
        try{MonoLog.Warning(text);}catch{/* Diagnostic logging must never control the transaction. */}
    }
}

internal static class NativeRules
{
    private static readonly System.Reflection.MethodInfo Anchored=HarmonyLib.AccessTools.Method(typeof(InventorySortHelper),"IsAnchored",new[]{typeof(GameItem)}) ?? throw new MissingMethodException("InventorySortHelper.IsAnchored");
    internal static bool IsAnchored(GameItem item)=>(bool)Anchored.Invoke(null,new object[]{item})!;
}
