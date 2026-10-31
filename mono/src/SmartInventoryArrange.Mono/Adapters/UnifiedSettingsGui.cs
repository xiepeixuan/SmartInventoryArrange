using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
namespace SmartInventoryArrange;

internal enum SettingsAction { None, BatchEnabled, PreserveEnabled, OpenModify, OpenDefault, ArrangeModify, ArrangeClear, Defaults, Close, MenuTop, ScopeMouse, ScopeAll, Notifications, DefaultOrientation }

internal sealed class UnifiedSettingsGui
{
    internal readonly SettingsHotkeys Model=new();
    private readonly ModConfig _config;
    private readonly ConfigEntry<string> _open,_arrange;
    private GUIStyle? _label,_button,_box,_toggle;
    private SettingsAction _pressed;
    private bool _waitRelease;
    private int _pressWidth,_pressHeight,_blockedPointerFrame=-1,_blockedCancelFrame=-1;
    private string _status="";
    private string _arrangeStatus="";
    private bool _lastChinese=Chinese;
    private static bool Chinese=>GameLanguage.Chinese;
    private static string T(string cn,string en)=>Chinese?cn:en;
    private static readonly KeyCode[] Keys=((KeyCode[])Enum.GetValues(typeof(KeyCode))).Distinct().Where(k=>SettingsHotkey.Valid(k)||k==KeyCode.Escape).OrderBy(k=>(int)k).ToArray();
    internal UnifiedSettingsGui(ModConfig config)
    {
        _config=config;
        _open=config.Define("OpenSettingsHotkey","F6","Shortcuts",()=>GameLanguage.Text("打开设置快捷键","Settings shortcut"),null,null,false);
        _arrange=config.Define("ArrangeOpenContainersHotkey","None","Shortcuts",()=>GameLanguage.Text("智能整理快捷键","Arrangement shortcut"),null,null,false);
        if(!SettingsHotkey.TryParse(_open.Value,out var open)||!Model.TrySet(SettingsBinding.Open,open,out _))MonoLog.Warning("Invalid settings shortcut; using F6.");
        if(!SettingsHotkey.TryParse(_arrange.Value,out var arrange)||!Model.TrySet(SettingsBinding.Arrange,arrange,out _))MonoLog.Warning("Invalid/conflicting batch shortcut; leaving unbound.");
        _status=T("修改后自动保存；快捷键只影响当前打开的容器。","Changes save automatically. Batch targets currently open containers only.");
    }
    internal void SetStatus(string text)=>_arrangeStatus=SettingsRuntime.ShowArrangeNotifications?text:"";
    internal void ClearArrangeStatus()=>_arrangeStatus="";
    private bool Save()
    {
        try {_open.Set(Model.Open.ToString());_arrange.Set(Model.Arrange.ToString());_config.Save();return true;}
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
        float w=Math.Max(1,Math.Min(570,Screen.width-20)),h=Math.Max(1,Math.Min(420,Screen.height-20));
        return new((Screen.width-w)/2f,(Screen.height-h)/2f,w,h);
    }
    private static Rect Local(float x,float y,float w,float h)
    {var p=Panel();return new(p.x+x*p.width/570,p.y+y*p.height/420,w*p.width/570,h*p.height/420);}
    internal static Rect Bounds(SettingsAction action)=>action switch
    {
        SettingsAction.BatchEnabled=>Local(20,42,530,26),SettingsAction.PreserveEnabled=>Local(20,122,530,26),
        SettingsAction.ScopeMouse=>Local(20,90,255,26),SettingsAction.ScopeAll=>Local(295,90,255,26),
        SettingsAction.MenuTop=>Local(20,152,530,26),
        SettingsAction.Notifications=>Local(20,286,530,26),
        SettingsAction.DefaultOrientation=>Local(20,314,530,26),
        SettingsAction.OpenModify=>Local(400,186,68,30),SettingsAction.OpenDefault=>Local(478,186,68,30),
        SettingsAction.ArrangeModify=>Local(400,222,68,30),SettingsAction.ArrangeClear=>Local(478,222,68,30),
        SettingsAction.Defaults=>Local(20,366,124,32),SettingsAction.Close=>Local(454,366,96,32),_=>default
    };
    internal bool BlocksPointer=>SmartArrangeMod.Lifecycle.Enabled&&(_blockedPointerFrame==Time.frameCount||(Model.IsOpen&&(Panel().Contains(Mouse())||_pressed!=SettingsAction.None)));
    internal bool BlocksCancel=>SmartArrangeMod.Lifecycle.Enabled&&(Model.IsOpen||_blockedCancelFrame==Time.frameCount);
    private SettingsAction Hit(Vector2 point)
    {
        if(!Model.IsOpen)return SettingsAction.None;
        for(int n=(int)SettingsAction.DefaultOrientation;n>=(int)SettingsAction.BatchEnabled;n--)
        {
            var action=(SettingsAction)n;
            if(Bounds(action).Contains(point))return action;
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
            if(Model.IsOpen)Close();else {Model.IsOpen=true;_pressed=SettingsAction.None;}
            MonoLog.Msg("Settings window "+(Model.IsOpen?"opened":"closed")+".");return;
        }
        if(!Model.IsOpen&&SettingsRuntime.ArrangeHotkeyEnabled&&Down(Model.Arrange))OpenInventoryBatch.Start();
    }
    private void CaptureKey()
    {
        foreach(var key in Keys)
        {
            if(!Input.GetKeyDown(key))continue;
            if(key==KeyCode.Escape){Model.Capture=SettingsBinding.None;_waitRelease=true;_blockedCancelFrame=Time.frameCount;_status=T("已取消修改。","Binding cancelled.");return;}
            Bind(Model.Capture,new(key,Ctrl,Alt,Shift));return;
        }
    }
    private void BeginCapture(SettingsBinding target){Model.Capture=target;_waitRelease=true;_status="";}
    private void Bind(SettingsBinding target,SettingsHotkey key)
    {
        if(!Model.TrySet(target,key,out var error)){_status=Chinese?error:"Invalid or duplicate shortcut. Choose another key combination.";return;}
        _waitRelease=true;GUIUtility.keyboardControl=0;
        if(Save())_status=T("快捷键已保存。","Shortcut saved.");
    }
    internal void Activate(SettingsAction action)
    {
        ClearArrangeStatus();
        try
        {
        switch(action)
        {
            case SettingsAction.ScopeMouse:SettingsRuntime.SetScope(ArrangeShortcutScope.UnderMouse);Save();break;
            case SettingsAction.ScopeAll:SettingsRuntime.SetScope(ArrangeShortcutScope.AllOpen);Save();break;
            case SettingsAction.MenuTop:SettingsRuntime.SetMenuTop(!SettingsRuntime.MenuOnTop);Save();break;
            case SettingsAction.DefaultOrientation:SettingsRuntime.SetDefaultOrientation(!SettingsRuntime.DefaultOrientation);Save();break;
            case SettingsAction.Notifications:SettingsRuntime.SetNotifications(!SettingsRuntime.ShowArrangeNotifications);Save();break;
            case SettingsAction.BatchEnabled:SettingsRuntime.SetBatch(!SettingsRuntime.ArrangeHotkeyEnabled);Save();break;
            case SettingsAction.PreserveEnabled:SettingsRuntime.SetPreserve(!SettingsRuntime.PreserveMenuEnabled);Save();break;
            case SettingsAction.OpenModify:BeginCapture(SettingsBinding.Open);break;
            case SettingsAction.OpenDefault:Bind(SettingsBinding.Open,SettingsHotkey.DefaultOpen);break;
            case SettingsAction.ArrangeModify:BeginCapture(SettingsBinding.Arrange);break;
            case SettingsAction.ArrangeClear:Bind(SettingsBinding.Arrange,SettingsHotkey.None);break;
            case SettingsAction.Defaults:SettingsRuntime.SetDefaultOrientation(false);Model.Reset();SettingsRuntime.SetBatch(false);SettingsRuntime.SetScope(ArrangeShortcutScope.AllOpen);SettingsRuntime.SetPreserve(true);SettingsRuntime.SetMenuTop(false);SettingsRuntime.SetNotifications(false);_waitRelease=true;if(Save())_status=T("已恢复默认：F6；全部打开；热键关闭且未绑定。","Defaults: F6; all open; shortcut off/unbound.");break;
            case SettingsAction.Close:Close();break;
        }
        }
        catch(Exception ex){_status=T("保存或菜单刷新失败，请查看模组日志。","Save or menu refresh failed; see mod log.");MonoLog.Warning("Settings action "+action+": "+ex.Message);}
    }
    private void Styles()
    {
        if(_label!=null)return;
        _label=new(GUI.skin.label){fontSize=17,wordWrap=true};_button=new(GUI.skin.button){fontSize=16};
        _box=new(GUI.skin.box){fontSize=19};_toggle=new(GUI.skin.toggle){fontSize=17};
    }
    private void Control(SettingsAction action,string text,GUIStyle style,bool value=false)
    {
        var rect=Bounds(action);bool hover=rect.Contains(Mouse());
        style.Draw(rect,new GUIContent(text),hover,hover&&_pressed==action,value,false);
    }
    private static string Display(SettingsHotkey key)=>key.Bound?key.ToString():T("未绑定","Unbound");
    internal void Draw()
    {
        if(!SmartArrangeMod.Lifecycle.Enabled||!Application.isFocused||!Model.IsOpen)return;
        bool enabled=GUI.enabled;var matrix=GUI.matrix;int depth=GUI.depth;
        try
        {
            GUI.enabled=true;GUI.matrix=Matrix4x4.identity;GUI.depth=-20000;
            if(Event.current==null||Event.current.type!=EventType.Repaint)return;
            if(_lastChinese!=Chinese){_lastChinese=Chinese;_arrangeStatus="";_status=T("修改后自动保存；快捷键只影响当前打开的容器。","Changes save automatically. Batch targets currently open containers only.");}
            Styles();var p=Panel();float scale=Math.Min(p.width/570,p.height/420);
            _label!.fontSize=Math.Max(8,(int)(17*scale));_toggle!.fontSize=_label.fontSize;_button!.fontSize=Math.Max(8,(int)(16*scale));_box!.fontSize=Math.Max(9,(int)(19*scale));
            GUI.Box(p,T("智能仓库排列设置","Smart Arrange Settings"),_box);
            Control(SettingsAction.BatchEnabled,T("启用智能整理快捷键","Enable arrangement shortcut"),_toggle,SettingsRuntime.ArrangeHotkeyEnabled);
            GUI.Label(Local(20,69,530,20),T("快捷键作用范围（仅影响快捷键）","Shortcut scope (does not affect the context menu)"),_label);
            bool mouse=SettingsRuntime.ShortcutScope==ArrangeShortcutScope.UnderMouse;
            Control(SettingsAction.ScopeMouse,(mouse?"● ":"○ ")+T("鼠标所在容器","Container under mouse"),_button,mouse);
            Control(SettingsAction.ScopeAll,(!mouse?"● ":"○ ")+T("所有打开的容器","All open containers"),_button,!mouse);
            Control(SettingsAction.PreserveEnabled,T("启用“保留容器排列”右键菜单","Show Preserve Containers in the sort menu"),_toggle,SettingsRuntime.PreserveMenuEnabled);
            Control(SettingsAction.MenuTop,T("将模组排列功能放在菜单顶部","Place mod arrangement actions at the top"),_toggle,SettingsRuntime.MenuOnTop);
            GUI.Label(Local(20,186,145,32),T("打开设置","Settings shortcut"),_label);
            GUI.Label(Local(165,186,230,34),Display(Model.Open),_label);
            Control(SettingsAction.OpenModify,Model.Capture==SettingsBinding.Open?T("按键中","Press key"):T("修改","Change"),_button);
            Control(SettingsAction.OpenDefault,T("默认","Default"),_button);
            GUI.Label(Local(20,222,145,32),T("智能整理","Arrange shortcut"),_label);
            GUI.Label(Local(165,222,230,34),Display(Model.Arrange),_label);
            Control(SettingsAction.ArrangeModify,Model.Capture==SettingsBinding.Arrange?T("按键中","Press key"):T("修改","Change"),_button);
            Control(SettingsAction.ArrangeClear,T("清除","Clear"),_button);
            GUI.Label(Local(20,259,530,24),mouse?T("按键时锁定鼠标下目标；无目标不整理其他容器。","Locks hovered target on keypress; no fallback to all."):T("依次整理打开的容器；展示柜、关闭目标自动跳过。","Queues open grids; skips showcase and closed targets."),_label);
            Control(SettingsAction.Notifications,T("显示整理通知（默认关闭，错误仍写入日志）","Show notifications (default off; errors stay logged)"),_toggle,SettingsRuntime.ShowArrangeNotifications);
            Control(SettingsAction.DefaultOrientation,T("实验性：使用物品原版默认朝向","Experimental: native default orientation"),_toggle,SettingsRuntime.DefaultOrientation);
            _label.fontSize=Math.Max(8,(int)(12*scale));
            GUI.Label(Local(20,342,530,22),Model.Capture!=SettingsBinding.None?T("请按新按键（支持 Ctrl / Alt / Shift）；Esc 取消。","Press a key with optional Ctrl / Alt / Shift. Esc cancels."):SettingsRuntime.ShowArrangeNotifications&&_arrangeStatus.Length>0?_arrangeStatus:_status,_label);
            Control(SettingsAction.Defaults,T("恢复默认","Reset defaults"),_button);Control(SettingsAction.Close,T("关闭","Close"),_button);
        }
        catch(Exception ex){MonoLog.Warning("Settings GUI: "+ex.Message);}
        finally{GUI.enabled=enabled;GUI.matrix=matrix;GUI.depth=depth;}
    }
    internal void Close(){Model.IsOpen=false;Model.Capture=SettingsBinding.None;_pressed=SettingsAction.None;_waitRelease=false;GUIUtility.keyboardControl=0;}
    internal void SceneChanged(){Close();_blockedPointerFrame=_blockedCancelFrame=-1;}
}
