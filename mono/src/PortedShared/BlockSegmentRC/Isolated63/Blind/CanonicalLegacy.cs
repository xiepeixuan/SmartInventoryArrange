using System.Diagnostics;
namespace SiaCanon63.Core;

/// <summary>A cold legacy call with no movable pose or continuation state in its input.</summary>
public static class CanonicalLegacy
{
    public const int NodeBudget = 250000;
    public const int SolutionBatch = 64;
    public sealed record Output(LayoutProblem Problem, IReadOnlyList<Placement> Placements,
        string ProblemKey, bool Restarted, long BootstrapNodes, long ReferenceNodes,
        double BootstrapMs, double ReferenceMs, bool EngineUsedFallback, string Reason)
    {public string CanonicalSeedHash{get;init;}="";public string SeedKind{get;init;}="";}

    public static LayoutProblem Normalize(LayoutProblem input)
    {
        ShapeMask Copy(ShapeMask m) => new(m.Cells);
        var items = input.Items.OrderBy(i => i.ItemId, StringComparer.Ordinal)
            .ThenBy(i => i.StableId, StringComparer.Ordinal).Select(i =>
            {
                var poses = i.Orientations.OrderBy(o => o.GameOrientation)
                    .ThenBy(o => o.Mask.Signature, StringComparer.Ordinal)
                    .Select(o => new Orientation(o.GameOrientation, Copy(o.Mask), o.Rotated)).ToArray();
                if (poses.Length == 0) throw new ArgumentException("Missing allowed mask: " + i.StableId);
                bool gun = i.Categories.Contains("FIREARM", StringComparer.Ordinal);
                if (!gun && poses.Any(o => o.GameOrientation != 0))
                    throw new ArgumentException("Canonical default path received non-default ordinary pose: " + i.StableId);
                var initial = poses.FirstOrDefault(o => o.GameOrientation == 0) ?? poses[0];
                return new LayoutItem
                {
                    StableId = i.StableId, ItemId = i.ItemId,
                    PrimaryCategory = i.PrimaryCategory,
                    Categories = i.Categories.OrderBy(c => c, StringComparer.Ordinal).ToArray(),
                    VisualPriority = i.VisualPriority, Orientations = poses,
                    // These are deterministic metadata, NOT a submitted layout.
                    // A complete legal canonical witness is obtained below before Begin.
                    OriginalX = 0, OriginalY = 0, OriginalOrientation = initial.GameOrientation,
                    OriginalMask = initial.Mask
                };
            }).ToArray();
        return new LayoutProblem
        {
            Width = input.Width, Height = input.Height, Usable = (bool[,])input.Usable.Clone(),
            Items = items,
            Fixed = input.Fixed.OrderBy(q => q.StableId, StringComparer.Ordinal)
                .Select(q => q with { Mask = Copy(q.Mask) }).ToArray(),
            CategoryOrder = input.CategoryOrder.OrderBy(p => p.Key, StringComparer.Ordinal)
                .ToDictionary(p => p.Key, p => p.Value, StringComparer.Ordinal)
        };
    }

    public static string Key(LayoutProblem p) => GlobalArrangeController.ProblemSignature(Normalize(p));

    public static Output Cold(LayoutProblem input,IReadOnlyList<Placement>? generated=null,CancellationToken cancel=default)
        =>RunNormalized(Normalize(input),generated,cancel);

    // This source is built together with verified 3.17.58 only.
    // The seed does not contain the client's input pose or continuation state.
    internal static Output RunNormalized(LayoutProblem p,IReadOnlyList<Placement>? generated,CancellationToken cancel)
    {
        using var refillResources=Native34Solver.RefillResources.Enter(p.Items.Count);
        DeterministicSolver.ValidateProblem(p);
        var key=GlobalArrangeController.ProblemSignature(p);
        cancel.ThrowIfCancellationRequested();
        var watch=Stopwatch.StartNew();
        var seed=generated?.OrderBy(q=>q.StableId,StringComparer.Ordinal).ToArray() ?? CanonicalSeedPacking.TryPack(p);
        if(seed==null)
        {
            // Tight or fragmented boards can defeat a greedy seed. One detached
            // fresh-only 3.17.58 run is then the result, not a costly bootstrap
            // followed by another 3.17.58 run. Never borrow the caller pose.
            double packMs=watch.Elapsed.TotalMilliseconds;watch.Restart();
            using var fresh=new Native34Solver{DefaultOrientationVisuals=true}.CreateFixedPlacementSession(p);
            var z=fresh.Advance(NodeBudget,SolutionBatch,cancel);
            if(!z.Result.Complete||BlockSegmentChecks.Validate(p,z.Result.Placements,false)!="")
                throw new InvalidOperationException("CANONICAL_58_NO_LEGAL_RESULT: "+z.Reason);
            return new(p,z.Result.Placements.OrderBy(q=>q.StableId,StringComparer.Ordinal).ToArray(),key,true,0,z.TotalNodes,packMs,
                watch.Elapsed.TotalMilliseconds,z.Result.UsedFallback,z.Reason){SeedKind="fresh-only-after-greedy-miss"};
        }
        if(BlockSegmentChecks.Validate(p,seed,false)!="")throw new InvalidOperationException("Invalid canonical 3.17.58 seed");
        double seedMs=watch.Elapsed.TotalMilliseconds;watch.Restart();
        using var controller=new GlobalArrangeController();
        var request=controller.Begin(p,seed,"block-segment-canonical-31758",true);
        if(!request.Restarted)throw new InvalidOperationException("Canonical 3.17.58 reused its session");
        try
        {
            var z=request.Session.Advance(request.NodeBudget,request.SolutionBatch,cancel);
            if(!z.Result.Complete||BlockSegmentChecks.Validate(p,z.Result.Placements,false)!="")
                throw new InvalidOperationException("Canonical 3.17.58 returned illegal result");
            var output=z.Result.Placements.OrderBy(q=>q.StableId,StringComparer.Ordinal).ToArray();
            controller.Complete(request,p,output);
            string seedHash=SiaCanon63.Migration.Compatibility.FingerprintHashCompat.UpperHex(
                SiaCanon63.Migration.Compatibility.FingerprintHashCompat.Sha256(System.Text.Encoding.UTF8.GetBytes(Native34Solver.Key(seed))));
            return new(p,output,key,true,0,z.TotalNodes,seedMs,watch.Elapsed.TotalMilliseconds,z.Result.UsedFallback,z.Reason)
            {CanonicalSeedHash=seedHash,SeedKind=generated==null?"greedy":"generated"};
        }
        catch{controller.Reset();throw;}
    }
}
