using HarmonyLib;
namespace SmartInventoryArrange;

// Observe only a transfer owned by this transaction on the main thread. Native
// split and factory behavior are not replaced. No snapshots while unarmed.
internal static class SmartInsertSplitJournal
{
    internal static SmartInsertTransaction.Move? Active;
}
[HarmonyPatch(typeof(GameItem),nameof(GameItem.GetSplitItem))]
internal static class SmartInsertSplitBegin
{
    [HarmonyPrepare]
    private static bool Prepare()=>StartupCompatibility.Prepare(CompatFeature.MakeRoom,typeof(SmartInsertSplitBegin));
    [HarmonyCleanup]
    private static Exception? Cleanup(Exception? __exception,System.Reflection.MethodBase? __originalMethod)
        =>StartupCompatibility.Cleanup(CompatFeature.MakeRoom,__exception,__originalMethod);

    // Capture the returned native instance after its factory/quantity
    // callbacks, but before SlotMarker attaches it to the receiving grid.
    [HarmonyPriority(Priority.Last)]
    private static void Postfix(GameItem __instance,GameItem __result)
    {
        try
        {
            var move=SmartInsertSplitJournal.Active;
            if(move?.Content is {} content&&ReferenceEquals(move.Request.Item,__instance)&&ReferenceEquals(move.SplitInstance,__result))
                content.TrackSplit(__result);
        }
        catch(Exception ex){InputRecovery.PatchFault("split-journal-content",ex);}
    }

    private static void Prefix(GameItem __instance,int requestedAmount)
    {
        try
        {
            var move=SmartInsertSplitJournal.Active;
            if(GameWork.Running&&StartupCompatibility.Available(CompatFeature.MakeRoom)&&move!=null&&ReferenceEquals(move.Request.Item,__instance)&&requestedAmount>0&&requestedAmount<move.OriginalCount)
                move.SplitAmount=requestedAmount;
        }
        catch(Exception ex){InputRecovery.PatchFault("split-journal-input",ex);}
    }
}
[HarmonyPatch(typeof(GameItem),nameof(GameItem.GetSplitItem))]
internal static class SmartInsertSplitCreated
{
    [HarmonyPrepare]
    private static bool Prepare()=>StartupCompatibility.Prepare(CompatFeature.MakeRoom,typeof(SmartInsertSplitCreated));
    [HarmonyCleanup]
    private static Exception? Cleanup(Exception? __exception,System.Reflection.MethodBase? __originalMethod)
        =>StartupCompatibility.Cleanup(CompatFeature.MakeRoom,__exception,__originalMethod);

    internal static GameItem CreateSplit(string identifier,bool isOwned)
    {
        var created=DirectoryMaster.Item(identifier,isOwned);
        try
        {
            var move=SmartInsertSplitJournal.Active;
            if(GameWork.Running&&StartupCompatibility.Available(CompatFeature.MakeRoom)&&move!=null&&move.SplitAmount>0)move.SplitInstance=created;
        }
        catch(Exception ex){InputRecovery.PatchFault("split-journal-created",ex);}
        return created;
    }
    // Inspect the body after ordinary third-party transpilers have run.
    [HarmonyPriority(Priority.Last)]
    internal static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var factory=AccessTools.Method(typeof(DirectoryMaster),nameof(DirectoryMaster.Item),new[]{typeof(string),typeof(bool)});
        var replacement=AccessTools.Method(typeof(SmartInsertSplitCreated),nameof(CreateSplit));
        var code=instructions.Select(i=>new CodeInstruction(i)).ToList();
        var matches=code.Where(i=>i.Calls(factory)).ToArray();
        if(matches.Length!=1)
        {
            StartupCompatibility.Disable(CompatFeature.MakeRoom,$"Native split factory call changed; expected exactly one, found {matches.Length}. No split observation installed; room-making disabled.",AccessTools.Method(typeof(GameItem),nameof(GameItem.GetSplitItem)));
            return code; // Do not guess which instance is the split result.
        }
        if(!StartupCompatibility.Available(CompatFeature.MakeRoom))return code;
        // Same signature, opcode, labels and exception blocks. Observe only this
        // exact GetSplitItem factory result, never nested same-name creations.
        matches[0].operand=replacement;
        return code;
    }
}
