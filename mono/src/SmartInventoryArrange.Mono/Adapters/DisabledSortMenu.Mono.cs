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
    internal static bool BlockRightClickSortMenu()=>!SmartArrangeMod.Lifecycle.Enabled&&EmporiumOption.SortMenuDisabled;

    internal static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        MethodInfo option=AccessTools.PropertyGetter(typeof(EmporiumOption),nameof(EmporiumOption.SortMenuDisabled))??throw new MissingMethodException("EmporiumOption.SortMenuDisabled");
        MethodInfo replacement=AccessTools.Method(typeof(DisabledSortRightClickPatch),nameof(BlockRightClickSortMenu));
        var code=instructions.Select(i=>new CodeInstruction(i)).ToList();
        var matches=code.Where(i=>i.Calls(option)).ToArray();
        if(matches.Length!=1)throw new InvalidOperationException($"Native right-click option gate changed: expected one exact call, found {matches.Length}.");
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
    private static bool Prefix(ItemContextHandler __instance,ref bool __result)
    {
        if(!SmartArrangeMod.Lifecycle.Enabled)return true;
        if(SettingsRuntime.Gui?.BlocksPointer??false){__result=false;return false;}
        bool ready=NativeSmartMenu.TryOpen(__instance);
        // Never expose native rows against the player's disabled preference if
        // injection fails. With native menus enabled, leave native fallback alone.
        if(!ready&&EmporiumOption.SortMenuDisabled){MenuAccess.Window(__instance)?.Hide();__result=false;return false;}
        return true;
    }
}
