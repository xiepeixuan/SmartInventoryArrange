using System.Collections;
using System.Reflection;
using HarmonyLib;
using Il2Cpp;
using MelonLoader;
using SmartInventoryArrange;
using SmartInventoryArrange.Core;
using UnityEngine;

// A full config save persists untouched defaults too. Do not infer whether the
// user selected "AllOpen" from the mere presence of the key.
public static class ScopeProfiles
{
    public static int Run()
    {
        const string key = "ArrangeShortcutScope";
        if (ModHelper.ConfigRoot != null) throw new Exception("In-memory profiles required");
        ModHelper.LegacyProfileFixture = false;
        foreach (string? saved in new string?[] { null, "AllOpen", "UnderMouse" })
        {
            ModHelper.Configs.Clear();
            var config = ModHelper.GetConfig("smart_inventory_arrange");
            if (saved != null) config.Saved[key] = saved;
            var mod = new SmartArrangeMonoMod();
            mod.Init(new());
            mod.OnEnable();
            string expected = saved ?? "AllOpen";
            if (SettingsRuntime.ShortcutScope.ToString() != expected) throw new Exception("Scope changed on load");
            var unrelated = (ConfigEntry<bool>)config.Entries["ShowReleaseNotices"];
            unrelated.Set(!unrelated.Value);
            if (config.Saved[key] != expected) throw new Exception("Scope changed on unrelated save");
            Console.WriteLine($"SCOPE {saved ?? "absent"} -> {SettingsRuntime.ShortcutScope} -> {config.Saved[key]}");
            mod.OnDisable();
        }
        Console.WriteLine("SCOPE_PROFILES PASS 3");
        return 0;
    }
}

// The report did not identify the incoming ID, source, selected page or prior version.
// Use synthetic non-stackable rectangles; vary one cause at a time. Never infer the
// expected destination from this trace: the separate oracle owns both page labels.
public static class FeedbackPages
{
    public static int Run() => GroupMatrix.RunPageFeedback();
}

public static partial class GroupMatrix
{
    static readonly string[] IncomingIds = { "combat_knife", "handmade_pistol", "heavy_pistol_ammo", "salve" };

    static GameItemElement FeedbackItem(int kind, int x, int y, bool resident = false)
    {
        var id = resident ? new[] { "combat_machete", "heavy_handmade_pistol", "small_pistol_ammo" }[kind]
                          : IncomingIds[kind];
        var it = Make(id, x, y, kind >= 2 ? 1 : 2, 1);
        it.itemTypes = kind switch
        {
            0 => new() { "MELEE_WEAPON", "WEAPON" },
            1 => new() { "CONTRABAND", "FIREARM", "LOWTECH", "MODDABLE", "WEAPON" },
            2 => new() { "AMMUNITION", "CONTRABAND" },
            _ => new() { "MEDICAL" }
        };
        return it;
    }

