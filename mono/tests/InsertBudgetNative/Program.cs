using Newtonsoft.Json.Linq;
using SmartInventoryArrange.Core;

// Runs the public planner from the requested package DLL inside the game's Mono
// VM. Inputs are detached snapshots; no Unity scene, hooks, or player data.
public static class InsertBudgetNativeChecks
{
    public static int Run()
    {
        var phase = Environment.GetEnvironmentVariable("SIA_INSERT_BUDGET_PHASE");
        Check(phase is "baseline" or "modified" or "rollback", "known test phase");
        bool modified = phase == "modified";
        var package = Environment.GetEnvironmentVariable("SIA_MONO_PACKAGE")!;
        Check(string.Equals(Path.GetFullPath(typeof(InsertPlanner).Assembly.Location),
            Path.GetFullPath(Path.Combine(package, "SmartInventoryArrange.Mono.dll")), StringComparison.OrdinalIgnoreCase), "loaded DLL is from the selected package");

        var witness = JObject.Parse(File.ReadAllText(Environment.GetEnvironmentVariable("SIA_MONO_TEST_INPUTS")!));
        int width = (int)witness["width"]!, height = (int)witness["height"]!;
        var originalById = witness["knownValidUnion"]!.ToDictionary(r => (string)r["StableId"]!, StringComparer.Ordinal);
        var all = witness["items"]!.Select(row =>
        {
            var id = (string)row["StableId"]!;
            var mask = new ShapeMask(row["mask"]!.Select(c => new Cell((int)c["X"]!, (int)c["Y"]!)));
            var p = originalById[id];
            return Item(id, (string)row["ItemId"]!, mask, (int)p["X"]!, (int)p["Y"]!);
        }).ToArray();
        var byId = all.ToDictionary(i => i.StableId, StringComparer.Ordinal);
        Placement ReadPose(JToken r)
        {
            var model = byId[(string)r["StableId"]!];
            return Pose(model, (int)r["X"]!, (int)r["Y"]!);
        }
        var original = witness["residentOriginals"]!.Select(ReadPose).ToArray();
        var residentIds = original.Select(p => p.StableId).ToHashSet(StringComparer.Ordinal);
        var incoming = all.Where(i => !residentIds.Contains(i.StableId)).ToArray();
        var residents = Board(width, height, all.Where(i => residentIds.Contains(i.StableId)).ToArray());
        Check(width == 12 && height == 10 && original.Length == 29 && incoming.Length == 1, "witness dimensions and counts");
        Check(Native34Solver.ValidateLayout(residents, original), "valid original snapshot");
        Check(Native34Solver.ValidateLayout(Board(width, height, all), witness["knownValidUnion"]!.Select(ReadPose).ToArray()), "known complete witness");
        var before = Native34Solver.Key(original);
        var result = InsertPlanner.Plan(residents, original, incoming, () => false);
        Check(!result.Direct && result.Attempts == 1 && result.Complete == modified, "single-item budget outcome");
        Check(result.Nodes == (modified ? 143016 : 62500) && Native34Solver.Key(original) == before, "deterministic node count and immutable snapshot");
        if (modified)
        {
            Check(result.IncomingIds.SequenceEqual(incoming.Select(i => i.StableId)) && Native34Solver.ValidateLayout(result.Problem, result.Placements), "accepted original identity and legal complete layout");
            Check(Native34Solver.Key(result.Placements) == Native34Solver.Key(witness["expanded"]!["Placements"]!.Select(ReadPose)), "same first legal result as the continued baseline search");
        }
        else Check(result.IncomingIds.Length == 0 && result.Placements.Count == 0, "baseline did not apply a partial layout");
        Console.WriteLine($"{phase!.ToUpperInvariant()} witness=12x10/29+1 complete={result.Complete} nodes={result.Nodes} attempts={result.Attempts} legal={result.Complete}");

        // Fixed divider splits 15 columns into two 7-wide regions. A width-8
        // item can never fit, even though the total free cell count allows it.
        var divider = Pose(Item("divider", "machine", Rectangle(1, 8)), 7, 0);
        var blockers = Enumerable.Range(0, 16).Select(n => Item("dot-" + n, "dot-" + n % 4, Rectangle(1, 1))).ToArray();
        var blockerPoses = blockers.Select((i, n) => Pose(i, n % 7, n / 7)).ToArray();
        var blocked = Board(15, 8, blockers, divider);
        var big = Enumerable.Range(0, 4).Select(n => Item("wide-" + n, "wide", Rectangle(8, 1))).ToArray();
        var multi = InsertPlanner.Plan(blocked, blockerPoses, big, () => false);
        Check(!multi.Complete && multi.Attempts == 3 && multi.Nodes == (modified ? 250000 : 187500), "three real attempts share the default global cap");
        var emptySplit = Board(15, 8, Array.Empty<LayoutItem>(), divider);
        var oversized = Enumerable.Range(0, 8).Select(n => Item("long-" + n, "long", Rectangle(8, 2))).ToArray();
        var areaFiltered = InsertPlanner.Plan(emptySplit, Array.Empty<Placement>(), oversized, () => false, 11);
        Check(!areaFiltered.Complete && areaFiltered.Attempts == 3 && areaFiltered.Nodes == (modified ? 11 : 6), "area-infeasible sizes don't receive budget; integer remainder is used");
        var fullSplit = Board(9, 3, Array.Empty<LayoutItem>(), Pose(Item("divider", "machine", Rectangle(1, 3)), 4, 0));
        var fillsFreeArea = Enumerable.Range(0, 4).Select(n => Item("span-" + n, "span", Rectangle(6, 1))).ToArray();
        var recycled = InsertPlanner.Plan(fullSplit, Array.Empty<Placement>(), fillsFreeArea, () => false, 33);
        Check(!recycled.Complete && recycled.Attempts == 3 && recycled.Nodes == (modified ? 33 : 24), "budget left by an exhausted full subset is reused by later subsets");
        var tiny = InsertPlanner.Plan(emptySplit, Array.Empty<Placement>(), big, () => false, 2);
        Check(!tiny.Complete && tiny.Attempts == 2 && tiny.Nodes == 2, "positive allowances never overspend a tiny shared cap");
        Console.WriteLine($"MULTI_BUDGET nodes={multi.Nodes} attempts={multi.Attempts} areaFilteredNodes={areaFiltered.Nodes} recycledNodes={recycled.Nodes} tinyNodes={tiny.Nodes}");

        var fixedMachine = Pose(Item("fixed", "machine", Rectangle(1, 2)), 1, 0);
        var split = Board(4, 2, Array.Empty<LayoutItem>(), fixedMachine);
        var large = Item("large", "large", Rectangle(3, 1));
        var firstSmall = Item("a", "small", Rectangle(1, 1));
        var secondSmall = Item("b", "small", Rectangle(1, 1));
        var fallback = InsertPlanner.Plan(split, Array.Empty<Placement>(), new[]{large,secondSmall,firstSmall}, () => false, 32);
        Check(fallback.Complete && !fallback.Direct && fallback.Attempts == 2 && fallback.Nodes <= 32 &&
            fallback.IncomingIds.SequenceEqual(new[]{firstSmall.StableId}) && fallback.Problem.Fixed.SequenceEqual(split.Fixed) &&
            Native34Solver.ValidateLayout(fallback.Problem, fallback.Placements), "failed largest subset still leaves budget for the legal smallest subset; fixed pose retained");
        var resident = Item("resident", "bar", Rectangle(1, 2));
        var originalPose = Pose(resident, 1, 0);
        var direct = InsertPlanner.Plan(Board(4, 2, new[]{resident}), new[]{originalPose}, new[]{firstSmall,secondSmall}, () => false);
        Check(direct.Complete && direct.Direct && direct.Attempts == 0 && direct.Nodes == 0 && direct.Placements.Contains(originalPose) &&
            Native34Solver.ValidateLayout(direct.Problem, direct.Placements), "direct drop leaves original residents unmoved");
        var full = InsertPlanner.Plan(Board(1, 2, new[]{resident}), new[]{Pose(resident,0,0)}, new[]{firstSmall}, () => false);
        Check(!full.Complete && full.Nodes == 0 && full.Attempts == 0 && full.Placements.Count == 0, "full grid rejected without search or staging");
        bool cancelled = false;
        try { InsertPlanner.Plan(residents, original, incoming, () => true); }
        catch (OperationCanceledException) { cancelled = true; }
        Check(cancelled && Native34Solver.Key(original) == before, "cancellation leaves original layout untouched");
        Console.WriteLine("BUDGET_REGRESSION PASS directNoMovement=True fixedPreserved=True subsetFallback=True fullRejected=True cancelled=True");
        return 0;
    }

