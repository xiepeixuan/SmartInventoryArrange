namespace SmartInventoryArrange;

internal static class ExpandedStorageHost
{
    internal static bool Is(GameItem item)
    {
        const string id="expanded_storage_save_bag";
        var name=item.identifier;
        // Same ordinal ID rule as ExpandedStorageHostIdentity.IsHostIdentifier.
        // The prefix is a namespace boundary, not a promise about suffix format.
        if(name!=id&&name?.StartsWith(id+"_",StringComparison.Ordinal)!=true)return false;
        var shape=item.modifiedShape;
        if(shape==null)return false;
        for(int y=0;y<shape.globalHeight;y++)
        for(int x=0;x<shape.globalWidth;x++)
            if(shape.Get(shape.minX+x,shape.minY+y)!=0)return false;
        return true;
    }
}
