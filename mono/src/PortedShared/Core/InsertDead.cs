using System.Buffers;
namespace SmartInventoryArrange.Core;

public sealed partial class Native34Solver
{
    // Disjoint bit fields encode the same vector as the former mixed-radix
    // integer. Field widths are fixed when this route starts. The working
    // vector changes only with the existing DFS push/pop; the memo owns copies.
    private sealed class InsertCounts
    {
        private readonly int[] _offsets;
        private readonly ulong[] _masks;
        internal readonly ulong[] Words;
        internal InsertCounts(int[] initial)
        {
            _offsets=new int[initial.Length];_masks=new ulong[initial.Length];
            int total=0;
            for(int i=0;i<initial.Length;i++)
            {
                int b=1;for(int n=initial[i]>>1;n!=0;n>>=1)b++;
                _offsets[i]=total;_masks[i]=(1UL<<b)-1;total=checked(total+b);
            }
            Words=new ulong[(total+63)/64];
            for(int i=0;i<initial.Length;i++)Set(i,initial[i]);
        }
        internal void Set(int i,int value)
        {
            int at=_offsets[i],word=at>>6,shift=at&63;
            ulong mask=_masks[i],v=(uint)value;
            Words[word]=(Words[word]&~(mask<<shift))|(v<<shift);
            if(shift==0)return;
            ulong carry=mask>>(64-shift);
            if(carry!=0)Words[word+1]=(Words[word+1]&~carry)|(v>>(64-shift));
        }
        internal int StateHash(ulong[] board)
        {
            int h=17;
            unchecked
            {
                foreach(ulong count in Words){h=(h*16777619)^(int)count;h=(h*16777619)^(int)(count>>32);}
                foreach(ulong word in board){h=(h*16777619)^(int)word;h=(h*16777619)^(int)(word>>32);}
            }
            return h;
        }
    }

    // The occupancy and count lanes form an exact key, never a probabilistic
    // fingerprint. The table is not enumerated. A different bucket hash cannot
    // change membership, the 60,000 unique-state cap or the traversal order.
    private sealed class InsertDead : IDisposable
    {
        private const int Limit=60000,SlabBits=8,SlabSize=1<<SlabBits;
        private readonly int _width,_countWords,_stride;
        private int _bucketSize,_capacity;
        private readonly List<ulong[]> _rows=new();
        private int[] _buckets=Array.Empty<int>(),_hashes=Array.Empty<int>();
        internal int Count {get;private set;}
        internal InsertDead(int width,int countWords){_width=width;_countWords=countWords;_stride=checked(width+countWords);}
        private static int Bucket(int hash,int mask)
        {
            uint value=unchecked((uint)hash*0x9E3779B9U);
            return (int)((value^(value>>16))&(uint)mask);
        }
        private bool Matches(int index,ulong[] board,ulong[] counts,int hash)
        {
            if(_hashes[index]!=hash)return false;
            var stored=_rows[index>>SlabBits];int offset=(index&(SlabSize-1))*_stride;
            return stored.AsSpan(offset,_width).SequenceEqual(board)&&stored.AsSpan(offset+_width,_countWords).SequenceEqual(counts);
        }
        internal bool Contains(ulong[] board,ulong[] counts,int hash)
        {
            if(Count==0)return false;int mask=_bucketSize-1,slot=Bucket(hash,mask);
            while(_buckets[slot]!=0)
            {
                if(Matches(_buckets[slot]-1,board,counts,hash))return true;
                slot=(slot+1)&mask;
            }
            return false;
        }
        private void Grow()
        {
            int size=_bucketSize==0?128:_bucketSize*2;
            var buckets=ArrayPool<int>.Shared.Rent(size);Array.Clear(buckets,0,size);
            int mask=size-1;
            for(int i=0;i<Count;i++)
            {
                int slot=Bucket(_hashes[i],mask);while(buckets[slot]!=0)slot=(slot+1)&mask;buckets[slot]=i+1;
            }
            Release(ref _buckets);_buckets=buckets;_bucketSize=size;
            int capacity=size/2;
            if(_capacity>=capacity)return;
            var next=ArrayPool<int>.Shared.Rent(capacity);
            Array.Copy(_hashes,0,next,0,Count);
            Release(ref _hashes);_hashes=next;_capacity=capacity;
        }
        private static void Release(ref int[] a)
        {
            if(a.Length!=0){ArrayPool<int>.Shared.Return(a);a=Array.Empty<int>();}
        }
        public void Dispose()
        {
            Release(ref _buckets);Release(ref _hashes);
            foreach(var slab in _rows)
                ArrayPool<ulong>.Shared.Return(slab);
            _rows.Clear();Count=_capacity=_bucketSize=0;
        }
        internal void Add(ulong[] board,ulong[] counts,int hash)
        {
            if(Count>=Limit)return;
            if(_bucketSize==0)Grow();
            int mask=_bucketSize-1,slot=Bucket(hash,mask);
            while(_buckets[slot]!=0)
            {
                if(Matches(_buckets[slot]-1,board,counts,hash))return;
                slot=(slot+1)&mask;
            }
            if(Count==_capacity)
            {
                Grow();mask=_bucketSize-1;slot=Bucket(hash,mask);while(_buckets[slot]!=0)slot=(slot+1)&mask;
            }
            int index=Count,slab=index>>SlabBits,offset=(index&(SlabSize-1))*_stride;
            if(slab==_rows.Count)
            {
                int length=checked(SlabSize*_stride);
                _rows.Add(ArrayPool<ulong>.Shared.Rent(length));
            }
            Array.Copy(board,0,_rows[slab],offset,_width);
            Array.Copy(counts,0,_rows[slab],offset+_width,_countWords);
            _hashes[index]=hash;_buckets[slot]=index+1;Count++;
        }
    }
}

