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
    private static void Prefix(GameItem __instance,int requestedAmount)
    {
        var move=SmartInsertSplitJournal.Active;
        if(move!=null&&ReferenceEquals(move.Request.Item,__instance)&&requestedAmount>0&&requestedAmount<move.OriginalCount)
            move.SplitAmount=requestedAmount;
    }
}
[HarmonyPatch(typeof(GameItem),nameof(GameItem.GetSplitItem))]
internal static class SmartInsertSplitCreated
{
    internal static GameItem CreateSplit(string identifier,bool isOwned)
    {
        var created=DirectoryMaster.Item(identifier,isOwned);
        var move=SmartInsertSplitJournal.Active;
        if(move!=null&&move.SplitAmount>0)move.SplitInstance=created;
        return created;
    }
    internal static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        var factory=AccessTools.Method(typeof(DirectoryMaster),nameof(DirectoryMaster.Item),new[]{typeof(string),typeof(bool)});
        var replacement=AccessTools.Method(typeof(SmartInsertSplitCreated),nameof(CreateSplit));
        var code=instructions.Select(i=>new CodeInstruction(i)).ToList();
        var matches=code.Where(i=>i.Calls(factory)).ToArray();
        if(matches.Length!=1)throw new InvalidOperationException("Native split factory call changed; expected exactly one.");
        // Same signature, opcode, labels and exception blocks. Observe only this
        // exact GetSplitItem factory result, never nested same-name creations.
        matches[0].operand=replacement;
        return code;
    }
}
