namespace SmartInventoryArrange.Core;

public sealed partial class Native34Solver
{
    private bool _budgetedInsertWords;
    private sealed class InsertFrame
    {
        internal int Phase,Area,Holes,Last,Hash,First,Next,HoleCell;
        internal long Prior;
        internal bool HoleVisited;
        internal SearchChoice? Undo;
        internal readonly List<SearchChoice> Choices=new();
        internal readonly List<SearchChoice> Pool=new();
    }
    private IEnumerable<SearchTick> EnumerateInsertWords(string order,bool whole)
    {
        int W=_p.Width,H=_p.Height,cells=checked(W*H);
        var occupied=PlacementProbeBoard(_p.Fixed);
        int blocked=0;
        foreach(ulong word in occupied)blocked+=SmartInventoryArrange.Migration.Compatibility.BitsCompat.PopCount((uint)word)+
            SmartInventoryArrange.Migration.Compatibility.BitsCompat.PopCount((uint)(word>>32));
        if((cells&63)!=0)occupied[occupied.Length-1]|=ulong.MaxValue<<(cells&63);
        var groups=OrderedFamilies(order);
        var counts=groups.Select(g=>g.Items.Length).ToArray();
        var patterns=new (int Count,PackedTemplate P,ulong[] Mask)[groups.Length][];
        var masks=new Dictionary<PackedTemplate,ulong[]>(SmartInventoryArrange.Migration.Compatibility.ManagedReferenceComparer<PackedTemplate>.Instance);
        for(int gi=0;gi<groups.Length;gi++)
        {
            var entries=new List<(int Count,PackedTemplate P)>();
            for(int count=counts[gi];count>=(whole?counts[gi]:1);count--)
                foreach(var t in Templates(groups[gi].Items.Take(count).ToArray(),"portrait"))
                {
                    if(_insertionWork!=null)ChargeInsert(InsertWork.Stage.TemplatePacking,t.Items.Sum(x=>x.Mask.Area));
                    entries.Add((count,Pack(t)));
                }
            ChargeInsert(InsertWork.Stage.TemplateOrder,entries.Count);
            entries=entries.OrderByDescending(e=>e.Count).ThenBy(e=>e.P.T.Rows).ThenBy(e=>e.P.T.Landscape)
                .ThenBy(e=>e.P.T.Height).ThenBy(e=>e.P.T.Width).ToList();
            var poses=new (int,PackedTemplate,ulong[])[entries.Count];
            for(int i=0;i<entries.Count;i++)
            {
                var entry=entries[i];
                if(!masks.TryGetValue(entry.P,out var mask))masks.Add(entry.P,mask=RefillWords(entry.P.Bits));
                poses[i]=(entry.Count,entry.P,mask);
            }
            patterns[gi]=poses;
        }
        var anchors=groups.Select(g=>g.Items.Any(Anchor)?0:1).ToArray();
        var countKey=new InsertCounts(counts);
        using var dead=new InsertDead(occupied.Length,countKey.Words.Length);
        var path=new List<SearchChoice>();
        var frames=new List<InsertFrame>();
        int depth=0,retained=0;
        long solutions=0;
        var node=new SearchTick(null);
        var comparison=Comparer<SearchChoice>.Create(Compare);
        int Compare(SearchChoice a,SearchChoice b)
        {
            int c=a.Continuation.CompareTo(b.Continuation);if(c!=0)return c;c=a.Anchor.CompareTo(b.Anchor);if(c!=0)return c;
            c=b.Count.CompareTo(a.Count);if(c!=0)return c;c=a.Pattern.T.Rows.CompareTo(b.Pattern.T.Rows);if(c!=0)return c;
            c=a.Pattern.T.Landscape.CompareTo(b.Pattern.T.Landscape);if(c!=0)return c;c=a.Gi.CompareTo(b.Gi);if(c!=0)return c;
            c=CompareWordChoiceKeys(a,b,groups);return c!=0?c:a.Sequence.CompareTo(b.Sequence);
        }
        void Push(int area,int holes,int last,SearchChoice? undo,int hole)
        {
            if(depth==frames.Count)frames.Add(new());
            var f=frames[depth++];
            f.Phase=0;f.Area=area;f.Holes=holes;f.Last=last;f.HoleCell=hole;
            f.Undo=undo;f.HoleVisited=false;f.Next=0;
        }
        void Pop(InsertFrame f)
        {
            if(f.Undo is {} move)
            {
                WordToggle(occupied,masks[move.Pattern],move.Y*W+move.X);
                path.RemoveAt(path.Count-1);counts[move.Gi]+=move.Count;countKey.Set(move.Gi,counts[move.Gi]);
            }
            else if(f.HoleCell>=0)occupied[f.HoleCell>>6]^=1UL<<(f.HoleCell&63);
            f.Undo=null;f.Choices.Clear();depth--;
        }
        Placement[] Materialize()
        {
            int size=0;for(int i=0;i<path.Count;i++)size+=path[i].Pattern.T.Items.Length;
            var result=new Placement[size];int at=0;
            foreach(var c in path)
            {
                var qs=c.Pattern.T.Items;
                for(int i=0;i<qs.Length;i++)
                {
                    var item=groups[c.Gi].Items[c.Offset+i];
                    result[at++]=At(item,qs[i].X+c.X,qs[i].Y+c.Y,_legalOrientations[item.StableId][qs[i].Mask.Signature]);
                }
            }
            return result;
        }
        int area=groups.Sum(g=>g.Items.Sum(i=>i.Area)),air=cells-blocked-area;
        if(air<0)yield break;
        Push(area,air,-1,null,-1);
        while(depth>0)
        {
            var f=frames[depth-1];
            if(f.Phase==0){f.Phase=1;yield return node;continue;}
            if(f.Phase==1)
            {
                if(f.Area==0)
                {
                    ChargeInsert(InsertWork.Stage.CandidateKey,_p.Items.Count);
                    solutions++;f.Phase=3;yield return new(Materialize());continue;
                }
                f.Hash=countKey.StateHash(occupied);
                if(dead.Contains(occupied,countKey.Words,f.Hash)){Pop(f);continue;}
                int first=WordFirstFree(occupied);if(first<0){Pop(f);continue;}
                f.First=first;f.Prior=solutions;
                int fx=first%W,fy=first/W;var choices=f.Choices;
                for(int gi=0;gi<groups.Length;gi++)if(counts[gi]>0)
                {
                    if(_insertionWork!=null)ChargeInsert(InsertWork.Stage.RouteChoices,patterns[gi].Length);
                    foreach(var entry in patterns[gi])
                    {
                        if(entry.Count>counts[gi])continue;
                        var packed=entry.P;var t=packed.T;
                        int x=fx-packed.First.X,y=fy-packed.First.Y;
                        if(x<0||y<0||x+t.Width>W||y+t.Height>H||WordCollides(occupied,entry.Mask,y*W+x))continue;
                        int at=choices.Count;
                        SearchChoice c;
                        if(at<f.Pool.Count)c=f.Pool[at];
                        else
                        {
                            c=new();
                            if(retained<8192){f.Pool.Add(c);retained++;}
                        }
                        c.Gi=gi;c.Count=entry.Count;c.X=x;c.Y=y;c.Offset=groups[gi].Items.Length-counts[gi];
                        c.Pattern=packed;c.Anchor=anchors[gi];c.Continuation=gi==f.Last?0:1;c.Sequence=at;c.TieKey=null;
                        choices.Add(c);
                    }
                }
                ChargeInsert(InsertWork.Stage.ChoiceOrder,choices.Count);
                if(choices.Count>1)choices.Sort(comparison);
                f.Phase=2;continue;
            }
            if(f.Phase==2)
            {
                if(f.Next<f.Choices.Count)
                {
                    var c=f.Choices[f.Next++];
                    counts[c.Gi]-=c.Count;countKey.Set(c.Gi,counts[c.Gi]);path.Add(c);
                    WordToggle(occupied,masks[c.Pattern],c.Y*W+c.X);
                    Push(f.Area-groups[c.Gi].Items[0].Area*c.Count,f.Holes,c.Gi,c,-1);continue;
                }
                if(f.Holes>0&&!f.HoleVisited)
                {
                    f.HoleVisited=true;
                    int first=f.First;occupied[first>>6]^=1UL<<(first&63);
                    Push(f.Area,f.Holes-1,f.Last,null,first);continue;
                }
                if(f.Prior==solutions)dead.Add(occupied,countKey.Words,f.Hash);
            }
            Pop(f);
        }
    }
}

