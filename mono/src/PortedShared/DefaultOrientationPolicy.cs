using SmartInventoryArrange.Core;
namespace SmartInventoryArrange;
/// <summary>Input-only experimental constraint. Original poses remain rollback-only.</summary>
public static class DefaultOrientationPolicy
{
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
}
