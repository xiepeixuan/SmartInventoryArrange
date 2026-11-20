using System.Runtime.CompilerServices;

namespace SmartInventoryArrange.Core;

public static partial class BlockSegmentChecks
{
    private sealed class AdmissionIndex
    {
        public readonly Dictionary<string,(LayoutItem Item,int Index,int Group,bool Gun)> Items;
        public readonly string[] GroupNames;
        public AdmissionIndex(LayoutProblem p)
        {
            GroupNames=p.Items.Select(i=>i.ItemId).Distinct(StringComparer.Ordinal).ToArray();
            var groups=GroupNames.Select((s,j)=>(s,j)).ToDictionary(z=>z.s,z=>z.j,StringComparer.Ordinal);
            Items=p.Items.Select((i,j)=>(i,j)).ToDictionary(z=>z.i.StableId,z=>(z.i,z.j,groups[z.i.ItemId],z.i.Categories.Contains("FIREARM",StringComparer.Ordinal)),StringComparer.Ordinal);
        }
    }
    private static readonly ConditionalWeakTable<LayoutProblem,AdmissionIndex> AdmissionIndices=new();
    public static string Validate(LayoutProblem p,IReadOnlyList<Placement> q,bool requireConnected=true)
    {
        if(q.Count!=p.Items.Count)return "instance-count";
        var index=AdmissionIndices.GetValue(p,z=>new AdmissionIndex(z));int w=p.Width,h=p.Height;
        var board=new int[checked(w*h)];var seen=new bool[q.Count];
        var area=requireConnected?new int[index.GroupNames.Length]:Array.Empty<int>();
        var start=requireConnected?new int[area.Length]:Array.Empty<int>();
        bool Paint(Placement z,int label)
        {
            foreach(var c in z.Mask.Cells)
            {
                int x=z.X+c.X,y=z.Y+c.Y;
                if((uint)x>=(uint)w||(uint)y>=(uint)h||!p.Usable[x,y]||board[y*w+x]!=0)return false;
                board[y*w+x]=label;
            }
            return true;
        }
        foreach(var z in p.Fixed)if(!Paint(z,-1))return "fixed-geometry";
        foreach(var z in q)
        {
            if(!index.Items.TryGetValue(z.StableId,out var id)||seen[id.Index])return "instance-identity";
            seen[id.Index]=true;bool mask=false;
            foreach(var o in id.Item.Orientations)
                if(z.GameOrientation==o.GameOrientation&&z.Mask.Signature==o.Mask.Signature){mask=true;break;}
            if(!mask)return "mask-orientation";
            if(!id.Gun&&z.GameOrientation!=0)return "ordinary-rotation";
            if(!Paint(z,id.Group+1))return "overlap-bounds-disabled";
            if(requireConnected)
            {
                var c=z.Mask.Cells[0];start[id.Group]=(z.Y+c.Y)*w+z.X+c.X;
                area[id.Group]+=z.Mask.Area;
            }
        }
        if(!requireConnected)return "";
        var queue=new int[board.Length];
        for(int group=0;group<area.Length;group++)
        {
            int label=group+1,head=0,tail=1;
            queue[0]=start[group];board[queue[0]]=-1;
            while(head<tail)
            {
                int at=queue[head++],x=at%w,y=at/w;
                if(x>0&&board[at-1]==label){board[at-1]=-1;queue[tail++]=at-1;}
                if(x+1<w&&board[at+1]==label){board[at+1]=-1;queue[tail++]=at+1;}
                if(y>0&&board[at-w]==label){board[at-w]=-1;queue[tail++]=at-w;}
                if(y+1<h&&board[at+w]==label){board[at+w]=-1;queue[tail++]=at+w;}
            }
            if(tail!=area[group])return "disconnected-itemid:"+index.GroupNames[group];
        }
        return "";
    }
}

