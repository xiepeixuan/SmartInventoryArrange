namespace SmartInventoryArrange.Core;

internal static class WorkTariff
{
    // Fit on measured Mono phases of the fixed large-board plan, pre-freeze.
    // Order: Setup, Proof, Library, Template, Slab, SlabResidual, Columns,
    // Graph, CoverPrep, Cover, Witness, Admission. No elapsed-time decisions.
    internal static readonly int[] Narrow={2613,368,222,401,186,292,730,133,120,98,161,637};
    internal static readonly int[] Wide={900,212,91,108,55,236,55,185,248,135,195,336};
    internal static readonly int[] Activation={300000,300000,8000000,24000000,12000000,16000000,16000000,2000000,4000000,2000000,16000000,2000000};
}
