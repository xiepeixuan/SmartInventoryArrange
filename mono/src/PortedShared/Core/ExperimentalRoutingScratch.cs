namespace SmartInventoryArrange.Core.BatchRouting;

// Only pure geometry and value buffers can be retained between gestures.
internal sealed class ExperimentalRoutingScratch
{
    private static ExperimentalRoutingScratch? _idle;
    internal readonly CrossPageBoard Board=new();
    internal readonly BatchPlanner Batch=new();
    internal readonly CrossPageMove[] Moves=new CrossPageMove[3], Drops=new CrossPageMove[CrossPageBoard.MaxRequests],
        BestMoves=new CrossPageMove[3],BestDrops=new CrossPageMove[CrossPageBoard.MaxRequests];
    internal readonly char[] Layers=new char[CrossPageBoard.MaxRequests],BestLayers=new char[CrossPageBoard.MaxRequests];
    internal readonly int[] Blocked=new int[3];
    internal int[] Claims=Array.Empty<int>();
    internal int[] ClaimStorage(int count)
    {
        if(Claims.Length<count)Array.Resize(ref Claims,Math.Max(count,Claims.Length*2));
        return Claims;
    }
    private readonly TabFit[] _fit=new TabFit[CrossPageBoard.MaxRequests*CrossPageBoard.MaxPages];
    internal ref TabFit FitAt(int item,int page)=>ref _fit[item*CrossPageBoard.MaxPages+page];
    internal readonly bool[] Trusted=new bool[CrossPageBoard.MaxPages],Blank=new bool[CrossPageBoard.MaxPages];
    internal static ExperimentalRoutingScratch Rent()=>Interlocked.Exchange(ref _idle,null)??new();
    internal void Return()
    {
        Batch.ReleaseReferences();
        Interlocked.CompareExchange(ref _idle,this,null);
    }
    internal static void Warm()=>Rent().Return();
}
