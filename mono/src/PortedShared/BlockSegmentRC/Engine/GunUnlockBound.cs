namespace SmartInventoryArrange.Core;

/// <summary>Relax the board to an empty rectangle. Any real lock edge survives this relaxation.</summary>
public static class GunUnlockBound
{
    public sealed record Proof(int Value, int Isolated, int OddPairOnly, string Components, bool Truncated);
    private sealed record ShapeClass(int Count, ShapeMask[] Poses);
    private sealed record Neighbor(int Class, int Dx, ShapeMask Pose);
    private const int ProbeLimit = 250000;

    // Single predicate shared by the proof, layout metric and Player routing.
    // This is the existing ordinal FIREARM classification, not a mask heuristic.
    public static bool IsGun(LayoutItem item)=>item.Categories.Contains("FIREARM",StringComparer.Ordinal);
    public static bool HasMovableGun(LayoutProblem p)=>p.Items.Any(IsGun);

    public static Proof Analyze(LayoutProblem p)=>Analyze(p,null);
    internal static Proof Analyze(LayoutProblem p,GenerationWork? work)
    {
        work?.Debit(WorkStage.Proof,25_000+350L*p.Items.Count);
        if(work!=null)foreach(var i in p.Items)
            if(IsGun(i))
                foreach(var o in i.Orientations)work.Debit(WorkStage.Proof,700L+120L*o.Mask.Area);
        var types = p.Items.Where(IsGun)
            .Select(i => i.Orientations.Select(o=>o.Mask)
                .Where(m => m.Width <= m.Height && m.Width <= p.Width && m.Height <= p.Height)
                .GroupBy(m => m.Signature, StringComparer.Ordinal).Select(g => g.First())
                .OrderBy(m=>m.Signature, StringComparer.Ordinal).ToArray())
            .GroupBy(a=>string.Join("|", a.Select(m=>m.Signature)), StringComparer.Ordinal)
            .OrderBy(g=>g.Key, StringComparer.Ordinal).Select(g=>new ShapeClass(g.Count(),g.First())).ToArray();
        if(types.Length==0)return new(0,0,0,"",false);
        int probes=0,n=types.Length;
        var parent=Enumerable.Range(0,n).ToArray();
        var edges=new bool[n];var triple=new bool[n];
        var cells=new Dictionary<ShapeMask,HashSet<Cell>>();
        int Root(int j){while(parent[j]!=j){j=parent[j];}return j;}
        bool Disjoint(ShapeMask a,int x,ShapeMask b,int y)
        {
            work?.Debit(WorkStage.Proof,90L+35L*(a.Area+b.Area));
            if(x+a.Width<=y||y+b.Width<=x)return true;
            if(!cells.TryGetValue(a,out var ac))cells.Add(a,ac=a.Cells.ToHashSet());
            foreach(var c in b.Cells)if(ac.Contains(new(c.X+y-x,c.Y)))return false;
            return true;
        }
        for(int a=0;a<n;a++)
        foreach(var m in types[a].Poses)
        {
            var neighbors=new List<Neighbor>();
            for(int b=0;b<n;b++)
            {
                work?.Debit(WorkStage.Proof,80L+80L*types[b].Poses.Length);
                if(a==b&&types[a].Count<2)continue;
                foreach(var v in types[b].Poses)
                {
                    if(v.Height!=m.Height)continue;
                    for(int dx=1-v.Width;dx<m.Width;dx++)
                    {
                        work?.Debit(WorkStage.Proof,120);
                        if(++probes>ProbeLimit)return new(0,0,0,"proof-work-cap",true);
                        if(Math.Max(m.Width,dx+v.Width)-Math.Min(0,dx)>p.Width||!Disjoint(m,0,v,dx))continue;
                        neighbors.Add(new(b,dx,v));edges[a]=edges[b]=true;
                        parent[Root(b)]=Root(a);
                    }
                }
            }
            if(triple[a])continue;
            for(int j=0;j<neighbors.Count&&!triple[a];j++)
            for(int k=0;k<j;k++)
            {
                work?.Debit(WorkStage.Proof,130);
                if(++probes>ProbeLimit)return new(0,0,0,"proof-work-cap",true);
                var b=neighbors[j];var c=neighbors[k];
                if(b.Class==c.Class&&types[b.Class].Count<(b.Class==a?3:2))continue;
                if(Math.Max(m.Width,Math.Max(b.Dx+b.Pose.Width,c.Dx+c.Pose.Width))-Math.Min(0,Math.Min(b.Dx,c.Dx))>p.Width)continue;
                if(Disjoint(b.Pose,b.Dx,c.Pose,c.Dx)){triple[a]=true;break;}
            }
        }
        int isolated=Enumerable.Range(0,n).Where(i=>!edges[i]).Sum(i=>types[i].Count),odd=0;
        var components=new List<string>();
        foreach(var set in Enumerable.Range(0,n).Where(i=>edges[i]).GroupBy(Root))
        {
            int count=set.Sum(i=>types[i].Count);
            bool pairOnly=!set.Any(i=>triple[i]);
            if(pairOnly&&(count&1)!=0)odd++;
            var heights=string.Join("/",set.SelectMany(i=>types[i].Poses).Select(m=>m.Height).Distinct().OrderBy(h=>h));
            components.Add($"{count}@{heights}/{(pairOnly?"pair-only":"may-triple")}");
        }
        return new(isolated+odd,isolated,odd,string.Join(";",components),false);
    }
    public static bool Certifies(BlockSegmentChecks.Counts counts,int heightBound,int gunBound)
        =>counts.H==heightBound&&counts.B==0&&counts.E==0&&counts.GunUnlock==gunBound;
}

