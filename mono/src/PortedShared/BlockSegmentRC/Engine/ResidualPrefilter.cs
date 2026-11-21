using System.Numerics;

namespace SmartInventoryArrange.Core;

public sealed partial class DefaultBlockSegmentGenerator
{
    private readonly record struct Anchor(int X,int Y,int At);
    private sealed record BlockDomain(int[] Offsets,int[] Groups,int[] GroupOffsets,Anchor[] Anchors);
    private readonly record struct PreparedRow(Block B,Anchor A,BlockDomain Domain);
    private sealed class PendingDomain
    {
        public readonly int[] Offsets,Groups,Starts;
        public readonly List<Anchor> Found=new();
        public int Next;
        public PendingDomain(int[] offsets,int[] groups,int[] starts){Offsets=offsets;Groups=groups;Starts=starts;}
    }
    private readonly Dictionary<Block,BlockDomain> _domains=new();
    private readonly Dictionary<Block,PendingDomain> _partialDomains=new();
    private sealed class ResidualCursor
    {
        public readonly bool[] Open,Covered;
        public readonly int[] Components,Capacity,Forced;
        public readonly List<PreparedRow> Rows=new();
        public BigInteger GroupsWithRow,MustVoid;
        public int BlockIndex,AnchorIndex;
        public bool Found,Done;
        public ResidualCursor(bool[] open,int[] components,int[] capacity,int[] forced,BigInteger groups)
        {Open=open;Covered=new bool[open.Length];Components=components;Capacity=capacity;Forced=forced;GroupsWithRow=groups;}
    }
    private readonly Dictionary<GraphKey,ResidualCursor> _residualFrontiers=new();
    private readonly List<GraphKey> _residualFifo=new();
    private void Forget(GraphKey key){_residualFrontiers.Remove(key);_residualFifo.Remove(key);}
    private int _domainHeight=-1;
    private bool[] _open=Array.Empty<bool>();
    private int _precheckCalls,_precheckNoGroup,_precheckUncoverable,_precheckComponents,_precheckNoVoid,_domainBuilds,_domainHits;

    private bool[] Open(BigInteger bits)
    {
        var r=new bool[_p.Width*_height];
        var bytes=bits.ToByteArray(isUnsigned:true);
        for(int i=0;i<r.Length;i++)
            r[i]=(i>>3)<bytes.Length&&(bytes[i>>3]&(1<<(i&7)))!=0;
        return r;
    }

    private BlockDomain Domain(Block b)
    {
        if(_domainHeight!=_height)
        {
            Charge(WorkStage.CoverPrep,1300+24L*_p.Width*_height+300L*_domains.Count);
            _open=Open(_available);_domainHeight=_height;_domains.Clear();_partialDomains.Clear();
        }
        if(_domains.TryGetValue(b,out var prior)){_domainHits++;return prior;}
        if(!_partialDomains.TryGetValue(b,out var scan))
        {
            Charge(WorkStage.CoverPrep,670+200L*b.Slots.Length+16L*b.Area);
            var offsets=new List<int>(b.Area);
            var groupStarts=new Dictionary<int,int>();
            foreach(var a in b.Slots)
            {
                int g=_groupIndex[_docs[a.StableId].ItemId];
                foreach(var c in a.Mask.Cells)
                {
                    int at=(a.Y+c.Y)*_p.Width+a.X+c.X;
                    if(!groupStarts.ContainsKey(g))groupStarts.Add(g,at);
                    offsets.Add(at);
                }
            }
            var j=groupStarts.Keys.OrderBy(g=>g).ToArray();
            scan=new(offsets.ToArray(),j,j.Select(g=>groupStarts[g]).ToArray());
            _partialDomains.Add(b,scan);
        }
        var slots=scan.Offsets;
        int xmax=_p.Width-b.Width+1,n=xmax*Math.Max(0,_height-b.Height+1);
        // Anchor scans are resumable when a fair turn yields, not rebuilt at
        // the next root or round. Only a complete domain can prove failure.
        while(scan.Next<n)
        {
            Charge(WorkStage.CoverPrep,52+5L*Math.Min(32,slots.Length));
            int x=scan.Next%xmax,y=scan.Next/xmax;
            int at=y*_p.Width+x;
            if(FitsMask(_open,at,slots,5))scan.Found.Add(new(x,y,at));
            scan.Next++;
        }
        var q=new BlockDomain(slots,scan.Groups,scan.Starts,scan.Found.ToArray());
        _partialDomains.Remove(b);
        _domains.Add(b,q);_domainBuilds++;
        return q;
    }

