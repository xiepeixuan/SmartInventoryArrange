using System;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace SiaConflictFixture;

public static class ForeignPatch
{
    public static int FactoryCalls;
    public static bool Skip()=>false;
    public static bool Allow()=>true;
    public static void SharedOnly(){}
    public static MethodInfo Factory(MethodBase original)
    {
        FactoryCalls++;
        return typeof(ForeignPatch).GetMethod(nameof(Skip))!;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static void Throw()=>throw new InvalidOperationException("injected external patch");
}
