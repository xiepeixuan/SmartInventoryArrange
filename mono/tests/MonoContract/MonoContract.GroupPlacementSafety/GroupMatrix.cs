using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;
using HarmonyLib;
using Il2Cpp;
using MelonLoader;
using SmartInventoryArrange;
using UnityEngine;

public static partial class GroupMatrix
{
    // Synthetic input only: selected members, native selection order and drop projection.
    // The three processes link identical fixtures to vanilla, 81 or candidate adapters.
    private static string suite="main";
    private static int stock;
    private static bool transfer;
    private static int run;
    private static bool measured;
    private static long wallStart;
    private static void PauseForTransfer()
    {
        if(suite=="timing" && !measured && accepted>=3) {measured=true;Thread.Sleep(8);}
    }
    private static int reads;

    private static int attempts;

    private static int accepted;

    private static int merges;



    private static int serial = 47000;

    private static int limit;

    private static void Accepted(SlotMarker __instance, int __result)
    {
        attempts++;
        accepted += __result;
        if (__instance.targetItem != null)
        {
            merges++;
        }
    }

    public static SlotMarker? Choose(GameGridInventory[] pages, int selected, bool priority, GameItem item)
    {
        SlotMarker? slotMarker = null;
        foreach (int item2 in from k in Enumerable.Range(0, pages.Length).Reverse()
            orderby k == selected descending
            select k)
        {
            SlotMarker? slotMarker2 = Find(pages[item2], item);
            if (slotMarker2 != null)
            {
                if (!priority)
                {
                    return slotMarker2;
                }
                if (slotMarker == null)
                {
                    slotMarker = slotMarker2;
                }
            }
        }
        return slotMarker;
    }

    public static SlotMarker? Find(GameGridInventory grid, GameItem item)
    {
        reads++;
        grid.childItems.Sort(delegate(GameItem a, GameItem b)
        {
            int num5 = a.modifiedShape.minY.CompareTo(b.modifiedShape.minY);
            return (num5 == 0) ? a.modifiedShape.minX.CompareTo(b.modifiedShape.minX) : num5;
        });
        if (!grid.MayHaveValidInventorySlot(item))
        {
            return null;
        }
        foreach (GameItem childItem in grid.childItems)
        {
            if (childItem.MayStack(item))
            {
                SlotMarker? stackSlot = childItem.GetStackSlot(item);
                if (stackSlot != null && stackSlot.numTransfer > 0)
                {
                    stackSlot.numTransfer = Math.Min(stackSlot.numTransfer, item.unitCount);
                    return stackSlot;
                }
            }
        }
        GridShape modifiedShape = item.modifiedShape;
        for (int num = 0; num < 2; num++)
        {
            for (int num2 = 0; num2 < 4; num2++)
            {
                GridShape gridShape = modifiedShape.Clone();
                gridShape.orientation = (4 - num2) % 4;
                gridShape.flipped = num != 0;
                for (int num3 = 0; num3 + gridShape.globalHeight <= grid.inventoryShape.height; num3++)
                {
                    for (int num4 = 0; num4 + gridShape.globalWidth <= grid.inventoryShape.width; num4++)
                    {
                        gridShape.minX = num4;
                        gridShape.minY = num3;
                        SlotMarker? slotMarker = grid.TryInventorySlot(item, item.unitCount, gridShape, item.modifiedState);
                        if (slotMarker != null && slotMarker.numTransfer > 0)
                        {
                            return slotMarker;
                        }
                    }
                }
            }
        }
        return null;
    }

