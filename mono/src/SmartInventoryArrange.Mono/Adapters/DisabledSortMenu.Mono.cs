using System.Reflection;
using HarmonyLib;
namespace SmartInventoryArrange;

// Replace ONLY the option read at the native empty-space right-click gate.
// All native equipment, pin, drag, item-raycast, keyboard and inventory checks
// remain original instructions. The real option/getter and saved value are not
// patched or written, so other callers still see the player's actual setting.
[HarmonyPatch(typeof(ItemContextHandler),"OnEventPress")]
internal static class DisabledSortRightClickPatch
{
    [HarmonyPrepare]
    private static bool Prepare()=>StartupCompatibility.Prepare(CompatFeature.DisabledMenu,typeof(DisabledSortRightClickPatch));
    [HarmonyCleanup]
    private static Exception? Cleanup(Exception? __exception,System.Reflection.MethodBase? __originalMethod)
        =>StartupCompatibility.Cleanup(CompatFeature.DisabledMenu,__exception,__originalMethod);

    internal static bool BlockRightClickSortMenu()=>(!SmartArrangeMod.Lifecycle.Enabled||!StartupCompatibility.Available(CompatFeature.DisabledMenu))&&EmporiumOption.SortMenuDisabled;

    // Inspect the body after ordinary third-party transpilers have run.
    [HarmonyPriority(Priority.Last)]
    internal static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        MethodInfo option=AccessTools.PropertyGetter(typeof(EmporiumOption),nameof(EmporiumOption.SortMenuDisabled))??throw new MissingMethodException("EmporiumOption.SortMenuDisabled");
        MethodInfo replacement=AccessTools.Method(typeof(DisabledSortRightClickPatch),nameof(BlockRightClickSortMenu));
        var code=instructions.Select(i=>new CodeInstruction(i)).ToList();
        var matches=code.Where(i=>i.Calls(option)).ToArray();
        if(matches.Length!=1)
        {
            StartupCompatibility.Disable(CompatFeature.DisabledMenu,$"Native right-click option gate changed: expected one exact call, found {matches.Length}. Native menu preference unchanged.",AccessTools.Method(typeof(ItemContextHandler),"OnEventPress"));
            return code;
        }
        if(!StartupCompatibility.Available(CompatFeature.DisabledMenu))return code;
        // Same zero-argument bool signature/opcode, with all labels/blocks kept.
        matches[0].operand=replacement;
        return code;
    }
}

// Applies to BOTH native open paths (right-click and the game's sort shortcut).
// Re-read the real option each time, rebuilding/restoring rows only on a change.
[HarmonyPatch(typeof(ItemContextHandler),"TryOpenSortMenu")]
internal static class ContextSortOpenPatch
{
    [HarmonyPrepare]
    private static bool Prepare()=>StartupCompatibility.Prepare(CompatFeature.Menu,typeof(ContextSortOpenPatch));
    [HarmonyCleanup]
    private static Exception? Cleanup(Exception? __exception,System.Reflection.MethodBase? __originalMethod)
        =>StartupCompatibility.Cleanup(CompatFeature.Menu,__exception,__originalMethod);


    [HarmonyPrefix, HarmonyPriority(Priority.Last)]
    private static void ObserveSkip(System.Reflection.MethodBase __originalMethod,bool __runOriginal,bool __state)
    {
        if(!__runOriginal&&!__state)RuntimeConflictEvidence.Skipped(__originalMethod,typeof(ContextSortOpenPatch));
    }
    private static bool Prefix(ItemContextHandler __instance,ref bool __result,out bool __state)
    {
        __state=true;
        try
        {
            if(!GameWork.Running||!StartupCompatibility.Available(CompatFeature.Menu))return true;
            if(SettingsRuntime.Gui?.BlocksPointer==true){__result=false;return false;}
            bool ready=NativeSmartMenu.TryOpen(__instance);
            // Do not expose native rows against the player's disabled preference.
            if(!ready&&EmporiumOption.SortMenuDisabled){MenuAccess.Window(__instance)?.Hide();__result=false;return false;}
            return true;
        }
        catch(Exception ex){InputRecovery.PatchFault("context-menu-open",ex);return true;}
    }
}
