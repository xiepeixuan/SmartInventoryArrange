using System.Runtime.CompilerServices;
// Narrow API doubles for linked production transfer code. Game data, Unity
// rendering and actual native callbacks are not emulated as a game acceptance.
public partial class RenderHandler
{
    public static Il2Cpp.GameItem? RaycastItem;
    public static Il2Cpp.GameInventory? RaycastInventory;
    public static T? RaycastElement<T>(UnityEngine.Vector2 position,Il2Cpp.TreeNodeRender? ignore) where T:class=>RaycastItem as T;
    public static T? RaycastFindParentElement<T>(UnityEngine.Vector2 position,Il2Cpp.TreeNodeRender? ignore) where T:class=>RaycastInventory as T;
    public static T? RaycastElement<T>(UnityEngine.Vector3 position) where T:class=>RaycastItem as T;
    public static T? RaycastFindParentElement<T>(UnityEngine.Vector3 position) where T:class=>RaycastInventory as T;
}
public static class GeneralHelper
{
    public static bool MayPlayerInsertInto(Il2Cpp.GameInventory inventory)=>inventory is Il2Cpp.GameGridInventory grid&&grid.InsertAllowed;
    public static bool MayPlayerInsertInto(Il2Cpp.GameItem item)=>item!=null;
    public static bool IsItemOwned(Il2Cpp.GameItem item)=>item.FixtureOwned;
}
public sealed class DirectoryMaster
{
    public static Func<string,Il2Cpp.GameItem>? Factory;
    public static readonly List<string> RegisteredItemIds=new();
    public static List<string> GetIdentifierList<T>(string? directoryClassName)=>RegisteredItemIds.ToList();
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static Il2Cpp.GameItem Item(string identifier,bool isOwned=true)=>Factory?.Invoke(identifier)??new(){identifier=identifier,Name=identifier};
}
namespace Il2Cpp
{
    public partial class GameItem
    {
        private TagSystem? _effective;
        public TagSystem modifiedState=>_effective??=new TagSystem{dict=new(state.dict)};
        public void RecomputeFixture()=>_effective=new TagSystem{dict=new(state.dict)};

        // Simulate a native tooltip read only. Keep the trap on production GetTagReadonly.
        public void InspectFixtureTag(string key)
            =>modifiedState.dict.TryAdd(key,new TagState{identifier=key,identifierName="TYPE-STRING_"+key,valueEnabled=false});
        public void FixtureRetail(bool entering)
        {
            if(!entering){itemFeatures.RemoveAll(f=>f.identifier=="retailMarkUp");return;}
            var feature=ItemFeatureList.RetailMarkUp();
            feature.parentItemUniqueId=uniqueId;
            itemFeatures.Add(feature);
        }
        public PixelWindow? examineWindow;
        public Func<GameItem,GameInventory,SlotMarker,int>? slotPriorityFunc;
        public bool TargetsItems,FixtureOwned=true;
        public bool MayTarget(GameItem item)=>TargetsItems;
        public bool MayHaveValidInventorySlot(GameItem item)
            =>contentWindow?.childElement is GameGridInventory grid?grid.MayHaveValidInventorySlot(item):
                contentWindow?.childElement is MachineryPanelRow row&&row.children.OfType<GameGridInventory>().Any(g=>g.MayHaveValidInventorySlot(item));
        public int StackLimit; public object? mayStackItemFunc=>StackLimit>1?this:null;
        public bool MayStack(GameItem other)=>!ReferenceEquals(this,other)&&identifier==other.identifier&&StackLimit>1&&other.StackLimit>1;
        public SlotMarker GetStackSlot(GameItem other)=>new(){item=other,targetItem=this,numTransfer=Math.Max(0,StackLimit-unitCount)};
        public Action<GameItem>? onChangeAmountItemFunc;
        public Action<GameItem,GameInventory,SlotMarker>? onSlotChangeAmountItemFunc;
        public Action? ValidateCallback;
        public void Validate()=>ValidateCallback?.Invoke();
        [MethodImpl(MethodImplOptions.NoInlining)]
        public GameItem GetSplitItem(int requestedAmount)
        {
            unitCount-=requestedAmount;Validate();onChangeAmountItemFunc?.Invoke(this);
            if(parentInventory!=null)
            {
                var s=parentInventory.GetIncompleteItemInventorySlot(this);onSlotChangeAmountItemFunc?.Invoke(this,parentInventory,s);
                parentInventory.onSlotChangeAmountItemFunc?.Invoke(this,parentInventory,s);
            }
            var part=DirectoryMaster.Item(identifier);part.unitCount=requestedAmount;part.onChangeAmountItemFunc?.Invoke(part);return part;
        }
    }
    public sealed class GameItemElement:GameItem
    {
        public TreeNodeRender fakeBackground=new();
        public GridShapeBuilder tempShape=>new(Preview??modifiedShape);
        public GridShape? Preview;public bool Destroyed;public bool IsDestroyed()=>Destroyed;
        public UnityEngine.Vector2 GetFakeRotatorCenteredPosition()=>default;
    }
    public partial class GameGridInventory
    {
        public bool InsertAllowed=true,RejectAccept,RejectAcceptAfterAttach;
        public int InsertLimit=int.MaxValue;public Predicate<GameItem>? Admit;
        public Action<GameItem>? BeforeAccept,AfterAccept,BeforeExpel,AfterExpel;

