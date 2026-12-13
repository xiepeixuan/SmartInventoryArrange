using UnityEngine;
namespace SmartInventoryArrange;

// Only traverses the presentation graph of CURRENTLY visible windows. Never
// descends through an item into an unopened child container, or scans PlayerStore.
internal static class OpenInventories
{
    internal sealed record Target(GameGridInventory Inventory,string WindowTitle,PixelWindow? Window=null,PixelElement? Root=null);
    internal static IReadOnlyList<Target> Snapshot(PixelWindow? onlyWindow=null,bool requireSortable=true)
    {
        NativeIdentity.AssertMainThread();
        var result=new List<Target>();var ids=new HashSet<IntPtr>();
        var host=WindowsHandler.current;if(host==null)return result;
        var windows=host.visibleWindows.ToArray();
        var seenWindows=new HashSet<IntPtr>();
        foreach(var window in windows)
        {
            if(onlyWindow!=null&&!ReferenceEquals(window,onlyWindow))continue;
            if(window==null||!seenWindows.Add(NativeIdentity.Of(window)))continue;
            try
            {
                if(!window.IsVisible()||window.handler==null||!window.handler.gameObject.activeInHierarchy||window.childElement==null)continue;
                var stack=new Stack<GraphNodeStorage>();var seen=new HashSet<IntPtr>();
                // child is only the first collected storage for some composite UI.
                var roots=window.children;
                for(int i=roots.Count-1;i>=0;i--)if(roots[i]!=null)stack.Push(roots[i]);
                while(stack.Count>0)
                {
                    var node=stack.Pop();if(node==null||!seen.Add(NativeIdentity.Of(node)))continue;
                    if(node is GameItem)continue;
                    if(node is GameInventory)
                    {
                        if(node is GameGridInventory grid&&grid.handler!=null&&grid.handler.gameObject.activeInHierarchy&&ReferenceEquals(grid.handler.element,grid)&&!HiddenByPanel(grid)&&
                           (!requireSortable||(InventorySortHelper.MaySort(grid)&&InventorySortHelper.CanSort(grid)))&&ids.Add(NativeIdentity.Of(grid)))
                            result.Add(new(grid,window.titleString??"",window,window.childElement));
                        continue;
                    }
                    var children=node.children;if(children==null)continue;
                    for(int i=children.Count-1;i>=0;i--)if(children[i]!=null)stack.Push(children[i]);
                }
                // The night expedition backpack is rendered inside a SLOT, not
                // a separately opened content window. Inspect only this active
                // window's actual display tree, never GameItem.children.
                foreach(var render in window.handler.gameObject.GetComponentsInChildren<TreeNodeRender>(false))
                {
                    if(render==null||render.element is not GameGridInventory grid||!ReferenceEquals(render,grid.handler)||!ReferenceEquals(VisibleInventoryWindow(grid),window))continue;
                    if(grid.handler!=null&&grid.handler.gameObject.activeInHierarchy&&(!requireSortable||(InventorySortHelper.MaySort(grid)&&InventorySortHelper.CanSort(grid)))&&ids.Add(NativeIdentity.Of(grid)))
                        result.Add(new(grid,window.titleString??"",window,window.childElement));
                }
            }
            catch(Exception ex){SortErrorRecord.External("enumeration-window-skipped",ex,true);}
        }
        return result;
    }
    private static bool HiddenByPanel(GameGridInventory inventory)
    {
        TreeNodeRender? node=inventory.handler;var seen=new HashSet<IntPtr>();
        while(node!=null&&seen.Add(NativeIdentity.Of(node)))
        {if(node.element is MachineryPanel panel&&panel.isHidden)return true;if(node.window!=null)break;node=node.parent;}
        return false;
    }
    internal static PixelWindow? VisibleInventoryWindow(GameGridInventory inventory)
    {
        TreeNodeRender? node=inventory.handler;var seen=new HashSet<IntPtr>();
        if(node==null||!node.gameObject.activeInHierarchy)return null;
        while(node!=null&&seen.Add(NativeIdentity.Of(node)))
        {
            if(node.element is MachineryPanel panel&&panel.isHidden)return null;
            if(node.window!=null)return node.window;
            node=node.parent;
        }
        return null;
    }
    private static bool RenderedIn(GameGridInventory inventory,PixelWindow window,bool requireSortable=true)
        =>window.IsVisible()&&window.handler!=null&&window.handler.gameObject.activeInHierarchy&&window.childElement!=null&&
          inventory.handler!=null&&inventory.handler.gameObject.activeInHierarchy&&ReferenceEquals(inventory.handler.element,inventory)&&ReferenceEquals(VisibleInventoryWindow(inventory),window)&&
          inventory.handler.gameObject.transform.IsChildOf(window.handler.gameObject.transform)&&(!requireSortable||(InventorySortHelper.MaySort(inventory)&&InventorySortHelper.CanSort(inventory)));
    internal static bool Contains(GameGridInventory inventory,bool requireSortable=true)
    {
        NativeIdentity.AssertMainThread();
        var window=VisibleInventoryWindow(inventory);var host=WindowsHandler.current;
        if(window!=null&&host!=null&&host.visibleWindows.Any(w=>ReferenceEquals(w,window))&&RenderedIn(inventory,window,requireSortable))return true;
        return Snapshot(requireSortable:requireSortable).Any(t=>ReferenceEquals(t.Inventory,inventory));
    }
    internal static bool Contains(OpenInventories.Target target,bool requireSortable=true)
    {
        NativeIdentity.AssertMainThread();var window=target.Window;var host=WindowsHandler.current;
        if(window==null||host==null||!host.visibleWindows.Any(w=>ReferenceEquals(w,window))||
           (target.Root!=null&&!ReferenceEquals(target.Root,window.childElement)))return false;
        return RenderedIn(target.Inventory,window,requireSortable)||Snapshot(window,requireSortable).Any(t=>ReferenceEquals(t.Inventory,target.Inventory));
    }

}

