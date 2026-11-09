namespace SmartInventoryArrange.Core;

internal enum ModuleSeries : byte
{
    None, Quality, Performance, Efficiency, NeuralCore, Hydroponic, Alarm,
    Furnace, Navigation, Hull, Printer, Chemical, Evaporator, Scanner, DnaManipulator
}

// Refine only the space already used by recognized modules in a legal result.
// Existing empty cells, non-module poses, fixed items and every item's selected
// orientation/mask stay identical. The main solver and its ranking stay untouched.
internal static class ModuleVisualOrder
{
    internal static ModuleSeries Classify(string itemId, string? moduleType) => moduleType switch
    {
        "MODULE_TYPE_UNIVERSAL" => itemId switch
        {
            "system_module_quality" or "system_module_fineness" => ModuleSeries.Quality,
            "system_module_performance" or "system_module_overclock" => ModuleSeries.Performance,
            "system_module_efficiancy" or "system_module_eco" or "system_module_streamlining" => ModuleSeries.Efficiency,
            "system_capped_neural_core" or "system_uncapped_neural_core" => ModuleSeries.NeuralCore,
            _ => ModuleSeries.None
        },
        "MODULE_TYPE_HYDROPONIC" => ModuleSeries.Hydroponic,
        "MODULE_TYPE_ALARM" => ModuleSeries.Alarm,
        "MODULE_TYPE_FURNACE" => ModuleSeries.Furnace,
        "MODULE_TYPE_NAVIGATION" => ModuleSeries.Navigation,
        "MODULE_TYPE_HULL" => ModuleSeries.Hull,
        "MODULE_TYPE_PRINTER" => ModuleSeries.Printer,
        "MODULE_TYPE_CHEM" => ModuleSeries.Chemical,
        "MODULE_TYPE_EVAPORATOR" => ModuleSeries.Evaporator,
        "MODULE_TYPE_SCAV_SCANNER" => ModuleSeries.Scanner,
        "MODULE_TYPE_DNA_MANIPULATOR" => ModuleSeries.DnaManipulator,
        _ => ModuleSeries.None
    };

    private readonly record struct Entry(int Index, string ItemId, ModuleSeries Series, Placement Pose)
    {
        internal int Anchor(int width) => (Pose.Y + Pose.Mask.RawCells[0].Y) * width + Pose.X + Pose.Mask.RawCells[0].X;
        internal Entry At(int x, int y) => this with { Pose = Pose with { X = x, Y = y } };
    }

    internal static IReadOnlyList<Placement> Apply(LayoutProblem problem, IReadOnlyList<Placement> placements, IReadOnlyDictionary<string, ModuleSeries> series)
    {
        if (series.Count < 2) return placements;
        if (!Native34Solver.ValidateLayout(problem, placements)) return placements;

        // Do not move a type with contradictory data: the existing same-type
        // instance-order pass must not swap a known series with an unknown one.
        var consistent = problem.Items.GroupBy(i => i.ItemId, StringComparer.Ordinal)
            .Where(g => g.Select(i => series.GetValueOrDefault(i.StableId)).Distinct().Take(2).Count() == 1)
            .SelectMany(g => g.Where(i => series.ContainsKey(i.StableId)))
            .ToDictionary(i => i.StableId, i => i.ItemId, StringComparer.Ordinal);
        var original = placements.Select((p, i) => new Entry(i, consistent.GetValueOrDefault(p.StableId) ?? "", series.GetValueOrDefault(p.StableId), p))
            .Where(e => e.ItemId.Length != 0 && e.Series != ModuleSeries.None).ToArray();
        if (original.Length < 2) return placements;
        var ordered = original.OrderBy(e => e.Series)
            .ThenBy(e => e.Pose.Mask, Comparer<ShapeMask>.Create(CompareShape))
            .ThenBy(e => e.ItemId, StringComparer.Ordinal)
            .ThenBy(e => e.Anchor(problem.Width)).ToArray();

        // Equal masks can always exchange slots, even across isolated pockets.
        var slotOrder = new List<Entry>(original.Length);
        foreach (var group in ordered.GroupBy(e => e.Pose.Mask.Signature, StringComparer.Ordinal))
        {
            var slots = group.OrderBy(e => e.Anchor(problem.Width)).Select(e => e.Pose).ToArray();
            int i = 0;
            foreach (var entry in group)
            {
                var slot = slots[i++];
                slotOrder.Add(entry.At(slot.X, slot.Y));
            }
        }

        var best = original;
        var bestScore = Rank(original, problem.Width);
        void Consider(Entry[] candidate)
        {
            var score = Rank(candidate, problem.Width);
            if (score.CompareTo(bestScore) >= 0) return;
            best = candidate;
            bestScore = score;
        }
        Consider(slotOrder.ToArray());
        if (ordered.Any(e => e.Pose.Mask.Signature != ordered[0].Pose.Mask.Signature) &&
            FillFootprint(ordered, problem.Width, problem.Height) is { } packed)
            Consider(packed);
        if (ReferenceEquals(best, original)) return placements;

        var result = placements.ToArray();
        foreach (var e in best) result[e.Index] = e.Pose;
        return Native34Solver.ValidateLayout(problem, result) ? result : placements;
    }

