namespace SmartInventoryArrange.Core;

public sealed partial class Native34Solver
{
    private FastMetricWorkspace? _fastMetricWorkspace;
    private sealed class FastMetricShape
    {
        internal readonly HashSet<string> Masks=new(StringComparer.Ordinal);
        internal LayoutItem First=null!;
    }
    private sealed class FastMetricGroup
    {
        internal readonly string Name;
        internal readonly int Index;
        internal readonly List<Placement> Items;
        internal readonly HashSet<int> Rows=new();
        internal readonly Dictionary<string,FastMetricShape> Shapes=new(StringComparer.Ordinal);
        internal int Left,Top,Bottom,MaxArea,Area,Portrait,MinimumWidth;
        internal LayoutItem First=null!;
        internal FastMetricGroup(string name,int index,int capacity){Name=name;Index=index;Items=new(capacity);}
        internal void Clear()
        {
            Items.Clear();Rows.Clear();foreach(var shape in Shapes.Values)shape.Masks.Clear();
            Left=Top=int.MaxValue;Bottom=int.MinValue;MaxArea=Area=Portrait=0;
        }
    }
    private sealed record FastMetricItem(LayoutItem Doc,FastMetricGroup Group,FastMetricShape Shape,bool Anchor,bool InterlockAnchor,int MinimumWidth);
    private sealed class FastMetricCohort
    {
        internal readonly HashSet<int> Types=new(),Rows=new();
        internal bool Active;
    }
    private sealed class FastMetricWorkspace
    {
        private readonly Native34Solver _solver;
        private readonly FastMetricGroup[] _groups;
        private readonly Dictionary<string,FastMetricItem> _items=new(StringComparer.Ordinal);
        private readonly Dictionary<(string Category,string Mask),FastMetricCohort> _cohorts=new();
        private readonly List<FastMetricCohort> _activeCohorts=new();
        private readonly List<GroupMetric> _bands=new();
        private readonly Placement[] _all;
        private readonly int _fixedHeight;
        internal FastMetricWorkspace(Native34Solver solver)
        {
            _solver=solver;
            _groups=solver._p.Items.GroupBy(Type,StringComparer.Ordinal).OrderBy(g=>g.Key,StringComparer.Ordinal).Select((g,k)=>new FastMetricGroup(g.Key,k,g.Count())).ToArray();
            var byName=_groups.ToDictionary(g=>g.Name,StringComparer.Ordinal);
            foreach(var doc in solver._p.Items)
            {
                var group=byName[Type(doc)];string key=solver.ShapeKey(doc);
                if(!group.Shapes.TryGetValue(key,out var shape))group.Shapes.Add(key,shape=new());
                _items.Add(doc.StableId,new(doc,group,shape,solver.Anchor(doc),solver._interlockAnchors.Contains(doc.StableId),solver._minimumWidths[doc]));
            }
            _all=new Placement[solver._p.Fixed.Count+solver._p.Items.Count];
            for(int i=0;i<solver._p.Fixed.Count;i++)_all[i]=solver._p.Fixed[i];
            _fixedHeight=solver._obstacleVisualActive?0:solver._p.Fixed.Select(q=>q.Y+q.Mask.Height).DefaultIfEmpty().Max();
        }
        internal Metrics Measure(IReadOnlyList<Placement> movable)
        {
            foreach(var group in _groups)group.Clear();
            foreach(var cohort in _activeCohorts){cohort.Types.Clear();cohort.Rows.Clear();cohort.Active=false;}_activeCohorts.Clear();_bands.Clear();
            int landscape=0,anchorArea=0,anchorBottom=0,height=_fixedHeight;
            double anchorY=0,priority=0;
            for(int i=0;i<movable.Count;i++)
            {
                var q=movable[i];var info=_items[q.StableId];var group=info.Group;
                if(group.Items.Count==0){group.First=info.Doc;group.MinimumWidth=info.MinimumWidth;}
                group.Items.Add(q);group.Rows.Add(q.Y);
                group.Left=Math.Min(group.Left,q.X);group.Top=Math.Min(group.Top,q.Y);group.Bottom=Math.Max(group.Bottom,q.Y+q.Mask.Height);
                group.Area=checked(group.Area+q.Mask.Area);group.MaxArea=Math.Max(group.MaxArea,q.Mask.Area);
                if(q.Mask.Width<=q.Mask.Height)group.Portrait++;else landscape++;
                if(info.Shape.Masks.Count==0)info.Shape.First=info.Doc;info.Shape.Masks.Add(q.Mask.Signature);
                _all[_solver._p.Fixed.Count+i]=q;height=Math.Max(height,q.Y+q.Mask.Height);
                // Match the original input-order double additions exactly.
                priority+=(double)q.Mask.Area*(q.Y*_solver._p.Width+q.X);
                if(info.Anchor)
                {
                    anchorArea=checked(anchorArea+q.Mask.Area);anchorY+=(double)q.Mask.Area*q.Y;
                    if(info.InterlockAnchor)anchorBottom=Math.Max(anchorBottom,q.Y+q.Mask.Height);
                }
                if(q.Mask.Area>=4)
                {
                    var key=(q.Category,q.Mask.Signature);
                    if(!_cohorts.TryGetValue(key,out var cohort))_cohorts.Add(key,cohort=new());
                    if(!cohort.Active){cohort.Active=true;_activeCohorts.Add(cohort);}
                    cohort.Types.Add(group.Index);cohort.Rows.Add(q.Y);
                }
            }
            int regions=0,detached=0,extraRows=0,mixedTotal=0,portraitInterlock=0,leftTotal=0;
            double rowDebt=0;
            foreach(var group in _groups)
            {
                if(group.Items.Count==0)continue;
                var components=_solver._metrics.Components(group.Items);int mixed=0;
                foreach(var shape in group.Shapes.Values)if(shape.Masks.Count>0&&!_solver.Interlocking(shape.First))mixed+=Math.Max(0,shape.Masks.Count-1);
                bool interlock=group.Items.Count>1&&_solver.Interlocking(group.First);
                var band=new GroupMetric(group.Name,group.Items.Count,components.Count,group.Area-components.MaxArea,group.Rows.Count,mixed,group.Portrait,interlock,group.Left,group.Top,group.Bottom,group.MaxArea);
                _bands.Add(band);regions+=Math.Max(0,band.Regions-1);detached+=band.DetachedArea;extraRows+=Math.Max(0,band.Rows-1);mixedTotal+=band.Mixed;leftTotal+=band.Left;
                if(interlock)portraitInterlock+=band.Portrait;
                rowDebt+=Math.Max(0,band.Rows-(int)Math.Ceiling(band.Count*group.MinimumWidth/(double)_solver._p.Width))/(double)band.Count;
            }
            if(_solver._obstacleVisualActive)_solver._metrics.MeasureObstacleSpace(_solver._p,movable);
            else _solver._metrics.MeasureSpace(_solver._p,_all);
            int overlaps=0,inversions=0;
            for(int i=0;i<_bands.Count;i++)for(int j=i+1;j<_bands.Count;j++)
            {
                var a=_bands[i];var b=_bands[j];
                if(Math.Min(a.Bottom,b.Bottom)>Math.Max(a.Top,b.Top)&&(a.Top,a.Bottom)!=(b.Top,b.Bottom))overlaps++;
                if(a.ItemArea>b.ItemArea&&a.Top>b.Top||b.ItemArea>a.ItemArea&&b.Top>a.Top)inversions++;
            }
            int cohortRows=0;foreach(var cohort in _activeCohorts)if(cohort.Types.Count>1)cohortRows+=Math.Max(0,cohort.Rows.Count-1);
            int intrusion=0;
            for(int i=0;i<movable.Count;i++)
            {
                var q=movable[i];if(_items[q.StableId].Anchor)continue;
                foreach(var cell in q.Mask.RawCells)if(q.Y+cell.Y<anchorBottom)intrusion++;
            }
            return new(_bands.ToArray(),regions,detached,extraRows,mixedTotal,landscape,portraitInterlock,overlaps,leftTotal,inversions,_solver._metrics.MiddleCount,_solver._metrics.LargestMiddle,height,anchorY,anchorArea,priority,cohortRows,rowDebt,intrusion);
        }
    }
}
