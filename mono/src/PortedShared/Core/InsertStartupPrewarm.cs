namespace SmartInventoryArrange.Core;

// Detached synthetic inputs only: no inventory, UI or original game types.
internal static class InsertStartupPrewarm
{
    internal static void Run(CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        _=global::SmartInventoryArrange.NamedTabCatalog.Default;
        WarmCrossPage(cancellation);
        BatchRouting.ExperimentalRoutingScratch.Warm();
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
            var rows=residents.Select(i=>(i,new Placement(i.StableId,i.OriginalX,i.OriginalY,0,i.OriginalMask!,i.PrimaryCategory,
                i.Orientations[0].Rotated))).ToList();
            var (model,before)=LightInsertModel.Build(w,h,cells,rows,new List<Placement>());
            var work=new InsertWork(100);
            _=InsertPlanner.Plan(model,before,new[]{add},()=>cancellation.IsCancellationRequested,128,null,pass,work.For(model,1));
        }
        Run(4,2,new[]{Item("warm-bar-1","warm-bar",bar,1,0),Item("warm-bar-2","warm-bar",bar,1,1)},
            Item("warm-box","warm-box",Box(2)),InsertPlanner.Pass.LocalOnly);
        Run(4,4,new[]{Item("warm-dot-1","warm-dot",dot,1,1),Item("warm-dot-2","warm-dot",dot,1,2),
            Item("warm-dot-3","warm-dot",dot,2,1),Item("warm-dot-4","warm-dot",dot,2,2)},
            Item("warm-large","warm-large",Box(3)),InsertPlanner.Pass.GlobalOnly);
    }
    private static void WarmCrossPage(CancellationToken cancellation)
    {
        cancellation.ThrowIfCancellationRequested();
        var board=new BatchRouting.CrossPageBoard();
        var ten=new bool[5,2];
        for(int y=0;y<2;y++)for(int x=0;x<5;x++)ten[x,y]=true;
        var dot=new ShapeMask(new[]{new Cell(0,0)});
        var pair=new ShapeMask(new[]{new Cell(0,0),new Cell(1,0)});
        if(!board.Reset(2,2,1,0)||!board.AddPage(0,ten)||!board.AddPage(1,ten)||
            !board.AddItem(0,0,1,dot,0,0)||!board.AddItem(1,1,2,dot,4,1)||!board.AddItem(2,-1,1,pair,0,0)||
            !board.TryRelief(0,0,1,0,0,0,dot,pair,0,0,false,true,1,out _)||
            !board.TryConsolidate(0,0,1,1,4,1,0,dot,false,true,true,true,1,2,1,2,out _))
            throw new InvalidOperationException("Synthetic cross-page warmup failed.");
        if(!board.Reset(2,0,1,0)||!board.AddPage(0,ten)||!board.AddPage(1,ten)||
            !board.AddItem(0,-1,1,pair,0,0)||!board.TryOpenEmpty(0,1,pair,0,true,true,false,2,out _))
            throw new InvalidOperationException("Synthetic empty-page warmup failed.");
    }
}