internal static class BatchInventoryPolicy
{
    // Verified against the actual native ShowCaseHelper consumers and the pure
    // backing-field getters. No title/name heuristics or PlayerStore traversal.
    internal static bool Allows(GameGridInventory inventory)=>!IsShowcase(inventory)&&!IsMachineModuleArea(inventory);
    internal static bool IsMachineModuleArea(GameGridInventory inventory)
    {
        NativeIdentity.AssertMainThread();
        TreeNodeRender? node=inventory.handler;var seen=new HashSet<IntPtr>();bool panelFound=false;
        while(node!=null&&seen.Add(NativeIdentity.Of(node)))
        {
            if(node.element is MachineryPanel panel)
            {panelFound=true;if(string.Equals(panel.role,"module",StringComparison.Ordinal))return true;}
            if(node.window!=null)break;
            node=node.parent;
        }
        // Modern machinery has a nonlocalized panel role. Its ordinary input /
        // container / output sections must not be filtered by their contents.
        if(panelFound)return false;
        var owner=inventory.GetParentItem();
        if(owner?.itemTypes==null||!owner.itemTypes.Any(t=>t is "MACHINE" or "MACHINERY"))return false;
        try{return ReferenceEquals(MachineHelper.GetModuleInv(owner),inventory);}
        catch(Exception ex){SortErrorRecord.External("batch-machine-module-policy",ex,true);return true;}
    }
    internal static bool IsOutputArea(GameGridInventory inventory)
    {
        TreeNodeRender? node=inventory.handler;
        // Native panel roles are nonlocalized. Do not infer output from owner,
        // text, or inability to sort; both a rendered source and role are required.
        for(int depth=0;node!=null&&depth<32;depth++,node=node.parent)
        {
            if(node.element is MachineryPanel panel)
            {
                if(panel.role=="output")return true;
                // The ammo press has a second, direct output grid. The role
                // does not grant removal: Capture must still admit the whole stack.
                return panel.role=="clean_output"&&ReferenceEquals(panel.content,inventory)&&
                    inventory.GetParentItem()?.identifier=="ammo_press";
            }
            if(node.window!=null)return false;
        }
        return false;
    }
    internal static bool IsShowcase(GameGridInventory inventory)
    {
        NativeIdentity.AssertMainThread();
        var entry=EmporiumEntry.Instance;
        return entry!=null&&ReferenceEquals(entry.showcaseElement,inventory);
    }
}

