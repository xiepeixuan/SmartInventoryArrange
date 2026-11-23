using System.Runtime.CompilerServices;

namespace Il2Cpp;

// The fixture returns the native key and names; only the real game supplies
// translations and renders the native preview. Observe the production patch
// at the same formatter boundary as the game.
public sealed record RichText(string nakedText);
public sealed class RichTextBuilder {}
public sealed class RichTextGenerator
{
    public static int FailureCalls;
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static RichText InsertItemInOtherItem(GameItem incoming,GameItem target,bool canInsert,RichTextBuilder? customBuilder=null)
    {
        if(!canInsert)FailureCalls++;
        return new($"{(canInsert?"mech_drag_insert_into":"mech_drag_cant_insert")}:{incoming.identifier}:{target.identifier}");
    }
}
public sealed class OverlayHandler
{
    public static OverlayHandler? current;
    public int Hides;
    public void HideTooltip()=>Hides++;
}