    private static string Formation(GameItem[] arr, GameGridInventory grid, int turns, bool edge)
    {
        GridShape[] array = arr.Select((GameItem i) => i.modifiedShape.Clone()).ToArray();
        GridShape[] array2 = array;
        foreach (GridShape gridShape in array2)
        {
            for (int num2 = 0; num2 < turns; num2++)
            {
                int minY = -(gridShape.minX + gridShape.globalWidth - 1);
                gridShape.minX = gridShape.minY;
                gridShape.minY = minY;
                gridShape.orientation = (gridShape.orientation + 1) % 4;
            }
        }
        int num3 = ((edge && turns == 0) ? (grid.inventoryShape.width - 1) : (-array.Min((GridShape s) => s.minX)));
        int num4 = ((!edge || turns == 0) ? (-array.Min((GridShape s) => s.minY)) : ((turns != 1) ? (grid.inventoryShape.height - 1) : 0));
        for (int num5 = 0; num5 < arr.Length; num5++)
        {
            GameItem gameItem = arr[num5];
            GridShape gridShape2 = array[num5];
            gridShape2.minX += num3;
            gridShape2.minY += num4;
            if (gameItem.parentInventory == null || !gameItem.MayRemove() || gameItem.MaxNumRemove() < gameItem.unitCount || !GeneralHelper.MayPlayerInsertInto(grid) || !grid.MayHaveValidInventorySlot(gameItem) || gridShape2.minX < 0 || gridShape2.minY < 0 || gridShape2.minX + gridShape2.globalWidth > grid.inventoryShape.width || gridShape2.minY + gridShape2.globalHeight > grid.inventoryShape.height || !grid.CheckShapePlacement(gameItem, gridShape2, arr.ToList()))
            {
                return "precise-no";
            }
        }
        foreach (GameItem gameItem2 in arr)
        {
            gameItem2.parentInventory!.Expel(gameItem2);
        }
        for (int num6 = 0; num6 < arr.Length; num6++)
        {
            arr[num6].modifiedShape = array[num6];
            grid.UncheckedAccept(arr[num6]);
        }
        return "precise-ok";
    }

    private static GameItemElement Make(string id, int x, int y, int w = 1, int ht = 1, int units = 1, int limit = 1, string cat = "MEDICINE")
    {
        return new GameItemElement
        {
            identifier = id,
            Name = id,
            uniqueId = ++serial,
            unitCount = units,
            StackLimit = limit,
            modifiedShape = GridShape.Rect(w, ht, x, y),
            itemTypes = new List<string> { cat }
        };
    }

