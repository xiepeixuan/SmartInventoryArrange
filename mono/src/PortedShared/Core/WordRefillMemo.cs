using System.Numerics;
using System.Buffers;

namespace SmartInventoryArrange.Core;

public sealed partial class Native34Solver
{
    // A route-local exact set, not a fingerprint cache. Store immutable board
    // copies in small slabs rather than one array object per failed state.
    // Neither bucket order nor storage order is consumed by search.
    private sealed class WordRefillMemo : IDisposable
    {
        private const int Limit=60000,SlabBits=5,SlabSize=1<<SlabBits;
        private readonly int _words;
        private readonly bool _small,_rent;
        private int _bucketSize,_capacity;
        private readonly List<ulong[]> _boards=new();
        private int[] _buckets=Array.Empty<int>(),_hashes=Array.Empty<int>();
        private ulong[] _smallCounts=Array.Empty<ulong>();
        private BigInteger[] _bigCounts=Array.Empty<BigInteger>();
        internal int Count {get;private set;}
        internal WordRefillMemo(int words,bool small,bool rent=false){_words=words;_small=small;_rent=rent;}
        private static int Bucket(int hash,int mask)
        {
            uint value=unchecked((uint)hash*0x9E3779B9U);
            return (int)((value^(value>>16))&(uint)mask);
        }
        private bool Matches(int index,ulong[] board,ulong smallCount,BigInteger bigCount,int hash)
        {
            if(_hashes[index]!=hash||(_small?_smallCounts[index]!=smallCount:_bigCounts[index]!=bigCount))return false;
            var stored=_boards[index>>SlabBits];int offset=(index&(SlabSize-1))*_words;
            for(int i=0;i<_words;i++)if(stored[offset+i]!=board[i])return false;
            return true;
        }
        internal bool Contains(ulong[] board,ulong smallCount,BigInteger bigCount,int hash)
        {
            if(Count==0)return false;int mask=_bucketSize-1,slot=Bucket(hash,mask);
            while(_buckets[slot]!=0)
            {
                if(Matches(_buckets[slot]-1,board,smallCount,bigCount,hash))return true;
                slot=(slot+1)&mask;
            }
            return false;
        }
        private void Grow()
        {
            int size=_bucketSize==0?128:_bucketSize*2;
            var buckets=_rent?ArrayPool<int>.Shared.Rent(size):new int[size];
            if(_rent)Array.Clear(buckets,0,size);
            int mask=size-1;
            for(int i=0;i<Count;i++)
            {
                int slot=Bucket(_hashes[i],mask);while(buckets[slot]!=0)slot=(slot+1)&mask;buckets[slot]=i+1;
            }
            Release(ref _buckets);_buckets=buckets;_bucketSize=size;
            int capacity=size/2;
            if(_capacity<capacity)
            {
                GrowEntries(ref _hashes,capacity);
                if(_small)GrowEntries(ref _smallCounts,capacity);else GrowEntries(ref _bigCounts,capacity,true);
                _capacity=capacity;
            }
        }
        private void GrowEntries<T>(ref T[] previous,int capacity,bool references=false)
        {
            if(!_rent){Array.Resize(ref previous,capacity);return;}
            var next=ArrayPool<T>.Shared.Rent(capacity);
            Array.Copy(previous,0,next,0,Count);
            Release(ref previous,references);previous=next;
        }
        private void Release<T>(ref T[] array,bool clear=false)
        {
            if(_rent&&array.Length!=0){ArrayPool<T>.Shared.Return(array,clear);array=Array.Empty<T>();}
        }
        public void Dispose()
        {
            if(!_rent)return;
            Release(ref _buckets);Release(ref _hashes);Release(ref _smallCounts);Release(ref _bigCounts,true);
            foreach(var slab in _boards)ArrayPool<ulong>.Shared.Return(slab);
            _boards.Clear();Count=_capacity=_bucketSize=0;
        }
        internal void Add(ulong[] board,ulong smallCount,BigInteger bigCount,int hash)
        {
            // Preserve the original cap on UNIQUE stored failed states. No
            // copies, evictions or approximate membership after this cap.
            if(Count>=Limit)return;
            if(_bucketSize==0)Grow();
            int mask=_bucketSize-1,slot=Bucket(hash,mask);
            while(_buckets[slot]!=0)
            {
                if(Matches(_buckets[slot]-1,board,smallCount,bigCount,hash))return;
                slot=(slot+1)&mask;
            }
            if(Count==_capacity)
            {
                Grow();mask=_bucketSize-1;slot=Bucket(hash,mask);while(_buckets[slot]!=0)slot=(slot+1)&mask;
            }
            int index=Count,slab=index>>SlabBits,offset=(index&(SlabSize-1))*_words;
            if(slab==_boards.Count)
            {
                int length=checked(SlabSize*_words);
                _boards.Add(_rent?ArrayPool<ulong>.Shared.Rent(length):new ulong[length]);
            }
            Array.Copy(board,0,_boards[slab],offset,_words);
            _hashes[index]=hash;
            if(_small)_smallCounts[index]=smallCount;else _bigCounts[index]=bigCount;
            _buckets[slot]=index+1;Count++;
        }
    }
}
