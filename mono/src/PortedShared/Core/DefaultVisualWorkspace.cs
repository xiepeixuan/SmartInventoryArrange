namespace SmartInventoryArrange.Core;

public sealed partial class Native34Solver
{
    private DefaultVisualWorkspace? _defaultVisualWorkspace;
    private sealed class DefaultVisualGroup
    {
        internal readonly string Type;
        internal readonly List<Placement> Members=new();
        internal readonly List<Placement>?[] RowBuffers;
        internal readonly List<int> RowYs=new();
        internal ShapeMask Mask=null!;
        internal bool SameMask,HasGun,TallSolid;
        internal int Left,Right,Top,Bottom,PerRow;
        internal bool Rectangle=>SameMask&&Mask.Area==Mask.Width*Mask.Height;
        internal DefaultVisualGroup(string type,int height){Type=type;RowBuffers=new List<Placement>?[height];Clear();}
        internal void Clear()
        {
            Members.Clear();foreach(int y in RowYs)RowBuffers[y]!.Clear();RowYs.Clear();
            SameMask=TallSolid=true;HasGun=false;Left=Top=int.MaxValue;Right=Bottom=PerRow=0;
        }
        internal void Add(Placement q,bool gun)
        {
            if(Members.Count==0)Mask=q.Mask;
            SameMask&=q.Mask.Signature==Mask.Signature;HasGun|=gun;
            TallSolid&=q.Mask.Area>=6&&q.Mask.Height>=3&&q.Mask.Area==q.Mask.Width*q.Mask.Height;
            Members.Add(q);Left=Math.Min(Left,q.X);Right=Math.Max(Right,q.X+q.Mask.Width);Top=Math.Min(Top,q.Y);Bottom=Math.Max(Bottom,q.Y+q.Mask.Height);
            var row=RowBuffers[q.Y]??=new();if(row.Count==0)RowYs.Add(q.Y);
            // Stable insertion equals OrderBy(X), including equal-X ties.
            int at=row.Count;while(at>0&&row[at-1].X>q.X)at--;row.Insert(at,q);
            PerRow=Math.Max(PerRow,row.Count);
        }
    }
    private sealed class DefaultVisualWorkspace
    {
        private readonly Native34Solver _solver;
        private readonly Dictionary<string,(DefaultVisualGroup Group,bool Gun)> _items=new(StringComparer.Ordinal);
        private readonly int[] _cross,_area,_prefix,_mixedRows;
        private Placement[]? _prepared;
        private int _bottom;
        internal readonly List<DefaultVisualGroup> Groups=new();
        internal DefaultVisualWorkspace(Native34Solver solver)
        {
            _solver=solver;int height=solver._p.Height;_cross=new int[height+1];_area=new int[height];_prefix=new int[height+1];_mixedRows=new int[height];
            var groups=new Dictionary<string,DefaultVisualGroup>(StringComparer.Ordinal);
            foreach(var item in solver._p.Items)
            {
                string type=Type(item);if(!groups.TryGetValue(type,out var group))groups.Add(type,group=new(type,height));
                _items.Add(item.StableId,(group,item.Categories.Contains("FIREARM",StringComparer.Ordinal)));
            }
        }
        internal void Prepare(Placement[] q)
        {
            if(ReferenceEquals(_prepared,q))return;_prepared=q;
            foreach(var group in Groups)group.Clear();Groups.Clear();_bottom=0;
            Array.Clear(_cross,0,_cross.Length);Array.Clear(_area,0,_area.Length);
            foreach(var item in q)
            {
                var info=_items[item.StableId];if(info.Group.Members.Count==0)Groups.Add(info.Group);info.Group.Add(item,info.Gun);
                _bottom=Math.Max(_bottom,item.Y+item.Mask.Height);_cross[item.Y+1]++;_cross[item.Y+item.Mask.Height]--;
                _area[item.Y]=checked(_area[item.Y]+item.Mask.Area);
            }
            foreach(var group in Groups)group.RowYs.Sort();
            _prefix[0]=0;for(int y=0;y<_area.Length;y++)_prefix[y+1]=checked(_prefix[y]+_area[y]);
        }
        internal double UniformMixDebt()
        {
            var shape=_prepared![0].Mask;
            if(shape.Area!=shape.Width*shape.Height)return 0;
            foreach(var group in Groups)if(!group.SameMask||group.Mask.Signature!=shape.Signature)return 0;
            int per=_solver._p.Width/shape.Width,needed=0;
            foreach(var group in Groups)
            {
                // Match the original unchecked per-group expression, then
                // Enumerable.Sum's checked accumulation, even at integer edges.
                int rows=(group.Members.Count+per-1)/per*shape.Height;needed=checked(needed+rows);
            }
            if(needed>_solver._p.Height)return 0;
            Array.Clear(_mixedRows,0,_mixedRows.Length);
            foreach(var group in Groups)foreach(int y in group.RowYs)_mixedRows[y]++;
            int mixed=0;foreach(int count in _mixedRows)mixed=checked(mixed+Math.Max(0,count-1));
            return 5.0*mixed;
        }
        internal bool SidePocket(DefaultVisualGroup group)
        {
            if(group.Mask.Area>2||!group.Rectangle)return false;
            foreach(var other in Groups)
            {
                if(other==group||other.Members.Count<=1||!other.TallSolid)continue;
                if(other.Top<=group.Top&&other.Bottom>=group.Bottom&&(other.Right<=group.Left||other.Left>=group.Right))return true;
            }
            return false;
        }
        internal bool CrossesOtherBand(DefaultVisualGroup group)
        {
            foreach(var other in Groups)
            {
                if(other==group||other.Members.Count<=1)continue;
                foreach(var item in other.Members)if(item.Y<group.Top&&item.Y+item.Mask.Height>group.Top)return true;
            }
            return false;
        }
        internal double AddDensityDebt(double debt)
        {
            if(_prepared!.Length==0||_solver._p.Fixed.Count!=0)return debt;
            int span=0,last=0,segment=0;double previous=0;
            for(int y=1;y<_bottom;y++)
            {
                span+=_cross[y];if(span!=0)continue;
                double density=(_prefix[y]-_prefix[last])/(double)(y-last);
                if(segment>0&&density>previous)debt+=4.0*(density-previous)/_solver._p.Width;
                previous=density;last=y;segment++;
            }
            double final=(_prefix[_bottom]-_prefix[last])/(double)(_bottom-last);
            if(segment>0&&final>previous)debt+=4.0*(final-previous)/_solver._p.Width;
            return debt;
        }
    }
}
