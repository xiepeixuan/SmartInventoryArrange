namespace SmartInventoryArrange.Core;

// Bounded partial packing. A directly blocking resident may recruit one helper
// if it has no landing, but every move retains the captured pose and mask.
internal sealed class LocalInsertPlanner
{
    internal const int ProbeLimit=4096;
    private readonly LayoutProblem _board;
    private readonly Placement[] _residents;
    private readonly LayoutItem[] _incoming;
    private readonly int[] _requestOrder;
    private readonly Func<bool> _cancelled;
    private readonly InsertWork.Page? _work;
    private readonly Cell _drop;
    private readonly bool _exactDrop;
    private readonly int[,] _owner;
    private readonly bool[,] _reserved;
    private readonly bool[] _moving;
    private readonly bool _hasStaticBlocks;
    private readonly List<int> _blockers=new(2);
    private readonly Placement?[] _incomingPoses;
    private readonly Placement[] _residentPoses;
    private readonly Dictionary<(ShapeMask Mask,Cell Position),bool> _fixedFits=new();
    private Placement[]? _best;
    private bool[]? _bestSelection;
    private int _bestCount,_bestMoves,_bestDistance;
    private int _maxMoves,_cap,_upperCount;
    internal int Probes {get;private set;}
    internal int Moves=>_bestMoves;
    internal bool BudgetLimited {get;private set;}

    internal LocalInsertPlanner(LayoutProblem board,IReadOnlyList<Placement> originals,IReadOnlyList<LayoutItem> incoming,Cell? drop,Func<bool> cancelled,bool exactDrop=false,InsertWork.Page? work=null)
    {
        _board=board;_residents=originals.ToArray();_residentPoses=originals.ToArray();_cancelled=cancelled;_work=work;
        var point=drop??new(0,0);
        _exactDrop=exactDrop;
        _drop=exactDrop?point:new(Math.Max(0,Math.Min(board.Width-1,point.X)),Math.Max(0,Math.Min(board.Height-1,point.Y)));
        _owner=new int[board.Width,board.Height];_reserved=new bool[board.Width,board.Height];_moving=new bool[_residents.Length];
        bool hasHoles=false;
        for(int y=0;y<board.Height;y++)for(int x=0;x<board.Width;x++)
        {
            bool usable=board.Usable[x,y];_owner[x,y]=usable?-1:-2;hasHoles|=!usable;
        }
        _hasStaticBlocks=hasHoles||board.Fixed.Count!=0;
        foreach(var p in board.Fixed)Occupy(p,-2);
        for(int i=0;i<_residents.Length;i++)Occupy(_residents[i],i);
        _cap=ProbeLimit/8;
        var ordered=incoming.Select((item,rank)=>(item,rank,slots:incoming.Count>1?CountSlots(item):0))
            .OrderBy(x=>x.slots).ThenByDescending(x=>x.item.Area).ThenBy(x=>x.rank).ToArray();
        _incoming=ordered.Select(x=>x.item).ToArray();
        _requestOrder=new int[ordered.Length];
        for(int i=0;i<ordered.Length;i++)_requestOrder[ordered[i].rank]=i;
        _incomingPoses=new Placement?[_incoming.Length];
    }
    private void Occupy(Placement p,int owner)
    {foreach(var c in p.Mask.RawCells)_owner[p.X+c.X,p.Y+c.Y]=owner;}

    private int CountSlots(LayoutItem item)
    {
        // Eight is enough to distinguish scarce positions from common ones.
        // An incomplete measurement must not masquerade as a zero domain.
        int count=0;
        foreach(var pos in Nearest(_drop,_board.Width,_board.Height))
        foreach(var o in item.Orientations)
        {
            if(!Probe(o.Mask.Area))return int.MaxValue;
            if(!FitsFixed(o.Mask,pos))continue;
            bool free=true;
            foreach(var c in o.Mask.RawCells)if(_owner[pos.X+c.X,pos.Y+c.Y]>=0){free=false;break;}
            if(free&&++count==8)return count;
        }
        return count;
    }

