using System.Reflection;
using SmartInventoryArrange.Core;

namespace SmartInventoryArrange;

// Called only on the game's existing, cancellable ModHelper scheduler.
// Compiler entry points here are only for managed methods in this assembly.
// No handle is called and no GameItem, grid, UI or configuration is touched.
internal static class InsertStartupPrewarm
{
    private const BindingFlags Local=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|
        BindingFlags.Static|BindingFlags.DeclaredOnly;

    internal static int Run(CancellationToken cancellation)
    {
        int compiled=0;
        // A literal list of our own managed methods. Do not scan a runtime
        // Type, game assembly, arbitrary assembly, or native entry point.
        Compile(typeof(InventoryTransaction).GetMethod("AssertSnapshotCurrent",Local));
        Compile(typeof(InventoryTransaction).GetMethod("BuildOrientations",Local));
        Compile(typeof(InventoryTransaction).GetMethod("ReadNativeMask",Local));
        Compile(typeof(InventoryTransaction).GetMethod("InputContext",Local));
        Compile(typeof(InventoryTransaction).GetMethod("Observe",Local));
        Compile(typeof(InventoryTransaction).GetMethod("Categories",Local));
        Compile(typeof(InventoryTransaction).GetMethod("CaptureInsertModel",Local));
        Compile(typeof(InventoryTransaction).GetMethod("CaptureInsertGeometryModel",Local));
        Compile(typeof(InventoryTransaction).GetMethod("InsertTarget",Local));
        Compile(typeof(InventoryTransaction).GetMethod("MatchesInsertTarget",Local));
        Compile(typeof(InventoryTransaction).GetMethod("ApplyCore",Local));
        Compile(typeof(InventoryTransaction).GetMethod("AssertInsertResidents",Local));
        Compile(typeof(InventoryTransaction).GetMethod("OrderInsertPlan",Local));
        Compile(typeof(InventoryTransaction.LightInsertPage).GetMethod("ReadItem",Local));
        Compile(typeof(InventoryTransaction.LightInsertPage).GetMethod("AssertCurrent",Local));
        Compile(typeof(InventoryTransaction.LightInsertPage).GetMethod("ApplyLocal",Local));
        Compile(typeof(InventoryTransaction.LightInsertPage).GetMethod("AssertResidents",Local));
        Compile(typeof(InstanceOrderNative).GetMethod("CaptureRaw",Local));
        Compile(typeof(InstanceOrderNative).GetMethod("ReadRaw",Local));
        Compile(typeof(InstanceOrderNative).GetMethod("ReadTypeArray",Local));
        Compile(typeof(InstanceOrderNative).GetMethod("ReadTypeFlags",Local));
        Compile(typeof(InstanceOrderNative).GetMethod("Features",Local));
        Compile(typeof(InstanceOrderNative).GetMethod("Volume",Local));
        Compile(typeof(CapturedNativeState).GetMethod("SameValues",Local));
        Compile(typeof(CapturedNativeState).GetMethod("SameContent",Local));
        Compile(typeof(CaptureValueScratch).GetMethod("Enter",Local));
        Compile(typeof(CapturedOrder).GetMethod("Materialize",Local));
        Compile(typeof(InsertInventorySnapshot).GetMethod("AssertOriginal",Local));
        Compile(typeof(InsertInventorySnapshot).GetMethod("ReadCurrent",Local));
        Compile(typeof(InsertInventorySnapshot).GetMethod("AssertContent",Local));
        Compile(typeof(SmartInsertTransaction).GetMethod("Commit",Local));
        Compile(typeof(SmartInsertTransaction).GetMethod("VerifyFinal",Local));
        Compile(typeof(SmartInsertTransaction).GetMethod("Recover",Local));
        Compile(typeof(SmartInsertController).GetMethod("EligibilityFailure",Local));
        Compile(typeof(SmartInsertController).GetMethod("Capture",Local));
        Compile(typeof(ClosedInsertOperation).GetMethod("Commit",Local));
        Compile(typeof(UndoInventory).GetMethod("Geometry",Local));
        // C# iterator factories and GetEnumerator do not execute their body.
        // Null represents no inventory; we prepare the MoveNext entry only.
        PrepareIterator(InventoryTransaction.CaptureSteps(null!,false,static _=>{}));
        PrepareIterator(InventoryTransaction.LightInsertPage.Steps(null!,false,static _=>{}));
        WarmSolver(cancellation);
        return compiled;

        void PrepareIterator(IEnumerable<int> iterable)
        {
            using var state=iterable.GetEnumerator();
            Func<bool> step=state.MoveNext;
            Compile(step.Method);
        }
        void Compile(MethodInfo? method)
        {
            cancellation.ThrowIfCancellationRequested();
            if(method==null)return;
            // PrepareMethod does not compile on this Unity Mono. Obtain the
            // managed entry point but never retain it or execute any method.
            _=method.MethodHandle.GetFunctionPointer();
            compiled++;
        }
    }

    private static void WarmSolver(CancellationToken cancellation)
    {
        var dot=new ShapeMask(new[]{new Cell(0,0)});
        var bar=new ShapeMask(new[]{new Cell(0,0),new Cell(1,0)});
        ShapeMask Box(int n)=>new(Enumerable.Range(0,n*n).Select(i=>new Cell(i%n,i/n)));
        LayoutItem Item(string id,string type,ShapeMask s,int x=0,int y=0)
            =>new(){StableId=id,ItemId=type,PrimaryCategory="MATERIAL",Categories=new[]{"MATERIAL"},
                OriginalMask=s,OriginalX=x,OriginalY=y,Orientations=new[]{new Orientation(0,s,s.Width>s.Height)}};
        void Run(int w,int h,LayoutItem[] residents,LayoutItem add,InsertPlanner.Pass pass)
        {
            cancellation.ThrowIfCancellationRequested();
            var cells=new bool[w,h];
            for(int y=0;y<h;y++)for(int x=0;x<w;x++)cells[x,y]=true;
            var model=new LayoutProblem{Width=w,Height=h,Usable=cells,Items=residents};
            var before=residents.Select(i=>new Placement(i.StableId,i.OriginalX,i.OriginalY,0,i.OriginalMask!,i.PrimaryCategory,
                i.Orientations[0].Rotated)).ToArray();
            var work=new InsertWork(100);
            _=InsertPlanner.Plan(model,before,new[]{add},()=>cancellation.IsCancellationRequested,128,null,pass,work.For(model,1));
        }
        Run(4,2,new[]{Item("warm-bar-1","warm-bar",bar,1,0),Item("warm-bar-2","warm-bar",bar,1,1)},
            Item("warm-box","warm-box",Box(2)),InsertPlanner.Pass.LocalOnly);
        Run(4,4,new[]{Item("warm-dot-1","warm-dot",dot,1,1),Item("warm-dot-2","warm-dot",dot,1,2),
            Item("warm-dot-3","warm-dot",dot,2,1),Item("warm-dot-4","warm-dot",dot,2,2)},
            Item("warm-large","warm-large",Box(3)),InsertPlanner.Pass.GlobalOnly);
    }
}
