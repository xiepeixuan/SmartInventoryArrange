using SmartInventoryArrange.Core;
using SmartInventoryArrange.Serialization;

namespace SmartInventoryArrange;

internal sealed partial class InventoryTransaction
{
    private sealed record SavedPose(int[][] Cells,int OffsetX,int OffsetY,int Width,int Height);
    private static SavedPose ReadSavedPose(GridShape shape)
    {
        var cells=new List<int[]>();
        for(int y=0;y<shape.globalHeight;y++)
        for(int x=0;x<shape.globalWidth;x++)
            if(shape.Get(shape.minX+x,shape.minY+y)!=0)cells.Add(new[]{x,y});
        if(cells.Count==0)return new(Array.Empty<int[]>(),0,0,0,0);
        int ox=cells.Min(c=>c[0]),oy=cells.Min(c=>c[1]);
        foreach(var c in cells){c[0]-=ox;c[1]-=oy;}
        return new(cells.ToArray(),ox,oy,cells.Max(c=>c[0])+1,cells.Max(c=>c[1])+1);
    }

    internal static string SaveCurrentInventory(GameGridInventory inventory,string title,DateTimeOffset now)=>
        SaveInventoryData(inventory,title,now,SmartArrangeMod.ShouldKeepContainers(SettingsRuntime.ShortcutPreserve),SettingsRuntime.DefaultOrientation,null);

    internal void WriteFallbackInventory(string runId,long sequence)
    {
        if(!Guid.TryParseExact(runId,"N",out _)||sequence<1)throw new ArgumentException("Invalid click identifier.");
        string id=FormattableString.Invariant($"{runId}-seq-{sequence:D6}");
        string title=_inventory.GetParentItem()?.GetDisplayName(true)??"Inventory";
        SaveInventoryData(_inventory,title,DateTimeOffset.Now,_keepContainers,_defaultOrientation,id);
    }

    private static string SaveInventoryData(GameGridInventory inventory,string title,DateTimeOffset now,bool keep,bool defaultOrientation,string? fallbackId)
    {
        NativeIdentity.AssertMainThread();
        var grid=inventory.inventoryShape??throw new InvalidOperationException("No inventory grid.");
        int width=grid.width,height=grid.height;
        if(width<=0||height<=0)throw new InvalidOperationException("Invalid inventory dimensions.");
        var disabled=new List<int[]>();
        for(int y=0;y<height;y++)
        for(int x=0;x<width;x++)
            if(grid.Get(x+grid.minX,y+grid.minY)!=0)disabled.Add(new[]{x,y});

        var children=inventory.childItems.ToArray();
        var counts=children.GroupBy(i=>$"{i.identifier}\u001f{i.uniqueId:D10}").ToDictionary(g=>g.Key,g=>g.Count(),StringComparer.Ordinal);
        var categories=children.SelectMany(Categories).Append("~unknown").Distinct(StringComparer.Ordinal)
            .OrderBy(CategoryRank).ThenBy(x=>x,StringComparer.Ordinal).Select((name,index)=>(name,index)).ToDictionary(x=>x.name,x=>x.index,StringComparer.Ordinal);
        var items=new List<object>();var fixedPlacements=new List<object>();var nonGridItems=new List<object>();
        for(int i=0;i<children.Length;i++)
        {
            var item=children[i];var shape=item.modifiedShape??throw new InvalidOperationException($"Missing shape: {item.identifier}.");
            var current=ReadSavedPose(shape);
            bool host=ExpandedStorageHost.Is(item);
            bool isFixed=host||!ReferenceEquals(item.parentInventory,inventory)||NativeRules.IsAnchored(item)||!item.MayRemove()||
                keep&&PreserveItem(item,item.contentWindow!=null);
            var vanilla=ReadSavedPose(new GridShapeBuilder(shape).SetOrientation(0).SetFlipped(false).SetPosition(0,0).Build());
            var cats=Categories(item);
            var primary=cats.OrderBy(CategoryRank).ThenBy(x=>x,StringComparer.Ordinal).FirstOrDefault()??"~unknown";
            var nativeOrientations=current.Cells.Length==0?Array.Empty<Orientation>():BuildOrientations(shape);
            var allowed=SupplyCrateOrientationPolicy.Allowed(cats,nativeOrientations);
            var entry=new{
                stableId=StableId(item,i,counts),itemId=item.identifier,name=item.GetDisplayName(true)??item.identifier,quantity=item.unitCount,
                x=shape.minX+current.OffsetX-grid.minX,y=shape.minY+current.OffsetY-grid.minY,orientation=shape.orientation,flipped=shape.flipped,
                nativeX=shape.minX-grid.minX,nativeY=shape.minY-grid.minY,nativeWidth=shape.globalWidth,nativeHeight=shape.globalHeight,
                offsetX=current.OffsetX,offsetY=current.OffsetY,cells=current.Cells,width=vanilla.Width,height=vanilla.Height,
                defaultOrientation=0,defaultFlipped=false,defaultCells=vanilla.Cells,defaultOffsetX=vanilla.OffsetX,defaultOffsetY=vanilla.OffsetY,
                categories=cats,@fixed=isFixed,priority=VisualPriority(primary),
                allowed=allowed.Select(o=>new{orientation=o.GameOrientation,cells=o.Mask.Cells.Select(c=>new[]{c.X,c.Y})}),
                nativeOrientations=nativeOrientations.Select(o=>new{orientation=o.GameOrientation,cells=o.Mask.Cells.Select(c=>new[]{c.X,c.Y})})
            };
            if(current.Cells.Length==0)nonGridItems.Add(entry);
            else if(isFixed)fixedPlacements.Add(entry);
            else items.Add(entry);
        }
        string filename=new string(title.Take(50).Select(c=>char.IsLetterOrDigit(c)||c is '-' or '_'?c:'_').ToArray());
        string sampleId=fallbackId??$"{now:yyyyMMdd-HHmmss-fff}_{filename}_{Guid.NewGuid():N}";
        string path=(fallbackId==null?"SavedInventories/":"SavedInventories/fallback/")+sampleId+".json";
        MonoDiagnostics.Write(path,GameJson.Serialize(new{schemaVersion=1,sampleId,version=PlayerTestBuild.Version,savedAt=now,containerName=title,
            width,height,disabled,fixedPlacements,defaultOrientation,keepContainers=keep,items,nonGridItems,
            instanceOrder=Array.Empty<object>(),categoryOrder=categories,provenance=new{nativeMasks=true,nativeStableIds=true,manualSnapshot=fallbackId==null}}));
        if(!ModHelper.ModDataFileExists(MonoDiagnostics.ModId,path))throw new InvalidOperationException("ModData did not confirm the file.");
        return path;
    }
}

