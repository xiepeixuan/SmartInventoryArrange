using SmartInventoryArrange;
using SmartInventoryArrange.Core;
using Il2Cpp;

NativeIdentity.Initialize();
MonoLog.Logger = new ModLog();
int checks = 0;
void Check(bool condition, string name) { checks++; if (!condition) throw new Exception(name); }

GridShape Sparse(string[] rows, int x, int y, int orientation = 0, bool flipped = false)
{
    int width = rows[0].Length;
    Check(rows.All(row => row.Length == width), "rectangular source mask");
    return new GridShape {
        minX = x, minY = y, orientation = orientation, flipped = flipped,
        BaseWidth = width, BaseHeight = rows.Length,
        DefaultCells = rows.SelectMany((row, yy) => row.Select((value, xx) => (value, xx, yy)))
            .Where(cell => cell.value == '#').Select(cell => (cell.xx, cell.yy)).ToArray()
    };
}

(int X, int Y) OccupiedOrigin(GridShape shape)
    => (shape.minX + shape.Cells.Min(cell => cell.X), shape.minY + shape.Cells.Min(cell => cell.Y));
string Pose(GridShape shape)
    => $"{shape.minX},{shape.minY},{shape.orientation},{shape.flipped}:" +
       string.Join(";", shape.Cells.OrderBy(cell => cell.Y).ThenBy(cell => cell.X));
GameItem Item(string identifier, int id, GridShape shape, bool removable = true)
    => new() { identifier = identifier, uniqueId = id, modifiedShape = shape,
        itemTypes = new() { "MATERIAL" }, Removable = removable };

int id = 10000;
foreach (string[] mask in new[] {
    new[] { "...", "###" },          // actual small silverblood collision coverage
    new[] { "....", "####" },        // actual middle coverage
    new[] { "..###", "#####" },      // actual large coverage
    new[] { "#..", "..." },          // transparent right and bottom
    new[] { "...", "..#" }           // transparent left and top
})
foreach (int orientation in new[] { 0, 1, 2, 3 })
foreach (bool flipped in new[] { false, true })
{
    var inv = new GameGridInventory(16, 12);
    inv.inventoryShape.minX = 10; inv.inventoryShape.minY = -3;
    var shape = Sparse(mask, 15, 1, orientation, flipped);
    var occupied = shape.Cells.ToHashSet();
    var empty = (from y in Enumerable.Range(0, shape.globalHeight)
                 from x in Enumerable.Range(0, shape.globalWidth)
                 where !occupied.Contains((x, y)) select (x, y)).First();
    var fish = Item("sparse_item", ++id, shape);
    var fixedItem = Item("fixed_item", ++id,
        GridShape.Rect(1, 1, shape.minX + empty.x, shape.minY + empty.y), false);
    inv.Add(fish); inv.Add(fixedItem);
    string fishBefore = Pose(fish.modifiedShape), fixedBefore = Pose(fixedItem.modifiedShape);
    var tx = InventoryTransaction.Capture(inv);
    var expected = OccupiedOrigin(fish.modifiedShape);
    var model = tx.Problem.Items.Single();
    Check(model.OriginalX == expected.X - inv.inventoryShape.minX &&
          model.OriginalY == expected.Y - inv.inventoryShape.minY,
          $"capture uses occupied origin for {mask[0]}/{mask[1]} orientation={orientation} flip={flipped}");
    Check(tx.Problem.Fixed.Single().X == fixedItem.modifiedShape.minX - inv.inventoryShape.minX &&
          tx.Problem.Fixed.Single().Y == fixedItem.modifiedShape.minY - inv.inventoryShape.minY,
          "fixed position remains occupied-cell position");
    Check(Native34Solver.ValidateLayout(tx.Problem, tx.OriginalPlacements),
          "valid native original accepted by model even when a fixed item is in transparent padding");
    tx.Apply(tx.OriginalPlacements);
    Check(OccupiedOrigin(fish.modifiedShape) == expected && Pose(fish.modifiedShape) == fishBefore,
          "apply original preserves native rotation, flip and all padding");
    tx.RestoreCapturedSnapshot();
    Check(Pose(fish.modifiedShape) == fishBefore && Pose(fixedItem.modifiedShape) == fixedBefore &&
          tx.RollbackStatus == "restored-verified", "rollback restores both native shapes");
}

// A solver placement on the first usable cell may require a negative native
// bounding-box origin. Only occupied cells must be inside the inventory.
foreach (int orientation in new[] { 0, 1, 2, 3 })
{
    var inv = new GameGridInventory(10, 9);
    var fish = Item("border_sparse", ++id, Sparse(new[] { "...", "###" }, 4, 4, orientation));
    inv.Add(fish);
    string before = Pose(fish.modifiedShape);
    var tx = InventoryTransaction.Capture(inv);
    var original = tx.OriginalPlacements.Single();
    var candidate = original with { X = 0, Y = 0 };
    Check(Native34Solver.ValidateLayout(tx.Problem, new[] { candidate }), "edge candidate valid in solver");
    tx.Apply(new[] { candidate });
    Check(OccupiedOrigin(fish.modifiedShape) == (0, 0), "native occupied origin matches target at zero boundary");
    Check(fish.modifiedShape.orientation == orientation && !fish.modifiedShape.flipped,
          "orientation and flip unaffected by translation");
    tx.RestoreCapturedSnapshot();
    Check(Pose(fish.modifiedShape) == before, "edge translation rolls back exactly");
}