    private static void Case(string profile, string kind, string source, int count, bool mixed, string keys, bool room, bool route)
    {
        SmartInsertController.Cancel();
        ArrangeUndo.Clear();
        FacilityDropPreview.Clear();
        SmartInsertFeedback.Cancel();
        SmartInsertFeedback.ClearFacilityFailure();
        PostInsertArrange.Clear();
        InsertFailureMemo.Cache.Clear();
        SettingsRuntime.SetRouteByContents(route);
        SettingsRuntime.SetBatchPageRoom(enabled: false);
        SettingsRuntime.SetReferenceTabNames(value: false);
        SettingsRuntime.SetAutoInsert(room);
        SettingsRuntime.SetIncludeHiddenPages(room);
        SettingsRuntime.SetArrangeAfterInsert(suite.StartsWith("stock")||suite=="post");
        SettingsRuntime.SetInsertStatus(value: true);
        SettingsRuntime.SetDefaultOrientation(value: true);
        PostInsertScopes.Reset();
        GameItem.RouteFixtureSortSearch = false;
        GameItem.RouteFixtureSearchProbe = null;
        ItemMouseDragHandler.current = null;
        ItemMultiSelectHandler.current = null;
        RenderHandler.RaycastInventory = null;
        RenderHandler.RaycastItem = null;
        MachineryTabs.DropTarget = null;
        MelonLogger.Lines.Clear();
        Application.isFocused = true;
        RichTextGenerator.FailureCalls = 0;
        OverlayHandler.current = new OverlayHandler();
        ModHelper.Data.Clear();
        Time.frameCount++;
        Time.unscaledDeltaTime = 1f / 60f;
        GameGridInventory ga = new GameGridInventory();
        GameGridInventory gb = new GameGridInventory();
        GameSlotInventory bin = new GameSlotInventory();
        bool isGrid = kind == "grid";
        bool flag = kind == "facility";
        bool scarce = profile == "corner";
        bool edge = profile == "edge";
        GameItemElement owner = Make(flag ? "hypertech_bay" : "storage", 11, 7, 1, 1, 1, 1, "STORAGE");
        ga.Add(owner);
        MachineryTabs machineryTabs = new MachineryTabs
        {
            selected = 0
        };
        int width = (scarce ? 3 : 10);
        int height = (scarce ? 2 : 10);
        GameGridInventory[] pages = (from _ in Enumerable.Range(0, isGrid ? 1 : 2)
            select new GameGridInventory(width, height)
            {
                Owner = (isGrid ? null : owner)
            }).ToArray();
        machineryTabs.Tabs.AddRange(pages);
        MachineryPanelRow machineryPanelRow = new MachineryPanelRow
        {
            searchUsingPriority = flag
        };
        machineryPanelRow.Panels["storage"] = new MachineryPanel("storage", machineryTabs);
        owner.contentWindow = new PixelWindow
        {
            Visible = false,
            childElement = machineryPanelRow
        };
        owner.children.Add(owner.contentWindow);
        WindowsHandler.current = new WindowsHandler();
        Open(ga);
        Open(gb);
        Open(bin);
        if (isGrid)
        {
            Open(pages[0]);
        }
        if (profile == "merge")
        {
            pages.Last().Add(Make("medical", width - 1, 0, 1, 1, 5, 8));
        }
        if (scarce)
        {
            pages[0].Add(Make("stone", 1, 0, 1, 1, 1, 1, "RAW"));
            pages[1].Add(Make("medical",2,0,1,1,Math.Max(1,stock),stock>0?8:1));
        }
        GameItem[] xs = Enumerable.Range(0, count).Select((Func<int, GameItem>)delegate(int i)
        {
            GameItemElement gameItemElement = ((mixed && i % 2 == 1) ? Make("supply", i * 2, 1, 2, (!scarce) ? 1 : 2, 1, 1, "TOOL") : Make("medical", i * 2, 1, 1, 1, scarce && stock==0 ? 1 : 2, scarce && stock==0 ? 1 : 8));
            if ((source == "slot-first" && i == 0) || (source == "slot-last" && i == count - 1))
            {
                bin.currentItem = gameItemElement;
                gameItemElement.parentInventory = bin;
            }
            else if (source == "double" && i % 2 == 1)
            {
                gb.Add(gameItemElement);
            }
            else
            {
                ga.Add(gameItemElement);
            }
            return gameItemElement;
        }).ToArray();
        GameGridInventory[] boards = new GameGridInventory[2] { ga, gb }.Concat(pages).ToArray();
        int num = Dest();
        int num2 = xs.Sum((GameItem x) => x.unitCount);
        string text = Units();
        bool common = xs.All((GameItem x) => x.parentInventory == ga);
        bool shift = keys == "shift";
        int turns = (common ? ((keys == "Q") ? 1 : ((keys == "E") ? 3 : 0)) : 0);
        reads = (attempts = (accepted = (merges = 0)));
        ItemMultiSelectHandler? itemMultiSelectHandler = (ItemMultiSelectHandler.current = new ItemMultiSelectHandler
        {
            Precise = shift
        });
        itemMultiSelectHandler.selectedItems.AddRange(xs);
        itemMultiSelectHandler.StartGroupDrag();
        itemMultiSelectHandler.formationTurns=turns;
        var initial=xs.Select(x=>(Parent:x.parentInventory,Count:x.unitCount,Pose:UndoInventory.Geometry(x.modifiedShape))).ToArray();
        var original=Live().ToDictionary(i=>i,i=>(i.parentInventory,i.unitCount,Pose:UndoInventory.Geometry(i.modifiedShape)));
        measured=false;
        int diverted=0;
        void Divert()
        {
            if (!transfer||diverted!=0||accepted<3||!pages.Contains(xs[0].parentInventory))return;
            diverted=xs[0].unitCount;
            if(GraphUtils.TryAcceptAll(gb,xs[0],-1)!=0)throw new Exception("independent receiver");
        }
        RenderHandler.RaycastItem = (isGrid ? null : owner);
        RenderHandler.RaycastInventory = (isGrid ? pages[0] : null);
        int claim = 0;
        int observed = 0;
        int intercepted = 0;
        string branch = "individual";
        itemMultiSelectHandler.NativeDropAction = delegate
        {
            PageRouteGesture? active = PageRouteGesture.Active;
            claim = ((active != null) ? active.Request.Items.Length : 0);
            SmartInsertRequest? active2 = NativeInsertUndoCapture.Active;
            observed = (active2?.Items.Length ?? 0);
            if (isGrid && common && (shift || turns != 0))
            {
                branch = Formation(xs, pages[0], turns, edge);
            }
            else
            {
                GameItem[] array3 = xs;
                foreach (GameItem gameItem in array3)
                {
                    if (gameItem.parentInventory != null && gameItem.MayRemove() && gameItem.MaxNumRemove() >= 1)
                    {
                        if (isGrid)
                        {
                            if (GeneralHelper.MayPlayerInsertInto(pages[0]) && gameItem.parentInventory != pages[0])
                            {
                                GraphUtils.TryAcceptAll(pages[0], gameItem, -1);
                            }
                        }
                        else if (GeneralHelper.MayPlayerInsertInto(owner) && owner.MayHaveValidInventorySlot(gameItem))
                        {
                            GraphUtils.TryAcceptAll(owner, gameItem, -1);
                        }
                    }
                }
            }
            intercepted = PageRouteGesture.Active?.Intercepted.Count ?? 0;
        };
        wallStart=System.Diagnostics.Stopwatch.GetTimestamp();
        itemMultiSelectHandler.EndGroupDrag();
        if(suite=="timing")Divert();
        ItemMultiSelectHandler.current = null;
        int pendingCount = SmartInsertController.PendingCount;
        int num3 = Dest() - num;
        SmartInsertController.Tick();
        int num4 = 0;
        IEnumerator[] array = MelonCoroutines.Jobs.ToArray();
        foreach (IEnumerator enumerator in array)
        {
            while (enumerator.MoveNext())
            {
                if(measured)Divert();
                if (++num4 > 10000)
                {
                    throw new Exception("queue timeout");
                }
                Time.frameCount++;
                Time.unscaledDeltaTime = 1f / 60f;
                if (num4 % 3 == 0)
                {
                    Thread.Sleep(1);
                }
            }
        }
        MelonCoroutines.Jobs.Clear();
        SmartInsertController.DrainRouteFallbacks();
        if(suite=="timing")Divert();
        double duration=(System.Diagnostics.Stopwatch.GetTimestamp()-wallStart)*1000d/System.Diagnostics.Stopwatch.Frequency;
        int num6 = Dest() - num;
        bool flag2 = Units() == text && Live().Distinct().Count() == Live().Length && boards.All((GameGridInventory g) => g.childItems.All((GameItem x) => x.parentInventory == g && g.CheckShapePlacement(x, x.modifiedShape, new List<GameItem>()))) && (bin.currentItem == null || bin.currentItem.parentInventory == bin);
        string text2 = SmartInsertFeedback.FacilityFailureText(SmartInsertFeedback.Now)?.Text ?? SmartInsertFeedback.Completed?.Result ?? "-";
        string[] array2 = MelonLogger.Lines.Where((string s) => s.Contains("SIA_SORT_ERROR") || s.Contains("SIA_ROUTE_FALLBACK") || s.Contains("SIA_INPUT_PATCH_ERROR") || s.Contains("SIA_INSERT_CANCEL")).ToArray();
        string text3 = string.Join("/", pages.Select((GameGridInventory g) => string.Join(";", from i in g.childItems
            select i.identifier + ":" + i.unitCount + "@" + i.modifiedShape.minX + "," + i.modifiedShape.minY + "," + i.modifiedShape.orientation into x
            orderby x
            select x)));
        var delivered=xs.Select((x,i)=>initial[i].Count-(x.parentInventory==initial[i].Parent?x.unitCount:0)).ToArray();
        var complete=delivered.Where((v,i)=>v==initial[i].Count).Count();
        var pos=delivered.Count(v=>v>0);
        var screen=SmartInsertStatusGui.SelectText(SmartInsertFeedback.Now);
        var post=PostInsertArrange.PendingCount;
        var undo="none";
        if(ArrangeUndo.RetainedItems>0 && !transfer)
        {
            bool start=ArrangeUndo.StartLatest();
            foreach(var job in MelonCoroutines.Jobs.ToArray())while(job.MoveNext())Time.frameCount++;
            MelonCoroutines.Jobs.Clear();
            undo=start&&ArrangeUndo.RetainedItems==0&&original.Count==Live().Length&&Live().All(i=>
                original.TryGetValue(i,out var prev)&&prev.parentInventory==i.parentInventory&&prev.unitCount==i.unitCount&&prev.Pose==UndoInventory.Geometry(i.modifiedShape))?"one":"failed";
        }
        if (!flag2 || delivered.Sum()!=num6+diverted)throw new Exception("inventory conservation "+run);
        Console.WriteLine(string.Join("\t","ROW",++run,suite,profile,kind,source,count,mixed?1:0,keys,room?1:0,route?1:0,turns,branch,claim,observed,intercepted,pendingCount,num2,num3,num6,complete,pos,delivered.Sum(),diverted,text3,post,undo,screen,duration.ToString("F3",System.Globalization.CultureInfo.InvariantCulture),array2.Length));
        if (array2.Length != 0 && limit++ < 6)
        {
            Console.WriteLine("DETAIL " + array2[0].Replace("\n", " ").Replace("\r", " ").Substring(0, Math.Min(260, array2[0].Length)));
        }
        int Dest()
        {
            return pages.Sum((GameGridInventory p) => p.childItems.Sum((GameItem it) => it.unitCount));
        }
        GameItem[] Live()
        {
            return boards.SelectMany((GameGridInventory g) => g.childItems).Concat((bin.currentItem == null) ? ((IEnumerable<GameItem>)Array.Empty<GameItem>()) : ((IEnumerable<GameItem>)new GameItem[1] { bin.currentItem })).ToArray();
        }
        static void Open(PixelElement g)
        {
            WindowsHandler.current!.visibleWindows.Add(new PixelWindow
            {
                Visible = true,
                childElement = g
            });
        }
        string Units()
        {
            return string.Join(";", from i in Live()
                group i by i.identifier into g
                orderby g.Key
                select g.Key + ":" + g.Sum((GameItem x) => x.unitCount));
        }
    }