internal static class SavedInventoryHotkey
{
    private static string _text="";
    private static double _until;
    internal static string Text(double now)=>now<_until?_text:"";
    internal static void Clear(){_text="";_until=0;}
    private static string L(string cn,string en,string ru)=>GameLanguage.Chinese?cn:GameLanguage.Russian?ru:en;
    private static void Show(string text){_text=text;_until=SmartInsertFeedback.Now+2;}
    internal static void Run()
    {
        try
        {
            if(SmartArrangeMod.Busy||ArrangeUndo.Running||ArrangeUndo.NativeSorting||OpenInventoryBatch.PendingCount>0||ItemMouseDragHandler.current?.IsDraggingItem==true||ItemMultiSelectHandler.current?.IsGroupDragging==true)
            {Show(L("保存失败：请先结束拖动或整理。","Save failed: finish dragging or arranging first.","Не удалось сохранить: завершите перетаскивание или сортировку."));return;}
            var hover=HoveredInventory.Capture(requireSortable:false);
            var targets=hover==null?OpenInventories.Snapshot(requireSortable:false,reportErrors:false):new[]{hover};
            if(targets.Count==0){Show(L("保存失败：没有打开的容器。","Save failed: no open containers.","Не удалось сохранить: нет открытых контейнеров."));return;}
            var lines=new List<string>();var now=DateTimeOffset.Now;
            foreach(var target in targets)
            {
                string title=target.WindowTitle;
                try
                {
                    if(string.IsNullOrWhiteSpace(title))title=target.Inventory.GetParentItem()?.GetDisplayName(true)??L("容器","Container","Контейнер");
                    InventoryTransaction.SaveCurrentInventory(target.Inventory,title,now);
                    lines.Add(L("已保存：","Saved: ","Сохранено: ")+title);
                }
                catch(Exception ex){lines.Add(L("保存失败：","Save failed: ","Не удалось сохранить: ")+title+" — "+ex.Message);}
            }
            Show(string.Join("\n",lines));
        }
        catch(Exception ex){Show(L("保存失败：","Save failed: ","Не удалось сохранить: ")+ex.Message);}
    }
}
