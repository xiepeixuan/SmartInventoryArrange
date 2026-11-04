using SmartInventoryArrange.Core;
namespace SmartInventoryArrange;
/// <summary>Input-only experimental constraint. Original poses remain rollback-only.</summary>
public static class DefaultOrientationPolicy
{
    // A firearm is an exact native type, not a name/shape/WEAPON heuristic.
    // Reuse all of its original native options: the unchanged solver already
    // prefers portrait interlocking and retains legal horizontal fallback routes.
    public static IReadOnlyList<Orientation> Allowed(bool enabled, IReadOnlyList<Orientation> native, IReadOnlyList<string> categories)
        => !enabled || IsFirearm(categories) ? native : Allowed(enabled, native);
    private static bool IsFirearm(IReadOnlyList<string> categories)
        => categories.Contains("FIREARM", StringComparer.Ordinal);

    // Retained strict overload for callers without a captured firearm type.
    public static IReadOnlyList<Orientation> Allowed(bool enabled, IReadOnlyList<Orientation> native)
    {
        if(!enabled)return native;
        var result=native.Where(o=>o.GameOrientation==0).ToArray();
        if(result.Length!=1)throw new InvalidOperationException("Default orientation requires exactly one native orientation 0.");
        return result;
    }
    public static void Validate(bool enabled, IReadOnlyList<Placement> placements)
    {
        if(enabled&&placements.Any(p=>p.GameOrientation!=0))throw new InvalidOperationException("Default orientation policy rejected non-default candidate.");
    }
    // Validate against detached capture permissions, never current native tags.
    // OriginalMask/OriginalOrientation are NOT exceptions here: those are only
    // permitted by the separate unchanged original-layout/rollback path.
    public static void Validate(bool enabled, IReadOnlyList<Placement> placements, IReadOnlyList<LayoutItem> items)
    {
        if(!enabled)return;
        var docs=items.ToDictionary(i=>i.StableId,StringComparer.Ordinal);
        foreach(var p in placements)
        {
            if(!docs.TryGetValue(p.StableId,out var item)||
                (!IsFirearm(item.Categories)&&p.GameOrientation!=0)||
                !item.Orientations.Any(o=>o.GameOrientation==p.GameOrientation&&o.Mask.Signature==p.Mask.Signature))
                throw new InvalidOperationException("Default orientation policy rejected candidate outside captured native permissions: "+p.StableId);
        }
    }
}
