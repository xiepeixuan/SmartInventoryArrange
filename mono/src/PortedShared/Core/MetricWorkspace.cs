namespace SmartInventoryArrange.Core;

public sealed partial class Native34Solver
{
    // Session-owned buffers; no static pool or native objects. Advance retains
    // the existing session lock.
    private sealed class MetricWorkspace
    {
        private readonly int _width,_height;
        private readonly int[] _member,_visited,_stack,_rowMin,_rowMax,_colMin,_colMax,_heights,_histogram;
        private readonly bool[] _occupied;
        private bool[]? _obstacles,_segmentGaps;
        private int _stamp;
        public int MiddleCount {get;private set;}
        public int LargestMiddle {get;private set;}
        public MetricWorkspace(int width,int height)
        {
            _width=width;_height=height;int size=checked(width*height);
            _member=new int[size];_visited=new int[size];_stack=new int[size];_occupied=new bool[size];
            _rowMin=new int[height];_rowMax=new int[height];_colMin=new int[width];_colMax=new int[width];
            _heights=new int[width];_histogram=new int[width+1];
        }
        public (int Count,int MaxArea) Components(IReadOnlyList<Placement> items)
        {
            if(_stamp==int.MaxValue){Array.Clear(_member,0,_member.Length);Array.Clear(_visited,0,_visited.Length);_stamp=0;}
            int stamp=++_stamp;
            for(int i=0;i<items.Count;i++)
            {
                var q=items[i];foreach(var cell in q.Mask.RawCells)_member[(q.Y+cell.Y)*_width+q.X+cell.X]=stamp;
            }
            int count=0,maxArea=0;
            for(int i=0;i<items.Count;i++)
            {
                var q=items[i];
                foreach(var cell in q.Mask.RawCells)
                {
                    int seed=(q.Y+cell.Y)*_width+q.X+cell.X;
                    if(_visited[seed]==stamp)continue;
                    count++;int top=0,area=0;_stack[top++]=seed;_visited[seed]=stamp;
                    while(top>0)
                    {
                        int at=_stack[--top];area++;int x=at%_width,y=at/_width;
                        if(x>0)Push(at-1,stamp,ref top);
                        if(x+1<_width)Push(at+1,stamp,ref top);
                        if(y>0)Push(at-_width,stamp,ref top);
                        if(y+1<_height)Push(at+_width,stamp,ref top);
                    }
                    if(area>maxArea)maxArea=area;
                }
            }
            return(count,maxArea);
        }
        private void Push(int at,int stamp,ref int top)
        {
            if(_member[at]!=stamp||_visited[at]==stamp)return;
            _visited[at]=stamp;_stack[top++]=at;
        }
        public void MeasureObstacleSpace(LayoutProblem problem,IReadOnlyList<Placement> movable)
        {
            // Static for this immutable session. A fixed or disabled cell cuts
            // the line; it is not itself a movable endpoint of a visual gap.
            if(_obstacles==null)
            {
                _obstacles=new bool[_occupied.Length];_segmentGaps=new bool[_occupied.Length];
                for(int y=0;y<_height;y++)for(int x=0;x<_width;x++)
                    _obstacles[y*_width+x]=!problem.Usable[x,y];
                foreach(var q in problem.Fixed)foreach(var c in q.Mask.RawCells)
                    _obstacles[(q.Y+c.Y)*_width+q.X+c.X]=true;
            }
            var gaps=_segmentGaps!;
            Array.Clear(_occupied,0,_occupied.Length);
            Array.Clear(gaps,0,gaps.Length);
            Array.Clear(_heights,0,_heights.Length);
            foreach(var q in movable)foreach(var c in q.Mask.RawCells)
                _occupied[(q.Y+c.Y)*_width+q.X+c.X]=true;
            for(int y=0;y<_height;y++)Mark(y*_width,_width,1);
            for(int x=0;x<_width;x++)Mark(x,_height,_width);
            MiddleCount=0;LargestMiddle=0;
            for(int y=0;y<_height;y++)
            {
                for(int x=0;x<_width;x++)
                {
                    bool middle=gaps[y*_width+x]&&!_occupied[y*_width+x];
                    if(middle)MiddleCount++;
                    _heights[x]=middle?_heights[x]+1:0;
                }
                int top=0;
                for(int x=0;x<=_width;x++)
                {
                    int height=x==_width?0:_heights[x];
                    while(top>0&&_heights[_histogram[top-1]]>height)
                    {
                        int i=_histogram[--top];int width=top>0?x-_histogram[top-1]-1:x;
                        LargestMiddle=Math.Max(LargestMiddle,_heights[i]*width);
                    }
                    _histogram[top++]=x;
                }
            }
            void Mark(int start,int count,int stride)
            {
                int last=-1;
                for(int k=0,at=start;k<count;k++,at+=stride)
                {
                    if(_obstacles[at]){last=-1;continue;}
                    if(!_occupied[at])continue;
                    if(last>=0)for(int gap=last+stride;gap<at;gap+=stride)gaps[gap]=true;
                    last=at;
                }
            }
        }
        public void MeasureSpace(LayoutProblem problem,Placement[] all)
        {
            Array.Clear(_occupied,0,_occupied.Length);Array.Clear(_heights,0,_heights.Length);
            for(int y=0;y<_height;y++){_rowMin[y]=_width;_rowMax[y]=-1;}
            for(int x=0;x<_width;x++){_colMin[x]=_height;_colMax[x]=-1;}
            foreach(var q in all)foreach(var cell in q.Mask.RawCells)
            {
                int x=q.X+cell.X,y=q.Y+cell.Y;_occupied[y*_width+x]=true;
                if(x<_rowMin[y])_rowMin[y]=x;if(x>_rowMax[y])_rowMax[y]=x;
                if(y<_colMin[x])_colMin[x]=y;if(y>_colMax[x])_colMax[x]=y;
            }
            MiddleCount=0;LargestMiddle=0;
            for(int y=0;y<_height;y++)
            {
                for(int x=0;x<_width;x++)
                {
                    int at=y*_width+x;
                    bool middle=problem.Usable[x,y]&&!_occupied[at]&&
                        ((_rowMin[y]<x&&x<_rowMax[y])||(_colMin[x]<y&&y<_colMax[x]));
                    if(middle)MiddleCount++;
                    _heights[x]=middle?_heights[x]+1:0;
                }
                int top=0;
                for(int x=0;x<=_width;x++)
                {
                    int height=x==_width?0:_heights[x];
                    while(top>0&&_heights[_histogram[top-1]]>height)
                    {
                        int i=_histogram[--top];int width=top>0?x-_histogram[top-1]-1:x;
                        LargestMiddle=Math.Max(LargestMiddle,_heights[i]*width);
                    }
                    _histogram[top++]=x;
                }
            }
        }
    }
}
