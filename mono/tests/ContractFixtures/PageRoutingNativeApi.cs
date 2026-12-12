using System.Runtime.CompilerServices;
using Il2Cpp;

public static class GraphUtils
{
    // Native 40-iteration admission boundary; the policy and transactions
    // above this boundary come from the actual linked production source.
    public static int TryAcceptAll(GraphNodeStorage owner,GameItem item,int amount)
    {
        int left=amount<0?item.unitCount:amount;
        for(int retry=0;retry<40&&left>0;retry++)
        {
#if GROUP_FIXTURE
            var slot=owner is GameGridInventory grid?GroupMatrix.Find(grid,item):(owner as GameItem)?.TryFindOneValidInventorySlot(item);
            if(slot==null||slot.numTransfer<=0)break;
#else
            if(owner is not GameItem target||target.TryFindOneValidInventorySlot(item) is not {numTransfer:>0} slot)break;
#endif
            int took=slot.TryAcceptOnce(left);if(took==0)break;left-=took;
        }
        return left;
    }
}
namespace Il2Cpp
{
    public partial class GameItem
    {
        public static bool RouteFixtureSortSearch;
        public static Action<GameItem,GameItem>? RouteFixtureSearchProbe;
        public int GetModifiedItemSize()=>modifiedShape.DefaultCells.Length;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public SlotMarker? TryFindOneValidInventorySlot(GameItem item)
        {
            RouteFixtureSearchProbe?.Invoke(this,item);
            var child=contentWindow?.childElement;
            if(child is GameGridInventory grid)return Slot(grid,item);
            if(child is not MachineryPanelRow row||row.GetPanel("storage")?.content is not MachineryTabs tabs)return null;
#if GROUP_FIXTURE
            return GroupMatrix.Choose(tabs.Tabs.OfType<GameGridInventory>().ToArray(),tabs.selected,row.searchUsingPriority,item);
#else
            var ordered=Enumerable.Range(0,tabs.Tabs.Count).Reverse().OrderByDescending(i=>i==tabs.selected);
            SlotMarker? first=null;
            foreach(int i in ordered)
            {
                if(tabs.Tabs[i] is not GameGridInventory g||Slot(g,item) is not {} slot)continue;
                if(!row.searchUsingPriority||!RouteFixtureSortSearch)return slot;
                first??=slot;
            }
            return first;
#endif
        }
        private static SlotMarker? Slot(GameGridInventory grid,GameItem item)
        {
            if(RouteFixtureSortSearch)grid.childItems.Sort((a,b)=>
            {
                int area=b.GetModifiedItemSize().CompareTo(a.GetModifiedItemSize());
                return area!=0?area:b.uniqueId.CompareTo(a.uniqueId);
            });
            if(!grid.MayHaveValidInventorySlot(item))return null;
            foreach(var stock in grid.childItems)
                if(stock.MayStack(item)&&stock.GetStackSlot(item) is {numTransfer:>0} stacked)return stacked;
            var shape=item.modifiedShape;
            for(int y=0;y+shape.globalHeight<=grid.inventoryShape.height;y++)
                for(int x=0;x+shape.globalWidth<=grid.inventoryShape.width;x++)
                {
                    var pos=shape.Clone();
                    pos.minX=x;pos.minY=y;
                    if(grid.TryInventorySlot(item,item.unitCount,pos,item.modifiedState) is {numTransfer:>0} slot)return slot;
                }
            return null;
        }
    }
}