// The target orientation can have a different transparent-edge offset from
// the captured orientation, and flip is preserved while turning.
foreach (bool flipped in new[] { false, true })
foreach (int targetOrientation in new[] { 0, 1, 2, 3 })
{
    var inv = new GameGridInventory(10, 9);
    var fish = Item("turn_sparse", ++id, Sparse(new[] { "....", ".###", "##.." }, 4, 4, 0, flipped));
    inv.Add(fish);
    var tx = InventoryTransaction.Capture(inv);
    var targetMask = tx.Problem.Items.Single().Orientations.Single(o => o.GameOrientation == targetOrientation);
    var candidate = tx.OriginalPlacements.Single() with {
        X = 0, Y = 0, GameOrientation = targetOrientation,
        Mask = targetMask.Mask, Rotated = targetMask.Rotated
    };
    Check(Native34Solver.ValidateLayout(tx.Problem, new[] { candidate }), "turned sparse candidate valid");
    tx.Apply(new[] { candidate });
    Check(OccupiedOrigin(fish.modifiedShape) == (0, 0) &&
          fish.modifiedShape.orientation == targetOrientation && fish.modifiedShape.flipped == flipped,
          "turned sparse item uses target orientation offset and retains flip");
}

// A fixed item can itself have transparent padding. Its normalized occupied
// origin, rather than native rectangle origin, must be the solver obstacle.
{
    var inv = new GameGridInventory(9, 7);
    var fixedFish = Item("fixed_sparse", ++id, Sparse(new[] { "...", "###" }, 3, 2, 1), false);
    var movable = Item("neighbor", ++id, GridShape.Rect(1, 1, 3, 2));
    inv.Add(fixedFish); inv.Add(movable);
    string before = Pose(fixedFish.modifiedShape);
    var tx = InventoryTransaction.Capture(inv);
    var fixedPose = OccupiedOrigin(fixedFish.modifiedShape);
    Check(tx.Problem.Fixed.Single().X == fixedPose.X && tx.Problem.Fixed.Single().Y == fixedPose.Y,
          "fixed sparse shape uses occupied-cell coordinates");
    Check(Native34Solver.ValidateLayout(tx.Problem, tx.OriginalPlacements),
          "movable neighbor in fixed item's transparent padding is valid");
    tx.Apply(tx.OriginalPlacements);
    Check(Pose(fixedFish.modifiedShape) == before, "fixed sparse item is never moved");
}

// The same normalized solver mask may belong to two different native padded
// shapes. Conversion must be per actual item, not cached by mask signature.
{
    var inv = new GameGridInventory(12, 7);
    var upper = Item("same_mask", ++id, Sparse(new[] { "..", "##" }, 1, 1));
    var lower = Item("same_mask", ++id, Sparse(new[] { "##", ".." }, 5, 1));
    inv.Add(upper); inv.Add(lower);
    var tx = InventoryTransaction.Capture(inv);
    var placements = tx.OriginalPlacements.Select(p =>
        p.StableId.Contains(upper.uniqueId.ToString("D10"), StringComparison.Ordinal)
            ? p with { X = 5, Y = 1 }
            : p with { X = 1, Y = 2 }).ToArray();
    Check(Native34Solver.ValidateLayout(tx.Problem, placements), "same-mask swapped candidate valid");
    tx.Apply(placements);
    Check(OccupiedOrigin(upper.modifiedShape) == (5, 1) &&
          OccupiedOrigin(lower.modifiedShape) == (1, 2),
          "same normalized signature uses each item's native padding");
}

// The fix must not relax the original native slot check or recovery path.
{
    var inv = new GameGridInventory(8, 5);
    var fish = Item("reject_sparse", ++id, Sparse(new[] { "...", "###" }, 2, 1));
    inv.Add(fish);
    string before = Pose(fish.modifiedShape);
    var tx = InventoryTransaction.Capture(inv);
    inv.RejectSlot = true;
    bool rejected = false;
    try { tx.Apply(new[] { tx.OriginalPlacements.Single() with { X = 0, Y = 0 } }); }
    catch (InvalidOperationException ex) { rejected = ex.Message.Contains("Game slot/state validation rejected", StringComparison.Ordinal); }
    Check(rejected && inv.SlotChecks > 0, "native slot rejection still enforced");
    Check(Pose(fish.modifiedShape) == before && tx.RollbackStatus == "restored-verified",
          "rejected candidate restores original native pose");
}

Console.WriteLine($"SHAPE_OFFSET_SAFETY checks={checks}/{checks} masks=5 orientations=4 flips=2 " +
    "fixedPadding=True offsetAtEdge=True perItemPadding=True nativeSlotAndRollback=True syntheticOnly=True exit=0");