    internal Placement[]? Find(IReadOnlyList<Placement> directPrefix,int upperCount)
    {
        _upperCount=upperCount;
        if(directPrefix.Count>_residents.Length)
        {
            _best=directPrefix.ToArray();_bestCount=_best.Length-_residents.Length;
            var ids=new HashSet<string>(_best.Skip(_residents.Length).Select(p=>p.StableId),StringComparer.Ordinal);
            _bestSelection=_incoming.Select(i=>ids.Contains(i.StableId)).ToArray();
        }
        for(_maxMoves=_incoming.Length>1?0:1;_maxMoves<=2;_maxMoves++)
        {
            if(_bestCount>=_upperCount)break;
            if(_maxMoves>0&&_residents.Length==0)break;
            _cap=_maxMoves switch{0=>ProbeLimit/4,1=>ProbeLimit/2,_=>ProbeLimit};
            if(PlaceIncoming(0,0))break;
            BudgetLimited|=Probes>=_cap;
        }
        return _best;
    }
    private bool Probe(int area)
    {
        if(Probes>=_cap||_work?.Try(InsertWork.Stage.LocalProbe,area)==false)return false;
        if((Probes++&31)==0&&_cancelled())throw new OperationCanceledException("Insertion request superseded or cancelled.");
        return true;
    }
    private bool FitsFixed(ShapeMask mask,Cell pos)
    {
        if(pos.X<0||pos.Y<0||pos.X+mask.Width>_board.Width||pos.Y+mask.Height>_board.Height)return false;
        if(!_hasStaticBlocks)return true;
        var key=(mask,pos);
        if(_fixedFits.TryGetValue(key,out bool cached))return cached;
        bool fits=true;
        foreach(var c in mask.RawCells)if(_owner[pos.X+c.X,pos.Y+c.Y]==-2){fits=false;break;}
        _fixedFits.Add(key,fits);
        return fits;
    }
    private bool PlaceIncoming(int index,int accepted)
    {
        if(accepted+_incoming.Length-index<_bestCount)return false;
        if(_blockers.Count==0&&accepted>_bestCount)Record(accepted);
        if(index==_incoming.Length||accepted==_upperCount)
        {
            if(_blockers.Count>0&&accepted>=_bestCount)Relocate(0,accepted);
            else if(_blockers.Count==0&&accepted>=_bestCount&&accepted>0)Record(accepted);
            return _bestCount==_upperCount;
        }
        if(Probes>=_cap)return false;
        var item=_incoming[index];
        foreach(var pos in _exactDrop?new[]{_drop}:Nearest(_drop,_board.Width,_board.Height))
        foreach(var o in item.Orientations)
        {
            if(!Probe(o.Mask.Area))return false;
            if(!FitsFixed(o.Mask,pos))continue;
            int prior=_blockers.Count;
            bool fits=true;
            foreach(var c in o.Mask.RawCells)
            {
                int x=pos.X+c.X,y=pos.Y+c.Y,owner=_owner[x,y];
                if(_reserved[x,y]){fits=false;break;}
                if(owner<0||_moving[owner])continue;
                if(_blockers.Count==_maxMoves){fits=false;break;}
                _moving[owner]=true;_blockers.Add(owner);
            }
            if(fits)
            {
                _incomingPoses[index]=new(item.StableId,pos.X,pos.Y,o.GameOrientation,o.Mask,item.PrimaryCategory,o.Rotated);
                Reserve(o.Mask,pos,true);
                bool full=PlaceIncoming(index+1,accepted+1);
                Reserve(o.Mask,pos,false);
                _incomingPoses[index]=null;
                if(full)return true;
            }
            while(_blockers.Count>prior)
            {
                int last=_blockers.Count-1;
                _moving[_blockers[last]]=false;_blockers.RemoveAt(last);
            }
        }
        return PlaceIncoming(index+1,accepted);
    }
    private void Record(int accepted)
    {
        int moves=_blockers.Count,distance=0;
        foreach(int i in _blockers)distance+=Math.Abs(_residents[i].X-_residentPoses[i].X)+Math.Abs(_residents[i].Y-_residentPoses[i].Y);
        if(accepted<_bestCount||(accepted==_bestCount&&(moves>_bestMoves||(moves==_bestMoves&&distance>_bestDistance))))return;
        if(accepted==_bestCount&&moves==_bestMoves&&distance==_bestDistance)
        {
            if(_bestSelection==null)return;
            int first=Array.FindIndex(_requestOrder,i=>(_incomingPoses[i]!=null)!=_bestSelection[i]);
            if(first<0||_incomingPoses[_requestOrder[first]]==null)return;
        }
        _bestCount=accepted;_bestMoves=moves;_bestDistance=distance;
        _bestSelection=_incomingPoses.Select(p=>p!=null).ToArray();
        _best=_residentPoses.Concat(_incomingPoses.OfType<Placement>()).ToArray();
    }
    private bool Relocate(int index,int accepted)
    {
        if(index==_blockers.Count){Record(accepted);return true;}
        int blocker=_blockers[index];var original=_residents[blocker];
        var positions=Nearest(new(original.X,original.Y),_board.Width-original.Mask.Width+1,_board.Height-original.Mask.Height+1);
        bool landed=false;
        foreach(var pos in positions)
        {
            if(!Probe(original.Mask.Area))return false;
            if(BlockerAt(pos)!=-1)continue;
            landed=true;
            if(TryLanding(pos))return true;
        }
        if(landed||index!=0||_blockers.Count!=1||_maxMoves!=2)return false;
        foreach(var pos in positions)
        {
            if(!Probe(original.Mask.Area))return false;
            int helper=BlockerAt(pos);
            if(helper<0)continue;
            _moving[helper]=true;_blockers.Add(helper);
            bool found=TryLanding(pos);
            _blockers.RemoveAt(1);_moving[helper]=false;
            if(found)return true;
        }
        return false;

        int BlockerAt(Cell pos)
        {
            if(!FitsFixed(original.Mask,pos))return -2;
            int other=-1;
            foreach(var c in original.Mask.RawCells)
            {
                int x=pos.X+c.X,y=pos.Y+c.Y,owner=_owner[x,y];
                if(_reserved[x,y])return -2;
                if(owner<0||_moving[owner])continue;
                if(other>=0&&other!=owner)return -2;
                other=owner;
            }
            return other;
        }
        bool TryLanding(Cell pos)
        {
            Reserve(original.Mask,pos,true);
            _residentPoses[blocker]=original with{X=pos.X,Y=pos.Y};
            bool found=Relocate(index+1,accepted);
            _residentPoses[blocker]=original;
            Reserve(original.Mask,pos,false);
            return found;
        }
    }
    private void Reserve(ShapeMask mask,Cell pos,bool value)
    {foreach(var c in mask.RawCells)_reserved[pos.X+c.X,pos.Y+c.Y]=value;}

    private static IEnumerable<Cell> Nearest(Cell origin,int width,int height)
    {
        for(int d=0;d<=width+height-2;d++)
        for(int y=Math.Max(0,origin.Y-d);y<=Math.Min(height-1,origin.Y+d);y++)
        {
            int dx=d-Math.Abs(y-origin.Y),left=origin.X-dx,right=origin.X+dx;
            if(left>=0&&left<width)yield return new(left,y);
            if(dx!=0&&right>=0&&right<width)yield return new(right,y);
        }
    }
}
