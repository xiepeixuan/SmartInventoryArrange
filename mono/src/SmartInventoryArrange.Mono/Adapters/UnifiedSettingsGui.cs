using TMPro;
using UnityEngine;
using static SmartInventoryArrange.SettingsVisualStyle;
using UnityEngine.EventSystems;
using UnityEngine.UI;
namespace SmartInventoryArrange;

internal enum SettingsAction { None, BatchEnabled, PreserveEnabled, OpenModify, OpenDefault, ArrangeModify, ArrangeClear, Defaults, Close, MenuTop, ScopeMouse, ScopeAll, Notifications, DefaultOrientation, ModeSmart, ModePreserve, UndoModify, UndoClear, AutoInsert, AutoInsertStatus, AfterInsert, ReleaseNotices, FixedPlacement, FixedRulesLink, AfterInsertContainers, AfterInsertInventory, AfterInsertWait, DefaultLayoutTidy, DefaultLayoutCompact, SaveInventoryModify, SaveInventoryClear }

internal sealed partial class UnifiedSettingsGui
{
    internal readonly SettingsHotkeys Model=new();
    private readonly ModConfig _config;
    private readonly ConfigEntry<string> _open,_arrange,_undo,_saveInventory;
    private GUIStyle? _label,_button,_heading,_title,_hint;
    private Texture2D? _circle;
    private SettingsAction _pressed;
    private bool _waitRelease;
    private int _pressWidth,_pressHeight,_blockedPointerFrame=-1,_blockedCancelFrame=-1;
    private string _status="";
    private string _arrangeStatus="";
    private bool _lastChinese=Chinese;
    private bool _lastRussian=GameLanguage.Russian;
    private static bool Chinese=>GameLanguage.Chinese;
    private static string T(string cn,string en)=>GameLanguage.Text(cn,en);
    private static readonly KeyCode[] Keys=((KeyCode[])Enum.GetValues(typeof(KeyCode))).Distinct().Where(k=>SettingsHotkey.Valid(k)||k==KeyCode.Escape).OrderBy(k=>(int)k).ToArray();
    internal UnifiedSettingsGui(ModConfig config)
    {
        _config=config;
        _open=config.Define("OpenSettingsHotkey","F6","Shortcuts",()=>GameLanguage.Text("打开设置快捷键","Settings shortcut"),null,null,false);
        _arrange=config.Define("ArrangeOpenContainersHotkey","None","Shortcuts",()=>GameLanguage.Text("智能整理快捷键","Arrangement shortcut"),null,null,false);
        if(!SettingsHotkey.TryParse(_open.Value,out var open)||!Model.TrySet(SettingsBinding.Open,open,out _))MonoLog.Warning("Invalid settings shortcut; using F6.");
        if(!SettingsHotkey.TryParse(_arrange.Value,out var arrange)||!Model.TrySet(SettingsBinding.Arrange,arrange,out _))MonoLog.Warning("Invalid/conflicting batch shortcut; leaving unbound.");
        _undo=config.Define("UndoArrangeHotkey","None","Shortcuts",()=>T("撤销整理快捷键","Undo arrange hotkey"),null,null,false);
        if(!SettingsHotkey.TryParse(_undo.Value,out var undo)||!Model.TrySet(SettingsBinding.Undo,undo,out _))MonoLog.Warning("Invalid/conflicting undo shortcut; leaving unbound.");
        _saveInventory=config.Define("SaveCurrentInventoryHotkey",SettingsHotkey.DefaultSaveInventory.ToString(),"Shortcuts",()=>SaveInventoryCaption,null,null,false);
        if(SettingsHotkey.TryParse(_saveInventory.Value,out var save))Model.TrySet(SettingsBinding.SaveInventory,save,out _);
        _status=T("修改后自动保存","Changes are saved automatically");
    }
    internal void SetStatus(string text)=>_arrangeStatus=SettingsRuntime.ShowArrangeNotifications?text:"";
    internal void ClearArrangeStatus()=>_arrangeStatus="";
    private bool Save()
    {
        try {_open.Set(Model.Open.ToString());_arrange.Set(Model.Arrange.ToString());_undo.Set(Model.Undo.ToString());_saveInventory.Set(Model.SaveInventory.ToString());_config.Save();return true;}
        catch(Exception ex){_status=T("保存失败；本次会话仍生效。","Save failed; session settings remain active.");MonoLog.Warning("Settings save: "+ex.Message);return false;}
    }
    private static bool Ctrl=>Input.GetKey(KeyCode.LeftControl)||Input.GetKey(KeyCode.RightControl);
    private static bool Alt=>Input.GetKey(KeyCode.LeftAlt)||Input.GetKey(KeyCode.RightAlt);
    private static bool Shift=>Input.GetKey(KeyCode.LeftShift)||Input.GetKey(KeyCode.RightShift);
    private static Vector2 Mouse(){var p=Input.mousePosition;return new(p.x,Screen.height-p.y);}
    private static bool Typing()
    {
        if(GUIUtility.keyboardControl!=0)return true;
        var selected=EventSystem.current?.currentSelectedGameObject;if(selected==null)return false;
        var field=selected.GetComponent<InputField>();if(field!=null&&field.isFocused)return true;
        var tmp=selected.GetComponent<TMP_InputField>();return tmp!=null&&tmp.isFocused;
    }
    internal static Rect Panel()
    {
        // The description is always visible, so both modes share the same
        // panel scale, height and input geometry.
        float w=Math.Max(1,Math.Min(Width,Screen.width-2*ScreenMargin));
        float expanded=Math.Max(1,Math.Min(ExpandedLayoutHeight*(w/Width),Screen.height-2*ScreenMargin));
        float h=expanded*LayoutHeight/ExpandedLayoutHeight;
        float top=Math.Max(ScreenMargin,Math.Min((Screen.height-h)/2f,Screen.height-ScreenMargin-expanded));
        if(_panelTop.HasValue&&_panelWidth==Screen.width&&_panelHeight==Screen.height)top=_panelTop.Value;
        return new((Screen.width-w)/2f,top,w,h);
    }
    private static Rect Local(float x,float y,float w,float h)
    {
        var p=Panel();float s=p.width/Width;
        return new((_drawingClip?0:p.x)+x*s,(_drawingClip?0:p.y)+(y-_mainScroll)*s,w*s,h*s);
    }
    internal static Rect Bounds(SettingsAction action)
    {
        if(_mainBounds.Count==0)BuildMainLayout(null);
        return _mainBounds.TryGetValue(action,out var r)?Local(r.x,r.y,r.width,r.height):default;
    }
    internal static bool ActionEnabled(SettingsAction action)=>
        action is SettingsAction.DefaultLayoutTidy or SettingsAction.DefaultLayoutCompact?SettingsRuntime.DefaultOrientation:
        action==SettingsAction.AutoInsertStatus?SettingsRuntime.AutoInsert:
        action==SettingsAction.AfterInsertWait?SettingsRuntime.ArrangeAfterInsert&&PostInsertScopes.AnyContainers:
        action is SettingsAction.AfterInsertContainers or SettingsAction.AfterInsertInventory?SettingsRuntime.ArrangeAfterInsert:
        SettingsRuntime.ArrangeHotkeyEnabled||
        action is not (SettingsAction.ArrangeModify or SettingsAction.ArrangeClear or SettingsAction.ScopeMouse or SettingsAction.ScopeAll or SettingsAction.UndoModify or SettingsAction.UndoClear);
    internal bool BlocksPointer=>SmartArrangeMod.Lifecycle.Enabled&&(_blockedPointerFrame==Time.frameCount||(Model.IsOpen&&((_fixedPage?_rulePanel:Panel()).Contains(Mouse())||_pressed!=SettingsAction.None||_rulePressed.Length>0||_afterScopePressed.Length>0)));
    internal bool BlocksCancel=>SmartArrangeMod.Lifecycle.Enabled&&(Model.IsOpen||_blockedCancelFrame==Time.frameCount);
    private SettingsAction Hit(Vector2 point)
    {
        if(!Model.IsOpen||!Panel().Contains(point))return SettingsAction.None;
        for(int n=(int)SettingsAction.SaveInventoryClear;n>=(int)SettingsAction.BatchEnabled;n--)
        {
            var action=(SettingsAction)n;
            if(ActionEnabled(action)&&Bounds(action).Contains(point))return action;
        }
        return SettingsAction.None;
    }
    private bool ProcessPointer()
    {
        if(!Model.IsOpen){_pressed=SettingsAction.None;return false;}
        var hit=Hit(Mouse());
        if(Input.GetMouseButtonDown(0)){_pressed=hit;_pressWidth=Screen.width;_pressHeight=Screen.height;if(Panel().Contains(Mouse()))_blockedPointerFrame=Time.frameCount;}
        if(_pressed!=SettingsAction.None)_blockedPointerFrame=Time.frameCount;
        if(!Input.GetMouseButtonUp(0))return false;
        var action=_pressed;_pressed=SettingsAction.None;
        if(action==SettingsAction.None||action!=hit||Screen.width!=_pressWidth||Screen.height!=_pressHeight)return false;
        GUIUtility.keyboardControl=0;Activate(action);return true;
    }
    internal void Update()
    {
        bool settingsReady=StartupCompatibility.Available(CompatFeature.SettingsInput);
        if(!settingsReady&&(Model.IsOpen||Model.Capture!=SettingsBinding.None))Close();
        if(!Application.isFocused){_afterScopePressed="";EndSearchInput();_rulePressed="";_pressed=SettingsAction.None;_waitRelease=true;return;}
        if(_fixedPage){UpdateFixedPage();return;}
        if(Model.IsOpen&&Panel().Contains(Mouse())&&Input.mouseScrollDelta.y!=0){_mainScroll=Math.Max(0,Math.Min(Math.Max(0,LayoutHeight-Panel().height/MainScale),_mainScroll-Input.mouseScrollDelta.y*MainWheelStep));_pressed=SettingsAction.None;_afterScopePressed="";}
        if(ProcessAfterScopePointer())return;
        if(ProcessPointer())return;
        if(_waitRelease){if(!Input.anyKey)_waitRelease=false;return;}
        if(Model.Capture!=SettingsBinding.None){CaptureKey();return;}
        if(Typing())return;
        if(Model.IsOpen&&Input.GetKeyDown(KeyCode.Escape)){_blockedCancelFrame=Time.frameCount;Close();return;}
        bool Down(SettingsHotkey key)=>key.Bound&&Input.GetKeyDown(key.Key)&&key==new SettingsHotkey(key.Key,Ctrl,Alt,Shift);
        if(settingsReady&&Down(Model.Open))
        {
            if(Model.IsOpen)Close();else {SmartInsertController.Cancel("settings-window-open");Model.IsOpen=true;_pressed=SettingsAction.None;SettingsIntro.SettingsOpened();}
            MonoLog.Msg("Settings window "+(Model.IsOpen?"opened":"closed")+".");return;
        }
        if(!Model.IsOpen&&settingsReady&&Down(Model.SaveInventory)){SavedInventoryHotkey.Run();return;}
        var selfCheck=new SettingsHotkey(KeyCode.F9,true,true,true);
        if(!Model.IsOpen&&settingsReady&&selfCheck!=Model.Open&&selfCheck!=Model.SaveInventory&&
            selfCheck!=Model.Arrange&&selfCheck!=Model.Undo&&Down(selfCheck)){ArrangeSelfCheck.Start();return;}
        // Hidden per-profile comparison switch. Existing user bindings take priority.
        var comparison=new SettingsHotkey(KeyCode.F10,true,true,true);
        if(!Model.IsOpen&&settingsReady&&comparison!=Model.SaveInventory&&comparison!=Model.Arrange&&comparison!=Model.Undo&&
            comparison!=Model.Open&&Down(comparison)){SettingsRuntime.ToggleComparisonEngine();return;}
        if(!Model.IsOpen&&SettingsRuntime.ArrangeHotkeyEnabled&&Down(Model.Undo)){ArrangeUndo.StartLatest();return;}
        if(!Model.IsOpen&&SettingsRuntime.ArrangeHotkeyEnabled&&Down(Model.Arrange))OpenInventoryBatch.Start();
    }
    private void CaptureKey()
    {
        foreach(var key in Keys)
        {
            if(!Input.GetKeyDown(key))continue;
            if(key==KeyCode.Escape){Model.Capture=SettingsBinding.None;_waitRelease=true;_blockedCancelFrame=Time.frameCount;_status="";return;}
            Bind(Model.Capture,new(key,Ctrl,Alt,Shift));return;
        }
    }
    private void BeginCapture(SettingsBinding target){Model.Capture=target;_waitRelease=true;_status="";}
    private void Bind(SettingsBinding target,SettingsHotkey key)
    {
        if(!Model.TrySet(target,key,out var error)){_status=T(error,"Invalid or duplicate shortcut. Choose another key combination.");return;}
        _waitRelease=true;GUIUtility.keyboardControl=0;
        if(Save())_status="";
    }
    internal void Activate(SettingsAction action)
    {
        if(!ActionEnabled(action))return;
        ClearArrangeStatus();
        try
        {
        switch(action)
        {
            case SettingsAction.FixedRulesLink:OpenFixedPage();break;
            case SettingsAction.ModeSmart:SettingsRuntime.SetShortcutPreserve(false);Save();break;
            case SettingsAction.ModePreserve:SettingsRuntime.SetShortcutPreserve(true);Save();break;
            case SettingsAction.ScopeMouse:SettingsRuntime.SetScope(ArrangeShortcutScope.UnderMouse);Save();break;
            case SettingsAction.ScopeAll:SettingsRuntime.SetScope(ArrangeShortcutScope.AllOpen);Save();break;
            case SettingsAction.MenuTop:SettingsRuntime.SetMenuTop(!SettingsRuntime.MenuOnTop);Save();break;
            case SettingsAction.FixedPlacement:SettingsRuntime.SetFixedPlacement(!SettingsRuntime.FixedPlacement);Save();break;
            case SettingsAction.AutoInsertStatus:SettingsRuntime.SetInsertStatus(!SettingsRuntime.ShowSmartInsertStatus);Save();break;
            case SettingsAction.SaveInventoryModify:BeginCapture(SettingsBinding.SaveInventory);break;
            case SettingsAction.SaveInventoryClear:Bind(SettingsBinding.SaveInventory,SettingsHotkey.None);break;
            case SettingsAction.ReleaseNotices:SettingsRuntime.SetReleaseNotices(!SettingsRuntime.ShowReleaseNotices);Save();break;
            case SettingsAction.AfterInsertWait:PostInsertScopes.SetWait(!PostInsertScopes.WaitForClose);Save();break;
            case SettingsAction.AfterInsertContainers:SettingsRuntime.SetAfterInsertContainers(!SettingsRuntime.AfterInsertContainers);Save();break;
            case SettingsAction.AfterInsertInventory:SettingsRuntime.SetAfterInsertInventory(!SettingsRuntime.AfterInsertInventory);Save();break;
            case SettingsAction.AfterInsert:SettingsRuntime.SetArrangeAfterInsert(!SettingsRuntime.ArrangeAfterInsert);Save();break;
            case SettingsAction.AutoInsert:SettingsRuntime.SetAutoInsert(!SettingsRuntime.AutoInsert);Save();break;
            case SettingsAction.DefaultLayoutTidy:SettingsRuntime.SetCompactDefaultLayout(false);Save();break;
            case SettingsAction.DefaultLayoutCompact:SettingsRuntime.SetCompactDefaultLayout(true);Save();break;
            case SettingsAction.DefaultOrientation:SettingsRuntime.SetDefaultOrientation(!SettingsRuntime.DefaultOrientation);Save();break;
            case SettingsAction.Notifications:SettingsRuntime.SetNotifications(!SettingsRuntime.ShowArrangeNotifications);Save();break;
            case SettingsAction.BatchEnabled:SettingsRuntime.SetBatch(!SettingsRuntime.ArrangeHotkeyEnabled);if(!SettingsRuntime.ArrangeHotkeyEnabled&&Model.Capture is SettingsBinding.Arrange or SettingsBinding.Undo){Model.Capture=SettingsBinding.None;_waitRelease=false;}Save();break;
            case SettingsAction.PreserveEnabled:SettingsRuntime.SetPreserve(!SettingsRuntime.PreserveMenuEnabled);Save();break;
            case SettingsAction.OpenModify:BeginCapture(SettingsBinding.Open);break;
            case SettingsAction.OpenDefault:Bind(SettingsBinding.Open,SettingsHotkey.DefaultOpen);break;
            case SettingsAction.UndoModify:BeginCapture(SettingsBinding.Undo);break;
            case SettingsAction.UndoClear:Bind(SettingsBinding.Undo,SettingsHotkey.None);break;
            case SettingsAction.ArrangeModify:BeginCapture(SettingsBinding.Arrange);break;
            case SettingsAction.ArrangeClear:Bind(SettingsBinding.Arrange,SettingsHotkey.None);break;
            case SettingsAction.Defaults:SettingsRuntime.SetCompactDefaultLayout(false);SettingsRuntime.SetFixedPlacement(false);SettingsRuntime.SetReleaseNotices(true);SettingsRuntime.SetArrangeAfterInsert(false);PostInsertScopes.Reset();SettingsRuntime.SetInsertStatus(true);SettingsRuntime.SetAutoInsert(false);SettingsRuntime.SetShortcutPreserve(false);SettingsRuntime.SetDefaultOrientation(false);Model.Reset();SettingsRuntime.SetBatch(false);SettingsRuntime.SetScope(ArrangeShortcutScope.AllOpen);SettingsRuntime.SetPreserve(true);SettingsRuntime.SetMenuTop(false);SettingsRuntime.SetNotifications(false);_waitRelease=true;if(Save())_status="";break;
            case SettingsAction.Close:Close();break;
        }
        }
        catch(Exception ex){_status=T("保存或菜单刷新失败，请查看模组日志。","Save or menu refresh failed; see mod log.");MonoLog.Warning("Settings action "+action+": "+ex.Message);}
    }
    private void Styles()
    {
        if(_label!=null)return;
        _label=new(GUI.skin.label){wordWrap=false,alignment=TextAnchor.MiddleLeft};
        _button=new(GUI.skin.label){wordWrap=false,alignment=TextAnchor.MiddleCenter};
        _heading=new(GUI.skin.label){wordWrap=false,alignment=TextAnchor.MiddleLeft};
        _hint=new(GUI.skin.label){wordWrap=true,alignment=TextAnchor.UpperLeft};
        _title=new(GUI.skin.label){wordWrap=false,alignment=TextAnchor.MiddleCenter};
        _child=new(GUI.skin.label){wordWrap=false,alignment=TextAnchor.MiddleLeft};
        _auxCenter=new(GUI.skin.label){wordWrap=false,alignment=TextAnchor.MiddleCenter};
        _experiment=new(GUI.skin.label){wordWrap=false,alignment=TextAnchor.MiddleCenter};
        foreach(var style in new[]{_label,_button,_heading,_hint,_title,_child,_auxCenter,_experiment})style.padding=new RectOffset(0,0,0,0);
        _circle=new Texture2D(CircleTextureSize,CircleTextureSize,TextureFormat.RGBA32,false){hideFlags=HideFlags.HideAndDontSave};
        for(int y=0;y<CircleTextureSize;y++)for(int x=0;x<CircleTextureSize;x++)
        {float dx=x-(CircleTextureSize-1)/2f,dy=y-(CircleTextureSize-1)/2f;_circle.SetPixel(x,y,new Color(1,1,1,Math.Max(0,Math.Min(1,CircleTextureSize/2f-(float)Math.Sqrt(dx*dx+dy*dy)))));}
        _circle.Apply();
    }
    private static void Fill(Rect rect,Color color,Texture2D? texture=null)
    {var old=GUI.color;try{GUI.color=color;GUI.DrawTexture(rect,texture??Texture2D.whiteTexture);}finally{GUI.color=old;}}
    private void Label(Rect rect,string text,Color color,GUIStyle? style=null)
    {style??=_label!;style.normal.textColor=color;GUI.Label(rect,text,style);}
    private void Group(float y,string cn,string en)=>GroupAt(Local(Padding,y,ContentWidth,GroupHeight),T(cn,en),MainScale);
    private void GroupAt(Rect r,string text,float scale)
    {
        float w=Math.Min(r.width-GroupLineGap*scale,_heading!.CalcSize(new GUIContent(text)).x);
        FitLabel(new Rect(r.x,r.y,w,r.height),text,Muted,_heading);
        Fill(new Rect(r.x+w+GroupLineGap*scale,r.y+r.height/2,Math.Max(0,r.width-w-GroupLineGap*scale),Border),Edge);
    }
    private void Control(SettingsAction action,string text,bool? value=null,bool radio=false)
    {
        var r=Bounds(action);bool active=ActionEnabled(action),hover=active&&Hovered(r);
        bool child=action is SettingsAction.ScopeMouse or SettingsAction.ScopeAll or SettingsAction.AfterInsertWait or SettingsAction.DefaultLayoutTidy or SettingsAction.DefaultLayoutCompact;
        var color=!active?Disabled:child?ChildColor:TextColor;
        if(value.HasValue)
        {
            float size=MarkerSize*MainScale;DrawMark(new Rect(r.x,r.y+(r.height-size)/2,size,size),value.Value,active,radio,hover);
            FitLabel(new Rect(r.x+MarkerGutter*MainScale,r.y,r.width-MarkerGutter*MainScale,r.height),text,color,child?_child!:_label!);
        }
        else{Frame(r,!active?Disabled:hover?Accent:Edge,hover&&_pressed==action?ButtonPressed:ButtonBackground);FitLabel(r,text,color,_button!);}
    }
    private static string Display(SettingsHotkey key)=>key.Bound?key.ToString():T("未绑定","Unbound");
    internal void Draw()
    {
        if(!SmartArrangeMod.Lifecycle.Enabled||!Application.isFocused||!Model.IsOpen||!StartupCompatibility.Available(CompatFeature.SettingsInput))return;
        bool enabled=GUI.enabled,changed=GUI.changed;var matrix=GUI.matrix;int depth=GUI.depth;var color=GUI.color;var content=GUI.contentColor;
        try
        {
            GUI.enabled=true;GUI.color=Color.white;GUI.contentColor=Color.white;GUI.matrix=Matrix4x4.identity;GUI.depth=-20000;
            if(Event.current==null)return;
            if(Event.current.type!=EventType.Repaint)
            {
                if(_fixedPage)DrawSearchInput(Event.current);
                return;
            }
            if(_lastChinese!=Chinese||_lastRussian!=GameLanguage.Russian){_lastChinese=Chinese;_lastRussian=GameLanguage.Russian;_arrangeStatus="";_status="";}
            Styles();if(_fixedPage){DrawFixedPage();DrawSearchInput(Event.current);return;}
            var scale=MainScale;
            SetVisualFonts(scale);
            MeasureLayout();var p=Panel();
            Frame(p,Edge,Background);
            GUI.BeginGroup(p);_drawingClip=true;DrawMainPage();
            float maximumScroll=Math.Max(0,LayoutHeight-p.height/scale);
            if(maximumScroll>0)
            {
                var track=new Rect(p.width-ScrollbarInset-ScrollbarWidth,ScrollbarInset,ScrollbarWidth,p.height-2*ScrollbarInset);
                ScrollVisual(track,LayoutHeight*scale-2*ScrollbarInset,_mainScroll*scale);
            }
        }
        catch(Exception ex){MonoLog.Warning("Settings GUI: "+ex.Message);}
        finally{if(_drawingClip){GUI.EndGroup();_drawingClip=false;}GUI.enabled=enabled;GUI.changed=changed;GUI.color=color;GUI.contentColor=content;GUI.matrix=matrix;GUI.depth=depth;}
    }
    internal void Dispose(){Close();if(_circle!=null)UnityEngine.Object.Destroy(_circle);_circle=null;_label=_button=_heading=_title=_hint=_child=_auxCenter=_experiment=null;}
    internal void Close(){_afterScopePressed="";LeaveFixedPage();Model.IsOpen=false;Model.Capture=SettingsBinding.None;_pressed=SettingsAction.None;_waitRelease=false;_panelTop=null;_mainScroll=0;GUIUtility.keyboardControl=0;}
    internal void SceneChanged(){Close();_blockedPointerFrame=_blockedCancelFrame=-1;}
}
