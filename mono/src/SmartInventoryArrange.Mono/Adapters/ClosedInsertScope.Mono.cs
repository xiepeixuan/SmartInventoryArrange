using SmartInventoryArrange.Core;

namespace SmartInventoryArrange;

// Resolves only an explicit native tab or an explicitly hit storage item. It
// never chooses a target from focus history or scans the player's inventories.
internal sealed class ClosedInsertScope
{
    internal sealed record Page(GameGridInventory Grid,int Tab);
    private static readonly System.Reflection.FieldInfo? InsideBorder=HarmonyLib.AccessTools.Field(typeof(GameGridInventory),"insideBorder");
    private static bool Ready(GameGridInventory grid)=>grid.handler!=null&&ReferenceEquals(grid.handler.element,grid)&&InsideBorder?.GetValue(grid)!=null;
    private readonly GameInventory _ownerParent;
    private readonly string _ownerPose;
    private readonly PixelElement _root;
    private readonly bool _visible;
    private readonly int _selected;
    internal GameItem Owner {get;}
    internal PixelWindow Window {get;}
    internal Page[] Pages {get;}
    internal Page[] NativeOrder {get;}
    internal bool Specified {get;}
    internal bool Facility {get;}

    private ClosedInsertScope(GameItem owner,GameInventory parent,PixelWindow window,PixelElement root,Page[] pages,
        int selected,GameGridInventory? exact,bool facility)
    {
        Owner=owner;_ownerParent=parent;Window=window;_root=root;Pages=pages;_selected=selected;
        _ownerPose=UndoInventory.Geometry(owner.modifiedShape);_visible=window.IsVisible();Specified=exact!=null;Facility=facility;
        NativeOrder=exact!=null?pages.Where(p=>ReferenceEquals(p.Grid,exact)).ToArray():
            ClosedInsertSelection.NativeTabOrder(pages.Length,selected).Select(i=>pages[i]).ToArray();
    }

    internal static ClosedInsertScope? Capture(GameItem owner,GameGridInventory? exact=null,bool facility=false)
    {
        NativeIdentity.AssertMainThread();
        if(owner.parentInventory is not {} parent||owner.contentWindow is not {} window||window.childElement is not {} root||
            !GeneralHelper.MayPlayerInsertInto(owner))return null;
        if(facility&&(exact!=null||!IsFacilityCandidate(owner)||owner.examineWindow!=null||window.IsVisible()))return null;
        if(!FindPages(root,exact!=null,facility,out var pages,out int selected))return null;
        if(exact!=null)
        {
            if(!pages.Any(x=>ReferenceEquals(x.Grid,exact))||OpenInventories.Contains(exact,requireSortable:false))return null;
            if(!Legal(owner,exact))return null;
        }
        else if(pages.All(x=>OpenInventories.Contains(x.Grid,requireSortable:false))||pages.Any(x=>!Legal(owner,x.Grid)))return null;
        return new(owner,parent,window,root,pages,selected,exact,facility);
    }

    internal bool Owns(GameGridInventory grid)
    {
        if(!ReferenceEquals(Owner.parentInventory,_ownerParent)||!ReferenceEquals(Owner.contentWindow,Window)||
            !ReferenceEquals(Window.childElement,_root)||!FindPages(_root,Specified,Facility,out var now,out _)||
            !NativeOrder.Any(p=>ReferenceEquals(p.Grid,grid))||!now.Any(p=>ReferenceEquals(p.Grid,grid)))
            return false;
        return Legal(Owner,grid)&&Ready(grid);
    }
    internal bool Current(bool requireReady=false)
    {
        NativeIdentity.AssertMainThread();
        if(!ReferenceEquals(Owner.parentInventory,_ownerParent)||!ReferenceEquals(Owner.contentWindow,Window)||
           !ReferenceEquals(Window.childElement,_root)||Window.IsVisible()!=_visible||
           UndoInventory.Geometry(Owner.modifiedShape)!=_ownerPose||!GeneralHelper.MayPlayerInsertInto(Owner))return false;
        if((Facility&&(!IsFacilityCandidate(Owner)||Owner.examineWindow!=null))||!FindPages(_root,Specified,Facility,out var pages,out int selected)||
            selected!=_selected||pages.Length!=Pages.Length)return false;
        for(int i=0;i<pages.Length;i++)
            if(!ReferenceEquals(Pages[i].Grid,pages[i].Grid))return false;
        foreach(var p in NativeOrder)
            if(!Legal(Owner,p.Grid)||requireReady&&!Ready(p.Grid))return false;
        return true;
    }

    private static bool Legal(GameItem owner,GameGridInventory grid)
        =>ReferenceEquals(grid.GetParentItem(),owner)&&BatchInventoryPolicy.Allows(grid)&&GeneralHelper.MayPlayerInsertInto(grid);

    // This is a native topology, not a localized name or a room-coordinate guess.
    internal static bool IsFacilityCandidate(GameItem owner)
        =>owner.itemTypes?.Contains("STORAGE")==true&&
          owner.contentWindow?.childElement is MachineryPanelRow{searchUsingPriority:true};

    internal static bool CanDeferFacilityPreview(GameItem owner)
        =>IsFacilityCandidate(owner)&&owner.parentInventory!=null&&owner.examineWindow==null&&
          owner.contentWindow is {} window&&!window.IsVisible()&&
          FindPages(window.childElement,false,true,out var pages,out _)&&
          pages.All(p=>ReferenceEquals(p.Grid.GetParentItem(),owner)&&Ready(p.Grid)&&BatchInventoryPolicy.Allows(p.Grid));

    private static bool FindPages(PixelElement? root,bool specified,bool facility,out Page[] pages,out int selected)
    {
        pages=Array.Empty<Page>();selected=-1;
        if(root is GameGridInventory grid){pages=new[]{new Page(grid,1)};selected=0;return true;}
        if(root is not MachineryPanelRow row||!specified&&row.searchUsingPriority!=facility||
            row.GetPanel("storage")?.content is not MachineryTabs tabs)return false;
        if(facility&&row.GetType()!=typeof(MachineryPanelRow))return false;
        var result=new List<Page>(tabs.count);var seen=new HashSet<IntPtr>();
        for(int i=0;i<tabs.count;i++)
        {
            if(tabs.GetTabInventory(i) is not GameGridInventory tab||!seen.Add(NativeIdentity.Of(tab))||
                facility&&(tab.GetType()!=typeof(GameGridInventory)||tab.slotPriorityFunc!=null))return false;
            result.Add(new(tab,i+1));
        }
        if(facility)
        {
            // In priority rows the native children collection is the actual
            // storage search input. Refuse extra panels or reordered children.
            var native=row.children;
            if(native.Count!=result.Count||native.Where((node,i)=>!ReferenceEquals(node,result[i].Grid)).Any())return false;
        }
        pages=result.ToArray();selected=tabs.selected;
        return pages.Length!=0;
    }
}
