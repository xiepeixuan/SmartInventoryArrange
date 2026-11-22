using SmartInventoryArrange.Core;

namespace SmartInventoryArrange;

internal sealed partial class InventoryTransaction
{
    // This is an early cancellation watch, not a substitute for the existing
    // native guard. It lives in the main-thread coroutine only. No validation
    // callbacks, state fingerprint serialization, or shape building per frame.
    internal sealed class PostInsertSnapshot
    {
        private readonly record struct Member(GameItem Item,GameInventory? Parent,GridShape Shape,int Id,int Count,
            string Identifier,string[] Types,CapturedNativeState State);
        private readonly InventoryTransaction _tx;
        private readonly Member[] _members;

        internal PostInsertSnapshot(InventoryTransaction tx)
        {
            NativeIdentity.AssertMainThread();
            _tx=tx;
            _members=new Member[tx._allOriginal.Count];
            for(int i=0;i<_members.Length;i++)
            {
                var (item,shape)=tx._allOriginal[i];
                _members[i]=new(item,item.parentInventory,shape,item.uniqueId,item.unitCount,item.identifier,
                    InstanceOrderNative.ReadTypeArray(item),tx._stateBaseline[NativeIdentity.Of(item)]);
            }
        }

        internal bool Matches()
        {
            NativeIdentity.AssertMainThread();
            var live=_tx._inventory.childItems;
            if(live.Count!=_members.Length)return false;
            var grid=_tx._inventory.inventoryShape;
            if(grid==null||grid.minX!=_tx._originX||grid.minY!=_tx._originY||grid.width!=_tx.Width||grid.height!=_tx.Height)return false;
            for(int y=0;y<_tx.Height;y++)for(int x=0;x<_tx.Width;x++)
                if((grid.Get(x+_tx._originX,y+_tx._originY)==0)!=_tx.Problem.Usable[x,y])return false;
            for(int i=0;i<live.Count;i++)
            {
                var item=live[i];var old=_members[i];
                if(item==null||!ReferenceEquals(item,old.Item)||!ReferenceEquals(item.parentInventory,old.Parent)||
                    item.uniqueId!=old.Id||item.identifier!=old.Identifier||item.unitCount!=old.Count)return false;
                if(!SameShape(item.modifiedShape,old.Shape)||!SameTags(item,old.State))return false;
                var types=item.itemTypes;
                if((types?.Count??0)!=old.Types.Length)return false;
                for(int j=0;j<old.Types.Length;j++)if(types![j]!=old.Types[j])return false;
            }
            return true;
        }

        private static bool SameShape(GridShape? shape,GridShape old)
        {
            if(shape==null||shape.minX!=old.minX||shape.minY!=old.minY||shape.orientation!=old.orientation||
                shape.flipped!=old.flipped||shape.globalWidth!=old.globalWidth||shape.globalHeight!=old.globalHeight)return false;
            int x0=old.minX,y0=old.minY;
            for(int y=y0;y<y0+old.globalHeight;y++)for(int x=x0;x<x0+old.globalWidth;x++)
                if(shape.Get(x,y)!=old.Get(x,y))return false;
            return true;
        }

        private static bool SameTags(GameItem item,CapturedNativeState expected)
        {
            var tags=expected.Tags;var current=item.state?.dict;
            if(current==null)return tags.Length==0;
            if(current.Count!=tags.Length)return false;
            foreach(var old in tags)
            {
                if(!current.TryGetValue(old.Key,out var tag))return false;
                if(tag==null){if(!old.Missing)return false;continue;}
                if(old.Missing||tag.identifier!=old.Identifier||tag.valueEnabled!=old.Enabled||
                    tag.valueInt!=old.Int||tag.valueLong!=old.Long||tag.valueBool!=old.Bool||tag.valueString!=old.Text||
                    BitConverter.SingleToInt32Bits(tag.valueFloat)!=old.FloatBits)return false;
                // Preserve the native transaction's existing allowance for
                // this one finite thermal value; the full guard still rebases.
                if(BitConverter.DoubleToInt64Bits(tag.valueDouble)!=old.DoubleBits&&
                    !(TemperatureDriftGuard.Thermal(old)&&double.IsFinite(tag.valueDouble)))return false;
            }
            return true;
        }
    }
}
