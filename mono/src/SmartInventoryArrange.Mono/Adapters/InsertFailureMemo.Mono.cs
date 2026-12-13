using SmartInventoryArrange.Core;

namespace SmartInventoryArrange;

internal static class InsertFailureMemo
{
    internal static readonly InsertFailureFifo Cache=new();

    // Native deposition/merging remains ahead of every lookup. Do not reuse a
    // partial transfer or a native receipt, even if the rest cannot fit.
    internal static bool Applicable(SmartInsertRequest request)=>!request.Undo.Inventories.Any();

    internal static string Route(SmartInsertRequest request,LayoutItem[] models,IEnumerable<string> pages)
    {
        string[] items=new string[request.Items.Length];
        for(int i=0;i<items.Length;i++)
        {
            var r=request.Items[i];var m=models[i];var signature=new InsertFailureFingerprint();
            signature.Add(NativeIdentity.Of(r.Source).ToInt64());signature.Add(NativeIdentity.Of(r.Item).ToInt64());
            signature.Add(r.Item.identifier);signature.Add(r.Item.uniqueId);signature.Add(r.Amount);signature.Add(r.ObservedCount);signature.Add(r.QueuedGeometry);
            signature.AddStrings(m.Categories);
            foreach(var pose in m.Orientations){signature.Add(pose.GameOrientation);signature.Add(pose.Mask.Signature);signature.Add(pose.Rotated);}
            items[i]=signature.Finish();
        }
        var scope=request.ClosedScope switch
        {
            null=>InsertFailureScope.Open,
            {Specified:true}=>InsertFailureScope.SpecifiedTab,
            {Facility:true}=>InsertFailureScope.StorageFacility,
            _=>InsertFailureScope.ContainerIcon
        };
        string route=InsertFailureFingerprint.Route(scope,request.KeepContainers,request.DefaultOrientation,FixedRules.Revision,request.DropAnchor,pages,items);
        return request.ContentRoute==null?route:route+"|content-routing:direct-v2";
    }
    internal static InsertFailureKey? Captured(string route,InsertInventorySnapshot[] snapshots)
    {
        try
        {
            var content=new InsertFailureFingerprint();
            foreach(var snapshot in snapshots.OrderBy(s=>NativeIdentity.Of(s.Inventory).ToInt64()))snapshot.AppendFailureFingerprint(content);
            return new(route,content.Finish());
        }
        catch(InvalidOperationException){return null;}
        catch(ArgumentException){return null;}
    }

    // Hidden pages have no transactional snapshot on failure. Sample content
    // cooperatively only for a potential hit or when actually recording a miss.
    internal static IEnumerable<int> HiddenContent(string route,IEnumerable<GameGridInventory> grids,
        Action<InsertFailureKey?,Func<bool>?> ready)
    {
        var content=new InsertFailureFingerprint();
        var observed=new List<(GameGridInventory Grid,string Shape,GameItem[] Members,string[] Keys)>();
        foreach(var grid in grids.Distinct().OrderBy(g=>NativeIdentity.Of(g).ToInt64()))
        {
            var shape=UndoInventory.Geometry(grid.inventoryShape);
            var members=grid.childItems.ToArray();
            var keys=new string[members.Length];
            content.Add(NativeIdentity.Of(grid).ToInt64());content.Add(shape);content.Add(members.Length);
            for(int i=0;i<members.Length;i++)
            {
                if(ItemKey(grid,members[i]) is not {} key){ready(null,null);yield break;}
                keys[i]=key;content.Add(key);
                yield return 0;
            }
            if(!members.SequenceEqual(grid.childItems)){ready(null,null);yield break;}
            observed.Add((grid,shape,members,keys));
        }
        ready(new(route,content.Finish()),StillCurrent);

        // Cooperative reads can span several frames; only accept a memo key
        // after checking that the complete collected state is still current.
        bool StillCurrent()
        {
            foreach(var (grid,shape,members,keys) in observed)
            {
                if(UndoInventory.Geometry(grid.inventoryShape)!=shape||!members.SequenceEqual(grid.childItems))return false;
                for(int i=0;i<members.Length;i++)if(ItemKey(grid,members[i])!=keys[i])return false;
            }
            return true;
        }
    }
    private static string? ItemKey(GameGridInventory grid,GameItem item)
    {
        if(item==null||item.modifiedShape==null||!ReferenceEquals(item.parentInventory,grid))return null;
        try
        {
            var content=new InsertFailureFingerprint();
            content.Add(NativeIdentity.Of(item).ToInt64());content.Add(item.identifier);content.Add(item.uniqueId);
            content.Add(item.unitCount);content.Add(NativeRules.IsAnchored(item));content.Add(RepackProtection.Holds(item));
            content.AddStrings(InstanceOrderNative.ReadTypeArray(item).OrderBy(x=>x,StringComparer.Ordinal));
            content.Add(UndoInventory.Geometry(item.modifiedShape));
            content.Add(InstanceOrderNative.CaptureRaw(item).Snapshot.Fingerprint);
            return content.Finish();
        }
        catch(InvalidOperationException){return null;}
        catch(ArgumentException){return null;}
    }
}
