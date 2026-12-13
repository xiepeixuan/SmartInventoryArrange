namespace SmartInventoryArrange;

internal sealed class CrossPageNativeAdmission
{
    private readonly ClosedInsertScope _scope;
    private readonly Dictionary<string,List<GameItem>> _byId;
    private readonly Dictionary<GraphNodeStorage,GraphNodeStorage[]> _edges;

    private CrossPageNativeAdmission(ClosedInsertScope scope,Dictionary<string,List<GameItem>> byId,
        Dictionary<GraphNodeStorage,GraphNodeStorage[]> edges)
    {_scope=scope;_byId=byId;_edges=edges;}

    internal static CrossPageNativeAdmission? Capture(ClosedInsertScope scope,Func<bool> charge)
    {
        NativeIdentity.AssertMainThread();
        if(scope.Specified||scope.Pages.Length<2||
            scope.Window.childElement is not MachineryPanelRow{searchUsingPriority:false} row)return null;
        var edges=new Dictionary<GraphNodeStorage,GraphNodeStorage[]>();
        if(!Read(scope.Owner,out var ownerChildren)||!ownerChildren.Contains(scope.Window)||
            !Read(scope.Window,out var windowChildren)||windowChildren.Length!=1||!ReferenceEquals(windowChildren[0],row)||
            !Read(row,out var panels))return null;

        int first=panels.Length,last=-1;
        foreach(var page in scope.Pages)
        {
            if(!charge()||!ReferenceEquals(page.Grid.GetParentItem(),scope.Owner))return null;
            int i=Array.IndexOf(panels,page.Grid);
            if(i<0||Array.LastIndexOf(panels,page.Grid)!=i)return null;
            first=Math.Min(i,first);last=Math.Max(i,last);
        }
        // The native queue expands these panel nodes in FIFO order. A panel
        // between two pages contributes its immediate items at the same depth.
        // Descendants deeper in the queue cannot interleave with a leaf move.
        var byId=new Dictionary<string,List<GameItem>>(StringComparer.Ordinal);
        var seen=new HashSet<GraphNodeStorage>();
        for(int i=first;i<=last;i++)
        {
            if(!seen.Add(panels[i])||!Read(panels[i],out var children))return null;
            foreach(var child in children)
            {
                if(child is not GameItem item)continue;
                if(!seen.Add(item)||!ReferenceEquals(item.parentInventory,panels[i]))return null;
                if(!byId.TryGetValue(item.identifier,out var same))byId.Add(item.identifier,same=new());
                same.Add(item);
            }
        }
        return new(scope,byId,edges);

        bool Read(GraphNodeStorage node,out GraphNodeStorage[] children)
        {
            children=Array.Empty<GraphNodeStorage>();
            if(!charge()||edges.ContainsKey(node))return false;
            var actual=node.children;
            foreach(var child in actual)if(child==null||!charge())return false;
            children=actual.ToArray();edges.Add(node,children);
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
        return ReferenceEquals(_scope,scope)&&scope.Window.childElement is MachineryPanelRow{searchUsingPriority:false};
    }

    internal bool AllowsItemMove(GameItem item,GameGridInventory from,GameGridInventory to,Func<bool> charge)
    {
        NativeIdentity.AssertMainThread();
        if(!_edges.ContainsKey(from)||!_edges.ContainsKey(to)||!ReferenceEquals(item.parentInventory,from)||
            !_byId.TryGetValue(item.identifier,out var same)||!same.Contains(item))return false;
        foreach(var peer in same)
        {
            if(!charge())return false;
            if(!ReferenceEquals(peer,item)&&!WarehouseStateEquivalent.Same(item,peer))return false;
        }
        return true;
    }

    internal static bool MayMoveWhole(GameItem item,GameGridInventory from,GameGridInventory to)
    {
        NativeIdentity.AssertMainThread();
        return !ReferenceEquals(from,to)&&ReferenceEquals(item.parentInventory,from)&&item.unitCount>0&&
            item.contentWindow==null&&item.examineWindow==null&&!RepackProtection.Holds(item)&&!NativeRules.IsAnchored(item)&&!FixedRules.PreserveGeometry(item)&&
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
            if(!ReferenceEquals(stack.parentInventory,target)||stack.contentWindow!=null||stack.examineWindow!=null||NativeRules.IsAnchored(stack)||
                RepackProtection.Holds(stack)||FixedRules.PreserveGeometry(stack)||!stack.MayStack(item))return null;
            slot=stack.GetStackSlot(item);
        }
        else slot=shape==null?null:target.TryInventorySlot(item,amount,shape,item.modifiedState);
        return slot!=null&&slot.numTransfer>=amount&&ReferenceEquals(slot.targetItem,stack)?slot:null;
    }
}
