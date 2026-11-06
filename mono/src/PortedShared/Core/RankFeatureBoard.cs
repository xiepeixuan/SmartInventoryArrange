namespace SmartInventoryArrange.Core;
public sealed partial class Native34Solver
{
    private RankFeatureBoard? _rankBoard;
    private sealed class RankFeatureBoard
    {
        internal readonly LayoutProblem Problem;
        private readonly int[] _owners,_member,_memberStamp,_parents,_stack,_heights,_histogram,_startMin,_startMax;
        private readonly bool[] _free,_seen;
        private readonly Dictionary<string,string> _types;
        private readonly Dictionary<string,int> _typeCodes;
        private readonly int[] _codes,_runCounts,_touched;
        internal int RowRunBreaks {get;private set;}
        internal int RowGaps {get;private set;}
        internal double UpperGaps {get;private set;}
        internal double Contour {get;private set;}
        private Placement[] _all=Array.Empty<Placement>();
        private int _stamp;
        internal int StartRowCount {get;private set;}
        internal int StartRowDrift {get;private set;}
        internal RankFeatureBoard(Native34Solver solver,LayoutProblem p)
        {
            Problem=p;int n=checked(p.Width*p.Height);_owners=new int[n];_member=new int[n];_memberStamp=new int[n];_parents=new int[p.Items.Count+p.Fixed.Count];_stack=new int[n];_free=new bool[n];_seen=new bool[n];_heights=new int[p.Width];_histogram=new int[p.Width+1];_startMin=new int[p.Height];_startMax=new int[p.Height];
            _types=p.Items.ToDictionary(i=>i.StableId,i=>Native34Solver.Type(i),StringComparer.Ordinal);
            foreach(var q in p.Fixed)_types.Add(q.StableId,solver.Type(q));
            // "~empty" is deliberately code zero: the original row-run map
            // treats a real type with that spelling the same as empty space.
            var codes=new Dictionary<string,int>(StringComparer.Ordinal){{"~empty",0}};
            _typeCodes=new(StringComparer.Ordinal);
            foreach(var row in _types){if(!codes.TryGetValue(row.Value,out int code))codes.Add(row.Value,code=codes.Count);_typeCodes.Add(row.Key,code);}
            _codes=new int[p.Items.Count+p.Fixed.Count+1];_runCounts=new int[codes.Count];_touched=new int[p.Width+1];
        }
        internal string TypeOf(Placement q)=>_types[q.StableId];
        internal void Prepare(Placement[] all)
        {
            _all=all;Array.Clear(_owners,0,_owners.Length);Array.Clear(_seen,0,_seen.Length);
            for(int y=0;y<Problem.Height;y++){_startMin[y]=Problem.Width;_startMax[y]=0;}
            for(int i=0;i<all.Length;i++)
            {
                var item=all[i];_codes[i+1]=_typeCodes[item.StableId];
                foreach(var c in item.Mask.RawCells)_owners[(item.Y+c.Y)*Problem.Width+item.X+c.X]=i+1;
                // ShapeMask normalization guarantees min X=0 and max X=Width-1.
                // The original starts map associates ALL mask Xs with item.Y.
                _startMin[item.Y]=Math.Min(_startMin[item.Y],item.X);_startMax[item.Y]=Math.Max(_startMax[item.Y],item.X+item.Mask.Width);
            }
            StartRowCount=StartRowDrift=0;int previousLeft=0,previousRight=0;
            for(int y=0;y<Problem.Height;y++)if(_startMax[y]>0)
            {
                if(StartRowCount++>0)StartRowDrift+=Math.Abs(_startMin[y]-previousLeft)+Math.Abs(_startMax[y]-previousRight);
                previousLeft=_startMin[y];previousRight=_startMax[y];
            }
            for(int y=0;y<Problem.Height;y++)for(int x=0;x<Problem.Width;x++){int at=y*Problem.Width+x;_free[at]=Problem.Usable[x,y]&&_owners[at]==0;}
            MeasureRows();
        }
        // The original row scan used a fresh string dictionary, X list and
        // enumerable range per row. Codes retain exact ordinal type equality;
        // occupancy and usable-cell predicates are still inspected cell by cell.
        private void MeasureRows()
        {
            RowRunBreaks=RowGaps=0;UpperGaps=Contour=0;int previousLeft=0,previousRight=0;bool hasPrevious=false;
            for(int y=0;y<Problem.Height;y++)
            {
                int touched=0,previous=-1,left=-1,right=-1,offset=y*Problem.Width;
                for(int x=0;x<Problem.Width;x++)
                {
                    int owner=_owners[offset+x],code=_codes[owner];
                    if(code!=previous){if(_runCounts[code]++==0)_touched[touched++]=code;previous=code;}
                    if(owner!=0){if(left<0)left=x;right=x;}
                }
                for(int k=0;k<touched;k++){int code=_touched[k];if(code!=0)RowRunBreaks+=Math.Max(0,_runCounts[code]-1);_runCounts[code]=0;}
                if(left<0)continue;
                int gaps=0;for(int x=left;x<=right;x++)if(Problem.Usable[x,y]&&_owners[offset+x]==0)gaps++;
                RowGaps+=gaps;UpperGaps+=gaps*(Problem.Height-y)/(double)Problem.Height;
                // Same occupied-row order, integer addition and individual
                // double additions as the original left/right contour lists.
                if(hasPrevious)Contour+=Math.Abs(left-previousLeft)+Math.Abs(right-previousRight);
                previousLeft=left;previousRight=right;hasPrevious=true;
            }
        }
        internal (int Type,int Category,int Interleaved,int Cohort) ContactMetrics()
        {
            int type=0,category=0,interleaved=0,cohort=0;
            for(int at=0;at<_owners.Length;at++)
            {
                int owner=_owners[at];if(owner==0)continue;int x=at%Problem.Width,y=at/Problem.Width;
                for(int direction=0;direction<2;direction++)
                {
                    if(direction==0?x+1>=Problem.Width:y+1>=Problem.Height)continue;
                    int other=_owners[direction==0?at+1:at+Problem.Width];if(other==0)continue;
                    var q=_all[owner-1];var z=_all[other-1];if(q.StableId==z.StableId)continue;
                    if(_codes[owner]==_codes[other])type++;
                    if(q.Category==z.Category)category++;else interleaved++;
                    if(_codes[owner]!=_codes[other]&&!q.Category.StartsWith('~')&&q.Category==z.Category&&q.Y==z.Y&&q.Mask.Signature==z.Mask.Signature)cohort++;
                }
            }
            return(type,category,interleaved,cohort);
        }
        public bool TryGetValue(Cell cell,out Placement value)
        {
            if(cell.X>=0&&cell.Y>=0&&cell.X<Problem.Width&&cell.Y<Problem.Height){int owner=_owners[cell.Y*Problem.Width+cell.X];if(owner!=0){value=_all[owner-1];return true;}}
            value=null!;return false;
        }
        public bool ContainsKey(Cell cell)=>cell.X>=0&&cell.Y>=0&&cell.X<Problem.Width&&cell.Y<Problem.Height&&_owners[cell.Y*Problem.Width+cell.X]!=0;
        public Enumerator GetEnumerator()=>new(this);
        public struct Enumerator
        {
            private readonly RankFeatureBoard _board;private int _at;
            internal Enumerator(RankFeatureBoard board){_board=board;_at=-1;}
            public bool MoveNext(){while(++_at<_board._owners.Length)if(_board._owners[_at]!=0)return true;return false;}
            public KeyValuePair<Cell,Placement> Current=>new(new(_at%_board.Problem.Width,_at/_board.Problem.Width),_board._all[_board._owners[_at]-1]);
        }
        internal int Components(Placement[] items)
        {
            if(items.Length==0)return 0;
            if(_stamp==int.MaxValue){Array.Clear(_memberStamp,0,_memberStamp.Length);_stamp=0;}int stamp=++_stamp;
            for(int i=0;i<items.Length;i++){_parents[i]=i;foreach(var c in items[i].Mask.RawCells){int at=(items[i].Y+c.Y)*Problem.Width+items[i].X+c.X;_memberStamp[at]=stamp;_member[at]=i;}}
            int Find(int i){while(_parents[i]!=i){_parents[i]=_parents[_parents[i]];i=_parents[i];}return i;}
            void Join(int a,int at){if(_memberStamp[at]!=stamp)return;int x=Find(a),y=Find(_member[at]);if(x!=y)_parents[y]=x;}
            for(int i=0;i<items.Length;i++)foreach(var c in items[i].Mask.RawCells)
            {
                int x=items[i].X+c.X,y=items[i].Y+c.Y,at=y*Problem.Width+x;
                if(x>0)Join(i,at-1);if(x+1<Problem.Width)Join(i,at+1);if(y>0)Join(i,at-Problem.Width);if(y+1<Problem.Height)Join(i,at+Problem.Width);
            }
            int result=0;for(int i=0;i<items.Length;i++)if(Find(i)==i)result++;return result;
        }
        internal int ComponentsList(List<Placement> items)
        {
            if(items.Count==0)return 0;
            if(_stamp==int.MaxValue){Array.Clear(_memberStamp,0,_memberStamp.Length);_stamp=0;}int stamp=++_stamp;
            for(int i=0;i<items.Count;i++){_parents[i]=i;foreach(var c in items[i].Mask.RawCells){int at=(items[i].Y+c.Y)*Problem.Width+items[i].X+c.X;_memberStamp[at]=stamp;_member[at]=i;}}
            int Find(int i){while(_parents[i]!=i){_parents[i]=_parents[_parents[i]];i=_parents[i];}return i;}
            void Join(int a,int at){if(_memberStamp[at]!=stamp)return;int x=Find(a),y=Find(_member[at]);if(x!=y)_parents[y]=x;}
            for(int i=0;i<items.Count;i++)foreach(var c in items[i].Mask.RawCells)
            {
                int x=items[i].X+c.X,y=items[i].Y+c.Y,at=y*Problem.Width+x;
                if(x>0)Join(i,at-1);if(x+1<Problem.Width)Join(i,at+1);if(y>0)Join(i,at-Problem.Width);if(y+1<Problem.Height)Join(i,at+Problem.Width);
            }
            int result=0;for(int i=0;i<items.Count;i++)if(Find(i)==i)result++;return result;
        }
        internal int EnclosedFree()
        {
            int result=0;
            for(int seed=0;seed<_free.Length;seed++)
            {
                if(!_free[seed]||_seen[seed])continue;int top=0,area=0;bool edge=false;_stack[top++]=seed;_seen[seed]=true;
                while(top>0)
                {
                    int at=_stack[--top],x=at%Problem.Width,y=at/Problem.Width;area++;
                    if(x==0||y==0||x+1==Problem.Width||y+1==Problem.Height)edge=true;
                    if(x>0)Push(at-1);if(x+1<Problem.Width)Push(at+1);if(y>0)Push(at-Problem.Width);if(y+1<Problem.Height)Push(at+Problem.Width);
                }
                if(!edge)result+=area;
                void Push(int at){if(_free[at]&&!_seen[at]){_seen[at]=true;_stack[top++]=at;}}
            }
            return result;
        }
        internal int BottomBlank()
        {
            int result=0;for(int y=Problem.Height-1;y>=0;y--){bool full=true;for(int x=0;x<Problem.Width;x++)if(!_free[y*Problem.Width+x]){full=false;break;}if(!full)break;result+=Problem.Width;}return result;
        }
        internal int BottomRectangle()
        {
            for(int x=0;x<Problem.Width;x++){int height=0;for(int y=Problem.Height-1;y>=0&&_free[y*Problem.Width+x];y--)height++;_heights[x]=height;}
            int top=0,best=0;
            for(int x=0;x<=Problem.Width;x++)
            {
                int height=x==Problem.Width?0:_heights[x];
                while(top>0&&_heights[_histogram[top-1]]>height){int i=_histogram[--top],width=top==0?x:x-_histogram[top-1]-1;best=Math.Max(best,width*_heights[i]);}
                _histogram[top++]=x;
            }
            return best;
        }
    }
    private IReadOnlyDictionary<string,double> RankFeatures(IReadOnlyList<Placement> movable)=>RankFeaturesKnown(movable,Measure(movable));
    private IReadOnlyDictionary<string,double> RankFeaturesKnown(IReadOnlyList<Placement> movable,Metrics m)
    {
        var work=_rankGroups??=new(this);work.Prepare(movable);var qs=work.All;
        int W=_p.Width,H=_p.Height,gridArea=W*H,n=Math.Max(1,qs.Length),usable=Math.Max(1,_usableCount);
        var byCell=_rankBoard;
        if(byCell==null||!ReferenceEquals(byCell.Problem,_p))_rankBoard=byCell=new(this,_p);
        byCell.Prepare(qs);var contacts=byCell.ContactMetrics();
        int typeEdges=contacts.Type,categoryEdges=contacts.Category,interleaved=contacts.Interleaved,cohort=contacts.Cohort;
        int runBreaks=byCell.RowRunBreaks,rowGaps=byCell.RowGaps,extraRows=work.ExtraRows,wraps=work.Wraps,colBreaks=work.ColumnBreaks,seams=work.Seams,rowDrift=byCell.StartRowDrift;
        double upperGaps=byCell.UpperGaps,compact=work.Compactness,contour=byCell.Contour;
        int typeRegions=0,categoryRegions=0;
        foreach(var group in work.Types)typeRegions=checked(typeRegions+Math.Max(0,byCell.ComponentsList(group.Items)-1));
        foreach(var group in work.Categories)categoryRegions=checked(categoryRegions+Math.Max(0,byCell.ComponentsList(group.Items)-1));
        int uniform=work.Uniform,holes=byCell.EnclosedFree(),bottomBlank=byCell.BottomBlank(),bottomRect=byCell.BottomRectangle();
        int totalArea=Math.Max(1,work.TotalArea),anchorArea=Math.Max(1,work.AnchorArea);
        return new Dictionary<string,double>(StringComparer.Ordinal){["typeConnectivity"]=-typeRegions/(double)n,["typeRowContinuity"]=-extraRows/(double)n,["adjacentWrapContinuity"]=-wraps/(double)n,["middleSpace"]=-m.Middle/(double)usable,["largestMiddleSpace"]=-m.LargestMiddle/(double)usable,["columnSeamAlignment"]=-seams/(double)(W*n),["rowBoundaryAlignment"]=-rowDrift/(double)(2*W*Math.Max(1,byCell.StartRowCount-1)),["columnContinuity"]=-colBreaks/(double)n,["categoryConnectivity"]=-categoryRegions/(double)n,["categoryCompactness"]=compact,["categorySeparation"]=-interleaved/(double)gridArea,["typeContact"]=typeEdges/(double)gridArea,["categoryContact"]=categoryEdges/(double)gridArea,["sameShapeCohortRowContact"]=cohort/(double)usable,["rowRunContinuity"]=-runBreaks/(double)n,["directionUniformity"]=uniform/(double)n,["uprightPreference"]=-work.Landscape/(double)n,["enclosedSpace"]=-holes/(double)gridArea,["bottomBlank"]=bottomBlank/(double)gridArea,["bottomEmptyRectangle"]=bottomRect/(double)gridArea,["interiorRowContinuity"]=-rowGaps/(double)gridArea,["upperRowContinuity"]=-upperGaps/gridArea,["contourAlignment"]=-contour/gridArea,["areaTopPriority"]=-work.TotalPriority/gridArea/totalArea,["anchorTopPriority"]=-work.AnchorPriority/gridArea/anchorArea};
    }
    private IReadOnlyDictionary<string,double> RankFeaturesKnownOriginal(IReadOnlyList<Placement> movable,Metrics m)
    {
        var qs = _p.Fixed.Concat(movable).ToArray(); int W = _p.Width, H = _p.Height, gridArea = W * H, n = Math.Max(1, qs.Length), usable = 0; foreach (bool v in _p.Usable) if (v) usable++; usable = Math.Max(1, usable);
        var byCell=_rankBoard;
        if(byCell==null||!ReferenceEquals(byCell.Problem,_p))_rankBoard=byCell=new(this,_p);
        byCell.Prepare(qs);string Type(Placement item)=>byCell.TypeOf(item);
        int typeEdges = 0, categoryEdges = 0, interleaved = 0, cohort = 0, runBreaks = 0, rowGaps = 0, extraRows = 0, wraps = 0, colBreaks = 0, seams = 0, rowDrift = 0; double upperGaps = 0;
        var family=qs.GroupBy(Type,StringComparer.Ordinal).ToArray();var categories=qs.GroupBy(q=>q.Category,StringComparer.Ordinal).ToArray();
        rowDrift=byCell.StartRowDrift;
        var contacts=byCell.ContactMetrics();typeEdges=contacts.Type;categoryEdges=contacts.Category;interleaved=contacts.Interleaved;cohort=contacts.Cohort;
        runBreaks=byCell.RowRunBreaks;rowGaps=byCell.RowGaps;upperGaps=byCell.UpperGaps;
        foreach(var g in family)
        {
            var rows=g.GroupBy(q=>q.Y).OrderBy(g=>g.Key).ToArray();if(g.Count()>1)extraRows+=rows.Length-1;for(int i=1;i<rows.Length;i++)if(rows[i].Key!=rows[i-1].Max(q=>q.Y+q.Mask.Height))wraps++;
            var eligible=g.Where(q=>q.Mask.Area>=4||q.Category=="MODULE").GroupBy(q=>q.X);
            foreach(var col in eligible){var items=col.OrderBy(q=>q.Y).ThenBy(q=>q.StableId,StringComparer.Ordinal).ToArray();for(int i=1;i<items.Length;i++)colBreaks+=(items[i-1].Mask.Width!=items[i].Mask.Width?1:0)+(items[i].Y!=items[i-1].Y+items[i-1].Mask.Height?1:0);}
        }
        var eligibleAll=qs.Where(q=>q.Mask.Area>=4||q.Category=="MODULE").ToArray();
        var seamRows=new Dictionary<(int Y,int Width),List<Placement>>();
        foreach(var item in eligibleAll){var at=(item.Y,item.Mask.Width);if(!seamRows.TryGetValue(at,out var row))seamRows.Add(at,row=new());row.Add(item);}
        foreach(var a in eligibleAll)if(seamRows.TryGetValue((a.Y+a.Mask.Height,a.Mask.Width),out var row))
        {
            int minimum=int.MaxValue;
            foreach(var b in row)if(Math.Max(a.X,b.X)<Math.Min(a.X+a.Mask.Width,b.X+b.Mask.Width))minimum=Math.Min(minimum,Math.Abs(a.X-b.X));
            if(minimum!=int.MaxValue)seams+=minimum;
        }
        int typeRegions=family.Sum(g=>Math.Max(0,byCell.Components(g.ToArray())-1));int categoryRegions=categories.Sum(g=>Math.Max(0,byCell.Components(g.ToArray())-1));
        double compact=categories.Select(g=>g.Sum(q=>q.Mask.Area)/(double)Math.Max(1,(g.Max(q=>q.X+q.Mask.Width)-g.Min(q=>q.X))*(g.Max(q=>q.Y+q.Mask.Height)-g.Min(q=>q.Y)))).DefaultIfEmpty().Average();
        int uniform=family.Sum(g=>g.GroupBy(q=>q.Mask.Width>q.Mask.Height?"landscape":q.Mask.Width<q.Mask.Height?"portrait":"square").Max(g=>g.Count()));
        int holes=byCell.EnclosedFree();int bottomBlank=byCell.BottomBlank();int bottomRect=byCell.BottomRectangle();
        double contour=byCell.Contour;int totalArea=Math.Max(1,qs.Sum(q=>q.Mask.Area));var anchors=movable.Where(q=>_docs[q.StableId].VisualPriority<100).ToArray();int anchorArea=Math.Max(1,anchors.Sum(q=>q.Mask.Area));
        return new Dictionary<string,double>(StringComparer.Ordinal){["typeConnectivity"]=-typeRegions/(double)n,["typeRowContinuity"]=-extraRows/(double)n,["adjacentWrapContinuity"]=-wraps/(double)n,["middleSpace"]=-m.Middle/(double)usable,["largestMiddleSpace"]=-m.LargestMiddle/(double)usable,["columnSeamAlignment"]=-seams/(double)(W*n),["rowBoundaryAlignment"]=-rowDrift/(double)(2*W*Math.Max(1,byCell.StartRowCount-1)),["columnContinuity"]=-colBreaks/(double)n,["categoryConnectivity"]=-categoryRegions/(double)n,["categoryCompactness"]=compact,["categorySeparation"]=-interleaved/(double)gridArea,["typeContact"]=typeEdges/(double)gridArea,["categoryContact"]=categoryEdges/(double)gridArea,["sameShapeCohortRowContact"]=cohort/(double)usable,["rowRunContinuity"]=-runBreaks/(double)n,["directionUniformity"]=uniform/(double)n,["uprightPreference"]=-qs.Count(q=>q.Mask.Width>q.Mask.Height)/(double)n,["enclosedSpace"]=-holes/(double)gridArea,["bottomBlank"]=bottomBlank/(double)gridArea,["bottomEmptyRectangle"]=bottomRect/(double)gridArea,["interiorRowContinuity"]=-rowGaps/(double)gridArea,["upperRowContinuity"]=-upperGaps/gridArea,["contourAlignment"]=-contour/gridArea,["areaTopPriority"]=-qs.Sum(q=>(double)q.Mask.Area*(q.Y*W+q.X))/gridArea/totalArea,["anchorTopPriority"]=-anchors.Sum(q=>(double)q.Mask.Area*(q.Y*W+q.X))/gridArea/anchorArea};
    }
}
