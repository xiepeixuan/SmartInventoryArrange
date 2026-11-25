namespace SmartInventoryArrange.Core;

// Detached synthetic inputs only: no inventory, UI or original game types.
internal static class InsertStartupPrewarm
{
    internal static void Run(CancellationToken cancellation)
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
}
