using HarmonyLib;
using UnityEngine;
namespace SmartInventoryArrange;
internal static class MenuAccess
{
    // Cached, read-only reflection ONLY on verified game-owned fields. No engine/system field access.
    // This avoids Harmony's Mono-specific dynamic-emitter requirement for simple field reads.
    private static System.Reflection.FieldInfo Field<T,F>(string name)=>StartupCompatibility.LookupField<T>(name,typeof(F));
    private static readonly System.Reflection.FieldInfo WindowField=Field<ItemContextHandler,PixelWindow>("sortWindow");
    internal static PixelWindow Window(ItemContextHandler owner)=>(PixelWindow)WindowField.GetValue(owner)!;
    private static readonly System.Reflection.FieldInfo InventoryField=Field<ItemContextHandler,GameGridInventory>("currentInventory");
    internal static GameGridInventory Inventory(ItemContextHandler owner)=>(GameGridInventory)InventoryField.GetValue(owner)!;
    private static readonly System.Reflection.FieldInfo ColorField=Field<ItemContextHandler,RenderHandler.ColorPalette>("textColor");
    internal static RenderHandler.ColorPalette Color(ItemContextHandler owner)=>(RenderHandler.ColorPalette)ColorField.GetValue(owner)!;
    private static readonly System.Reflection.FieldInfo SourceField=Field<ItemContextHandler,RichTextElement>("buttonSortSmallEnd");
    internal static RichTextElement Source(ItemContextHandler owner)=>(RichTextElement)SourceField.GetValue(owner)!;
    private static readonly System.Reflection.FieldInfo UndoField=Field<ItemContextHandler,RichTextElement>("buttonSortUndo");
    internal static RichTextElement Undo(ItemContextHandler owner)=>(RichTextElement)UndoField.GetValue(owner)!;
    private static readonly System.Reflection.FieldInfo XSpacingField=Field<GridPixelElement,int>("_xSpacing");
    internal static int XSpacing(GridPixelElement owner)=>(int)XSpacingField.GetValue(owner)!;
    private static readonly System.Reflection.FieldInfo YSpacingField=Field<GridPixelElement,int>("_ySpacing");
    internal static int YSpacing(GridPixelElement owner)=>(int)YSpacingField.GetValue(owner)!;
    private static readonly System.Reflection.FieldInfo leftPaddingField=Field<RichTextElement,int>("leftPadding");
    internal static int leftPadding(RichTextElement owner)=>(int)leftPaddingField.GetValue(owner)!;
    private static readonly System.Reflection.FieldInfo rightPaddingField=Field<RichTextElement,int>("rightPadding");
    internal static int rightPadding(RichTextElement owner)=>(int)rightPaddingField.GetValue(owner)!;
    private static readonly System.Reflection.FieldInfo topPaddingField=Field<RichTextElement,int>("topPadding");
    internal static int topPadding(RichTextElement owner)=>(int)topPaddingField.GetValue(owner)!;
    private static readonly System.Reflection.FieldInfo bottomPaddingField=Field<RichTextElement,int>("bottomPadding");
    internal static int bottomPadding(RichTextElement owner)=>(int)bottomPaddingField.GetValue(owner)!;
    internal static bool Validate()=>WindowField!=null && SourceField!=null && leftPaddingField!=null;
}
internal static class NativeSmartMenu
{
    internal static RichTextElement? Button,PreserveButton;
    private static GridPixelElement? _grid,_original;
    private static PixelWindow? _window;
    private static int _width,_height;
    private static bool _withPreserve;
    private static bool _modsOnly;
    private static bool _onTop,_chinese,_russian;
    private static (PixelElement element,int x,int y)[] _children=Array.Empty<(PixelElement,int,int)>();
    internal static bool IsCurrent(ItemContextHandler owner)=>_grid!=null && ReferenceEquals(MenuAccess.Window(owner),_window) && ReferenceEquals(_window?.childElement,_grid);
    internal static bool TryOpen(ItemContextHandler owner)
    {
        if(!SmartArrangeMod.Lifecycle.Enabled||!StartupCompatibility.Available(CompatFeature.Menu))return false;
        try {if(MenuAccess.Window(owner)==null || MenuAccess.Source(owner)==null)return false;Open(owner);return IsCurrent(owner); } catch(Exception ex) { InputRecovery.PatchFault("menu-injection",ex);return false; }
    }
    internal static void Open(ItemContextHandler owner)
    {
        NativeIdentity.AssertMainThread();
        bool modsOnly=EmporiumOption.SortMenuDisabled;
        if(IsCurrent(owner)&&_withPreserve==SettingsRuntime.PreserveMenuEnabled&&_modsOnly==modsOnly&&_onTop==SettingsRuntime.MenuOnTop&&_chinese==GameLanguage.Chinese&&_russian==GameLanguage.Russian)return;
        Restore();
        var window=MenuAccess.Window(owner);
        var original=window.childElement as GridPixelElement ?? throw new InvalidOperationException("Native sort grid type changed.");
        if(original.gridWidth!=1 || original.gridHeight<5)throw new InvalidOperationException("Native five-row sort/undo grid expected.");
        var source=MenuAccess.Source(owner);
        var children=new List<(PixelElement element,int x,int y)>();
        for(int y=0;y<original.gridHeight;y++)for(int x=0;x<original.gridWidth;x++)
        {var e=original.GetElement(x,y);if(e!=null)children.Add((e,x,y));}
        int width=Math.Max(window.widthPixels,source.widthPixels),rowHeight=Math.Max(1,source.heightPixels);
        bool chinese=GameLanguage.Chinese;
        RichTextElement Make(string text)
        {
            var b=new RichTextElement(false,width,rowHeight,true);
            b.SetPadding(MenuAccess.leftPadding(source),MenuAccess.rightPadding(source),MenuAccess.topPadding(source),MenuAccess.bottomPadding(source));
            b.SetText(text,Math.Max(source.maxCharWidth,text.Length),MenuAccess.Color(owner));b.Validate();
            b.handler.gameObject.tag="ContextMenuNode";
            return b;
        }
        var smart=Make(GameLanguage.Text("\u667A\u80FD\u6392\u5217","Smart Arrange"));
        var preserve=SettingsRuntime.PreserveMenuEnabled?Make(GameLanguage.Text("保留原位排列","Keep-in-Place Arrange")):null;
        int addedRows=preserve!=null?2:1;
        int nativeRows=modsOnly?1:original.gridHeight;
        width=Math.Max(width,Math.Max(smart.widthPixels,preserve?.widthPixels??0));
        var grid=new GridPixelElement(1,nativeRows+addedRows,false).SetSpacing(MenuAccess.XSpacing(original),MenuAccess.YSpacing(original));
        grid.justifyWidth=original.justifyWidth;grid.searchUsingPriority=original.searchUsingPriority;
        _window=window;_original=original;_grid=grid;_width=window.widthPixels;_height=window.heightPixels;_children=children.ToArray();
        try
        {
            if(!window.Detach(original))throw new InvalidOperationException("Native sort grid detach failed.");
            original.DetachAll();
            int smartOffset=SettingsRuntime.MenuOnTop?0:nativeRows;
            int nativeOffset=SettingsRuntime.MenuOnTop?addedRows:0;
            if(!modsOnly)foreach(var c in children)if(!grid.AttachPos(c.element,c.x,c.y+nativeOffset))throw new InvalidOperationException("Native button attach failed.");
            if(modsOnly&&!grid.AttachPos(MenuAccess.Undo(owner),0,nativeOffset))throw new InvalidOperationException("Undo button attach failed.");
            if(!grid.AttachPos(smart,0,smartOffset)||(preserve!=null&&!grid.AttachPos(preserve,0,smartOffset+1))||!window.Attach(grid))throw new InvalidOperationException("Smart rows attach failed.");
            // PixelWindow.Validate recomputes final padding/chrome from child
            // content. The mods-only grid has NO five-row placeholder slots.
            int height=modsOnly?(nativeRows+addedRows)*rowHeight+Math.Max(0,nativeRows+addedRows-1)*Math.Max(0,MenuAccess.YSpacing(original)):_height+addedRows*(rowHeight+MenuAccess.YSpacing(original));
            window.ResizePixels(width,height);window.Validate();Button=smart;PreserveButton=preserve;_withPreserve=preserve!=null;_modsOnly=modsOnly;_onTop=SettingsRuntime.MenuOnTop;_chinese=chinese;_russian=GameLanguage.Russian;
        }
        catch(Exception originalError)
        {
            try{Restore();}catch(Exception recovery){throw new AggregateException("Menu injection and restoration both failed.",originalError,recovery);}
            throw;
        }
        MonoLog.Msg($"Smart menu injected: nativeRows={nativeRows}, nativeRowsRetained={original.gridHeight}, smartRows={addedRows}, modsOnly={modsOnly}.");
    }
    internal static void Restore()
    {
        NativeIdentity.AssertMainThread();
        if(_window!=null&&_original!=null&&_grid!=null&&ReferenceEquals(_window.childElement,_grid))
        {
            _window.Detach(_grid);_grid.DetachAll();
            foreach(var c in _children)if(!_original.AttachPos(c.element,c.x,c.y))throw new InvalidOperationException("Original sort menu restore failed.");
            if(!_window.Attach(_original))throw new InvalidOperationException("Original sort grid reattach failed.");
            _window.ResizePixels(_width,_height);_window.Validate();
        }
        else if(_window!=null&&_original!=null&&_grid!=null&&_window.childElement==null)
        {
            _grid.DetachAll();_original.DetachAll();
            foreach(var c in _children)if(!_original.AttachPos(c.element,c.x,c.y))throw new InvalidOperationException("Partial menu restore failed.");
            if(!_window.Attach(_original))throw new InvalidOperationException("Partial sort grid reattach failed.");
            _window.ResizePixels(_width,_height);_window.Validate();
        }
        Forget();
    }
    internal static void Forget() { Button=null;PreserveButton=null;_grid=null;_original=null;_window=null;_children=Array.Empty<(PixelElement,int,int)>(); }
}
[HarmonyPatch(typeof(ItemContextHandler),"OnEventInit")]
internal static class ContextInitPatch
{
    [HarmonyPrepare]
    private static bool Prepare()=>StartupCompatibility.Prepare(CompatFeature.Menu,typeof(ContextInitPatch));
    [HarmonyCleanup]
    private static Exception? Cleanup(Exception? __exception,System.Reflection.MethodBase? __originalMethod)
        =>StartupCompatibility.Cleanup(CompatFeature.Menu,__exception,__originalMethod);

