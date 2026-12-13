using UnityEngine;
using UnityEngine.EventSystems;
namespace SmartInventoryArrange;

internal enum ArrangeShortcutScope { AllOpen, UnderMouse }

internal static class HoveredInventory
{
    // Trigger-time only. The FIRST sorted UI hit is authoritative: do not scan
    // lower hits for an inventory behind a modal, window header or unrelated UI.
    internal static OpenInventories.Target? Capture()=>Capture(out _);
    internal static OpenInventories.Target? Capture(out bool stash)
    {
        stash=false;
        NativeIdentity.AssertMainThread();
        if(EventSystem.current==null||(ItemMouseDragHandler.current?.IsDraggingItem??false))return null;
        var hits=new List<RaycastResult>();
        EventSystem.current.RaycastAll(new PointerEventData(EventSystem.current){position=Input.mousePosition},hits);
        if(hits.Count==0||hits[0].gameObject==null||!hits[0].gameObject.activeInHierarchy)return null;
        var node=hits[0].gameObject.GetComponentInParent<TreeNodeRender>();
        var seen=new HashSet<IntPtr>();GameGridInventory? inventory=null;PixelWindow? window=null;
        while(node!=null&&seen.Add(NativeIdentity.Of(node)))
        {
            // Window chrome is not an inventory. Never traverse another window.
            if(node.window!=null){window=node.window;break;}
            if(inventory==null)
            {
                if(node.element is GameItem item)
                {inventory=item.parentInventory as GameGridInventory;if(inventory==null)return null;}
                else if(node.element is GameInventory found)
                {inventory=found as GameGridInventory;if(inventory==null)return null;}
            }
            node=node.parent;
        }
        if(window==null||inventory==null)return null;
        // Prove membership in this exact visible window, not just in any window.
        var target=OpenInventories.Snapshot(window).FirstOrDefault(t=>ReferenceEquals(t.Inventory,inventory));
        if(target==null&&ReferenceEquals(inventory,EmporiumEntry.Instance?.afterhourInventory)&&
            OpenInventories.Snapshot(window,requireSortable:false).Any(t=>ReferenceEquals(t.Inventory,inventory)))
            stash=GroundNotice.Blocked(inventory);
        return target;
    }
}
