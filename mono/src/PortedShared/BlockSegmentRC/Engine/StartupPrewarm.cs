using System.Threading;

namespace SmartInventoryArrange.Core;

/// <summary>Called by the game-owned worker; touches detached managed data only.</summary>
public static class StartupPrewarm
{
    public sealed record Result(double QueueMs,double GenerationMs,double LegacyMs,double TotalMs,string Error)
    {
        public double Legacy63Ms {get;init;}
        public long CoreMainNodes {get;init;}
        public long CoreChildNodes {get;init;}
        public long CanonicalMainNodes {get;init;}
        public long CanonicalChildNodes {get;init;}
        public bool CoveredGunAndRectRefill {get;init;}
    }
    internal static Result Run(CancellationToken cancel)
    {
        try
        {
            cancel.ThrowIfCancellationRequested();
            var p=BuiltIn();
            using var controller=new BlockSegmentArrangeController();
            _=controller.Arrange(p,Array.Empty<Placement>(),"startup-jit",true,cancel:cancel,cache:false);
            // Exercise both traversal kernels on the same little data set; do
            // not retain any selected result or seed for the player's inventory.
            var norm=CanonicalLegacy.Normalize(p);
            var budget=new BudgetPlan(256,512,512,128,256,1);
            var ledger=new GenerationWork(norm.Usable.Length);
            _=GunUnlockBound.Analyze(norm,ledger);
            using var columns=new DefaultBlockSegmentGenerator(norm,budget,cancel,ledger,isolateTemplates:true);
            columns.Search(6,budget.Slab,false,_=>false);columns.Retain(_=>false);columns.Expand();
            columns.Search(6,budget.Columns,true,_=>false);
            var core=NativeStartupPrewarm.Run(cancel);
            var canonical=global::SiaCanon63.Core.NativeStartupPrewarm.Run(cancel);
            return new(0,0,0,0,"")
            {
                CoreMainNodes=core.MainNodes,CoreChildNodes=core.ChildNodes,
                CanonicalMainNodes=canonical.MainNodes,CanonicalChildNodes=canonical.ChildNodes,
                CoveredGunAndRectRefill=core.Gun&&core.Rect&&core.Word&&canonical.Gun&&canonical.Rect&&canonical.Word
            };
        }
        catch(OperationCanceledException) when(cancel.IsCancellationRequested){return new(0,0,0,0,"");}
        catch(Exception ex){return new(0,0,0,0,ex.GetType().Name+": "+ex.Message);}
    }
    private static LayoutProblem BuiltIn()
    {
        var usable=new bool[6,6];for(int y=0;y<6;y++)for(int x=0;x<6;x++)usable[x,y]=true;
        var box=new ShapeMask(new[]{new Cell(0,0),new Cell(1,0),new Cell(0,1),new Cell(1,1)});
        var tile=new ShapeMask(new[]{new Cell(0,0)});
        var gunA=new ShapeMask(new[]{new Cell(0,0),new Cell(0,1),new Cell(1,1)});
        var gunB=new ShapeMask(new[]{new Cell(1,0),new Cell(0,0),new Cell(1,1)});
        LayoutItem Item(string id,string kind,string cat,ShapeMask a,ShapeMask? b=null)=>new()
        {StableId=id,ItemId=kind,PrimaryCategory=cat,Categories=new[]{cat},OriginalMask=a,
            Orientations=b==null?new[]{new Orientation(0,a,false)}:new[]{new Orientation(0,a,false),new Orientation(2,b,false)}};
        return new(){Width=6,Height=6,Usable=usable,Items=new[]{
            Item("a","unit-a","food",box),Item("b","unit-a","food",box),Item("c","unit-b","food",tile),
            Item("d","unit-b","food",tile), Item("e","unit-c","FIREARM",gunA,gunB),Item("f","unit-c","FIREARM",gunA,gunB)}};
    }
}

