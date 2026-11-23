using System.Buffers;
using System.Numerics;
namespace SmartInventoryArrange.Core;

public sealed partial class DefaultBlockSegmentGenerator
{
    // Exact non-enumerated state table. The caller continues to own the same
    // scope, key and count cap. Renting capacity never changes Work debits.
    private sealed class PooledSlabSet<T>:IDisposable where T:struct
    {
        private static readonly EqualityComparer<T> Equality=EqualityComparer<T>.Default;
        private T[] _keys=Array.Empty<T>();
        private int[] _slots=Array.Empty<int>();
        private int _size;
        internal int Count{get;private set;}
        private static int Start(T key,int mask)
        {
            uint h=unchecked((uint)Equality.GetHashCode(key)*0x9E3779B9U);
            return (int)((h^(h>>16))&(uint)mask);
        }
        internal bool Contains(T key)
        {
            if(Count==0)return false;
            int mask=_size-1,at=Start(key,mask);
            for(int slot; (slot=_slots[at])!=0;at=(at+1)&mask)
                if(Equality.Equals(key,_keys[slot-1]))return true;
            return false;
        }
        private void Grow()
        {
            int size=_size==0?32:checked(_size*2);
            var slots=ArrayPool<int>.Shared.Rent(size);Array.Clear(slots,0,size);
            var keys=ArrayPool<T>.Shared.Rent(size/2);
            Array.Copy(_keys,0,keys,0,Count);
            int mask=size-1;
            for(int i=0;i<Count;i++)
            {
                int at=Start(keys[i],mask);while(slots[at]!=0)at=(at+1)&mask;
                slots[at]=i+1;
            }
            Release();_size=size;_slots=slots;_keys=keys;
        }
        internal void Add(T key)
        {
            if(Contains(key))return;
            if(Count>=_size/2)Grow();
            int mask=_size-1,at=Start(key,mask);
            while(_slots[at]!=0)at=(at+1)&mask;
            _keys[Count]=key;_slots[at]=++Count;
        }
        private void Release()
        {
            if(_slots.Length!=0)ArrayPool<int>.Shared.Return(_slots);
            if(_keys.Length!=0)ArrayPool<T>.Shared.Return(_keys,true);
        }
        public void Dispose()
        {
            Release();_keys=Array.Empty<T>();_slots=Array.Empty<int>();_size=Count=0;
        }
    }

    private readonly Dictionary<BigInteger,ulong[]> _areaWordSubsets=new();
    private bool AreaPossibleWords(BigInteger groups,int left)
    {
        if(!_areaWordSubsets.TryGetValue(groups,out var bits))
        {
            Charge(WorkStage.Slab,250L+150L*_wide*_groups.Length);
            bits=new ulong[(_area>>6)+1];bits[0]=1;
            ulong picked=(ulong)groups;
            for(int i=0;i<_groups.Length;i++)if((picked&(1UL<<i))==0)
            {
                int cells=_groupAreas[i],words=cells>>6,offset=cells&63;
                // Walk downward so every source is from before this shift.
                for(int w=bits.Length-1;w>=words;w--)
                {
                    int source=w-words;
                    ulong moved=bits[source]<<offset;
                    if(offset!=0&&source>0)moved|=bits[source-1]>>(64-offset);
                    bits[w]|=moved;
                }
            }
            if(_areaWordSubsets.Count<200000)_areaWordSubsets.Add(groups,bits);
        }
        bool ok=left>=0&&left<=_area&&(bits[left>>6]&(1UL<<(left&63)))!=0;
        if(!ok)_subsetAreaRejects++;
        return ok;
    }
}

