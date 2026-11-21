using System.Numerics;
namespace SmartInventoryArrange.Core;

public sealed partial class Native34Solver
{
    private bool _reuseWordComparer=true;
    // Exact occupancy + remaining-count identity. A lookup may reference the
    // current mutable board; only cloned immutable boards enter the set.
    private readonly struct WordRefillState : IEquatable<WordRefillState>
    {
        private readonly ulong[] _words;
        private readonly BigInteger _remaining;
        private readonly int _hash;
        internal WordRefillState(ulong[] words,BigInteger remaining,int hash){_words=words;_remaining=remaining;_hash=hash;}
        public bool Equals(WordRefillState other)
        {
            if(_remaining!=other._remaining||_words.Length!=other._words.Length)return false;
            for(int i=0;i<_words.Length;i++)if(_words[i]!=other._words[i])return false;
            return true;
        }
        public override bool Equals(object? other)=>other is WordRefillState state&&Equals(state);
        public override int GetHashCode()=>_hash;
    }
    // One route fixes the mixed-radix domain. When the INITIAL complete code
    // fits ulong, every descendant and radix*chosenCount also fits exactly.
    // Large domains retain the original arbitrary-precision representation.
    private readonly struct WordSmallState : IEquatable<WordSmallState>
    {
        private readonly ulong[] _words;
        private readonly ulong _remaining;
        private readonly int _hash;
        internal WordSmallState(ulong[] words,ulong remaining,int hash){_words=words;_remaining=remaining;_hash=hash;}
        public bool Equals(WordSmallState other)
        {
            if(_remaining!=other._remaining||_words.Length!=other._words.Length)return false;
            for(int i=0;i<_words.Length;i++)if(_words[i]!=other._words[i])return false;
            return true;
        }
        public override bool Equals(object? other)=>other is WordSmallState state&&Equals(state);
        public override int GetHashCode()=>_hash;
    }
    private sealed class RefillWordMask
    {
        internal readonly ulong[] Words;
        internal ulong[]?[]? Shifted;
        internal RefillWordMask(ulong[] words){Words=words;}
    }
    private Dictionary<PackedTemplate,RefillWordMask>? _wordMaskCache;
    private int _wordShiftWords,_wordVisited;
    private ulong[]? AlignedRefillMask(RefillWordMask mask,int shift)
    {
        int bits=shift&63;if(bits==0)return mask.Words;
        var cached=mask.Shifted?[bits];if(cached!=null)return cached;
        // Tiny searches keep the scalar loop. Only hot immutable patterns
        // acquire aligned masks; retained payload is capped at 256 KiB/solver.
        if(_wordVisited<128)return null;
        var words=mask.Words;int size=words.Length+((words[words.Length-1]>>(64-bits))!=0?1:0);
        if(_wordShiftWords+size>32768)return null;
        var aligned=new ulong[size];
        for(int i=0;i<words.Length;i++)
        {aligned[i]|=words[i]<<bits;ulong carry=words[i]>>(64-bits);if(carry!=0)aligned[i+1]|=carry;}
        mask.Shifted??=new ulong[]?[64];mask.Shifted[bits]=aligned;_wordShiftWords+=size;return aligned;
    }
    private static bool AlignedWordCollision(ulong[] board,ulong[] mask,int offset)
    {for(int i=0;i<mask.Length;i++)if((board[offset+i]&mask[i])!=0)return true;return false;}
    private static void AlignedWordToggle(ulong[] board,ulong[] mask,int offset)
    {for(int i=0;i<mask.Length;i++)board[offset+i]^=mask[i];}
    private sealed class WordRefillFrame
    {
        internal int Phase,Area,Holes,Last,Hash,First,Next,HoleCell;
        internal BigInteger Remaining;
        internal ulong SmallRemaining;
        internal long PriorSolutions;
        internal bool HoleVisited;
        internal SearchChoice? Undo;
        internal readonly List<SearchChoice> Choices=new();
        internal readonly List<SearchChoice> ChoicePool=new();
    }
    private static void WordPush(List<WordRefillFrame> frames,ref int depth,BigInteger remaining,ulong smallRemaining,int area,int holes,int last,SearchChoice? undo,int holeCell)
    {
        if(depth==frames.Count)frames.Add(new());var frame=frames[depth++];
        frame.Phase=0;frame.Remaining=remaining;frame.SmallRemaining=smallRemaining;frame.Area=area;frame.Holes=holes;frame.Last=last;frame.Undo=undo;frame.HoleCell=holeCell;frame.HoleVisited=false;frame.Next=0;
    }
    private static ulong[] RefillWords(BigInteger bits,int count=0)
    {
        var bytes=bits.ToByteArray(isUnsigned:true);var words=new ulong[count==0?(bytes.Length+7)/8:count];
        for(int i=0;i<bytes.Length;i++)words[i>>3]|=(ulong)bytes[i]<<((i&7)*8);
        return words;
    }
    private static bool WordCollides(ulong[] occupied,ulong[] mask,int shift)
    {
        int word=shift>>6,bits=shift&63;
        for(int i=0;i<mask.Length;i++)
        {
            ulong value=mask[i];
            if((occupied[word+i]&(value<<bits))!=0)return true;
            if(bits!=0)
            {
                ulong carry=value>>(64-bits);
                if(carry!=0&&(occupied[word+i+1]&carry)!=0)return true;
            }
        }
        return false;
    }
    private static void WordToggle(ulong[] occupied,ulong[] mask,int shift)
    {
        int word=shift>>6,bits=shift&63;
        for(int i=0;i<mask.Length;i++)
        {
            ulong value=mask[i];occupied[word+i]^=value<<bits;
            if(bits!=0)
            {
                ulong carry=value>>(64-bits);
                if(carry!=0)occupied[word+i+1]^=carry;
            }
        }
    }
    private static int WordFirstFree(ulong[] occupied)
    {
        for(int i=0;i<occupied.Length;i++)
        {
            ulong free=~occupied[i];if(free==0)continue;uint low=(uint)free;
            return i*64+(low!=0?SmartInventoryArrange.Migration.Compatibility.BitsCompat.TrailingZeroCount(low):32+SmartInventoryArrange.Migration.Compatibility.BitsCompat.TrailingZeroCount((uint)(free>>32)));
        }
        return -1;
    }
    private static int WordStateHash(ulong[] occupied,BigInteger remaining)
    {
        int hash=remaining.GetHashCode();
        unchecked{foreach(ulong word in occupied){hash=(hash*16777619)^(int)word;hash=(hash*16777619)^(int)(word>>32);}}
        return hash;
    }
    private static int WordSmallHash(ulong[] occupied,ulong remaining)
    {
        int hash=unchecked((int)remaining^(int)(remaining>>32));
        unchecked{foreach(ulong word in occupied){hash=(hash*16777619)^(int)word;hash=(hash*16777619)^(int)(word>>32);}}
        return hash;
    }
    private IEnumerable<SearchTick> EnumerateWordRefill(string order,bool whole)
    {
        int W=_p.Width,H=_p.Height;BigInteger full=(BigInteger.One<<checked(W*H))-1,initial=0;
        for(int y=0;y<H;y++)for(int x=0;x<W;x++)if(!_p.Usable[x,y])initial|=BigInteger.One<<(y*W+x);
        foreach(var c in Cells(_p.Fixed))initial|=BigInteger.One<<(c.Y*W+c.X);
        var groups=OrderedFamilies(order);
        var counts=groups.Select(g=>g.Items.Length).ToArray();var patterns=new List<(int Count,PackedTemplate P)>[groups.Length];
        var radix=new BigInteger[groups.Length];BigInteger multiplier=1,code=0;
        for(int gi=0;gi<groups.Length;gi++)
        {
            radix[gi]=multiplier;code+=multiplier*counts[gi];multiplier*=counts[gi]+1;patterns[gi]=new();
            foreach(int count in whole?new[]{counts[gi]}:Enumerable.Range(1,counts[gi]).Reverse())
                foreach(var t in Templates(groups[gi].Items.Take(count).ToArray(),"portrait"))patterns[gi].Add((count,Pack(t)));
            patterns[gi]=patterns[gi].OrderByDescending(t=>t.Count).ThenBy(t=>t.P.T.Rows).ThenBy(t=>t.P.T.Landscape).ThenBy(t=>t.P.T.Height).ThenBy(t=>t.P.T.Width).ToList();
        }
        var anchors=groups.Select(g=>g.Items.Any(Anchor)?0:1).ToArray();var path=new List<SearchChoice>();
        bool small=code<=ulong.MaxValue;var smallRadix=small?radix.Select(n=>(ulong)n).ToArray():Array.Empty<ulong>();
        using var memo=new WordRefillMemo((W*H+63)/64,small,UseBoundedCopyFastPaths);long solutions=0;
        var occupied=RefillWords(initial,(W*H+63)/64);
        if((W*H&63)!=0)occupied[occupied.Length-1]|=ulong.MaxValue<<(W*H&63);
        var maskWords=_wordMaskCache??=new(SmartInventoryArrange.Migration.Compatibility.ManagedReferenceComparer<PackedTemplate>.Instance);
        var wordPatterns=new (int Count,PackedTemplate P,RefillWordMask Mask)[patterns.Length][];
        for(int gi=0;gi<patterns.Length;gi++)
        {
            wordPatterns[gi]=new (int,PackedTemplate,RefillWordMask)[patterns[gi].Count];
            for(int k=0;k<patterns[gi].Count;k++)
            {
                var entry=patterns[gi][k];if(!maskWords.TryGetValue(entry.P,out var mask))maskWords.Add(entry.P,mask=new(RefillWords(entry.P.Bits)));
                wordPatterns[gi][k]=(entry.Count,entry.P,mask);
            }
        }
        // Patterns are already sorted by descending Count. A remaining-count
        // lookup skips only the same ineligible prefix that the original loop
        // checked entry by entry; every eligible template keeps its old order.
        var firstPattern=new int[groups.Length][];
        for(int gi=0;gi<groups.Length;gi++)
        {
            var entries=wordPatterns[gi];var first=new int[counts[gi]+1];int at=0;
            for(int remaining=counts[gi];remaining>=0;remaining--)
            {while(at<entries.Length&&entries[at].Count>remaining)at++;first[remaining]=at;}
            firstPattern[gi]=first;
        }
        void ToggleCached(PackedTemplate pattern,int shift)
        {
            var mask=maskWords[pattern];var aligned=AlignedRefillMask(mask,shift);
            if(aligned!=null)AlignedWordToggle(occupied,aligned,shift>>6);else WordToggle(occupied,mask.Words,shift);
        }
        var working=new SearchTick(null);
        Placement[] Materialize(SearchChoice c)
        {
            var qs=c.Pattern.T.Items;var q=new Placement[qs.Length];for(int i=0;i<qs.Length;i++){var item=groups![c.Gi].Items[c.Offset+i];q[i]=At(item,qs[i].X+c.X,qs[i].Y+c.Y,_legalOrientations[item.StableId][qs[i].Mask.Signature]);}return q;
        }
        Placement[] MaterializePath()
        {
            int count=0;
            foreach(var c in path)count+=c.Pattern.T.Items.Length;
            var result=new Placement[count];int at=0;
            foreach(var c in path)
            {
                var poses=c.Pattern.T.Items;
                for(int i=0;i<poses.Length;i++)
                {
                    var item=groups[c.Gi].Items[c.Offset+i];
                    var pose=poses[i];
                    result[at++]=At(item,pose.X+c.X,pose.Y+c.Y,_legalOrientations[item.StableId][pose.Mask.Signature]);
                }
            }
            return result;
        }
        bool singleArray=_runtimeTarget;
        int Compare(SearchChoice a,SearchChoice b)
        {
            int c=a.Continuation.CompareTo(b.Continuation);if(c!=0)return c;c=a.Anchor.CompareTo(b.Anchor);if(c!=0)return c;
            c=b.Count.CompareTo(a.Count);if(c!=0)return c;c=a.Pattern.T.Rows.CompareTo(b.Pattern.T.Rows);if(c!=0)return c;
            c=a.Pattern.T.Landscape.CompareTo(b.Pattern.T.Landscape);if(c!=0)return c;c=a.Gi.CompareTo(b.Gi);if(c!=0)return c;
            c=CompareWordChoiceKeys(a,b,groups);return c!=0?c:a.Sequence.CompareTo(b.Sequence);
        }
        // Hoist the SAME closure-backed comparison once per route. It still
        // reads the current choices' Offset and culture on every comparison;
        // no unproven per-cell static order is introduced. Empty/singleton
        // lists invoke no comparison in the original Sort either.
        Comparison<SearchChoice>? reusedComparison=_reuseWordComparer?Compare:null;
        // Explicit frames keep the identical preorder but avoid allocating a
        // recursive iterator/state-machine object for every visited node.
        var frames=new List<WordRefillFrame>();int depth=0,retainedChoices=0;
        void Pop(WordRefillFrame frame)
        {
            if(frame.Undo is {} move)
            {
                ToggleCached(move.Pattern,move.Y*W+move.X);
                path.RemoveAt(path.Count-1);counts[move.Gi]+=move.Count;
            }
            else if(frame.HoleCell>=0){occupied[frame.HoleCell>>6]^=1UL<<(frame.HoleCell&63);}
            frame.Undo=null;frame.Choices.Clear();depth--;
        }
        int leftArea=groups.Sum(g=>g.Items.Sum(i=>i.Area)),holes=W*H-CountBits(initial)-leftArea;
        if(holes<0)yield break;
        WordPush(frames,ref depth,small?default:code,small?(ulong)code:0,leftArea,holes,-1,null,-1);
        while(depth>0)
        {
            var frame=frames[depth-1];
            if(frame.Phase==0)
            {frame.Phase=1;if(_wordVisited<128)_wordVisited++;yield return working;continue;}
            if(frame.Phase==1)
            {
                if(frame.Area==0)
                {
                    solutions++;frame.Phase=3;
                    var layout=singleArray?MaterializePath():path.SelectMany(Materialize).ToArray();
                    yield return new(layout);
                    continue;
                }
                frame.Hash=small?WordSmallHash(occupied,frame.SmallRemaining):WordStateHash(occupied,frame.Remaining);
                if(memo.Contains(occupied,frame.SmallRemaining,frame.Remaining,frame.Hash)){Pop(frame);continue;}
                int first=WordFirstFree(occupied);if(first<0){Pop(frame);continue;}
                frame.First=first;int fx=first%W,fy=first/W;frame.PriorSolutions=solutions;
                var choices=frame.Choices;choices.Clear();
                for(int gi=0;gi<groups.Length;gi++)if(counts[gi]>0)
                {
                    var entries=wordPatterns[gi];
                    for(int pi=firstPattern[gi][counts[gi]];pi<entries.Length;pi++)
                    {
                    var entry=entries[pi];var packed=entry.P;var t=packed.T;int x=fx-packed.First.X,y=fy-packed.First.Y;
                    if(x<0||y<0||x+t.Width>W||y+t.Height>H)continue;
                    int shift=y*W+x;var aligned=AlignedRefillMask(entry.Mask,shift);
                    if(aligned!=null?AlignedWordCollision(occupied,aligned,shift>>6):WordCollides(occupied,entry.Mask.Words,shift))continue;
                    int index=choices.Count;SearchChoice choice;
                    if(index<frame.ChoicePool.Count)choice=frame.ChoicePool[index];
                    else
                    {
                        choice=new();
                        // Bound the retained pool for one route; overflow keeps
                        // the original allocation behavior, never drops choices.
                        if(retainedChoices<8192){frame.ChoicePool.Add(choice);retainedChoices++;}
                    }
                    choice.Gi=gi;choice.Count=entry.Count;choice.X=x;choice.Y=y;choice.Offset=groups[gi].Items.Length-counts[gi];choice.Pattern=packed;choice.Anchor=anchors[gi];choice.Continuation=gi==frame.Last?0:1;choice.Sequence=index;choice.TieKey=null;
                    choices.Add(choice);
                    }
                }
                if(reusedComparison!=null){if(choices.Count>1)choices.Sort(reusedComparison);}
                else choices.Sort(Compare);
                frame.Phase=2;continue;
            }
            if(frame.Phase==2)
            {
                if(frame.Next<frame.Choices.Count)
                {
                    var c=frame.Choices[frame.Next++];
                    counts[c.Gi]-=c.Count;path.Add(c);ToggleCached(c.Pattern,c.Y*W+c.X);
                    WordPush(frames,ref depth,small?default:frame.Remaining-radix[c.Gi]*c.Count,small?frame.SmallRemaining-smallRadix[c.Gi]*(ulong)c.Count:0,frame.Area-groups[c.Gi].Items[0].Area*c.Count,frame.Holes,c.Gi,c,-1);continue;
                }
                if(frame.Holes>0&&!frame.HoleVisited)
                {
                    frame.HoleVisited=true;int first=frame.First;occupied[first>>6]^=1UL<<(first&63);
                    WordPush(frames,ref depth,frame.Remaining,frame.SmallRemaining,frame.Area,frame.Holes-1,frame.Last,null,first);continue;
                }
                if(frame.PriorSolutions==solutions)
                {
                    memo.Add(occupied,frame.SmallRemaining,frame.Remaining,frame.Hash);
                }
            }
            Pop(frame);
        }
    }
}
