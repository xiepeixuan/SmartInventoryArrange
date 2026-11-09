using System.Runtime.CompilerServices;
using UnityEngine;
namespace Il2Cpp
{
    public sealed class ItemQuickTransferHandler
    {
        public GameItem? currentItem;public bool isQuickTransfer;public Action? Transfer;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void OnEventRelease(ISet<KeyCode> keys)=>Transfer?.Invoke();
    }
    public sealed class ItemQuickTransferAltHandler
    {
        public GameItem? currentItem;public bool isQuickTransfer;public Action? Transfer;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void OnEventRelease(ISet<KeyCode> keys)=>Transfer?.Invoke();
    }
    public sealed class ItemQuickTransferAltHandler1
    {
        public GameItem? currentItem;public bool isQuickTransfer;public Action? Transfer;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void OnEventRelease(ISet<KeyCode> keys)=>Transfer?.Invoke();
    }
}
