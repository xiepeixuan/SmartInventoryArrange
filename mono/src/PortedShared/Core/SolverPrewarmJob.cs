namespace SmartInventoryArrange.Core;

// The host only hands us cancellation tokens and a compatibility flag. Do not
// add game or Unity calls here: Mono may initialize a referenced native type
// as early as JIT compilation, before the game has selected its language.
internal sealed class SolverPrewarmJob
{
    private readonly CancellationToken _lifetime;
    private readonly bool _makeRoom;
    private int _insertReady;
    internal bool InsertReady=>Volatile.Read(ref _insertReady)!=0;
    internal SolverPrewarmJob(CancellationToken lifetime,bool makeRoom)
    {_lifetime=lifetime;_makeRoom=makeRoom;}

    internal void Run(CancellationToken hostToken)
    {
        using var linked=CancellationTokenSource.CreateLinkedTokenSource(_lifetime,hostToken);
        var token=linked.Token;
        if(token.IsCancellationRequested)return;
        try
        {
            if(_makeRoom)
            {
                InsertStartupPrewarm.Run(token);
                if(!token.IsCancellationRequested)Volatile.Write(ref _insertReady,1);
            }
        }
        catch(OperationCanceledException) when(token.IsCancellationRequested){return;}
        // Optional cache warm-up must not stop the other independent solver.
        catch(Exception){ }
        if(!token.IsCancellationRequested)_=StartupPrewarm.Run(token);
    }
}