    public static int RunPageFeedback()
    {
        var mod = new SmartArrangeMonoMod();
        var h = new Harmony("sia.offline.feedback.tab");
        try
        {
            mod.Init(new()); mod.OnEnable();
            Application.version = "1.0.1.5";
            Application.systemLanguage = SystemLanguage.ChineseSimplified;
            ModHelper.InterceptBackground = action => { action(default); return true; };
            typeof(SmartArrangeMonoMod).GetMethod("StartPrewarm", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(mod, null);
            if (!SmartArrangeMonoMod.BatchRoutingReady) throw new Exception("prewarm incomplete");
            foreach (var type in new[] { typeof(PageRouteSingleDrop), typeof(PageRouteGroupDrop), typeof(PageRouteNativeSlot),
                typeof(SmartInsertSingleDrop), typeof(SmartInsertGroupDrop), typeof(FacilityDropPreview),
                typeof(SmartInsertSplitBegin), typeof(SmartInsertSplitCreated), typeof(NativeInsertUndoCapture),
                typeof(SmartInsertDragStart), typeof(PostInsertNativeAccept), typeof(PostInsertGroupGesture) })
                h.CreateClassProcessor(type).Patch();
#if FEEDBACK_RECEIPTS
            CoverageObserver.Bind(h);
#endif
            int cases = 0;
            string? paired = Environment.GetEnvironmentVariable("SIA_SAME_ID_INPUT");
            string? catalog = Environment.GetEnvironmentVariable("SIA_ITEM_CASES");
            if (!string.IsNullOrEmpty(catalog))
            {
                VocabularyChecks(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(catalog!)!, "items.tsv"));
                foreach (var line in System.IO.File.ReadAllLines(catalog!))
                {
                    var f = line.Split('\t');
                    var record = new LabelCase(f[0],f[1],f[2],f[3],f[4],"grid",f[5]=="1",f[6]=="1",2,
                        f[7],f[8],f[9],f[10],f[11],f[12]);
                    Exercise(f[0].Split('|')[1],f[3],f[4],f[8],false,record.ByName,record.Experiment,1,f[7],record);
                }
                Console.WriteLine("ITEM_CASES " + cases);
                return 0;
            }
            if (!string.IsNullOrEmpty(paired))
            {
                foreach (var probe in SameIdCases(paired!))
                    Exercise(probe.Name.Split('|')[1],probe.Page1,probe.Page2,probe.Resident,probe.Role!="grid",
                        probe.ByName,probe.Experiment,probe.Selected-1,probe.Batch,probe);
                Console.WriteLine("SAME_CASES " + cases);
                return 0;
            }
            string? labels = Environment.GetEnvironmentVariable("SIA_LABEL_TABLE");
            if (!string.IsNullOrEmpty(labels))
            {
                VocabularyChecks(labels!);
                foreach (var probe in Labels())
                    Exercise("zh",probe.Page1,probe.Page2,probe.Resident,probe.Role!="grid",probe.ByName,
                        probe.Experiment,probe.Selected-1,probe.Batch,probe);
                Console.WriteLine("LABEL_CASES " + cases);
                return 0;
            }
            bool[] both = { false, true };
            foreach (var (lang, left, right) in new[]
            {
                ("zh", "近战武器", "枪械弹药"),
                ("en", "Melee Weapons", "Firearms & Ammunition"),
                ("ru", "Оружие ближнего боя", "Огнестрельное оружие / Боеприпасы")
            })
            foreach (string stock in new[] { "empty", "both", "left", "right", "rightGun", "stray", "same" })
            foreach (bool output in both)
            foreach (bool names in both)
            foreach (bool experimental in both)
            foreach (int selected in new[] { 0, 1 })
            foreach (string batch in new[] { "0", "1", "2", "012", "210", "03", "30" })
                Exercise(lang,left,right,stock,output,names,experimental,selected,batch,null);
            void Exercise(string lang, string left, string right, string stock, bool output, bool names,
                bool experimental, int selected, string batch, LabelCase? probe)
            {
                SmartInsertController.Cancel(); ArrangeUndo.Clear(); FacilityDropPreview.Clear();
                SmartInsertFeedback.Cancel(); SmartInsertFeedback.ClearFacilityFailure();
                PostInsertArrange.Clear(); InsertFailureMemo.Cache.Clear();
                SettingsRuntime.SetRouteByContents(true); SettingsRuntime.SetReferenceTabNames(names);
                SettingsRuntime.SetBatchPageRoom(experimental);
                SettingsRuntime.SetAutoInsert(true); SettingsRuntime.SetIncludeHiddenPages(true);
                SettingsRuntime.SetArrangeAfterInsert(false); SettingsRuntime.SetDefaultOrientation(true);
                RenderHandler.RaycastInventory = null; MachineryTabs.DropTarget = null;
                ItemMouseDragHandler.current = null; ItemMultiSelectHandler.current = null;
                OverlayHandler.current = new(); MelonLogger.Lines.Clear(); Application.isFocused = true;
                Time.frameCount++; Time.unscaledDeltaTime = 1f / 60;
                var src = new GameGridInventory(12, 8);
                if (output)
                {
                    src.CanSort = false;
                    var role = probe?.Role ?? "output";
                    src.Owner = Make(role is "output" or "other-machine" ? "auto_butcher" : "ammo_press", 0, 0, cat: "MACHINE");
                    var panel = new MachineryPanel(role is "output" or "module" or "fake_output" ? role : "clean_output",
                        role == "mismatch" ? new GameGridInventory(1,1) : src);
                    src.handler.parent = panel.handler;
                }
                var owner = Make("storage_bay_large", 10, 6, cat: "STORAGE");
                var outside = new GameGridInventory(12, 8);
                outside.Add(owner);
                var narrow = stock is "tight" or "spare";
                int width = stock=="tight" ? 2 : 3;
                var pages = new[] {
                    new GameGridInventory(narrow ? width : 10, narrow ? 1 : 6) { Owner = owner },
                    new GameGridInventory(narrow ? 2 : 10, narrow ? 1 : 6) { Owner = owner }
                };
                if (probe?.Role=="denied") foreach(var page in pages) page.InsertAllowed=false;
                var tabs = new MachineryTabs { selected = selected };
                tabs.Tabs.AddRange(pages);
                tabs.SetCaption(0, left).SetCaption(1, right);
                var row = new MachineryPanelRow { searchUsingPriority = false };
                row.Panels["storage"] = new MachineryPanel("storage", tabs);
                owner.contentWindow = new PixelWindow { Visible = false, childElement = row };
                owner.children.Add(owner.contentWindow);
                WindowsHandler.current = new();
                foreach (var grid in new[] { outside, src })
                    WindowsHandler.current.visibleWindows.Add(new PixelWindow { Visible = true, childElement = grid });
                if (stock is "both" or "left" or "same")
                    pages[0].Add(FeedbackItem(0, 0, 0, stock != "same"));
                if (stock is "both" or "right" or "same")
                {
                    pages[1].Add(FeedbackItem(1, 0, 0, stock != "same"));
                    pages[1].Add(FeedbackItem(2, 3, 0, stock != "same"));
                }
                if (stock == "rightGun") pages[1].Add(FeedbackItem(1, 0, 0, true));
                if (stock == "stray") pages[1].Add(FeedbackItem(0, 0, 0));
                if (probe!=null && stock is "leftHeavy" or "rightHeavy")
                {
                    for (int tab=0; tab<2; tab++)
                        for (int n=0; n<((tab==0)==(stock=="leftHeavy") ? 4 : 1); n++)
                            pages[tab].Add(probe.Incoming(tab==0?'0':'1',n));
                }
                else if (probe!=null && stock!="empty" && !narrow)
                {
                    var existing = probe.Incoming('0',0);
                    if (stock=="relativeLeft") existing.identifier="other_same_categories";
                    pages[stock=="sameRight"?1:0].Add(existing);
                    if (stock=="closeSame")
                    {
                        // Leave exactly two one-cell destinations in the same-ID tab.
                        pages[0].Add(Make("wall_base",0,2,10,4,cat:"UNKNOWN"));
                        pages[0].Add(Make("wall_side",1,1,9,1,cat:"UNKNOWN"));
                        pages[0].Add(Make("wall_top",2,0,8,1,cat:"UNKNOWN"));
                    }
                }
                var index = pages.Select(grid =>
                {
                    var profile = new PageContentIndex();
                    foreach (var x in grid.childItems) profile.Add(x.identifier, x.unitCount, x.GetModifiedItemSize(), x.itemTypes);
                    return profile;
                }).ToArray();
                var parsed = new[] { left, right }.Select(x => NamedTabCatalog.Default.Parse(x)).ToArray();
                var input = batch.Select((id, i) => probe?.Incoming(id, i * 3) ?? FeedbackItem(id - '0', i * 3, 1)).ToArray();
                foreach (var x in input) src.Add(x);
                if (probe?.Role=="blocked") input[0].Removable=false;
                if (probe?.Role=="partial") input[0].MaxRemovable=0;
                var before = pages.Append(src).SelectMany(x => x.childItems).ToArray();
#if FEEDBACK_RECEIPTS
                CoverageObserver.Reset();
#endif
                int captured = 0;
                void Drop()
                {
                    captured = PageRouteGesture.Active?.Request.Items.Length ?? 0;
                    foreach (var it in input) GraphUtils.TryAcceptAll(owner, it, -1);
                }
                RenderHandler.RaycastItem = owner;
                if (input.Length > 1)
                {
                    var group = ItemMultiSelectHandler.current = new();
                    group.selectedItems.AddRange(input); group.StartGroupDrag();
                    group.NativeDropAction = Drop; group.EndGroupDrag(); ItemMultiSelectHandler.current = null;
                }
                else
                {
                    var single = ItemMouseDragHandler.current = new() { lastItem = owner, currentItem = input[0],
                        currentRemove = 1, IsDraggingItem = true, NativeDropAction = Drop };
                    single.EndDrag(); ItemMouseDragHandler.current = null;
                }
                RenderHandler.RaycastItem = null;
                SmartInsertController.Tick();
                foreach (IEnumerator job in MelonCoroutines.Jobs.ToArray())
                {
                    int frames = 0;
                    while (job.MoveNext())
                    {
                        Time.frameCount++;
                        if (++frames > 10000) throw new TimeoutException();
                        if (frames % 3 == 0) Thread.Sleep(1);
                    }
                }
                MelonCoroutines.Jobs.Clear(); SmartInsertController.DrainRouteFallbacks();
                var after = pages.Append(src).SelectMany(x => x.childItems).ToArray();
                if (before.Length != after.Length || before.Any(x => after.Count(y => ReferenceEquals(x, y)) != 1 || x.unitCount != 1))
                    throw new Exception("instance/count drift " + batch);
                foreach (var it in input)
                {
                    string Tags(int n) => string.Join(",", parsed[n].Tags);
                    int Match(int n)
                    {
                        // Historical source arms have a two-argument matcher.
                        if (catalog == null) return parsed[n].Match(it.identifier, it.itemTypes);
                        var method = parsed[n].GetType().GetMethod("Match", BindingFlags.Instance | BindingFlags.NonPublic)!;
                        var args = new object[] { it.identifier, it.itemTypes, it.spritePath };
                        return (int)method.Invoke(parsed[n],args.Take(method.GetParameters().Length).ToArray())!;
                    }
                    string Score(int n) => index[n].Similarity(it.itemTypes).Ratio.ToString("0.000000", System.Globalization.CultureInfo.InvariantCulture);
                    int dest = Array.FindIndex(pages, x => ReferenceEquals(it.parentInventory, x)) + 1;
                    if (!string.IsNullOrEmpty(paired))
                    {
                        Console.WriteLine(string.Join("\t","SAME",probe!.Name,left,right,probe.Role,
                            names?1:0,experimental?1:0,batch,stock,Array.IndexOf(input,it),it.identifier,
                            Match(0),Match(1),string.Join(",",parsed[0].Items),Tags(0),captured,dest));
                        continue;
                    }
                    if (probe!=null)
                    {
                        Console.WriteLine(string.Join("\t","LABEL",probe.Name,probe.Page1,probe.Page2,probe.Role,
                            names?1:0,experimental?1:0,selected+1,batch,stock,Array.IndexOf(input,it),it.identifier,
                            Match(0),Match(1),Score(0),Score(1),captured,dest,ArrangeUndo.RetainedItems,
                            it.modifiedShape.minX,it.modifiedShape.minY));
                        continue;
                    }
                    Console.WriteLine(string.Join("\t", "PAGES", lang, stock, output ? "output" : "grid", names ? 1 : 0,
                        experimental ? 1 : 0, selected + 1, batch, it.identifier, Tags(0), Tags(1),
                        Match(0), Match(1), Score(0), Score(1), captured, dest));
                }
                cases++;
#if FEEDBACK_RECEIPTS
                CoverageObserver.Report(cases);
#endif
            }
            Console.WriteLine("FEEDBACK_PAGES " + cases);
            return 0;
        }
        finally { h.UnpatchAll(h.Id); mod.OnDisable(); }
    }
}
