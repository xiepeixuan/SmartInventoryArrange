namespace SmartInventoryArrange;

internal static class ExpandedStorageHost
{
    internal static bool IsKnownId(string? name)
        =>name=="expanded_storage_save_bag"||name?.StartsWith("expanded_storage_save_bag_",StringComparison.Ordinal)==true;
    internal static bool Is(GameItem item)
    {
        // A namespace match is not enough: the actual shape must be empty.
        if(!IsKnownId(item.identifier))return false;
        var shape=item.modifiedShape;
        if(shape==null)return false;
        for(int y=0;y<shape.globalHeight;y++)
        for(int x=0;x<shape.globalWidth;x++)
            if(shape.Get(shape.minX+x,shape.minY+y)!=0)return false;
        return true;
    }
}
