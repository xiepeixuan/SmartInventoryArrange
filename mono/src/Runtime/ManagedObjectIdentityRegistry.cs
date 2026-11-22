using System;
using System.Runtime.CompilerServices;
using System.Threading;

namespace SmartInventoryArrange.Migration.Runtime;

// Prepared replacement for native Pointer comparisons. Tokens are not pointers,
// not save IDs and never layout-order keys. A registry must span the same runtime
// host/search-session lifetime; do not recreate it for each Capture.
internal sealed class ManagedObjectIdentityRegistry
{
    private sealed class Token
    {
        internal readonly IntPtr Value;
        internal Token(IntPtr value) { Value = value; }
    }
    private readonly ConditionalWeakTable<object, Token> _tokens = new ConditionalWeakTable<object, Token>();
    private readonly MainThreadGuard _mainThread = new MainThreadGuard();
    private long _next;
    private readonly ConditionalWeakTable<object, Token>.CreateValueCallback _create;
    internal ManagedObjectIdentityRegistry()=>_create=CreateToken;

    internal IntPtr IdentityOf(object? instance)
    {
        _mainThread.AssertCurrent();
        if (ReferenceEquals(instance, null)) return IntPtr.Zero;
        return _tokens.GetValue(instance, _create).Value;
    }

    private Token CreateToken(object instance)
    {
        long next = Interlocked.Increment(ref _next);
        if (next <= 0 || (IntPtr.Size == 4 && next > int.MaxValue))
            throw new InvalidOperationException("Runtime identity token space exhausted.");
        return new Token(new IntPtr(next));
    }

    // Do not use Unity overloaded == or value Equals to decide instance identity.
    internal static bool SameReference(object? left, object? right) =>
        !ReferenceEquals(left, null) && ReferenceEquals(left, right);
}