        public bool MayHaveValidInventorySlot(GameItem item)=>InsertAllowed&&item!=Owner&&(Admit?.Invoke(item)??true);
        public SlotMarker TryInventorySlot(GameItem item,int requested,GridShape shape,TagSystem? state=null)
        {
            var slot=new SlotMarker{item=item,inventory=this,itemGridShape=shape};
            if(MayHaveValidInventorySlot(item)&&item.MayRemove()&&CheckShapePlacement(item,shape,new())&&!RejectSlot)
                slot.numTransfer=Math.Min(requested,Math.Min(item.MaxNumRemove(),InsertLimit));
            return slot;
        }
        public SlotMarker TryInventorySlot(GameItem item,int requested,UnityEngine.Vector2 center,GridShapeBuilder shape,TagSystem state)
            =>TryInventorySlot(item,requested,shape.Build(),state);

        public override bool Expel(GameItem item)
        {
            if(item.parentInventory!=this||!childItems.Contains(item))return false;
            BeforeExpel?.Invoke(item);childItems.Remove(item);item.parentInventory=null;AfterExpel?.Invoke(item);return true;
        }
        public bool UncheckedAccept(GameItem item)
        {
            if(item.parentInventory!=null||childItems.Contains(item))return false;
            BeforeAccept?.Invoke(item);if(RejectAccept)return false;
            childItems.Add(item);item.parentInventory=this;AfterAccept?.Invoke(item);item.RecomputeFixture();
            if(RejectAcceptAfterAttach)return false;return true;
        }
    }
    public sealed class SlotMarker
    {
        public GameItem? item,targetItem;
        public GameInventory? inventory;
        public GridShape? itemGridShape;
        public int numTransfer;
        public static void StackItemUnchecked(GameItem item,GameItem targetItem,int amount=-1)
        {
            if(amount==-1)amount=item.unitCount;
            targetItem.unitCount+=amount;item.unitCount-=amount;targetItem.Validate();item.Validate();
            item.onChangeAmountItemFunc?.Invoke(item);targetItem.onChangeAmountItemFunc?.Invoke(targetItem);
            if(item.unitCount<1)item.parentInventory?.Expel(item);
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        public int TryAcceptOnce(int amount=-1)
        {
            if(item==null)return 0;if(amount<0)amount=numTransfer;
            amount=Math.Min(amount,Math.Min(numTransfer,item.MaxNumRemove()));if(amount<=0)return 0;
            if(targetItem!=null){StackItemUnchecked(item,targetItem,amount);return amount;}
            if(inventory is GameGridInventory grid&&itemGridShape!=null)
            {
                if(amount<item.unitCount)item=item.GetSplitItem(amount);
                else item.parentInventory?.Expel(item);
                item.modifiedShape=itemGridShape.Clone();return grid.UncheckedAccept(item)?amount:0;
            }
            return 0;
        }
    }
    public sealed partial class ItemMouseDragHandler
    {
        public GameItem? currentItem,lastItem;
        public GameInventory? lastInventory;
        public SlotMarker? lastSlot;
        public int currentRemove;
        public Action? NativeDropAction;
        public GameItem? GetCurrentItem()=>currentItem;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void StartDrag(){IsDraggingItem=true;}
        [MethodImpl(MethodImplOptions.NoInlining)]
#if SIA_LEGACY_DRAG
        public void EndDrag()
        {
            NativeDropAction?.Invoke();
            IsDraggingItem=false;
        }
#else
        public void EndDrag(bool cancelled=false)
        {
            if(!cancelled||lastInventory!=null||lastItem!=null)NativeDropAction?.Invoke();
            IsDraggingItem=false;
        }
#endif
    }
    public sealed class ItemMultiSelectHandler
    {
        public static ItemMultiSelectHandler? current;
        public bool IsGroupDragging,Precise;
        public int formationTurns;
        public static bool IsFormationPlacement(GameInventory? target,GameInventory? home)
            =>home!=null&&(home==target||IsPreciseModifierHeld()||current?.formationTurns!=0);
        public readonly List<GameItem> selectedItems=new();
        public Action? NativeDropAction;
        public static bool IsPreciseModifierHeld()=>current?.Precise??false;
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void StartGroupDrag(){IsGroupDragging=true;}
        [MethodImpl(MethodImplOptions.NoInlining)]
        public void EndGroupDrag(){NativeDropAction?.Invoke();IsGroupDragging=false;selectedItems.Clear();}
    }
}
