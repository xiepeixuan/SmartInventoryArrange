using HarmonyLib;
using UnityEngine;

namespace SmartInventoryArrange;

// Only a trace of the current native hover. It never supplies a target to the
// algorithm; EndDrag must independently supply the very same GameItem.
internal sealed class FacilityDropNotice
{
    private readonly GameItem _item,_owner;
    private readonly GameInventory? _source;
    private readonly long _lifecycle;
    private readonly int _observedCount;
    private bool _shown;
    private FacilityDropNotice(GameItem item,GameItem owner)
    {_item=item;_owner=owner;_source=item.parentInventory;_observedCount=item.unitCount;_lifecycle=SmartArrangeMod.Lifecycle.Generation;}
    internal static FacilityDropNotice For(GameItem item,GameItem owner)=>new(item,owner);
    internal bool Matches(GameItem item,GameItem owner)=>ReferenceEquals(item,_item)&&ReferenceEquals(owner,_owner)&&
        ReferenceEquals(_item.parentInventory,_source)&&SmartArrangeMod.Lifecycle.IsCurrent(_lifecycle);
    internal bool ShowFailure(bool onlyIfNativeUnchanged=false)
    {
        if(_shown||onlyIfNativeUnchanged&&_item.unitCount!=_observedCount||_source==null||!Matches(_item,_owner)||_item.unitCount<=0||!Application.isFocused||
            SettingsRuntime.Gui?.Model.IsOpen==true||ItemMouseDragHandler.current?.IsDraggingItem==true||
            ItemMultiSelectHandler.current?.IsGroupDragging==true)return false;
        _shown=true;
        try
        {
            // The native hover window is owned by the item-tooltip handler
            // after release, so present the exact localized native sentence
            // in the existing timed result overlay instead of fighting it.
            var text=RichTextGenerator.InsertItemInOtherItem(_item,_owner,false,null).nakedText;
            if(string.IsNullOrEmpty(text))return false;
            SmartInsertFeedback.NativeFacilityFailure(text);
            return true;
        }
        catch(Exception ex){InputRecovery.PatchFault("facility-drop-feedback",ex);return false;}
    }
}

[HarmonyPatch(typeof(RichTextGenerator),nameof(RichTextGenerator.InsertItemInOtherItem),
    typeof(GameItem),typeof(GameItem),typeof(bool),typeof(RichTextBuilder))]
internal static class FacilityDropPreview
{
    private static FacilityDropNotice? _deferred;
    [HarmonyPrepare]
    private static bool Prepare()=>StartupCompatibility.Prepare(CompatFeature.FacilityDrop,typeof(FacilityDropPreview));
    [HarmonyCleanup]
    private static Exception? Cleanup(Exception? __exception,System.Reflection.MethodBase? __originalMethod)
        =>StartupCompatibility.Cleanup(CompatFeature.FacilityDrop,__exception,__originalMethod);

    internal static void Clear()=>_deferred=null;
    internal static void Remember(GameItem item,GameItem owner,bool refresh=false)
    {if(refresh||_deferred?.Matches(item,owner)!=true)_deferred=FacilityDropNotice.For(item,owner);}
    internal static FacilityDropNotice? Take(GameItem? item,GameItem? owner)
    {
        var deferred=_deferred;_deferred=null;
        return item!=null&&owner!=null&&deferred?.Matches(item,owner)==true?deferred:null;
    }
    private static bool Prefix(GameItem __0,GameItem __1,bool __2,ref RichText? __result)
    {
        try
        {
            if(!GameWork.AutomaticAllowed||!Application.isFocused||ItemMouseDragHandler.current is not {IsDraggingItem:true} handler||
                !ReferenceEquals(handler.GetCurrentItem(),__0)||__2)return true;
            int amount=PageRouteSingleDrop.Requested(handler);
            if(SettingsRuntime.RouteByContents&&PageRouteGesture.CanDeferPreview(__1,__0,amount))
            {
                Remember(__0,__1);
                OverlayHandler.current?.HideTooltip();__result=null;return false;
            }
            if(!SettingsRuntime.AutoInsert||!SettingsRuntime.IncludeHiddenPages||
                !StartupCompatibility.Available(CompatFeature.FacilityDrop)||SettingsRuntime.Gui?.Model.IsOpen==true)return true;
            if(!ClosedInsertScope.IsFacilityCandidate(__1)||__1.contentWindow!.IsVisible()||__0.slotPriorityFunc!=null||
                __0.parentInventory is not GameGridInventory)return true;
            if(amount<=0||ClosedInsertDrop.Resolve(__1,__0 as GameItemElement,new[]{(__0,amount)}) is not {} request||
                request.Items.Length!=1||request.Items[0].Amount!=amount)return true;
            Remember(__0,__1);
            // The verified native ShowTooltip returns immediately on null.
            // Hide a previous hover preview only on this matched branch.
            OverlayHandler.current?.HideTooltip();
            __result=null;
            return false;
        }
        catch(Exception ex){_deferred=null;InputRecovery.PatchFault("facility-drop-preview",ex);return true;}
    }
}
