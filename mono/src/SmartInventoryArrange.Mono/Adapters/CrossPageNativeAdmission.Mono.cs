namespace SmartInventoryArrange;

// Admission bridge for a future complete P4 witness. A null certificate is
// not an empty graph: without explicit, complete native roots P4 stays off.
internal sealed class CrossPageNativeAdmission
{
    private readonly HashSet<GraphNodeStorage> _baseNodes;
    private readonly HashSet<GraphNodeStorage> _otherSources;
    private readonly Dictionary<string,List<GameItem>> _byId;
    private readonly Dictionary<GraphNodeStorage,GraphNodeStorage[]> _edges;

    private CrossPageNativeAdmission(HashSet<GraphNodeStorage> baseNodes,HashSet<GraphNodeStorage> otherSources,
        Dictionary<string,List<GameItem>> byId,Dictionary<GraphNodeStorage,GraphNodeStorage[]> edges)
    {_baseNodes=baseNodes;_otherSources=otherSources;_byId=byId;_edges=edges;}

    internal static CrossPageNativeAdmission? Capture(GraphNodeStorage? inside,GraphNodeStorage? outside,
        IReadOnlyList<GraphNodeStorage> otherNativeRoots,bool complete,Func<bool> charge)
    {
        NativeIdentity.AssertMainThread();
        if(!complete)return null;
        var byId=new Dictionary<string,List<GameItem>>(StringComparer.Ordinal);
        var edges=new Dictionary<GraphNodeStorage,GraphNodeStorage[]>();
        var baseNodes=new HashSet<GraphNodeStorage>();
        var otherNodes=new HashSet<GraphNodeStorage>();
        if((inside==null)!=(outside==null))return null;
        if(inside!=null&&(!Walk(inside,baseNodes,byId)||!Walk(outside!,baseNodes,byId)))return null;
        foreach(var root in otherNativeRoots)
            if(root==null||!Walk(root,otherNodes,null))return null;
        return new(baseNodes,otherNodes,byId,edges);

        bool Walk(GraphNodeStorage root,HashSet<GraphNodeStorage> nodes,Dictionary<string,List<GameItem>>? items)
        {
            if(!charge())return false;
            var queue=new Queue<GraphNodeStorage>();
            if(nodes.Add(root))queue.Enqueue(root);
            while(queue.Count!=0)
            {
                if(!charge())return false;
                var n=queue.Dequeue();
                if(items!=null&&n is GameItem i)
                {
                    if(!items.TryGetValue(i.identifier,out var same))items.Add(i.identifier,same=new());
                    same.Add(i);
                }
                if(!edges.TryGetValue(n,out var children))
                {
                    var actual=n.children;
                    foreach(var _ in actual)if(!charge())return false;
                    children=actual.ToArray();edges.Add(n,children);
                }
                foreach(var child in children)
                {
                    if(child==null||!charge())return false;
                    if(nodes.Add(child))queue.Enqueue(child);
                }
            }
            return true;
        }
    }

    internal bool TopologyCurrent(Func<bool> charge)
    {
        NativeIdentity.AssertMainThread();
        foreach(var edge in _edges)
        {
            if(!charge())return false;
            var actual=edge.Key.children;
            if(actual.Count!=edge.Value.Length)return false;
            for(int i=0;i<actual.Count;i++)
                if(!charge()||!ReferenceEquals(actual[i],edge.Value[i]))return false;
        }
        return true;
    }

    internal bool AllowsWarehouse(ClosedInsertScope scope)
    {
        NativeIdentity.AssertMainThread();
        if(scope.Specified||scope.Facility||scope.Window.childElement is not MachineryPanelRow row||
            row.searchUsingPriority||_otherSources.Contains(scope.Owner))return false;
        foreach(var p in scope.Pages)
            if(_otherSources.Contains(p.Grid)||!ReferenceEquals(p.Grid.GetParentItem(),scope.Owner))return false;
        return true;
    }

    internal bool AllowsBaseMove(GameItem item,GameGridInventory from,GameGridInventory to,Func<bool> charge)
    {
        NativeIdentity.AssertMainThread();
        if(!_baseNodes.Contains(from)&&!_baseNodes.Contains(to))return true;
        if(!_byId.TryGetValue(item.identifier,out var same)||!same.Contains(item))return false;
        foreach(var peer in same)
        {
            if(!charge())return false;
            if(!ReferenceEquals(peer,item)&&(!item.MayStack(peer)||!peer.MayStack(item)))return false;
        }
        return true;
    }

    internal static bool MayMoveWhole(GameItem item,GameGridInventory from,GameGridInventory to)
    {
        NativeIdentity.AssertMainThread();
        return !ReferenceEquals(from,to)&&ReferenceEquals(item.parentInventory,from)&&item.unitCount>0&&
            item.contentWindow==null&&!NativeRules.IsAnchored(item)&&!FixedRules.PreserveGeometry(item)&&
            item.MayRemove()&&item.MaxNumRemove()>=item.unitCount&&GeneralHelper.MayPlayerInsertInto(to)&&
            to.MayHaveValidInventorySlot(item);
    }

    internal static SlotMarker? ExactSlot(GameItem item,GameGridInventory expectedSource,GameGridInventory target,
        GridShape? shape,GameItem? stack,int amount)
    {
        NativeIdentity.AssertMainThread();
        if(!ReferenceEquals(item.parentInventory,expectedSource)||amount!=item.unitCount||!MayMoveWhole(item,expectedSource,target))
            return null;
        SlotMarker? slot;
        if(stack!=null)
        {
            if(!ReferenceEquals(stack.parentInventory,target)||stack.contentWindow!=null||NativeRules.IsAnchored(stack)||
                FixedRules.PreserveGeometry(stack)||!stack.MayStack(item))return null;
            slot=stack.GetStackSlot(item);
        }
        else slot=shape==null?null:target.TryInventorySlot(item,amount,shape,item.modifiedState);
        return slot!=null&&slot.numTransfer>=amount&&ReferenceEquals(slot.targetItem,stack)?slot:null;
    }
}