internal static class OpenInventoryBatch
{
    private static readonly Queue<OpenInventories.Target> Pending=new();
    private static long _generation;
    private static int _index,_total;
    private static bool _underMouse,_preserve;
    private static ArrangeUndo.Group? _undoGroup;
    internal static int PendingCount=>Pending.Count;
    internal static bool AlreadyRunning=>SmartArrangeMod.Busy||ArrangeUndo.Running||ArrangeUndo.NativeSorting||PendingCount>0;
    internal static void Clear(){Pending.Clear();_generation++;_index=_total=0;_undoGroup=null;}
    internal static void Start()
    {
        NativeIdentity.AssertMainThread();
        if(!SmartArrangeMod.Lifecycle.Enabled||!SettingsRuntime.ArrangeHotkeyEnabled)return;
        if(!StartupCompatibility.Use(CompatFeature.Scheduling)){CompatibilityMessages.Show(CompatFeature.Scheduling);return;}
        if(AlreadyRunning){ArrangeFeedback.Notice("已有整理任务正在执行。","An arrangement is already running.");SettingsRuntime.Status(GameLanguage.Text("已有整理任务正在执行。","An arrangement is already running."));return;}
        _preserve=SettingsRuntime.ShortcutPreserve;
        _underMouse=SettingsRuntime.ShortcutScope==ArrangeShortcutScope.UnderMouse;
        IReadOnlyList<OpenInventories.Target> targets;
        bool stash=false;
        if(_underMouse)
        {
            OpenInventories.Target? hovered;
            try{hovered=HoveredInventory.Capture(out stash);}
            catch(Exception ex){SortErrorRecord.External("mouse-target-selection",ex,true);hovered=null;}
            targets=hovered==null?Array.Empty<OpenInventories.Target>():new[]{hovered};
        }
        else targets=OpenInventories.Snapshot().Where(t=>BatchInventoryPolicy.Allows(t.Inventory)).ToArray();
        _undoGroup=new ArrangeUndo.Group();
        foreach(var target in targets)Pending.Enqueue(target);
        _generation++;_index=0;_total=targets.Count;
        string cn=targets.Count==0?(_underMouse?"鼠标下没有可整理的容器，本次未执行。":"当前没有打开且可整理的网格容器。"):$"已加入 {targets.Count} 个容器，依次整理。";
        string en=targets.Count==0?(_underMouse?"No sortable container under the mouse; nothing arranged.":"No open sortable grid inventories."):$"Queued {targets.Count} containers.";
        if(!_underMouse&&targets.Count==0&&EmporiumEntry.Instance?.afterhourInventory is GameGridInventory ground&&
            OpenInventories.Contains(ground,requireSortable:false))stash=GroundNotice.Blocked(ground);
        if(stash)
        {
            string message=GroundNotice.Message;
            ArrangeFeedback.NoticeRestricted(message,message,message,0);
            SettingsRuntime.Status(message);
        }
        else {ArrangeFeedback.Notice(cn,en);SettingsRuntime.Status(GameLanguage.Text(cn,en));}
        MonoLog.Msg($"Open-container batch: queued={targets.Count}, scope={(_underMouse?"under-mouse":"all-open")}, mode={(_preserve?"preserve":"smart")}, includesEmpty=True, skipsShowcase={!_underMouse}, skipsMachineModules={!_underMouse}, noHiddenTraversal=True.");
    }
    internal static void Tick()
    {
        NativeIdentity.AssertMainThread();
        if(!SmartArrangeMod.Lifecycle.Enabled||!SettingsRuntime.ArrangeHotkeyEnabled){if(Pending.Count>0)Clear();return;}
        if(SmartArrangeMod.Busy||ArrangeUndo.Running||ArrangeUndo.NativeSorting||Pending.Count==0)return;
        var target=Pending.Dequeue();long generation=_generation;_index++;
        bool underMouse=_underMouse; // Freeze mode/target; moving the mouse never retargets queued work.
        bool Eligible()=>generation==_generation&&SettingsRuntime.ArrangeHotkeyEnabled&&(underMouse||BatchInventoryPolicy.Allows(target.Inventory))&&(underMouse?OpenInventories.Contains(target):OpenInventories.Contains(target.Inventory));
        if(!Eligible()){ArrangeFeedback.Notice($"容器 {_index}/{_total} 已关闭或失效，已跳过。",$"Container {_index}/{_total} closed or invalid; skipped.");MonoLog.Msg("Open-container batch skipped closed/rebound/ineligible inventory.");return;}
        MonoLog.Msg($"Open-container batch dispatch: title={target.WindowTitle}, remaining={Pending.Count}.");
        SmartArrangeMod.Run(target.Inventory,_preserve,Eligible,_index,_total,_undoGroup);
    }
}
