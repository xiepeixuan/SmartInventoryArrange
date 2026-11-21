using System.Numerics;
namespace SmartInventoryArrange.Core;

public sealed partial class DefaultBlockSegmentGenerator
{
    /// <summary>Algorithm X using cached placement/conflict row bitsets, not scalar DLX unlink storms.</summary>
    private sealed class BitsetCoverGraph
    {
        private readonly int[] _cell;
        private readonly List<(Block B,int X,int Y)> _rows=new();
        private readonly int[][] _rowColumns;
        private readonly ulong[][] _columnRows,_conflicts,_primaryByRow;
        private readonly ulong[] _initialPrimary;
        private readonly ulong[][] _active,_uncovered,_scratch;
        private readonly int[] _groups,_cellsByRarity,_chosen;
        private readonly int _rowWords,_columnWords;
        private long _words;
        private static int Low(ulong x)
        {
            int n=0;if((x&0xffffffffUL)==0){n+=32;x>>=32;}if((x&0xffffUL)==0){n+=16;x>>=16;}
            if((x&0xffUL)==0){n+=8;x>>=8;}if((x&15UL)==0){n+=4;x>>=4;}if((x&3UL)==0){n+=2;x>>=2;}return n+((x&1UL)==0?1:0);
        }
        private static int Count(ulong x)
        {
            x-=((x>>1)&0x5555555555555555UL);x=(x&0x3333333333333333UL)+((x>>2)&0x3333333333333333UL);
            return(int)((((x+(x>>4))&0x0f0f0f0f0f0f0f0fUL)*0x0101010101010101UL)>>56);
        }
        private static void Set(ulong[] bits,int i)=>bits[i>>6]|=1UL<<(i&63);
        private static bool Has(ulong[] bits,int i)=>(bits[i>>6]&(1UL<<(i&63)))!=0;
        private static bool Empty(ulong[] bits){for(int i=0;i<bits.Length;i++)if(bits[i]!=0)return false;return true;}
        public BitsetCoverGraph(DefaultBlockSegmentGenerator owner,BigInteger usedGroups,BigInteger occupied,BigInteger optional,
            IReadOnlyList<PreparedRow> prepared)
        {
            int size=owner._p.Width*owner._height;
            owner.Charge(WorkStage.Graph,2900+135L*owner._wide*size+130L*owner._groups.Length);
            _cell=Enumerable.Repeat(-1,size).ToArray();var gm=Enumerable.Repeat(-1,owner._groups.Length).ToArray();
            var primary=new List<bool>();var cellcols=new List<int>();var groupcols=new List<int>();
            var free=(owner._available&~occupied).ToByteArray(isUnsigned:true);
            var opt=optional.ToByteArray(isUnsigned:true);
            for(int i=0;i<size;i++)if((i>>3)<free.Length&&(free[i>>3]&(1<<(i&7)))!=0)
            {_cell[i]=primary.Count;cellcols.Add(primary.Count);primary.Add((i>>3)>=opt.Length||(opt[i>>3]&(1<<(i&7)))==0);}
            for(int i=0;i<gm.Length;i++)if(((usedGroups>>i)&BigInteger.One)==0){gm[i]=primary.Count;groupcols.Add(primary.Count);primary.Add(true);}
            _columnWords=(primary.Count+63)/64;_initialPrimary=new ulong[_columnWords];
            for(int c=0;c<primary.Count;c++)if(primary[c])Set(_initialPrimary,c);
            int depth=owner._groups.Length+2, rw=(prepared.Count+63)/64;
            owner.Charge(WorkStage.Graph,300+55L*prepared.Count);
            long incidence=0;
            foreach(var r in prepared)incidence+=r.B.Area+r.Domain.Groups.Length;
            // A matrix that cannot fit in this turn is not partially allocated
            // and thrown away. The completed row frontier remains reusable.
            owner.Charge(WorkStage.Graph,1800+240L*(primary.Count+prepared.Count+depth)+
                10L*primary.Count*rw+4L*prepared.Count*_columnWords+
                depth*(9L*rw+4L*_columnWords)+22L*incidence);
            var rowcols=new List<int[]>();
            foreach(var row in prepared)
            {
                var b=row.B;var a=row.A;var domain=row.Domain;
                var cols=new int[b.Area+domain.Groups.Length];int n=0;
                foreach(int g in domain.Groups)cols[n++]=gm[g];
                foreach(int offset in domain.Offsets)cols[n++]=_cell[a.At+offset];
                _rows.Add((b,a.X,a.Y));rowcols.Add(cols);
            }
            _rowColumns=rowcols.ToArray();_rowWords=(_rows.Count+63)/64;
            _columnRows=Enumerable.Range(0,primary.Count).Select(_=>new ulong[_rowWords]).ToArray();
            _primaryByRow=Enumerable.Range(0,_rows.Count).Select(_=>new ulong[_columnWords]).ToArray();
            var rowCounts=new int[primary.Count];
            for(int r=0;r<_rows.Count;r++)foreach(int c in _rowColumns[r])
            {Set(_columnRows[c],r);rowCounts[c]++;if(primary[c])Set(_primaryByRow[r],c);}
            // Bound only cache memory, not the placements or the search space.
            bool cacheConflicts=(long)_rows.Count*_rowWords*8<=64*1024*1024;
            _conflicts=cacheConflicts?new ulong[_rows.Count][]:Array.Empty<ulong[]>();
            _groups=groupcols.ToArray();
            _cellsByRarity=cellcols.Where(c=>primary[c]).OrderBy(c=>rowCounts[c]).ThenBy(c=>c).ToArray();
            _active=Enumerable.Range(0,depth).Select(_=>new ulong[_rowWords]).ToArray();
            _uncovered=Enumerable.Range(0,depth).Select(_=>new ulong[_columnWords]).ToArray();
            _scratch=Enumerable.Range(0,depth).Select(_=>new ulong[_rowWords]).ToArray();_chosen=new int[depth];
        }
        public bool Solve(DefaultBlockSegmentGenerator owner,BigInteger space,bool flexible=false)
        {
            owner.Charge(WorkStage.Cover,800+8L*(_rowWords+_columnWords));
            var active=_active[0];for(int i=0;i<active.Length;i++)active[i]=ulong.MaxValue;
            if(_rows.Count%64!=0&&active.Length>0)active[active.Length-1]=(1UL<<(_rows.Count%64))-1;
            if(flexible)
            {
                // All groups still occur exactly once, all cells still reject
                // overlaps. Only the choice of which cells are air is left free.
                Array.Clear(_uncovered[0],0,_columnWords);
                foreach(int g in _groups)Set(_uncovered[0],g);
            }
            else Array.Copy(_initialPrimary,_uncovered[0],_columnWords);
            while(space!=0)
            {
                owner.Charge(WorkStage.Cover,175L*owner._wide+5L*_rowWords);
                int at=First(space);space&=~(BigInteger.One<<at);int c=_cell[at];if(c<0)throw new InvalidOperationException("Bit cover void outside board");
                for(int i=0;i<_rowWords;i++)active[i]&=~_columnRows[c][i];
                _uncovered[0][c>>6]&=~(1UL<<(c&63));
            }
            long before=_words;bool result=Visit(owner,0,flexible);owner._matrixWords+=_words-before;return result;
        }
        private bool Visit(DefaultBlockSegmentGenerator owner,int depth,bool flexible)
        {
            if(owner._hit)return false;owner._nodes++;
            owner.Charge(WorkStage.Cover,320+4L*_columnWords);
            var uncovered=_uncovered[depth];var active=_active[depth];
            if(Empty(uncovered))
            {
                bool captured=false;owner.WithPrefix(()=>
                {
                    owner.Charge(WorkStage.Witness,700+180L*owner._p.Items.Count);
                    int before=owner._placed.Count;
                    for(int i=0;i<depth;i++){var p=_rows[_chosen[i]];foreach(var q in p.B.Slots)owner._placed.Add(q with{X=q.X+p.X,Y=q.Y+p.Y});}
                    bool ok=owner.Capture();captured=ok;owner._placed.RemoveRange(before,owner._placed.Count-before);return ok;
                });return captured;
            }
            int best=-1,bestCount=int.MaxValue;
            bool Consider(int c)
            {
                owner.Charge(WorkStage.Cover,42);
                if(!Has(uncovered,c))return false;
                int count=0;
                for(int w=0;w<_rowWords;w++)
                {
                    if((w&15)==0)owner.Charge(WorkStage.Cover,11L*Math.Min(16,_rowWords-w));
                    count+=Count(active[w]&_columnRows[c][w]);_words++;if(count>=bestCount)break;
                }
                if(count<bestCount){best=c;bestCount=count;}return bestCount<=1;
            }
            foreach(int c in _groups)if(Consider(c))break;
            // Search order only: every group and the board's first free cell are candidates.
            // A few initially scarce cells expose narrow residual corners without O(cells*rows) rescans.
            if(!flexible&&bestCount>1)
            {
                for(int w=0;w<uncovered.Length;w++)if(uncovered[w]!=0){Consider(w*64+Low(uncovered[w]));break;}
                int scanned=0;foreach(int c in _cellsByRarity)
                {
                    owner.Charge(WorkStage.Cover,29);
                    if(Has(uncovered,c)){if(Consider(c)||++scanned>=12)break;}
                }
            }
            if(best<0||bestCount==0)return false;
            bool witnessed=false;
            for(int w=0;w<_rowWords;w++)
            {
                if((w&31)==0)owner.Charge(WorkStage.Cover,6L*Math.Min(32,_rowWords-w));
                ulong possibilities=active[w]&_columnRows[best][w];
                while(possibilities!=0)
                {
                    int row=w*64+Low(possibilities);possibilities&=possibilities-1;
                    if(!owner.Spend())return witnessed;_chosen[depth]=row;
                    owner.Charge(WorkStage.Cover,85+6L*_rowWords+5L*_columnWords);
                    ulong[] conflicts;
                    if(_conflicts.Length>0&&_conflicts[row]!=null)conflicts=_conflicts[row];
                    else
                    {
                        owner.Charge(WorkStage.Cover,90+5L*_rowWords*_rowColumns[row].Length);
                        conflicts=_conflicts.Length>0?new ulong[_rowWords]:_scratch[depth];
                        if(_conflicts.Length==0)Array.Clear(conflicts,0,conflicts.Length);
                        foreach(int c in _rowColumns[row])for(int j=0;j<_rowWords;j++)conflicts[j]|=_columnRows[c][j];
                        if(_conflicts.Length>0)_conflicts[row]=conflicts;
                    }
                    for(int j=0;j<_rowWords;j++)_active[depth+1][j]=active[j]&~conflicts[j];
                    for(int j=0;j<_columnWords;j++)_uncovered[depth+1][j]=uncovered[j]&~_primaryByRow[row][j];
                    _words+=_rowWords+_columnWords;witnessed|=Visit(owner,depth+1,flexible);if(owner._hit)return witnessed;
                }
            }
            return witnessed;
        }
    }
}
