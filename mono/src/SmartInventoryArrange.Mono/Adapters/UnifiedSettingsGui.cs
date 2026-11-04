using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
namespace SmartInventoryArrange;

internal enum SettingsAction { None, BatchEnabled, PreserveEnabled, OpenModify, OpenDefault, ArrangeModify, ArrangeClear, Defaults, Close, MenuTop, ScopeMouse, ScopeAll, Notifications, DefaultOrientation, ModeSmart, ModePreserve, UndoModify, UndoClear, AutoInsert, AutoInsertStatus }

internal sealed class UnifiedSettingsGui
{
    internal readonly SettingsHotkeys Model=new();
    private readonly ModConfig _config;
    private readonly ConfigEntry<string> _open,_arrange,_undo;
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
        _status=T("修改后自动保存","Changes are saved automatically");
    }
    internal void SetStatus(string text)=>_arrangeStatus=SettingsRuntime.ShowArrangeNotifications?text:"";
    internal void ClearArrangeStatus()=>_arrangeStatus="";
    private bool Save()
    {
        try {_open.Set(Model.Open.ToString());_arrange.Set(Model.Arrange.ToString());_undo.Set(Model.Undo.ToString());_config.Save();return true;}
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
    private static float _hintOne=40,_hintTwo=40;
    internal static float LayoutHeight=>505+_hintOne+_hintTwo;
    private static float InsertY=>396+_hintOne;
    private static float StatusY=>InsertY+28+_hintTwo;
    private static float ButtonsY=>StatusY+31;
    private int _layoutWidth=-1,_layoutHeight=-1;
    private string _layoutText="";
    private static string OrientationHint=>T("默认会把物品转成竖放来省空间。开启后不转。枪械除外。","Items are normally rotated upright to save space. When enabled, they stay in their vanilla orientation. Firearms are excluded.");
    private static string InsertHint=>T("能直接放进去就不动任何东西。放不下也没关系，不用先腾出整块空位：把东西拖到容器内任意位置，就会自动整理并塞进去。仅对已打开的容器有效。一次拖入多件会尽量全部塞入，塞不下的留在外面。","If items fit directly, nothing moves. If they don't, there is no need to clear a large space first: drop them anywhere inside the container and the mod will rearrange things to fit them in. Only works with open containers. When dropping multiple items, it tries to fit them all; any that don't fit remain in their original location.");
    // Measure with Unity's actual font, wrapping and available pixel width.
    // Cache until viewport or localization changes; Update hit testing uses the
    // same measured coordinates as drawing, with no separate guessed rectangles.
    private void MeasureLayout()
    {
        string text=OrientationHint+InsertHint;
        if(_layoutWidth==Screen.width&&_layoutHeight==Screen.height&&_layoutText==text)return;
        _layoutWidth=Screen.width;_layoutHeight=Screen.height;_layoutText=text;_pressed=SettingsAction.None;
        _hintOne=_hintTwo=40;
        for(int n=0;n<16;n++)
        {
            var p=Panel();float sy=p.height/LayoutHeight,scale=Math.Min(p.width/570,sy);
            _hint!.fontSize=Math.Max(8,(int)(13*scale));
            float width=507*p.width/570;
            float one=Math.Max(_hintOne,(_hint.CalcHeight(new GUIContent(OrientationHint),width)+6)/sy);
            float two=Math.Max(_hintTwo,(_hint.CalcHeight(new GUIContent(InsertHint),width)+6)/sy);
            if(one-_hintOne<.1f&&two-_hintTwo<.1f)break;
            _hintOne=one;_hintTwo=two;
        }
    }
    internal static Rect Panel()
    {
        float w=Math.Max(1,Math.Min(570,Screen.width-20)),h=Math.Max(1,Math.Min(LayoutHeight,Screen.height-20));
        return new((Screen.width-w)/2f,(Screen.height-h)/2f,w,h);
    }
    private static Rect Local(float x,float y,float w,float h)
    {var p=Panel();return new(p.x+x*p.width/570,p.y+y*p.height/LayoutHeight,w*p.width/570,h*p.height/LayoutHeight);}
    internal static Rect Bounds(SettingsAction action)=>action switch
    {
        SettingsAction.UndoModify=>Local(400,111,68,25),SettingsAction.UndoClear=>Local(478,111,68,25),
        SettingsAction.BatchEnabled=>Local(20,55,530,24),
        SettingsAction.ArrangeModify=>Local(400,82,68,25),SettingsAction.ArrangeClear=>Local(478,82,68,25),
        SettingsAction.ModeSmart=>Local(112,140,234,24),SettingsAction.ModePreserve=>Local(346,140,204,24),
        SettingsAction.ScopeMouse=>Local(112,168,234,24),SettingsAction.ScopeAll=>Local(346,168,204,24),
        SettingsAction.PreserveEnabled=>Local(20,226,530,24),SettingsAction.MenuTop=>Local(20,254,530,24),
        SettingsAction.OpenModify=>Local(400,311,68,25),SettingsAction.OpenDefault=>Local(478,311,68,25),
        SettingsAction.Notifications=>Local(20,340,530,24),SettingsAction.DefaultOrientation=>Local(20,368,530,24),
        SettingsAction.AutoInsert=>Local(20,InsertY,530,24),
        SettingsAction.AutoInsertStatus=>Local(38,StatusY,512,24),
        SettingsAction.Defaults=>Local(20,ButtonsY,124,28),SettingsAction.Close=>Local(454,ButtonsY,96,28),_=>default
    };
    internal static bool ActionEnabled(SettingsAction action)=>SettingsRuntime.ArrangeHotkeyEnabled||
        action is not (SettingsAction.ArrangeModify or SettingsAction.ArrangeClear or SettingsAction.ModeSmart or SettingsAction.ModePreserve or SettingsAction.ScopeMouse or SettingsAction.ScopeAll or SettingsAction.UndoModify or SettingsAction.UndoClear);
    internal bool BlocksPointer=>SmartArrangeMod.Lifecycle.Enabled&&(_blockedPointerFrame==Time.frameCount||(Model.IsOpen&&(Panel().Contains(Mouse())||_pressed!=SettingsAction.None)));
    internal bool BlocksCancel=>SmartArrangeMod.Lifecycle.Enabled&&(Model.IsOpen||_blockedCancelFrame==Time.frameCount);
    private SettingsAction Hit(Vector2 point)
    {
        if(!Model.IsOpen)return SettingsAction.None;
        for(int n=(int)SettingsAction.AutoInsertStatus;n>=(int)SettingsAction.BatchEnabled;n--)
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
        if(!Application.isFocused){_pressed=SettingsAction.None;_waitRelease=true;return;}
        if(ProcessPointer())return;
        if(_waitRelease){if(!Input.anyKey)_waitRelease=false;return;}
        if(Model.Capture!=SettingsBinding.None){CaptureKey();return;}
        if(Typing())return;
        if(Model.IsOpen&&Input.GetKeyDown(KeyCode.Escape)){_blockedCancelFrame=Time.frameCount;Close();return;}
        bool Down(SettingsHotkey key)=>key.Bound&&Input.GetKeyDown(key.Key)&&key==new SettingsHotkey(key.Key,Ctrl,Alt,Shift);
        if(Down(Model.Open))
        {
            if(Model.IsOpen)Close();else {SmartInsertController.Cancel("settings-window-open");Model.IsOpen=true;_pressed=SettingsAction.None;}
            MonoLog.Msg("Settings window "+(Model.IsOpen?"opened":"closed")+".");return;
        }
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
            case SettingsAction.ModeSmart:SettingsRuntime.SetShortcutPreserve(false);Save();break;
            case SettingsAction.ModePreserve:SettingsRuntime.SetShortcutPreserve(true);Save();break;
            case SettingsAction.ScopeMouse:SettingsRuntime.SetScope(ArrangeShortcutScope.UnderMouse);Save();break;
            case SettingsAction.ScopeAll:SettingsRuntime.SetScope(ArrangeShortcutScope.AllOpen);Save();break;
            case SettingsAction.MenuTop:SettingsRuntime.SetMenuTop(!SettingsRuntime.MenuOnTop);Save();break;
            case SettingsAction.AutoInsertStatus:SettingsRuntime.SetInsertStatus(!SettingsRuntime.ShowSmartInsertStatus);Save();break;
            case SettingsAction.AutoInsert:SettingsRuntime.SetAutoInsert(!SettingsRuntime.AutoInsert);Save();break;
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
            case SettingsAction.Defaults:SettingsRuntime.SetInsertStatus(true);SettingsRuntime.SetAutoInsert(true);SettingsRuntime.SetShortcutPreserve(false);SettingsRuntime.SetDefaultOrientation(false);Model.Reset();SettingsRuntime.SetBatch(false);SettingsRuntime.SetScope(ArrangeShortcutScope.AllOpen);SettingsRuntime.SetPreserve(true);SettingsRuntime.SetMenuTop(false);SettingsRuntime.SetNotifications(false);_waitRelease=true;if(Save())_status="";break;
            case SettingsAction.Close:Close();break;
        }
        }
        catch(Exception ex){_status=T("保存或菜单刷新失败，请查看模组日志。","Save or menu refresh failed; see mod log.");MonoLog.Warning("Settings action "+action+": "+ex.Message);}
    }
    private static readonly Color TextColor=new(.92f,.94f,.96f,1),Muted=new(.66f,.70f,.74f,1),Disabled=new(.36f,.39f,.43f,1),Accent=new(.38f,.78f,.91f,1);
    private void Styles()
    {
        if(_label!=null)return;
        _label=new(GUI.skin.label){wordWrap=false,alignment=TextAnchor.MiddleLeft};
        _button=new(GUI.skin.label){wordWrap=false,alignment=TextAnchor.MiddleCenter};
        _heading=new(GUI.skin.label){wordWrap=false,alignment=TextAnchor.MiddleLeft};
        _hint=new(GUI.skin.label){wordWrap=true,alignment=TextAnchor.MiddleLeft};
        _title=new(GUI.skin.label){wordWrap=false,alignment=TextAnchor.MiddleCenter};
        _circle=new Texture2D(32,32,TextureFormat.RGBA32,false){hideFlags=HideFlags.HideAndDontSave};
        for(int y=0;y<32;y++)for(int x=0;x<32;x++)
        {float dx=x-15.5f,dy=y-15.5f;_circle.SetPixel(x,y,new Color(1,1,1,Math.Max(0,Math.Min(1,16-(float)Math.Sqrt(dx*dx+dy*dy)))));}
        _circle.Apply();
    }
    private static void Fill(Rect rect,Color color,Texture2D? texture=null)
    {var old=GUI.color;try{GUI.color=color;GUI.DrawTexture(rect,texture??Texture2D.whiteTexture);}finally{GUI.color=old;}}
    private void Label(Rect rect,string text,Color color,GUIStyle? style=null)
    {style??=_label!;style.normal.textColor=color;GUI.Label(rect,text,style);}
    private void Group(float y,string cn,string en)
    {Label(Local(20,y,160,20),T(cn,en),Muted,_heading);Fill(Local(185,y+10,365,1),new Color(.26f,.29f,.33f,1));}
    private void Control(SettingsAction action,string text,bool? value=null,bool radio=false)
    {
        var r=Bounds(action);bool active=ActionEnabled(action),hover=active&&r.Contains(Mouse());
        var color=active?TextColor:Disabled;float scale=Math.Min(Panel().width/570,Panel().height/LayoutHeight);
        if(value.HasValue)
        {
            float size=16*scale,edge=Math.Max(1,scale);var mark=new Rect(r.x,r.y+(r.height-size)/2,size,size);
            Fill(mark,active&&value.Value?Accent:active?Muted:Disabled,radio?_circle:null);
            Fill(new Rect(mark.x+edge,mark.y+edge,size-2*edge,size-2*edge),new Color(.08f,.10f,.13f,1),radio?_circle:null);
            if(value.Value)Fill(new Rect(mark.x+4*scale,mark.y+4*scale,size-8*scale,size-8*scale),active?Accent:Disabled,radio?_circle:null);
            Label(new Rect(r.x+23*scale,r.y,r.width-23*scale,r.height),text,color);
        }
        else
        {
            Fill(r,active&&hover?Accent:new Color(.30f,.34f,.39f,1));
            float edge=Math.Max(1,scale);
            Fill(new Rect(r.x+edge,r.y+edge,r.width-2*edge,r.height-2*edge),hover&&_pressed==action?new Color(.15f,.30f,.36f,1):new Color(.13f,.16f,.20f,1));
            Label(r,text,color,_button);
        }
    }
    private void Keycap(float y,SettingsHotkey key,SettingsBinding binding,Color foreground)
    {
        var r=Local(215,y,180,24);float scale=Math.Min(Panel().width/570,Panel().height/LayoutHeight);
        Fill(r,Model.Capture==binding?Accent:new Color(.34f,.39f,.45f,1));
        Fill(Local(216,y+1,178,22),new Color(.12f,.15f,.19f,1));
        var caption=Model.Capture==binding?T("请按键… Esc 取消","Press key… Esc cancels"):Display(key);
        Label(Local(222,y,166,24),caption,Model.Capture==binding?Accent:foreground);
    }
    private void ExperimentBadge(float y,string chinese,string english)
    {
        bool cn=Chinese;float badgeWidth=cn?38:94;
        var badge=Local(43,y+4,badgeWidth,16);Fill(badge,new Color(.27f,.20f,.13f,1));
        int previousSize=_heading!.fontSize;
        _heading.fontSize=Math.Max(8,(int)(12*Math.Min(Panel().width/570,Panel().height/LayoutHeight)));
        Label(badge,T("实验","Experimental"),new Color(.95f,.70f,.38f,1),_heading);
        _heading.fontSize=previousSize;
        Label(Local(cn?86:142,y,cn?464:408,24),T(chinese,english),TextColor);
    }
    private static string Display(SettingsHotkey key)=>key.Bound?key.ToString():T("未绑定","Unbound");
    internal void Draw()
    {
        if(!SmartArrangeMod.Lifecycle.Enabled||!Application.isFocused||!Model.IsOpen)return;
        bool enabled=GUI.enabled;var matrix=GUI.matrix;int depth=GUI.depth;var color=GUI.color;var content=GUI.contentColor;
        try
        {
            GUI.enabled=true;GUI.color=Color.white;GUI.contentColor=Color.white;GUI.matrix=Matrix4x4.identity;GUI.depth=-20000;
            if(Event.current==null||Event.current.type!=EventType.Repaint)return;
            if(_lastChinese!=Chinese||_lastRussian!=GameLanguage.Russian){_lastChinese=Chinese;_lastRussian=GameLanguage.Russian;_arrangeStatus="";_status="";}
            Styles();MeasureLayout();var p=Panel();float scale=Math.Min(p.width/570,p.height/LayoutHeight);
            _label!.fontSize=Math.Max(8,(int)((Chinese?16:14)*scale));_button!.fontSize=Math.Max(8,(int)(14*scale));
            _heading!.fontSize=Math.Max(8,(int)(13*scale));_hint!.fontSize=_heading.fontSize;_title!.fontSize=Math.Max(9,(int)(19*scale));
            Fill(p,new Color(.25f,.29f,.34f,1));Fill(new Rect(p.x+1,p.y+1,p.width-2,p.height-2),new Color(.075f,.09f,.115f,1));
            Label(Local(20,6,530,28),T("智能仓库排列设置","Smart Inventory Arrange Settings"),TextColor,_title);
            Group(33,"快捷键","Hotkey");
            Control(SettingsAction.BatchEnabled,T("启用整理快捷键","Enable arrange hotkey"),SettingsRuntime.ArrangeHotkeyEnabled);
            var child=SettingsRuntime.ArrangeHotkeyEnabled?TextColor:Disabled;
            Label(Local(40,82,175,25),T("整理快捷键","Arrange hotkey"),child);
            Keycap(83,Model.Arrange,SettingsBinding.Arrange,child);
            Control(SettingsAction.ArrangeModify,Model.Capture==SettingsBinding.Arrange?T("按键中","Press key"):T("修改","Change"));
            Control(SettingsAction.ArrangeClear,T("清除","Clear"));
            Label(Local(40,111,175,25),T("撤销整理快捷键","Undo arrange hotkey"),child);
            Keycap(112,Model.Undo,SettingsBinding.Undo,child);
            Control(SettingsAction.UndoModify,Model.Capture==SettingsBinding.Undo?T("按键中","Press key"):T("修改","Change"));
            Control(SettingsAction.UndoClear,T("清除","Clear"));
            Label(Local(40,140,72,24),T("整理方式","Mode"),child);
            Control(SettingsAction.ModeSmart,T("智能排列","Smart Arrange"),!SettingsRuntime.ShortcutPreserve,true);
            Control(SettingsAction.ModePreserve,T("保留容器排列","Keep Container Layout"),SettingsRuntime.ShortcutPreserve,true);
            Label(Local(40,168,72,24),T("整理范围","Scope"),child);
            bool mouse=SettingsRuntime.ShortcutScope==ArrangeShortcutScope.UnderMouse;
            Control(SettingsAction.ScopeMouse,T("鼠标所在容器","Container under cursor"),mouse,true);
            Control(SettingsAction.ScopeAll,T("所有打开的容器","All open containers"),!mouse,true);
            Group(203,"右键菜单","Right-click Menu");
            Control(SettingsAction.PreserveEnabled,T("显示“保留容器排列”","Show “Keep Container Layout”"),SettingsRuntime.PreserveMenuEnabled);
            Control(SettingsAction.MenuTop,T("模组功能放在菜单顶部","Put mod options at top of menu"),SettingsRuntime.MenuOnTop);
            Group(288,"其他","Other");
            Label(Local(20,309,195,30),T("打开本窗口的按键（默认 F6）","Open this window (default F6)"),TextColor,_hint);
            Keycap(311,Model.Open,SettingsBinding.Open,TextColor);
            Control(SettingsAction.OpenModify,Model.Capture==SettingsBinding.Open?T("按键中","Press key"):T("修改","Change"));
            Control(SettingsAction.OpenDefault,T("重置","Reset"));
            Control(SettingsAction.Notifications,T("显示整理通知","Show arrange notifications"),SettingsRuntime.ShowArrangeNotifications);
            Control(SettingsAction.DefaultOrientation,"",SettingsRuntime.DefaultOrientation);
            ExperimentBadge(368,"整理时物品不旋转（保持原版摆放方向）","Do not rotate items when arranging (vanilla orientation)");
            Label(Local(43,392,507,_hintOne),OrientationHint,Muted,_hint);
            Control(SettingsAction.AutoInsert,"",SettingsRuntime.AutoInsert);
            ExperimentBadge(InsertY,"拖入放不下时自动腾位","Make room if dropped items don't fit");
            Label(Local(43,InsertY+24,507,_hintTwo),InsertHint,Muted,_hint);
            Control(SettingsAction.AutoInsertStatus,T("腾位时显示提示","Show prompts when making room"),SettingsRuntime.ShowSmartInsertStatus);
            Control(SettingsAction.Defaults,T("恢复默认","Reset All"));Control(SettingsAction.Close,T("关闭","Close"));
            Label(Local(20,ButtonsY+29,530,20),T("修改后自动保存","Changes are saved automatically"),Muted,_heading);
            // Errors/capture feedback replace the footer temporarily, never permanent help text.
            if(_status.Length>0&&_status!=T("修改后自动保存","Changes are saved automatically"))
            {Fill(Local(20,ButtonsY+29,530,20),new Color(.075f,.09f,.115f,1));Label(Local(20,ButtonsY+29,530,20),_status,Muted,_heading);}
        }
        catch(Exception ex){MonoLog.Warning("Settings GUI: "+ex.Message);}
        finally{GUI.enabled=enabled;GUI.color=color;GUI.contentColor=content;GUI.matrix=matrix;GUI.depth=depth;}
    }
    internal void Dispose(){Close();if(_circle!=null)UnityEngine.Object.Destroy(_circle);_circle=null;_label=_button=_heading=_title=_hint=null;}
    internal void Close(){Model.IsOpen=false;Model.Capture=SettingsBinding.None;_pressed=SettingsAction.None;_waitRelease=false;GUIUtility.keyboardControl=0;}
    internal void SceneChanged(){Close();_blockedPointerFrame=_blockedCancelFrame=-1;}
}
