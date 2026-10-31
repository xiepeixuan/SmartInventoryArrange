namespace SmartInventoryArrange;

// Only traverses the presentation graph of CURRENTLY visible windows. Never
// descends through an item into an unopened child container, or scans PlayerStore.
internal static class OpenInventories
{
    internal sealed record Target(GameGridInventory Inventory,string WindowTitle,PixelWindow? Window=null);
    internal static IReadOnlyList<Target> Snapshot(PixelWindow? onlyWindow=null)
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
                if(!window.IsVisible()||window.handler==null||!window.handler.gameObject.activeInHierarchy||window.child==null)continue;
                var stack=new Stack<GraphNodeStorage>();var seen=new HashSet<IntPtr>();stack.Push(window.child);
                while(stack.Count>0)
                {
                    var node=stack.Pop();if(node==null||!seen.Add(NativeIdentity.Of(node)))continue;
                    if(node is GameItem)continue;
                    if(node is GameInventory)
                    {
                        if(node is GameGridInventory grid&&grid.handler!=null&&grid.handler.gameObject.activeInHierarchy&&
                           InventorySortHelper.MaySort(grid)&&InventorySortHelper.CanSort(grid)&&ids.Add(NativeIdentity.Of(grid)))
                            result.Add(new(grid,window.titleString??"",window));
                        continue;
                    }
                    var children=node.children;if(children==null)continue;
                    for(int i=children.Count-1;i>=0;i--)if(children[i]!=null)stack.Push(children[i]);
                }
            }
            catch(Exception ex){SortErrorRecord.External("enumeration-window-skipped",ex,true);}
        }
        return result;
    }
    internal static bool Contains(GameGridInventory inventory)=>Snapshot().Any(t=>ReferenceEquals(t.Inventory,inventory));
    internal static bool Contains(OpenInventories.Target target)=>target.Window!=null&&Snapshot(target.Window).Any(t=>ReferenceEquals(t.Inventory,target.Inventory));
}

internal static class BatchInventoryPolicy
{
    // Verified against the actual native ShowCaseHelper consumers and the pure
    // backing-field getters. No title/name heuristics or PlayerStore traversal.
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
    private static bool _underMouse;
    internal static int PendingCount=>Pending.Count;
    internal static void Clear(){Pending.Clear();_generation++;_index=_total=0;}
    internal static void Start()
    {
        NativeIdentity.AssertMainThread();
        if(!SmartArrangeMod.Lifecycle.Enabled||!SettingsRuntime.ArrangeHotkeyEnabled)return;
        if(SmartArrangeMod.Busy||Pending.Count>0){ArrangeFeedback.Notice("已有整理任务正在执行。","An arrangement is already running.");SettingsRuntime.Status(GameLanguage.Text("已有整理任务正在执行。","An arrangement is already running."));return;}
        _underMouse=SettingsRuntime.ShortcutScope==ArrangeShortcutScope.UnderMouse;
        IReadOnlyList<OpenInventories.Target> targets;
        if(_underMouse)
        {
            OpenInventories.Target? hovered;
            try{hovered=HoveredInventory.Capture();}
            catch(Exception ex){SortErrorRecord.External("mouse-target-selection",ex,true);hovered=null;}
            targets=hovered==null?Array.Empty<OpenInventories.Target>():new[]{hovered};
        }
        else targets=OpenInventories.Snapshot().Where(t=>!BatchInventoryPolicy.IsShowcase(t.Inventory)).ToArray();
        foreach(var target in targets)Pending.Enqueue(target);
        _generation++;_index=0;_total=targets.Count;
        string cn=targets.Count==0?(_underMouse?"鼠标下没有可整理的容器，本次未执行。":"当前没有打开且可整理的网格容器。"):$"已加入 {targets.Count} 个容器，依次整理。";
        string en=targets.Count==0?(_underMouse?"No sortable container under the mouse; nothing arranged.":"No open sortable grid inventories."):$"Queued {targets.Count} containers.";
        ArrangeFeedback.Notice(cn,en);SettingsRuntime.Status(GameLanguage.Chinese?cn:en);
        MonoLog.Msg($"Open-container batch: queued={targets.Count}, scope={(_underMouse?"under-mouse":"all-open")}, mode=smart, includesEmpty=True, skipsShowcase={!_underMouse}, noHiddenTraversal=True.");
    }
    internal static void Tick()
    {
        NativeIdentity.AssertMainThread();
        if(!SmartArrangeMod.Lifecycle.Enabled||!SettingsRuntime.ArrangeHotkeyEnabled){if(Pending.Count>0)Clear();return;}
        if(SmartArrangeMod.Busy||Pending.Count==0)return;
        var target=Pending.Dequeue();long generation=_generation;_index++;
        bool underMouse=_underMouse; // Freeze mode/target; moving the mouse never retargets queued work.
        bool Eligible()=>generation==_generation&&SettingsRuntime.ArrangeHotkeyEnabled&&(underMouse||!BatchInventoryPolicy.IsShowcase(target.Inventory))&&(underMouse?OpenInventories.Contains(target):OpenInventories.Contains(target.Inventory));
        if(!Eligible()){ArrangeFeedback.Notice($"容器 {_index}/{_total} 已关闭或失效，已跳过。",$"Container {_index}/{_total} closed or invalid; skipped.");MonoLog.Msg("Open-container batch skipped closed/rebound/ineligible inventory.");return;}
        MonoLog.Msg($"Open-container batch dispatch: title={target.WindowTitle}, remaining={Pending.Count}.");
        SmartArrangeMod.Run(target.Inventory,false,Eligible,_index,_total);
    }
}
