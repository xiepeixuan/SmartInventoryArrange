namespace SmartInventoryArrange;

// Per-instance, current-grid only. Never change tags, pin state or settings.
// The machine takes power from its own slot, but works on neighbouring cells.
internal static class RepackProtection
{
    private static bool Active(GameItem machine)=>machine.identifier=="repackager"&&
        (machine.IsTag("PINNED_TAG")||SettingsRuntime.ShortcutPreserve&&FixedRules.PreserveGeometry(machine));

    internal static bool Holds(GameItem item)
    {
        if(item.parentInventory is not GameGridInventory grid)return false;
        if(Active(item))return true;
        if(!item.IsTag("STOLEN_TAG")||!GeneralHelper.IsItemOwned(item))return false;
        foreach(var other in grid.childItems)
        {
            if(other==null||ReferenceEquals(item,other)||!Active(other))continue;
            if(!ReferenceEquals(other.parentInventory,grid)||item.modifiedShape==null||other.modifiedShape==null)
                throw new OperationCanceledException("Repackager membership or footprint changed.");
            if(Touches(item.modifiedShape,other.modifiedShape))return true;
        }
        return false;
    }

    private static bool Touches(GridShape a,GridShape b)
    {
        int x0=b.minX,y0=b.minY,right=x0+b.globalWidth,bottom=y0+b.globalHeight;
        bool Occupied(int x,int y)=>x>=x0&&x<right&&y>=y0&&y<bottom&&b.Get(x,y)!=0;
        int endX=Math.Min(a.minX+a.globalWidth,right+1),endY=Math.Min(a.minY+a.globalHeight,bottom+1);
        for(int y=Math.Max(a.minY,y0-1);y<endY;y++)
        for(int x=Math.Max(a.minX,x0-1);x<endX;x++)
            if(a.Get(x,y)!=0&&(Occupied(x-1,y)||Occupied(x+1,y)||Occupied(x,y-1)||Occupied(x,y+1)))return true;
        return false;
    }
}