    private static void Postfix(ItemContextHandler __instance,bool __result)
    {
        try{if(GameWork.Running&&__result)NativeSmartMenu.TryOpen(__instance);}
        catch(Exception ex){InputRecovery.PatchFault("context-menu-init",ex);}
    }
}
[HarmonyPatch(typeof(ItemContextHandler),"TriggerButton")]
internal static class ContextTriggerPatch
{
    [HarmonyPrepare]
    private static bool Prepare()=>StartupCompatibility.Prepare(CompatFeature.Menu,typeof(ContextTriggerPatch));
    [HarmonyCleanup]
    private static Exception? Cleanup(Exception? __exception,System.Reflection.MethodBase? __originalMethod)
        =>StartupCompatibility.Cleanup(CompatFeature.Menu,__exception,__originalMethod);


    [HarmonyPrefix, HarmonyPriority(Priority.Last)]
    private static void ObserveSkip(System.Reflection.MethodBase __originalMethod,bool __runOriginal,bool __state)
    {
        if(!__runOriginal&&!__state)RuntimeConflictEvidence.Skipped(__originalMethod,typeof(ContextTriggerPatch));
    }
    private static bool Prefix(ItemContextHandler __instance,RichTextElement button,out bool __state)
    {
        __state=true;
        try
        {
            if(!GameWork.Running||!StartupCompatibility.Available(CompatFeature.Menu)||!NativeSmartMenu.IsCurrent(__instance))return true;
            bool preserve=ReferenceEquals(button,NativeSmartMenu.PreserveButton);
            if(!preserve&&!ReferenceEquals(button,NativeSmartMenu.Button))return true;
            if(SettingsRuntime.Gui?.BlocksPointer==true)return false;
            var inventory=MenuAccess.Inventory(__instance);
            if(inventory==null)return true;
            MenuAccess.Window(__instance)?.Hide();SmartArrangeMod.Run(inventory,preserve);
            return false;
        }
        catch(Exception ex){InputRecovery.PatchFault("context-menu-dispatch",ex);return true;}
    }
}
