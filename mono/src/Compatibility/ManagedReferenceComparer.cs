using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace SmartInventoryArrange.Migration.Compatibility;

// Reference identity is for caches/guards ONLY, never stable layout tie-breaking.
internal sealed class ManagedReferenceComparer<T> : IEqualityComparer<T> where T : class
{
    internal static readonly ManagedReferenceComparer<T> Instance = new ManagedReferenceComparer<T>();
    public bool Equals(T? left, T? right) => ReferenceEquals(left, right);
    public int GetHashCode(T value) => RuntimeHelpers.GetHashCode(value);
}
