namespace SmartInventoryArrange.Core;

/// <summary>Warms the native default/word-refill lane with no player data.</summary>
internal static class NativeStartupPrewarm
{
    internal readonly record struct Report(long MainNodes,long ChildNodes,bool Gun,bool Rect,bool Word);
    internal static Report Run(CancellationToken cancellation)=>Native34Solver.WarmNativePaths(cancellation);
}

public sealed partial class Native34Solver
{
    // Present only on detached startup fixtures. Real controllers never set it.
    private StartupLimits? _startupLimits;
    private sealed class StartupLimits
    {
        internal readonly CancellationToken Cancellation;
        private int _guns=384,_rect=256;
        internal long MainNodes,ChildNodes;
        internal bool Gun,Rect,Word;
        internal StartupLimits(CancellationToken cancellation)=>Cancellation=cancellation;
        internal int Nodes(bool rect)=>Math.Min(96,rect?_rect:_guns);
        internal void Observe(bool rect,long nodes)
        {
            if(rect){_rect-=checked((int)nodes);Rect=true;}
            else{_guns-=checked((int)nodes);Gun=true;}
            ChildNodes+=nodes;
        }
    }
    private SearchProgress AdvanceRefill(SearchSession session,int nodes,bool rectangular,CancellationToken cancellation)
    {
        var limits=_startupLimits;
        if(limits==null)return cancellation.CanBeCanceled?session.Advance(nodes,64,cancellation):session.Advance(nodes,64);
        var result=session.Advance(limits.Nodes(rectangular),4,limits.Cancellation);
        limits.Observe(rectangular,result.NewNodes);
        return result;
    }

    internal static NativeStartupPrewarm.Report WarmNativePaths(CancellationToken token)
    {
        var limits=new StartupLimits(token);
        var gp=WarmGunFixture();
        var a=new Native34Solver{UseCompactDefaultLayout=false,DefaultOrientationVisuals=true,_startupLimits=limits};
        using(var session=a.CreateSession(gp))
        {
            token.ThrowIfCancellationRequested();
            // Legal separated poses deliberately need the repair/refill path.
            a.Add(a._p.Items.Select(i=>At(i,i.OriginalX,i.OriginalY,i.Orientations.First(o=>o.GameOrientation==0))),
                "startup-fixture-only");
            a.DefaultGunRepairSeeds();
            limits.MainNodes+=session.Advance(128,4,token).NewNodes;
        }
        var rp=WarmRectFixture();
        var b=new Native34Solver{UseCompactDefaultLayout=false,DefaultOrientationVisuals=true,_startupLimits=limits};
        using(var session=b.CreateSession(rp))
        {
            // The empty pool is required by the regular-rectangle recovery lane.
            token.ThrowIfCancellationRequested();
            b.DefaultRectangularRecovery();
        }
        return new(limits.MainNodes,limits.ChildNodes,limits.Gun,limits.Rect,limits.Word);
    }

    private static LayoutProblem WarmGunFixture()
    {
        var upright=new ShapeMask(new[]{
            new Cell(0,0),new Cell(1,0),new Cell(0,1),new Cell(1,1),
            new Cell(0,2),new Cell(1,2),new Cell(2,2),new Cell(0,3),new Cell(1,3),new Cell(2,3)});
        var opposite=new ShapeMask(upright.RawCells.Select(c=>new Cell(2-c.X,3-c.Y)));
        var horizontal=new ShapeMask(upright.RawCells.Select(c=>new Cell(c.Y,2-c.X)));
        var poses=new[]{new Orientation(0,horizontal,true),new Orientation(1,upright,false),new Orientation(3,opposite,false)};
        var square=WarmMask(2,2);
        var dot=WarmMask(1,1);
        return WarmBoard(8,7,
            WarmItem("warm-a1","warm-a","FIREARM",0,0,poses),
            WarmItem("warm-a2","warm-a","FIREARM",4,0,poses),
            WarmItem("warm-b1","warm-b","MATERIAL",0,3,square),
            WarmItem("warm-b2","warm-b","MATERIAL",2,3,square),
            WarmItem("warm-c1","warm-c","MATERIAL",0,5,dot),
            WarmItem("warm-c2","warm-c","MATERIAL",1,5,dot),
            WarmItem("warm-c3","warm-c","MATERIAL",2,5,dot));
    }
    private static LayoutProblem WarmRectFixture()
    {
        var box=WarmMask(2,3);
        var bar=WarmMask(2,1);
        return WarmBoard(8,7,
            WarmItem("warm-d1","warm-d","CONTAINER",0,0,box),
            WarmItem("warm-d2","warm-d","CONTAINER",2,0,box),
            WarmItem("warm-e1","warm-e","MATERIAL",4,0,bar),
            WarmItem("warm-e2","warm-e","MATERIAL",4,1,bar),
            WarmItem("warm-e3","warm-e","MATERIAL",4,2,bar));
    }
    private static ShapeMask WarmMask(int w,int h)=>new(
        Enumerable.Range(0,w*h).Select(j=>new Cell(j%w,j/w)));
    private static LayoutItem WarmItem(string stable,string id,string cat,int x,int y,ShapeMask mask)
        =>WarmItem(stable,id,cat,x,y,new[]{new Orientation(0,mask,mask.Width>mask.Height)});
    private static LayoutItem WarmItem(string stable,string id,string cat,int x,int y,Orientation[] poses)=>new()
    {
        StableId=stable,ItemId=id,PrimaryCategory=cat,Categories=new[]{cat},OriginalX=x,OriginalY=y,
        OriginalMask=poses[0].Mask,OriginalOrientation=0,Orientations=poses
    };
    private static LayoutProblem WarmBoard(int w,int h,params LayoutItem[] items)
    {
        var cells=new bool[w,h];
        for(int y=0;y<h;y++)for(int x=0;x<w;x++)cells[x,y]=true;
        return new(){Width=w,Height=h,Usable=cells,Items=items,CategoryOrder=new Dictionary<string,int>(StringComparer.Ordinal)
            {["FIREARM"]=0,["CONTAINER"]=1,["MATERIAL"]=2,["~unknown"]=3}};
    }
}