    private static int CompareShape(ShapeMask a, ShapeMask b)
    {
        int c = b.Area.CompareTo(a.Area);
        if (c != 0) return c;
        c = b.Height.CompareTo(a.Height);
        if (c != 0) return c;
        c = b.Width.CompareTo(a.Width);
        return c != 0 ? c : StringComparer.Ordinal.Compare(a.Signature, b.Signature);
    }

    // One greedy pass, no new DFS. Because each attempt uses the original
    // footprint, a complete result occupies exactly the same cells as before.
    // If an earlier/larger module cannot anchor at a pocket, try the next shape.
    private static Entry[]? FillFootprint(Entry[] ordered, int width, int height)
    {
        var free = new bool[checked(width * height)];
        foreach (var entry in ordered)
            foreach (var cell in entry.Pose.Mask.RawCells)
                free[(entry.Pose.Y + cell.Y) * width + entry.Pose.X + cell.X] = true;
        var used = new bool[ordered.Length];
        var result = new Entry[ordered.Length];
        var tried = new HashSet<string>(StringComparer.Ordinal);
        int anchor = 0, firstRemaining = 0, probes = 0;
        for (int placed = 0; placed < ordered.Length; placed++)
        {
            while (anchor < free.Length && !free[anchor]) anchor++;
            if (anchor == free.Length) return null;
            tried.Clear();
            bool found = false;
            for (int i = firstRemaining; i < ordered.Length; i++)
            {
                if (used[i]) continue;
                var entry = ordered[i];
                var mask = entry.Pose.Mask;
                if (!tried.Add(mask.Signature)) continue;
                if (++probes > 4096) return null;
                var first = mask.RawCells[0];
                int x = anchor % width - first.X, y = anchor / width - first.Y;
                if (x < 0 || y < 0 || x + mask.Width > width || y + mask.Height > height ||
                    mask.RawCells.Any(c => !free[(y + c.Y) * width + x + c.X])) continue;
                foreach (var cell in mask.RawCells) free[(y + cell.Y) * width + x + cell.X] = false;
                used[i] = found = true;
                result[placed] = entry.At(x, y);
                while (firstRemaining < used.Length && used[firstRemaining]) firstRemaining++;
                break;
            }
            if (!found) return null;
        }
        return result;
    }

    private static (int SeriesRuns, int SeriesRegions, int SeriesDescents, int ShapeDescents, int ShapeRuns, int TypeRuns, int TypeRegions) Rank(Entry[] entries, int width)
    {
        int seriesRuns = 1, seriesDescents = 0, shapeDescents = 0, shapeRuns = 1, typeRuns = 1;
        var scan = entries.OrderBy(e => e.Anchor(width)).ToArray();
        for (int i = 1; i < scan.Length; i++)
        {
            var a = scan[i - 1];
            var b = scan[i];
            if (a.Series != b.Series)
            {
                seriesRuns++;
                if (a.Series > b.Series) seriesDescents++;
            }
            else if (CompareShape(a.Pose.Mask, b.Pose.Mask) > 0) shapeDescents++;
            if (a.Series != b.Series || a.Pose.Mask.Signature != b.Pose.Mask.Signature) shapeRuns++;
            if (a.Series != b.Series || a.ItemId != b.ItemId) typeRuns++;
        }
        int seriesRegions = entries.GroupBy(e => e.Series).Sum(g => Native34Solver.InstanceComponents(g.Select(e => e.Pose).ToArray()));
        int typeRegions = entries.GroupBy(e => e.ItemId, StringComparer.Ordinal).Sum(g => Native34Solver.InstanceComponents(g.Select(e => e.Pose).ToArray()));
        return (seriesRuns, seriesRegions, seriesDescents, shapeDescents, shapeRuns, typeRuns, typeRegions);
    }
}
