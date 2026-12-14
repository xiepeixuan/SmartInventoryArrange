namespace SmartInventoryArrange.Core.BatchRouting;

// Pure slices of the frozen dc8bf35 planner. A geometry witness is not a
// native admission receipt and must never be applied on its own.
internal enum CrossPageKind { Relief, Consolidate, OpenEmpty }
internal readonly record struct CrossPageMove(int Item,int From,int To,int X,int Y,int Turn,int Receiver,int Units);
internal readonly record struct CrossPageScore(int Both,int Title,int Same,int Category,int Exact,int Similarity,
    int Empty,int Join,int LowSame,int Fallback,int Native):IComparable<CrossPageScore>
{
    private int Product { get; init; }
    public int CompareTo(CrossPageScore other)=>(Product,Both,Same,Title,Category,Exact,Similarity,Empty,Join,LowSame,Fallback,Native)
        .CompareTo((other.Product,other.Both,other.Same,other.Title,other.Category,other.Exact,other.Similarity,other.Empty,other.Join,other.LowSame,other.Fallback,other.Native));
    internal bool PrimaryImproves(CrossPageScore old)=>(Product,Both,Same,Title,Category,Exact,Similarity)
        .CompareTo((old.Product,old.Both,old.Same,old.Title,old.Category,old.Exact,old.Similarity))>0;
    internal CrossPageScore Add(TabFit fit,int count,int priority)=>this with
    {
        Product=Product+(fit.NameStrength==2?count:0),
        Both=Both+(fit.Layer=='B'?count:0),Title=Title+(fit.Layer=='T'?count:0),Same=Same+(fit.Layer=='S'?count:0),
        Category=Category+(fit.Layer=='C'?count:0),Empty=Empty+(fit.Layer=='E'?count:0),
        LowSame=LowSame+(fit.Layer=='s'?count:0),Fallback=Fallback+(fit.Layer=='F'?count:0),Native=Native-count*priority,
        Exact=Exact+count*fit.NameStrength,Similarity=Similarity+count*fit.SimilarityOrder
    };
}

internal sealed class CrossPageBoard
{
    internal const int MaxPages=12,MaxObjects=420,MaxRequests=24,MaxCells=7200,MaxTrials=24;
    internal const long DragCap=2_000_000_000L,CrossCap=600_000_000L;
    private readonly int[] _board=new int[MaxCells],_width=new int[MaxPages],_height=new int[MaxPages],
        _offset=new int[MaxPages],_usable=new int[MaxPages],_count=new int[MaxObjects];
    private int _pages,_objects,_cells,_trials;
    private long _limit;
    internal bool Exhausted {get;private set;}
    internal bool CanTry=>!Exhausted&&_trials<MaxTrials;
    internal long Used {get;private set;}
    internal bool Reset(int pages,int residents,int requests,long spent)
    {
        Used=0;Exhausted=false;_pages=_objects=_cells=_trials=0;
        if(pages is <2 or >MaxPages||requests is <1 or >MaxRequests||
            residents<0||residents>MaxObjects-requests||spent<0||spent>=DragCap)return false;
        _pages=pages;_objects=residents+requests;_limit=Math.Min(CrossCap,DragCap-spent);
        return true;
    }
    internal bool AddPage(int page,bool[,] usable)
    {
        int width=usable.GetLength(0),height=usable.GetLength(1);
        long cells=(long)width*height;
        if((uint)page>=(uint)_pages||cells<=0||cells>MaxCells-_cells||
            !Pay(350_000+950L*cells))return false;
        _width[page]=width;_height[page]=height;_offset[page]=_cells;_usable[page]=0;
        for(int y=0;y<height;y++)for(int x=0;x<width;x++)
        {
            bool has=usable[x,y];
            _board[_cells+y*width+x]=has?0:-1;
            if(has)_usable[page]++;
        }
        _cells+=(int)cells;
        return true;
    }
    internal bool AddItem(int actor,int page,int units,ShapeMask mask,int x,int y)
    {
        if((uint)actor>=(uint)_objects||units<=0||!Pay(12_500+450L*mask.Area))return false;
        _count[actor]=units;
        return page<0||Paint(page,mask,x,y,actor+1,0);
    }
    internal bool Capped(ulong scope,int weighted,int ink)
    {
        if(weighted>3||ink<0||weighted<0||scope==0||scope>>_pages!=0)return false;
        int involved=0,min=int.MaxValue;
        for(int p=0;p<_pages;p++)if((scope&(1UL<<p))!=0)
        {
            if(++involved>3)return false;
            min=Math.Min(min,_usable[p]);
        }
        return ink*100L<=15L*min;
    }
    internal static bool TrustedTitle(int matching,int residents)=>residents>0&&matching*10L>=residents*3L;
    internal static bool CraftingEquivalent(int reachableInstances,bool comparedAll,bool stateEquivalent)
        =>comparedAll&&(reachableInstances==1||reachableInstances>1&&stateEquivalent);
    internal int Count(int actor)=>_count[actor];
    internal bool Charge(long work)=>Pay(work);
    internal bool TryTrial()=>StartTrial();
    internal bool Fit(int page,ShapeMask mask,out int x,out int y)=>Find(page,mask,out x,out y);
    internal bool Put(int page,ShapeMask mask,int x,int y,int actor)=>Paint(page,mask,x,y,actor+1,0);
    internal bool Lift(int page,ShapeMask mask,int x,int y,int actor)=>Paint(page,mask,x,y,0,actor+1);
    internal int Area(int page)=>_usable[page];

