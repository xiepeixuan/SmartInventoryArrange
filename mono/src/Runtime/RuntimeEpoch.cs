namespace SmartInventoryArrange.Migration.Runtime;
// Main-thread lifecycle token. Invalidating a worker never mutates its frontier.
internal sealed class RuntimeEpoch
{
    internal bool Enabled { get; private set; }
    internal long Generation { get; private set; }
    internal void Enable() { Enabled=true; Invalidate(); }
    internal void Disable() { Enabled=false; Invalidate(); }
    internal void Invalidate() { Generation=checked(Generation+1); }
    internal bool IsCurrent(long generation)=>Enabled && generation==Generation;
}
