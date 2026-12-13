namespace SmartInventoryArrange;

internal static class GroundNotice
{
    internal static bool Blocked(GameGridInventory? grid)
    {
        if(grid==null||!ReferenceEquals(grid,EmporiumEntry.Instance?.afterhourInventory))return false;
        try
        {
            if(!InventorySortHelper.MaySort(grid)||InventorySortHelper.CanSort(grid))return false;
            foreach(var i in grid.childItems)
                if(i!=null&&ReferenceEquals(i.parentInventory,grid)&&i.identifier=="dumping_ground_stash"&&
                    i.IsTag("HIDDEN_STASH_TAG")&&!i.IsTag("PINNED_TAG")&&!NativeRules.IsAnchored(i)&&!i.MayRemove())return true;
        }
        catch(Exception){return false;} // Failed diagnostics must not replace the original reason.
        return false;
    }

    internal static string Message=>FixedRules.L(
        "地面有不可移动的暗格，游戏也不能整理这页。若能用游戏的固定功能钉住暗格，请固定后再试。",
        "The game cannot sort this ground page because it has an immovable Hidden Stash. If the game lets you pin the stash, pin it and try again.",
        "Игра не может отсортировать эту страницу: на земле есть неподвижный тайник. Если игра позволяет, закрепите его и попробуйте снова.");
}
