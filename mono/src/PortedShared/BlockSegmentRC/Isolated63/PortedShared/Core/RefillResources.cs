using System.Buffers;
namespace SiaCanon63.Core;

public sealed partial class Native34Solver
{
    // One synchronous canonical solve owns these empty, reusable work buffers.
    // ThreadStatic transports the owner to private child solvers only. A
    // nested canonical request gets a distinct owner; nothing survives it.
    internal sealed class RefillResources : IDisposable
    {
        [ThreadStatic] private static RefillResources? _active;
        private readonly RefillResources? _previous;
        private readonly Dictionary<int,Stack<ulong[]>> _slabs=new();
        private readonly Stack<object> _emptyFrames=new();
        private readonly Placement?[] _poses;
        private int _idleWords;
        private const int RetainedWords=2_097_152; // 16 MiB idle bound for one solve, not a search limit.
        private RefillResources(int itemCount)
        {
            _previous=_active;_active=this;
            _poses=itemCount>=24?new Placement?[4096]:Array.Empty<Placement?>();
        }
        internal static RefillResources Enter(int itemCount)=>new(itemCount);
        internal static RefillResources? Active=>_active;
        internal ulong[] Rent(int size)
        {
            if(_slabs.TryGetValue(size,out var items)&&items.Count!=0)
            {
                var a=items.Pop();_idleWords-=a.Length;return a;
            }
            return ArrayPool<ulong>.Shared.Rent(size);
        }
        internal void Return(int size,ulong[] array)
        {
            if(_idleWords+array.Length>RetainedWords){ArrayPool<ulong>.Shared.Return(array);return;}
            if(!_slabs.TryGetValue(size,out var items))_slabs.Add(size,items=new());
            items.Push(array);_idleWords+=array.Length;
        }
        internal T? TakeFrames<T>() where T:class=>_emptyFrames.Count==0?null:(T)_emptyFrames.Pop();
        internal void ReleaseFrames(object frames){if(_emptyFrames.Count<8)_emptyFrames.Push(frames);}
        internal Placement Make(LayoutItem item,int x,int y,Orientation o)
        {
            if(_poses.Length==0)return New();
            int key;
            unchecked{key=(StringComparer.Ordinal.GetHashCode(item.StableId)*16777619+x)*16777619+y*397+o.GameOrientation;}
            int slot=key&(_poses.Length-1);var old=_poses[slot];
            if(old!=null&&old.StableId==item.StableId&&old.Category==item.PrimaryCategory&&old.X==x&&old.Y==y&&
                old.GameOrientation==o.GameOrientation&&ReferenceEquals(old.Mask,o.Mask))
                return old;
            return _poses[slot]=New();
            Placement New()=>new(item.StableId,x,y,o.GameOrientation,o.Mask,item.PrimaryCategory,o.Mask.Width>o.Mask.Height);
        }
        public void Dispose()
        {
            _active=_previous;
            foreach(var unused in _slabs.Values)
                foreach(var slab in unused)ArrayPool<ulong>.Shared.Return(slab);
            _slabs.Clear();_emptyFrames.Clear();Array.Clear(_poses,0,_poses.Length);
        }
    }
}

