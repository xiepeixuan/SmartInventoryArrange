using System.Runtime.CompilerServices;
namespace SmartInventoryArrange.Core;

public static partial class BlockSegmentChecks
{
    private sealed record Doc(string ItemId,string[] Categories,int Group,bool Gun);
    private sealed class Context
    {
        public readonly Dictionary<string,Doc> Docs=new(StringComparer.Ordinal);
        public readonly string[] GroupIds;
        public Context(LayoutProblem p)
        {
            GroupIds=p.Items.Select(i=>i.ItemId).Distinct(StringComparer.Ordinal).ToArray();
            var ids=GroupIds.Select((id,n)=>(id,n)).ToDictionary(z=>z.id,z=>z.n,StringComparer.Ordinal);
            foreach(var i in p.Items)Docs.Add(i.StableId,new(i.ItemId,i.Categories.ToArray(),ids[i.ItemId],i.Categories.Contains("FIREARM",StringComparer.Ordinal)));
        }
    }
    private static readonly ConditionalWeakTable<LayoutProblem,Context> Contexts=new();
    private static bool Shared(string[] a,string[] b){foreach(string x in a)foreach(string y in b)if(StringComparer.Ordinal.Equals(x,y))return true;return false;}

    /// <summary>Same metric definitions as MeasureReference; dense grid workspace avoids per-cell HashSet/LINQ allocation.</summary>
    public static Counts Measure(LayoutProblem p,IReadOnlyList<Placement> q)
    {
        var context=Contexts.GetValue(p,z=>new Context(z));int w=p.Width,ht=p.Height,n=w*ht;
        var occ=new bool[n];var owner=Enumerable.Repeat(-1,n).ToArray();var gunbox=new bool[n];
        var docs=new Doc[q.Count];var guns=new List<int>();var right=Enumerable.Repeat(-1,ht).ToArray();
        int area=0,h=0,top=ht;
        void Occupy(Placement a,int who)
        {
            foreach(var c in a.Mask.Cells)
            {
                int x=a.X+c.X,y=a.Y+c.Y,at=y*w+x;
                if(!occ[at]){area++;occ[at]=true;}owner[at]=who;right[y]=Math.Max(right[y],x);h=Math.Max(h,y+1);top=Math.Min(top,y);
            }
        }
        foreach(var a in p.Fixed)Occupy(a,-1);
        for(int i=0;i<q.Count;i++)
        {
            docs[i]=context.Docs[q[i].StableId];Occupy(q[i],i);
            if(!docs[i].Gun)continue;guns.Add(i);var a=q[i];
            for(int y=a.Y;y<a.Y+a.Mask.Height;y++)for(int x=a.X;x<a.X+a.Mask.Width;x++)gunbox[y*w+x]=true;
        }
        if(area==0)top=0;
        int cap=0,hmin=0;while(hmin<ht&&cap<area){for(int x=0;x<w;x++)if(p.Usable[x,hmin])cap++;hmin++;}
        if(p.Fixed.Count>0)hmin=Math.Max(hmin,p.Fixed.Max(a=>a.Y+a.Mask.Height));
        var locked=new bool[q.Count];
        for(int i=0;i<guns.Count;i++)for(int j=i+1;j<guns.Count;j++)
        {
            var a=q[guns[i]];var b=q[guns[j]];
            if(a.Mask.Width<=a.Mask.Height&&b.Mask.Width<=b.Mask.Height&&a.Y==b.Y&&a.Mask.Height==b.Mask.Height&&Math.Min(a.X+a.Mask.Width,b.X+b.Mask.Width)>Math.Max(a.X,b.X))locked[guns[i]]=locked[guns[j]]=true;
        }
        int unlock=guns.Count(i=>!locked[i]);
        var free=new bool[n];for(int y=0;y<ht;y++)for(int x=0;x<w;x++)free[y*w+x]=p.Usable[x,y]&&!occ[y*w+x];
        var labels=new int[n];var queue=new int[n];bool[]? splitSeen=null;int[]? splitQueue=null;
        int components=0,perimeter=0,enclosed=0,big=0,tag=0;long bottom=0,rightSum=0;bool bottomConnected=true;
        for(int seed=0;seed<n;seed++)
        {
            if(!free[seed]||labels[seed]!=0)continue;
            tag++;int head=0,tail=1;queue[0]=seed;labels[seed]=tag;
            int count=0,x0=w,y0=ht,x1=0,y1=0;bool reachesBottom=false,open=false;
            while(head<tail)
            {
                int at=queue[head++],x=at%w,y=at/w;
                if(y==ht-1)reachesBottom=true;if(y>=h||y==ht-1)open=true;
                if(!gunbox[at]){count++;x0=Math.Min(x0,x);x1=Math.Max(x1,x);y0=Math.Min(y0,y);y1=Math.Max(y1,y);bottom+=y;rightSum+=x;}
                void Push(int k){if(free[k]&&labels[k]==0){labels[k]=tag;queue[tail++]=k;}}
                if(x>0)Push(at-1);if(x+1<w)Push(at+1);if(y>0)Push(at-w);if(y+1<ht)Push(at+w);
            }
            if(count==0)continue;
            components++;perimeter+=2*(x1-x0+y1-y0+2);if(!reachesBottom)bottomConnected=false;
            if(open)continue;enclosed+=count;
            splitSeen??=new bool[n];splitQueue??=new int[n];
            for(int k=0;k<tail;k++)
            {
                int start=queue[k],yy=start/w;
                if(splitSeen[start]||gunbox[start]||yy<top||yy>=h)continue;
                int sh=0,st=1;splitQueue[0]=start;splitSeen[start]=true;
                while(sh<st)
                {
                    int at=splitQueue[sh++],x=at%w,y=at/w;
                    void Push(int z){int zy=z/w;if(labels[z]==tag&&!splitSeen[z]&&!gunbox[z]&&zy>=top&&zy<h){splitSeen[z]=true;splitQueue[st++]=z;}}
                    if(x>0)Push(at-1);if(x+1<w)Push(at+1);if(y>0)Push(at-w);if(y+1<ht)Push(at+w);
                }
                if(st>=4&&st<=12)big+=st;
            }
        }
        int band=h==0?0:p.Fixed.Concat(q).Where(a=>a.Mask.Cells.Any(c=>a.Y+c.Y==h-1)).Min(a=>a.Y),f=0,prefix=0;
        for(int y=0;y<ht;y++)
        {
            if(y<band)for(int x=right[y]+1;x<w;x++)if(p.Usable[x,y])f++;
            bool full=true;for(int x=0;x<w;x++)if(p.Usable[x,y]&&!occ[y*w+x]){full=false;break;}
            if(full&&prefix==y)prefix++;
        }
        int nonl1=0,stairs=0;long groupY=0,scatter=0,large=0;var fills=new Dictionary<string,double>(StringComparer.Ordinal);
        foreach(var g in q.GroupBy(a=>context.Docs[a.StableId].ItemId,StringComparer.Ordinal))
        {
            var members=g.ToArray();int ga=0,x0=w,y0=ht,x1=0,y1=0;long anchor=long.MaxValue;
            foreach(var a in members)
            {
                anchor=Math.Min(anchor,(long)a.Y*w+a.X);
                foreach(var c in a.Mask.Cells){ga++;x0=Math.Min(x0,a.X+c.X);x1=Math.Max(x1,a.X+c.X);y0=Math.Min(y0,a.Y+c.Y);y1=Math.Max(y1,a.Y+c.Y);}
            }
            fills.Add(g.Key,(double)ga/((x1-x0+1)*(y1-y0+1)));groupY+=(long)ga*y0;
            if(members.Length<=2||x1-x0+1==1)scatter+=anchor;else large+=(long)ga*anchor;
            if(!IsL1(members))nonl1++;
            foreach(var shape in members.GroupBy(a=>a.Mask.Signature,StringComparer.Ordinal))
            {
                var rows=shape.GroupBy(a=>a.Y).OrderBy(r=>r.Key).ToArray();
                for(int i=1;i<rows.Length;i++)
                {
                    var a=rows[i-1];var b=rows[i];int mh=a.First().Mask.Height;
                    if(b.Key-a.Key<=mh&&Math.Min(a.Max(z=>z.X+z.Mask.Width),b.Max(z=>z.X+z.Mask.Width))>=Math.Max(a.Min(z=>z.X),b.Min(z=>z.X))&&
                        (a.Min(z=>z.X)!=b.Min(z=>z.X)||b.Key-a.Key!=mh))stairs++;
                }
            }
        }
        var pairs=new HashSet<(int,int)>();
        void Adjacent(int a,int b)
        {
            if(a<0||b<0||a==b)return;var x=docs[a];var y=docs[b];
            if(x.Group==y.Group||!Shared(x.Categories,y.Categories))return;
            pairs.Add(x.Group<y.Group?(x.Group,y.Group):(y.Group,x.Group));
        }
        for(int y=0;y<ht;y++)for(int x=0;x<w;x++)
        {
            int at=y*w+x;if(x+1<w)Adjacent(owner[at],owner[at+1]);if(y+1<ht)Adjacent(owner[at],owner[at+w]);
        }
        return new(h,hmin,big,enclosed,f,unlock,nonl1,stairs,components,perimeter,bottom,rightSum,pairs.Count,prefix,groupY,bottomConnected,fills,scatter,large);
    }
}
