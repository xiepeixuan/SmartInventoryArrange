using TMPro;
using UnityEngine;
using static SmartInventoryArrange.SettingsVisualStyle;
using UnityEngine.EventSystems;
using UnityEngine.UI;
namespace SmartInventoryArrange;

internal enum SettingsAction { None, BatchEnabled, PreserveEnabled, OpenModify, OpenDefault, ArrangeModify, ArrangeClear, Defaults, Close, MenuTop, ScopeMouse, ScopeAll, Notifications, DefaultOrientation, ModeSmart, ModePreserve, UndoModify, UndoClear, AutoInsert, AutoInsertStatus, AfterInsert, ReleaseNotices, FixedPlacement, FixedRulesLink, AfterInsertContainers, AfterInsertInventory, AfterInsertWait, AutoInsertHidden, ContentRouting, CopyDiagnostics, ReferenceTabNames, BatchPageRoom, ReplayReleaseNotice, AfterScopeToggle, TopClose }

internal sealed partial class UnifiedSettingsGui
{
    internal readonly SettingsHotkeys Model=new();
    private readonly ModConfig _config;
    private readonly ConfigEntry<string> _open,_arrange,_undo;
    private GUIStyle? _label,_button,_heading,_title,_hint;
    private Texture2D? _circle;
    private SettingsAction _pressed;
    private int _consumedShortcutFrame=-1,_paintedFrame=-1;
    private bool _ownsLeftPress;
    private int _pressWidth,_pressHeight,_blockedPointerFrame=-1,_blockedCancelFrame=-1;
    private float _pressScale;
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
        _status=T("修改后自动保存","Changes are saved automatically");
    }
    internal void SetStatus(string text)=>_arrangeStatus=SettingsRuntime.ShowArrangeNotifications?text:"";
    internal void ClearArrangeStatus()=>_arrangeStatus="";
    private bool Save()
    {
        try {_open.Set(Model.Open.ToString());_arrange.Set(Model.Arrange.ToString());_undo.Set(Model.Undo.ToString());_config.Save();return true;}
        catch(Exception ex){_status=T("保存失败；本次会话仍生效。","Save failed; session settings remain active.");MonoLog.Warning("Settings save: "+ex.Message);return false;}
    }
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
        float s=MainScale,w=F6Width*s;
        float h=Math.Max(1,Math.Min(LayoutHeight*s,Screen.height-2*ScreenMargin));
        float top=Math.Max(ScreenMargin,(Screen.height-h)/2f);
        if(_panelTop.HasValue&&_panelWidth==Screen.width&&_panelHeight==Screen.height&&_panelScale==s)
            top=Math.Min(_panelTop.Value,Screen.height-ScreenMargin-h);
        return new((Screen.width-w)/2f,top,w,h);
    }
    private static Rect MainBodyPanel()
    {
        var p=Panel();float title=F6TitleHeight*MainScale;
        return new(p.x,p.y+title,p.width,Math.Max(0,p.height-title-F6Stroke*MainScale));
    }
    private static Rect Local(float x,float y,float w,float h)
    {
        var p=Panel();float s=MainScale;
        return new((_drawingClip?0:p.x)+x*s,(_drawingClip?-F6TitleHeight*s:p.y)+(y-_mainScroll)*s,w*s,h*s);
    }
    internal static Rect Bounds(SettingsAction action)
    {
        if(action==SettingsAction.TopClose)
        {
            var p=Panel();float s=MainScale;
            return new(p.x+p.width-(F6HeaderRight+F6HeaderClose)*s,p.y+(F6TitleHeight-F6HeaderClose)*s/2,F6HeaderClose*s,F6HeaderClose*s);
        }
        if(_mainBounds.Count==0)BuildMainLayout(null);
        return _mainBounds.TryGetValue(action,out var r)?Local(r.x,r.y,r.width,r.height):default;
    }
    private static Rect ClipHit(Rect rect,Rect viewport)
    {
        float x=Math.Max(rect.x,viewport.x),y=Math.Max(rect.y,viewport.y);
        float right=Math.Min(rect.x+rect.width,viewport.x+viewport.width),bottom=Math.Min(rect.y+rect.height,viewport.y+viewport.height);
        return right>x&&bottom>y?new Rect(x,y,right-x,bottom-y):default;
    }
    internal static Rect HitBounds(SettingsAction action)
        =>!ActionEnabled(action)?default:ClipHit(Bounds(action),action==SettingsAction.TopClose?Panel():MainBodyPanel());
    internal static bool ActionEnabled(SettingsAction action)=>
        (action==SettingsAction.AutoInsertStatus||action==SettingsAction.AutoInsertHidden)?SettingsRuntime.AutoInsert:
        action==SettingsAction.ContentRouting?SettingsRuntime.ContentRoutingAvailable:
        action is SettingsAction.ReferenceTabNames or SettingsAction.BatchPageRoom?SettingsRuntime.RouteByContents:
        action==SettingsAction.CopyDiagnostics?StartupCompatibility.HasDiagnostics:
        action==SettingsAction.AfterInsertWait?SettingsRuntime.ArrangeAfterInsert&&PostInsertScopes.AnyContainers:
        action is SettingsAction.AfterInsertContainers or SettingsAction.AfterInsertInventory or SettingsAction.AfterScopeToggle?SettingsRuntime.ArrangeAfterInsert:
        SettingsRuntime.ArrangeHotkeyEnabled||
        action is not (SettingsAction.ArrangeModify or SettingsAction.ArrangeClear or SettingsAction.ScopeMouse or SettingsAction.ScopeAll or SettingsAction.UndoModify or SettingsAction.UndoClear);
    private bool PointerOverPanel=>Model.IsOpen&&_paintedFrame>=0&&Time.frameCount-_paintedFrame<=1&&
        (_fixedPage?_rulePanel:Panel()).Contains(Mouse());
    internal bool BlocksPointer=>SmartArrangeMod.Lifecycle.Enabled&&Application.isFocused&&(_blockedPointerFrame==Time.frameCount||PointerOverPanel);
    internal bool BlocksPointerTail=>SmartArrangeMod.Lifecycle.Enabled&&Application.isFocused&&_blockedPointerFrame==Time.frameCount;
    private void CancelPointerPress(){_ownsLeftPress=false;_pressed=SettingsAction.None;_rulePressed=_afterScopePressed="";}
    internal void FocusLost(){CancelPointerPress();_paintedFrame=_blockedPointerFrame=_blockedCancelFrame=-1;EndSearchInput();}
    private void UpdatePointerLifetime()
    {
        if(Input.GetMouseButtonDown(0))
        {
            CancelPointerPress();
            _ownsLeftPress=PointerOverPanel;
            if(_ownsLeftPress)_blockedPointerFrame=Time.frameCount;
        }
        else if(Input.GetMouseButtonUp(0))
        {
            if(_ownsLeftPress&&PointerOverPanel)_blockedPointerFrame=Time.frameCount;
            _ownsLeftPress=false;
        }
        else if(!Input.GetMouseButton(0))CancelPointerPress();
    }
    internal bool BlocksCancel=>SmartArrangeMod.Lifecycle.Enabled&&(Model.IsOpen||_blockedCancelFrame==Time.frameCount);
    private SettingsAction Hit(Vector2 point)
    {
        if(!Model.IsOpen||!Panel().Contains(point))return SettingsAction.None;
        for(int n=(int)SettingsAction.TopClose;n>=(int)SettingsAction.BatchEnabled;n--)
        {
            var action=(SettingsAction)n;
            if(HitBounds(action).Contains(point))return action;
        }
        return SettingsAction.None;
    }
    private bool ProcessPointer()
    {
        if(!Model.IsOpen){_pressed=SettingsAction.None;return false;}
        var hit=Hit(Mouse());
        if(Input.GetMouseButtonDown(0)){_pressed=hit;_pressWidth=Screen.width;_pressHeight=Screen.height;_pressScale=MainScale;}
        if(!Input.GetMouseButtonUp(0))return false;
        var action=_pressed;_pressed=SettingsAction.None;
        if(action==SettingsAction.None||action!=hit||Screen.width!=_pressWidth||Screen.height!=_pressHeight||MainScale!=_pressScale)return false;
        _blockedPointerFrame=Time.frameCount;
        GUIUtility.keyboardControl=0;Activate(action);return true;
    }
    internal void Update()
    {
        bool settingsReady=StartupCompatibility.Available(CompatFeature.SettingsInput);
        if(!settingsReady&&(Model.IsOpen||Model.Capture!=SettingsBinding.None))Close();
        if(!Application.isFocused){InputRecovery.FocusChanged();FocusLost();ReportIgnored("unfocused",default,show:false);return;}
        var mods=InputRecovery.Read();
        UpdatePointerLifetime();
        if(_fixedPage){UpdateFixedPage(mods);return;}
        if(Model.IsOpen&&Panel().Contains(Mouse())&&Input.mouseScrollDelta.y!=0){_mainScroll=ClampMainScroll(_mainScroll-Input.mouseScrollDelta.y*MainWheelStep);_pressed=SettingsAction.None;_afterScopePressed="";}
        if(ProcessAfterScopePointer()||ProcessPointer()){ReportIgnored("settings-window",mods);return;}
        if(_consumedShortcutFrame==Time.frameCount){ReportIgnored("waiting-release",mods);return;}
        if(Model.Capture!=SettingsBinding.None){CaptureKey(mods);return;}
        if(Typing()){ReportIgnored("typing",mods);return;}
        if(Model.IsOpen&&Input.GetKeyDown(KeyCode.Escape)){_blockedCancelFrame=Time.frameCount;Close();return;}
        if(Pressed(Model.Open)&&mods.Matches(Model.Open))
        {
            if(!settingsReady){CompatibilityMessages.Show(CompatFeature.SettingsInput);return;}
            InputRecovery.ClearHint();
            if(Model.IsOpen)Close();else {SmartInsertController.Cancel("settings-window-open");Model.IsOpen=true;_pressed=SettingsAction.None;SettingsIntro.SettingsOpened();}
            MonoLog.Msg("Settings window "+(Model.IsOpen?"opened":"closed")+".");return;
        }
        if(!Model.IsOpen&&SettingsRuntime.ArrangeHotkeyEnabled)
        {
            if(Pressed(Model.Undo)&&mods.Matches(Model.Undo))
            {
                InputRecovery.ClearHint();
                if(!ArrangeUndo.StartLatest()&&StartupCompatibility.Available(CompatFeature.Undo))
                    InputRecovery.Ignored("undo",Model.Undo,OpenInventoryBatch.AlreadyRunning||
                        SmartInsertController.PendingCount>0?"busy":"no-undo",mods);
                return;
            }
            if(Pressed(Model.Arrange)&&mods.Matches(Model.Arrange))
            {
                if(OpenInventoryBatch.AlreadyRunning&&StartupCompatibility.Available(CompatFeature.Scheduling))
                    InputRecovery.Ignored("arrange",Model.Arrange,"busy",mods);
                else{InputRecovery.ClearHint();OpenInventoryBatch.Start();}
                return;
            }
        }
        ReportIgnored("modifiers-mismatch",mods);
    }
    private static bool Pressed(SettingsHotkey key)=>key.Bound&&Input.GetKeyDown(key.Key);
    private void ReportIgnored(string reason,InputModifiers mods,bool show=true)
    {
        if(!show&&(Pressed(Model.Open)||SettingsRuntime.ArrangeHotkeyEnabled&&(Pressed(Model.Undo)||Pressed(Model.Arrange))))
            mods=InputRecovery.RawForDiagnostics();
        if(Pressed(Model.Open))InputRecovery.Ignored("settings",Model.Open,reason,mods,show);
        else if(SettingsRuntime.ArrangeHotkeyEnabled)
        {
            if(Model.IsOpen&&reason=="modifiers-mismatch")reason="settings-window";
            if(Pressed(Model.Undo))InputRecovery.Ignored("undo",Model.Undo,reason,mods,show);
            else if(Pressed(Model.Arrange))InputRecovery.Ignored("arrange",Model.Arrange,reason,mods,show);
        }
    }
    private string FooterStatus
    {
        get{var hint=InputRecovery.Hint(SmartInsertFeedback.Now);return hint.Length>0?hint:_status;}
    }
    private void CaptureKey(InputModifiers mods)
    {
        foreach(var key in Keys)
        {
            if(!Input.GetKeyDown(key))continue;
            if(key==KeyCode.Escape){Model.Capture=SettingsBinding.None;_consumedShortcutFrame=Time.frameCount;_blockedCancelFrame=Time.frameCount;_status="";return;}
            Bind(Model.Capture,new(key,mods.Ctrl,mods.Alt,mods.Shift));return;
        }
    }
    private void BeginCapture(SettingsBinding target){Model.Capture=target;_consumedShortcutFrame=Time.frameCount;_status="";}
    private void Bind(SettingsBinding target,SettingsHotkey key)
    {
        if(!Model.TrySet(target,key,out var error)){_status=T(error,"Invalid or duplicate shortcut. Choose another key combination.");return;}
        _consumedShortcutFrame=Time.frameCount;GUIUtility.keyboardControl=0;
        if(Save())_status="";
    }
    internal void Activate(SettingsAction action)
    {
        if(!ActionEnabled(action))return;
        if(action==SettingsAction.AfterScopeToggle){_scopesExpanded=!_scopesExpanded;return;}
        ClearArrangeStatus();
        try
        {
        switch(action)
        {
            case SettingsAction.ReplayReleaseNotice:Close();ReleaseNotice.Replay();break;
            case SettingsAction.CopyDiagnostics:CopyDiagnostics();break;
            case SettingsAction.FixedRulesLink:OpenFixedPage();break;
            case SettingsAction.ModeSmart:SettingsRuntime.SetShortcutPreserve(false);Save();break;
            case SettingsAction.ModePreserve:SettingsRuntime.SetShortcutPreserve(true);Save();break;
            case SettingsAction.ScopeMouse:SettingsRuntime.SetScope(ArrangeShortcutScope.UnderMouse);Save();break;
            case SettingsAction.ScopeAll:SettingsRuntime.SetScope(ArrangeShortcutScope.AllOpen);Save();break;
            case SettingsAction.MenuTop:SettingsRuntime.SetMenuTop(!SettingsRuntime.MenuOnTop);Save();break;
            case SettingsAction.FixedPlacement:SettingsRuntime.SetFixedPlacement(!SettingsRuntime.FixedPlacement);Save();break;
            case SettingsAction.AutoInsertHidden:SettingsRuntime.SetIncludeHiddenPages(!SettingsRuntime.IncludeHiddenPages);Save();break;
            case SettingsAction.ContentRouting:SettingsRuntime.SetRouteByContents(!SettingsRuntime.RouteByContents);Save();break;
            case SettingsAction.BatchPageRoom:SettingsRuntime.SetBatchPageRoom(!SettingsRuntime.BatchPageRoom);Save();break;
            case SettingsAction.ReferenceTabNames:SettingsRuntime.SetReferenceTabNames(!SettingsRuntime.ReferenceTabNames);Save();break;
            case SettingsAction.AutoInsertStatus:SettingsRuntime.SetInsertStatus(!SettingsRuntime.ShowSmartInsertStatus);Save();break;
            case SettingsAction.ReleaseNotices:SettingsRuntime.SetReleaseNotices(!SettingsRuntime.ShowReleaseNotices);Save();break;
            case SettingsAction.AfterInsertWait:PostInsertScopes.SetWait(!PostInsertScopes.WaitForClose);Save();break;
            case SettingsAction.AfterInsertContainers:SettingsRuntime.SetAfterInsertContainers(!SettingsRuntime.AfterInsertContainers);Save();break;
            case SettingsAction.AfterInsertInventory:SettingsRuntime.SetAfterInsertInventory(!SettingsRuntime.AfterInsertInventory);Save();break;
            case SettingsAction.AfterInsert:SettingsRuntime.SetArrangeAfterInsert(!SettingsRuntime.ArrangeAfterInsert);Save();break;
            case SettingsAction.AutoInsert:SettingsRuntime.SetAutoInsert(!SettingsRuntime.AutoInsert);Save();break;
            case SettingsAction.DefaultOrientation:SettingsRuntime.SetDefaultOrientation(!SettingsRuntime.DefaultOrientation);Save();break;
            case SettingsAction.Notifications:SettingsRuntime.SetNotifications(!SettingsRuntime.ShowArrangeNotifications);Save();break;
            case SettingsAction.BatchEnabled:SettingsRuntime.SetBatch(!SettingsRuntime.ArrangeHotkeyEnabled);if(!SettingsRuntime.ArrangeHotkeyEnabled&&Model.Capture is SettingsBinding.Arrange or SettingsBinding.Undo){Model.Capture=SettingsBinding.None;_consumedShortcutFrame=-1;}Save();break;
            case SettingsAction.PreserveEnabled:SettingsRuntime.SetPreserve(!SettingsRuntime.PreserveMenuEnabled);Save();break;
            case SettingsAction.OpenModify:BeginCapture(SettingsBinding.Open);break;
            case SettingsAction.OpenDefault:Bind(SettingsBinding.Open,SettingsHotkey.DefaultOpen);break;
            case SettingsAction.UndoModify:BeginCapture(SettingsBinding.Undo);break;
            case SettingsAction.UndoClear:Bind(SettingsBinding.Undo,SettingsHotkey.None);break;
            case SettingsAction.ArrangeModify:BeginCapture(SettingsBinding.Arrange);break;
            case SettingsAction.ArrangeClear:Bind(SettingsBinding.Arrange,SettingsHotkey.None);break;
            case SettingsAction.Defaults:SettingsRuntime.SetFixedPlacement(false);SettingsRuntime.SetReleaseNotices(true);SettingsRuntime.SetArrangeAfterInsert(false);PostInsertScopes.Reset();SettingsRuntime.SetRouteByContents(false);SettingsRuntime.SetReferenceTabNames(false);if(SettingsRuntime.BatchPageRoom)SettingsRuntime.SetBatchPageRoom(false);SettingsRuntime.SetInsertStatus(true);SettingsRuntime.SetIncludeHiddenPages(false);SettingsRuntime.SetAutoInsert(false);SettingsRuntime.SetShortcutPreserve(false);SettingsRuntime.SetDefaultOrientation(false);Model.Reset();SettingsRuntime.SetBatch(false);SettingsRuntime.SetScope(ArrangeShortcutScope.AllOpen);SettingsRuntime.SetPreserve(true);SettingsRuntime.SetMenuTop(false);SettingsRuntime.SetNotifications(false);_consumedShortcutFrame=Time.frameCount;if(Save())_status="";break;
            case SettingsAction.TopClose:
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
        _mainTitle=new(GUI.skin.label){fontStyle=FontStyle.Normal,wordWrap=false,alignment=TextAnchor.MiddleLeft};
        _mainSection=new(GUI.skin.label){fontStyle=FontStyle.Normal,wordWrap=false,alignment=TextAnchor.MiddleLeft};
        _mainCloseLabel=new(GUI.skin.label){wordWrap=false,alignment=TextAnchor.MiddleCenter};
        foreach(var style in new[]{_label,_button,_heading,_hint,_title,_child,_auxCenter,_experiment,_mainTitle,_mainSection,_mainCloseLabel})style.padding=new RectOffset(0,0,0,0);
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
        bool child=action is SettingsAction.ScopeMouse or SettingsAction.ScopeAll or SettingsAction.AfterInsertWait or SettingsAction.AutoInsertHidden or SettingsAction.ReferenceTabNames or SettingsAction.BatchPageRoom;
        var color=active?TextColor:Disabled;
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
            Styles();if(_fixedPage){DrawFixedPage();_paintedFrame=Time.frameCount;DrawSearchInput(Event.current);return;}
            var scale=MainScale;
            SetVisualFonts(scale);
            MeasureClues(scale);
            MeasureLayout();var p=Panel();
            DrawMainShell(p);
            var body=MainBodyPanel();
            GUI.BeginGroup(body);_drawingClip=true;
            DrawMainPage();
            GUI.EndGroup();_drawingClip=false;
            DrawMainHeader();_paintedFrame=Time.frameCount;
            float scrollInset=ScrollbarInset*scale,scrollWidth=ScrollbarWidth*scale;
            if(ClampMainScroll(float.MaxValue)>0&&body.height>2*scrollInset)
            {
                var track=new Rect(body.x+body.width-scrollInset-scrollWidth,body.y+scrollInset,scrollWidth,body.height-2*scrollInset);
                ScrollVisual(track,(LayoutHeight-F6TitleHeight)*scale-2*scrollInset,_mainScroll*scale,scale);
            }
        }
        catch(Exception ex){MonoLog.Warning("Settings GUI: "+ex.Message);}
        finally{if(_drawingClip){GUI.EndGroup();_drawingClip=false;}GUI.enabled=enabled;GUI.changed=changed;GUI.color=color;GUI.contentColor=content;GUI.matrix=matrix;GUI.depth=depth;}
    }
    internal void Dispose(){Close();if(_circle!=null)UnityEngine.Object.Destroy(_circle);_circle=null;_label=_button=_heading=_title=_hint=_child=_auxCenter=_experiment=_mainTitle=_mainSection=_mainCloseLabel=null;_fontCaption=null;_titleLoader=null;}
    internal void Close(){_diagnosticsCopied=false;_afterScopePressed="";LeaveFixedPage();Model.IsOpen=false;Model.Capture=SettingsBinding.None;CancelPointerPress();_consumedShortcutFrame=_paintedFrame=-1;_panelTop=null;_mainScroll=0;GUIUtility.keyboardControl=0;}
    internal void SceneChanged(){Close();_blockedPointerFrame=_blockedCancelFrame=-1;}
}