    private static LayoutProblem Board(int width, int height, IReadOnlyList<LayoutItem> items, params Placement[] fixedItems)
    {
        var usable = new bool[width,height];
        for (int y=0;y<height;y++) for (int x=0;x<width;x++) usable[x,y] = true;
        return new() { Width=width, Height=height, Usable=usable, Items=items, Fixed=fixedItems, CategoryOrder=new Dictionary<string,int>{{"MATERIAL",0}} };
    }

    private static LayoutItem Item(string id, string type, ShapeMask mask, int x=0, int y=0)
        => new() { StableId=id, ItemId=type, PrimaryCategory="MATERIAL", Categories=new[]{"MATERIAL"},
            Orientations=new[]{new Orientation(0,mask,mask.Width>mask.Height)}, OriginalMask=mask, OriginalX=x, OriginalY=y, VisualPriority=100 };

    private static ShapeMask Rectangle(int width,int height)
        => new(Enumerable.Range(0,height).SelectMany(y => Enumerable.Range(0,width).Select(x => new Cell(x,y))));

    private static Placement Pose(LayoutItem item,int x,int y)
        => new(item.StableId,x,y,0,item.Orientations[0].Mask,item.PrimaryCategory,item.Orientations[0].Rotated);

    private static void Check(bool ok,string label)
    {
        if (!ok) throw new InvalidOperationException(label);
    }
}
