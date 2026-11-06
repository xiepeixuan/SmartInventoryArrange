namespace SmartInventoryArrange.Core;

public sealed partial class Native34Solver
{
    private RankGroupingWorkspace? _rankGroups;
    private class RankGroup
    {
        internal readonly List<Placement> Items=new();
        internal int Area,Left,Right,Top,Bottom;
        internal RankGroup(){Clear();}
        internal void Clear(){Items.Clear();Area=0;Left=Top=int.MaxValue;Right=Bottom=int.MinValue;}
        internal void Add(Placement q)
        {
            Items.Add(q);Area=checked(Area+q.Mask.Area);
            Left=Math.Min(Left,q.X);Right=Math.Max(Right,q.X+q.Mask.Width);Top=Math.Min(Top,q.Y);Bottom=Math.Max(Bottom,q.Y+q.Mask.Height);
        }
    }
    private sealed class RankTypeGroup : RankGroup
    {
        internal sealed class Row
        {
            internal readonly int Y;internal int Count,Bottom;
            internal Row(int y){Y=y;}
        }
        private readonly Dictionary<int,Row> _rows=new();
        private readonly Dictionary<int,List<(Placement Q,int Order)>> _columns=new();
        internal readonly List<Row> Rows=new();
        internal readonly List<List<(Placement Q,int Order)>> Columns=new();
        internal int Landscape,Portrait,Square;
        internal void Reset()
        {
            Clear();foreach(var row in Rows)row.Count=0;Rows.Clear();
            foreach(var column in Columns)column.Clear();Columns.Clear();Landscape=Portrait=Square=0;
        }
        internal void Add(Placement q,int order)
        {
            base.Add(q);
            if(q.Mask.Width>q.Mask.Height)Landscape++;else if(q.Mask.Width<q.Mask.Height)Portrait++;else Square++;
            if(!_rows.TryGetValue(q.Y,out var row))_rows.Add(q.Y,row=new(q.Y));
            if(row.Count++==0){row.Bottom=q.Y+q.Mask.Height;Rows.Add(row);}else row.Bottom=Math.Max(row.Bottom,q.Y+q.Mask.Height);
            if(q.Mask.Area<4&&q.Category!="MODULE")return;
            if(!_columns.TryGetValue(q.X,out var column))_columns.Add(q.X,column=new());
            if(column.Count==0)Columns.Add(column);column.Add((q,order));
        }
    }
    private sealed class RankGroupingWorkspace
    {
        private readonly Native34Solver _solver;
        private readonly Dictionary<string,(RankTypeGroup Group,bool Anchor)> _items=new(StringComparer.Ordinal);
        private readonly Dictionary<string,RankGroup> _categories=new(StringComparer.Ordinal);
        private RankGroup? _nullCategory;
        private readonly Dictionary<(int Y,int Width),List<Placement>> _seams=new();
        private readonly List<List<Placement>> _activeSeams=new();
        private readonly List<Placement> _eligible=new();
        private static readonly IComparer<RankTypeGroup.Row> RowOrder=Comparer<RankTypeGroup.Row>.Create(static (a,b)=>a.Y.CompareTo(b.Y));
        private static readonly IComparer<(Placement Q,int Order)> ColumnOrder=Comparer<(Placement Q,int Order)>.Create(static (a,b)=>{
            int c=a.Q.Y.CompareTo(b.Q.Y);if(c!=0)return c;c=StringComparer.Ordinal.Compare(a.Q.StableId,b.Q.StableId);return c!=0?c:a.Order.CompareTo(b.Order);
        });
        internal Placement[] All=Array.Empty<Placement>();
        internal readonly List<RankTypeGroup> Types=new();
        internal readonly List<RankGroup> Categories=new();
        internal int ExtraRows,Wraps,ColumnBreaks,Seams,Uniform,Landscape,TotalArea,AnchorArea;
        internal double Compactness,TotalPriority,AnchorPriority;

