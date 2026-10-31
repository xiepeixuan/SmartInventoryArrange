#if NETSTANDARD2_1
namespace System.Runtime.CompilerServices
{
    // Compiler compatibility for existing record/init syntax; no solver changes.
    internal static class IsExternalInit { }
}
#endif
