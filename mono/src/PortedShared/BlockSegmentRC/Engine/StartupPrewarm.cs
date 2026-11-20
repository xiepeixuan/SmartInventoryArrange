using System.Diagnostics;
using System.Threading.Tasks;

namespace SmartInventoryArrange.Core;

/// <summary>Scheduled only once per load domain; touches detached managed data only.</summary>
public static class StartupPrewarm
{
    public sealed record Result(double QueueMs,double GenerationMs,double LegacyMs,double TotalMs,string Error)
    {public double Legacy63Ms {get;init;}}
    private static readonly Lazy<Task<Result>> RunOnce=new(()=>
    {
        long queued=Stopwatch.GetTimestamp();
        return Task.Run(()=>Run(queued));
    });
    public static Task<Result> Start()=>RunOnce.Value;
    private static Result Run(long queued)
    {
        var watch=Stopwatch.StartNew();
        double queue=(Stopwatch.GetTimestamp()-queued)*1000.0/Stopwatch.Frequency;
        double gen=0,legacy=0;
        try
        {
            var p=BuiltIn();
            using var controller=new BlockSegmentArrangeController();
            var result=controller.Arrange(p,Array.Empty<Placement>(),"startup-jit",true,cache:false);
            // Exercise both traversal kernels on the same little data set; do
            // not retain any selected result or seed for the player's inventory.
            var norm=CanonicalLegacy.Normalize(p);
            var budget=new BudgetPlan(256,512,512,128,256,1);
            var ledger=new GenerationWork(norm.Usable.Length);
            _=GunUnlockBound.Analyze(norm,ledger);
            var columns=new DefaultBlockSegmentGenerator(norm,budget,default,ledger);
            columns.Search(6,budget.Slab,false,_=>false);columns.Retain(_=>false);columns.Expand();
            columns.Search(6,budget.Columns,true,_=>false);
            gen=watch.Elapsed.TotalMilliseconds-result.Legacy63Ms;
            return new(queue,gen,legacy,watch.Elapsed.TotalMilliseconds,""){Legacy63Ms=result.Legacy63Ms};
        }
        catch(Exception ex){return new(queue,gen,legacy,watch.Elapsed.TotalMilliseconds,ex.GetType().Name+": "+ex.Message);}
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