        internal RankGroupingWorkspace(Native34Solver solver)
        {
            _solver=solver;var types=new Dictionary<string,RankTypeGroup>(StringComparer.Ordinal);
            foreach(var item in solver._p.Items)
            {
                string type=Type(item);if(!types.TryGetValue(type,out var group))types.Add(type,group=new());
                _items.Add(item.StableId,(group,item.VisualPriority<100));
            }
            foreach(var item in solver._p.Fixed)
            {
                string type=solver.Type(item);if(!types.TryGetValue(type,out var group))types.Add(type,group=new());
                _items.Add(item.StableId,(group,false));
            }
        }
        private void Add(Placement q,bool moving,int at)
        {
            All[at]=q;var info=_items[q.StableId];
            if(info.Group.Items.Count==0)Types.Add(info.Group);info.Group.Add(q,at);
            RankGroup category;
            if(q.Category==null)category=_nullCategory??=new();
            else if(!_categories.TryGetValue(q.Category,out category!))_categories.Add(q.Category,category=new());
            if(category.Items.Count==0)Categories.Add(category);category.Add(q);
            TotalArea=checked(TotalArea+q.Mask.Area);TotalPriority+=(double)q.Mask.Area*(q.Y*_solver._p.Width+q.X);
            if(q.Mask.Width>q.Mask.Height)Landscape++;
            if(moving&&info.Anchor){AnchorArea=checked(AnchorArea+q.Mask.Area);AnchorPriority+=(double)q.Mask.Area*(q.Y*_solver._p.Width+q.X);}
            if(q.Mask.Area<4&&q.Category!="MODULE")return;
            _eligible.Add(q);var key=(q.Y,q.Mask.Width);
            if(!_seams.TryGetValue(key,out var row))_seams.Add(key,row=new());
            if(row.Count==0)_activeSeams.Add(row);row.Add(q);
        }
        internal void Prepare(IReadOnlyList<Placement> movable)
        {
            foreach(var type in Types)type.Reset();Types.Clear();
            foreach(var category in Categories)category.Clear();Categories.Clear();
            foreach(var row in _activeSeams)row.Clear();_activeSeams.Clear();_eligible.Clear();
            ExtraRows=Wraps=ColumnBreaks=Seams=Uniform=Landscape=TotalArea=AnchorArea=0;Compactness=TotalPriority=AnchorPriority=0;
            int fixedCount=_solver._p.Fixed.Count,count=fixedCount+movable.Count;
            if(All.Length!=count)All=new Placement[count];
            for(int i=0;i<fixedCount;i++)Add(_solver._p.Fixed[i],false,i);
            for(int i=0;i<movable.Count;i++)Add(movable[i],true,fixedCount+i);
            foreach(var type in Types)
            {
                type.Rows.Sort(RowOrder);
                if(type.Items.Count>1)ExtraRows+=type.Rows.Count-1;
                for(int i=1;i<type.Rows.Count;i++)if(type.Rows[i].Y!=type.Rows[i-1].Bottom)Wraps++;
                foreach(var column in type.Columns)
                {
                    column.Sort(ColumnOrder);
                    for(int i=1;i<column.Count;i++)
                    {
                        var a=column[i-1].Q;var b=column[i].Q;
                        ColumnBreaks+=(a.Mask.Width!=b.Mask.Width?1:0)+(b.Y!=a.Y+a.Mask.Height?1:0);
                    }
                }
                Uniform=checked(Uniform+Math.Max(type.Landscape,Math.Max(type.Portrait,type.Square)));
            }
            foreach(var a in _eligible)if(_seams.TryGetValue((a.Y+a.Mask.Height,a.Mask.Width),out var row))
            {
                int minimum=int.MaxValue;
                foreach(var b in row)if(Math.Max(a.X,b.X)<Math.Min(a.X+a.Mask.Width,b.X+b.Mask.Width))minimum=Math.Min(minimum,Math.Abs(a.X-b.X));
                if(minimum!=int.MaxValue)Seams+=minimum;
            }
            // Preserve first-appearance category order and every double
            // addition in Select(...).DefaultIfEmpty().Average().
            double sum=0;long categories=0;
            foreach(var category in Categories)
            {
                sum+=category.Area/(double)Math.Max(1,(category.Right-category.Left)*(category.Bottom-category.Top));categories++;
            }
            Compactness=categories==0?0:sum/categories;
        }
    }
}