    public static int Run()
    {
        var val=new Harmony("sia.offline.group");
        var mod=new SmartArrangeMonoMod();
        try
        {
            mod.Init(new ModManifest());mod.OnEnable();
            Application.systemLanguage=SystemLanguage.ChineseSimplified;
            Application.version="1.0.1.5";
#if !GROUP_VANILLA
            foreach(var type in new[]{typeof(PageRouteGroupDrop),typeof(PageRouteNativeSlot),typeof(SmartInsertGroupDrop),
                typeof(FacilityDropPreview),typeof(SmartInsertSplitBegin),typeof(SmartInsertSplitCreated),
                typeof(NativeInsertUndoCapture),typeof(SmartInsertDragStart),typeof(PostInsertNativeAccept),
                typeof(PostInsertGroupGesture),typeof(FixedPlacementDrop)})
                val.CreateClassProcessor(type).Patch();
#endif
            val.Patch(AccessTools.Method(typeof(SlotMarker),"TryAcceptOnce"),postfix:new HarmonyMethod(typeof(GroupMatrix),nameof(Accepted)){priority=-10});
            val.Patch(AccessTools.Method(typeof(InventorySortHelper),"IsAnchored"),prefix:new HarmonyMethod(typeof(GroupMatrix),nameof(PauseForTransfer)));
            Console.WriteLine("TYPE\tno\tsuite\tprofile\ttarget\tsource\tn\tmixed\tkey\troom\troute\tturns\tbranch\tclaim\tobserve\tintercepted\tpending\twant\toriginal\tfinal\tcomplete\tpositive\tunits\tdiverted\tlayout\tpost\tundo\tscreen\tms\tdiag");
            var toggles=new[]{false,true};
            var keys=new[]{"none","Q","E","shift"};
            var owners=new[]{"icon","facility"};
            foreach(bool route in toggles)
            foreach(bool room in toggles)
            foreach(string key in keys)
            {
                foreach(string target in new[]{"icon","facility","grid"})
                foreach(string source in new[]{"one","double","slot-first","slot-last"})
                {
                    for(int n=2;n<=5;n++)
                    foreach(bool mixed in toggles)
                    foreach(string profile in new[]{"empty","merge"})
                        Case(profile,target,source,n,mixed,key,room,route);
                    if(target!="grid")Case("corner",target,source,2,true,key,room,route);
                }
                if(key!="none")for(int n=2;n<=5;n++)Case("edge","grid","one",n,true,key,room,route);
            }
            foreach(string target in owners)
            foreach(string source in new[]{"one","double","slot-last"})
            foreach(int units in new[]{0,8,7,6})
            foreach(bool room in toggles)
            foreach(bool route in toggles)
            {
                stock=units;suite="stock"+stock;Case("corner",target,source,2,true,"none",room,route);
            }
            stock=0;suite="post";
            foreach(string key in keys)
            foreach(bool room in toggles)
            foreach(bool route in toggles)
            {
                Case("empty","grid","one",2,true,key,room,route);
                Case("empty","grid","double",2,true,key,room,route);
                if(key!="none")Case("edge","grid","one",2,true,key,room,route);
            }
            suite="timing";
            foreach(string target in owners)
            foreach(string key in keys.Take(3))
            foreach(bool second in toggles)
            foreach(bool route in toggles)
            {
                transfer=second;Case("empty",target,"one",2,true,key,false,route);
            }
            return run==3412?0:1;
        }
        finally{val.UnpatchAll(val.Id);mod.OnDisable();}
    }
}