    internal int Obstacles(int page,ShapeMask mask,int x,int y,Span<int> blockers)
    {
        if(!Pay(4_400L+450L*mask.Area))return -1;
        int count=0;
        var cells=mask.Cells;
        for(int k=0;k<cells.Count;k++)
        {
            var c=cells[k];
            int dx=x+c.X,dy=y+c.Y;
            if((uint)dx>=(uint)_width[page]||(uint)dy>=(uint)_height[page])return -1;
            int occupant=_board[_offset[page]+dy*_width[page]+dx];
            if(occupant<0)return -1;
            if(occupant==0)continue;
            int actor=occupant-1;
            bool duplicate=false;
            for(int i=0;i<count;i++)duplicate|=blockers[i]==actor;
            if(duplicate)continue;
            if(count==blockers.Length)return -1;
            blockers[count++]=actor;
        }
        return count;
    }
    private bool Pay(long charge)
    {
        if(charge>_limit-Used){Exhausted=true;return false;}
        Used+=charge;return true;
    }
    private bool Paint(int page,ShapeMask shape,int x,int y,int value,int expected,bool write=true)
    {
        if((uint)page>=(uint)_pages)return false;
        var cells=shape.Cells;
        for(int i=0;i<cells.Count;i++)
        {
            var c=cells[i];
            int dx=x+c.X,dy=y+c.Y;
            if((uint)dx>=(uint)_width[page]||(uint)dy>=(uint)_height[page]||
                _board[_offset[page]+dy*_width[page]+dx]!=expected)return false;
        }
        if(write)
            for(int i=0;i<cells.Count;i++)
            {
                var c=cells[i];
                _board[_offset[page]+(y+c.Y)*_width[page]+x+c.X]=value;
            }
        return true;
    }
    private bool Find(int page,ShapeMask mask,out int x,out int y)
    {
        x=y=0;if((uint)page>=(uint)_pages)return false;
        for(y=0;y+mask.Height<=_height[page];y++)for(x=0;x+mask.Width<=_width[page];x++)
        {
            if(!Pay(1_600+220L*mask.Area))return false;
            if(Paint(page,mask,x,y,0,0,false))return true;
        }
        return false;
    }
    internal bool TryRelief(int actor,int from,int to,int x,int y,int turn,ShapeMask moving,
        ShapeMask incoming,int incomingX,int incomingY,bool locked,bool improves,int weight,out CrossPageMove move)
    {
        move=default;
        if(from==to||(uint)actor>=(uint)_objects||locked||!improves||(uint)from>=(uint)_pages||(uint)to>=(uint)_pages||
            !Capped((1UL<<from)|(1UL<<to),weight,moving.Area)||!StartTrial()||
            !Pay(42_000+2_900L*_objects*(_pages+1)))return false;
        if(!Paint(from,moving,x,y,0,actor+1))return false;
        try
        {
            if(!Paint(from,incoming,incomingX,incomingY,0,0,false)||!Find(to,moving,out var a,out var b))return false;
            move=new(actor,from,to,a,b,turn,-1,_count[actor]);
            return true;
        }
        finally
        {
            if(!Paint(from,moving,x,y,actor+1,0))throw new InvalidOperationException("Invalid detached relief restore.");
        }
    }
    internal bool TryConsolidate(int actor,int from,int to,int receiver,int receiverX,int receiverY,int turn,ShapeMask donor,
        bool protectedEndpoint,bool compatible,bool noWorseDestination,bool sourceItemRequested,int weighted,int observedPairCapacity,
        long originalSourceUnits,long originalDestinationUnits,out CrossPageMove move)
    {
        move=default;
        if((uint)actor>=(uint)_objects||(uint)receiver>=(uint)_objects||actor==receiver||
            protectedEndpoint||!compatible||!noWorseDestination||!sourceItemRequested||from==to||
            (uint)from>=(uint)_pages||(uint)to>=(uint)_pages||_count[actor]<=0||_count[receiver]<=0||
            _count[actor]>observedPairCapacity||originalDestinationUnits<=originalSourceUnits||
            !Capped((1UL<<from)|(1UL<<to),weighted,donor.Area)||!StartTrial()||!Pay(45_000+7_200L*_objects))
            return false;
        move=new(actor,from,to,receiverX,receiverY,turn,receiver,_count[actor]);
        return true;
    }
    internal bool TryOpenEmpty(int incoming,int page,ShapeMask mask,int turn,bool defaultName,bool empty,
        bool categoryAlreadyExists,int placedCategoryInk,out CrossPageMove placement)
    {
        placement=default;
        if((uint)incoming>=(uint)_objects||(uint)page>=(uint)_pages||!defaultName||!empty||categoryAlreadyExists||
            placedCategoryInk*5L<_usable[page]||!StartTrial()||!Pay(14_000+900L*_objects)||
            !Find(page,mask,out int x,out int y))return false;
        placement=new(incoming,-1,page,x,y,turn,-1,_count[incoming]);
        return true;
    }
    private bool StartTrial()
    {
        if(_trials>=MaxTrials)return false;
        _trials++;
        return true;
    }
}
