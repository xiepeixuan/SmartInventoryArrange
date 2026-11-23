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
    private bool _shown;
    private FacilityDropNotice(GameItem item,GameItem owner)
    {_item=item;_owner=owner;_source=item.parentInventory;_lifecycle=SmartArrangeMod.Lifecycle.Generation;}
    internal static FacilityDropNotice For(GameItem item,GameItem owner)=>new(item,owner);
    internal bool Matches(GameItem item,GameItem owner)=>ReferenceEquals(item,_item)&&ReferenceEquals(owner,_owner)&&
        ReferenceEquals(_item.parentInventory,_source)&&SmartArrangeMod.Lifecycle.IsCurrent(_lifecycle);
    internal bool ShowFailure()
    {
        if(_shown||_source==null||!Matches(_item,_owner)||_item.unitCount<=0||!Application.isFocused||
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
        catch(Exception ex){SortErrorRecord.External("facility-drop-feedback",ex,true);return false;}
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
    internal static FacilityDropNotice? Take(GameItem? item,GameItem? owner)
    {
        var deferred=_deferred;_deferred=null;
        return item!=null&&owner!=null&&deferred?.Matches(item,owner)==true?deferred:null;
    }
    private static bool Prefix(GameItem __0,GameItem __1,bool __2,ref RichText? __result)
    {
        if(!SmartArrangeMod.Lifecycle.Enabled||ItemMouseDragHandler.current is not {IsDraggingItem:true} handler||
            !ReferenceEquals(handler.GetCurrentItem(),__0))return true;
        if(!__2&&SettingsRuntime.RouteByContents)
        {
            try
            {
                if(PageRouteGesture.CanDeferPreview(__1,__0))
                {
                    OverlayHandler.current?.HideTooltip();__result=null;return false;
                }
            }
            catch(Exception ex){SortErrorRecord.External("storage-routing-preview",ex,true);}
        }
        if(__2||!SettingsRuntime.AutoInsert||!SettingsRuntime.IncludeHiddenPages||
            !StartupCompatibility.Available(CompatFeature.FacilityDrop)||SettingsRuntime.Gui?.Model.IsOpen==true)return true;
        try
        {
            if(!ClosedInsertScope.IsFacilityCandidate(__1)||__1.contentWindow!.IsVisible()||__0.slotPriorityFunc!=null||
                __0.parentInventory is not GameGridInventory source)return true;
            if(_deferred?.Matches(__0,__1)!=true)
            {
                if(__0.MayTarget(__1)||!ClosedInsertScope.CanDeferFacilityPreview(__1)||
                    !OpenInventories.Contains(source,requireSortable:false))return true;
                _deferred=FacilityDropNotice.For(__0,__1);
            }
            // The verified native ShowTooltip returns immediately on null.
            // Hide a previous hover preview only on this matched branch.
            OverlayHandler.current?.HideTooltip();
            __result=null;
            return false;
        }
        catch(Exception ex){SortErrorRecord.External("facility-drop-preview",ex,true);return true;}
    }
}