    private bool FitsMask(bool[] allowed,int at,int[] offsets,int unit)
    {
        for(int k=0;k<offsets.Length;k++)
        {
            if(k!=0&&(k&31)==0)Charge(WorkStage.CoverPrep,unit*(long)Math.Min(32,offsets.Length-k));
            if(!allowed[at+offsets[k]])return false;
        }
        return true;
    }

    private int[] Components(bool[] open,out int[] area)
    {
        int w=_p.Width;
        var component=Enumerable.Repeat(-1,open.Length).ToArray();var q=new int[open.Length];
        var sizes=new List<int>();
        for(int i=0;i<open.Length;i++)
        {
            if(!open[i]||component[i]>=0)continue;
            int head=0,tail=1;q[0]=i;component[i]=sizes.Count;
            while(head<tail)
            {
                int j=q[head++],x=j%w;
                if(x>0)Push(j-1);if(x+1<w)Push(j+1);
                if(j>=w)Push(j-w);if(j+w<open.Length)Push(j+w);
                void Push(int k){if(open[k]&&component[k]<0){component[k]=sizes.Count;q[tail++]=k;}}
            }
            sizes.Add(tail);
        }
        area=sizes.ToArray();return component;
    }

    /// <summary>Only necessary conditions. Keep all potentially feasible original rows and voids.</summary>
    private List<PreparedRow>? PrepareResidual(GraphKey key,BigInteger groups,BigInteger free,BigInteger optional,List<BigInteger> voids,int air)
    {
        if(!_residualFrontiers.TryGetValue(key,out var c))
        {
            Charge(WorkStage.CoverPrep,3100+105L*_p.Width*_height+110L*_groups.Length);
            var open=Open(free);
            var component=Components(open,out var area);
            c=new(open,component,area,Enumerable.Repeat(-1,_groups.Length).ToArray(),groups);
            if(_residualFifo.Count>=12)Forget(_residualFifo[0]);
            _residualFrontiers.Add(key,c);_residualFifo.Add(key);_precheckCalls++;
        }
        bool unprefixed=free==_available;
        while(c.BlockIndex<_ordered.Length)
        {
            var b=_ordered[c.BlockIndex];
            if(c.AnchorIndex==0)Charge(WorkStage.CoverPrep,80L*_wide);
            if((b.Groups&groups)!=0){c.BlockIndex++;continue;}
            var domain=Domain(b);
            while(c.AnchorIndex<domain.Anchors.Length)
            {
                var a=domain.Anchors[c.AnchorIndex];
                Charge(WorkStage.CoverPrep,40+5L*Math.Min(32,domain.Offsets.Length));
                if(!unprefixed&&!FitsMask(c.Open,a.At,domain.Offsets,5)){c.AnchorIndex++;continue;}
                Charge(WorkStage.CoverPrep,65+10L*domain.Offsets.Length+25L*domain.Groups.Length);
                c.Rows.Add(new(b,a,domain));c.Found=true;c.AnchorIndex++;
                foreach(int o in domain.Offsets)c.Covered[a.At+o]=true;
                if(c.Capacity.Length>1)
                    for(int i=0;i<domain.Groups.Length;i++)
                    {
                        int g=domain.Groups[i],component=c.Components[a.At+domain.GroupOffsets[i]];
                        if(c.Forced[g]==-1)c.Forced[g]=component;else if(c.Forced[g]!=component)c.Forced[g]=-2;
                    }
            }
            if(c.Found)c.GroupsWithRow|=b.Groups;
            c.BlockIndex++;c.AnchorIndex=0;c.Found=false;
        }
        if(!c.Done)
        {
            Charge(WorkStage.CoverPrep,450+60L*c.Open.Length+80L*_groups.Length);
            if(c.GroupsWithRow!=_allGroups){_precheckNoGroup++;Forget(key);return null;}
            if(c.Capacity.Length>1)
            {
                for(int g=0;g<c.Forced.Length;g++)
                    if(c.Forced[g]>=0&&(c.Capacity[c.Forced[g]]-=_minimumAreas[g])<0){_precheckComponents++;Forget(key);return null;}
            }
            for(int i=0;i<c.Open.Length;i++)
                if(c.Open[i]&&!c.Covered[i])c.MustVoid|=BigInteger.One<<i;
            if(Pop(c.MustVoid)>air){_precheckUncoverable++;Forget(key);return null;}
            c.MustVoid&=~optional;c.Done=true;
        }
        if(c.MustVoid!=0)voids.RemoveAll(v=>(v&c.MustVoid)!=c.MustVoid);
        if(air==0&&voids.Count==0){_precheckUncoverable++;Forget(key);return null;}
        return c.Rows;
    }
}
