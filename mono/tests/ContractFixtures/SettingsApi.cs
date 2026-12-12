// Headless API doubles only. None of this file is compiled into the player DLL.
using Il2Cpp;
public sealed class EmporiumEntry {public static EmporiumEntry? Instance;public Il2Cpp.GameGridInventory? showcaseElement,invElement,frontInvinvElement,backInvinvElement,backInvinvElementCounter,trashcanInvElement,afterhourInventory,hiddenElement,bazarLeftinvElement;}
public static partial class LocHelper {public static int Reads;private static string _code="";public static string Code {get=>_code;set{_code=value;UnityEngine.Localization.Settings.LocalizationSettings.Set(value);}}public static bool Fail;public static Func<string,string,string>? ItemLocalization;public static string GetLocalizedOrDefault(string table,string key,string fallback,params object[] args){
var native=NativeNameFixture.Localize(table,key,fallback,args);
return ItemLocalization?.Invoke(key,native)??native;
}public static string GetCurrentLocaleCode(){Reads++;if(Fail)throw new InvalidOperationException("locale not ready");return Code;}}
public interface IMod {void Init(ModManifest manifest);void OnEnable();void OnDisable();}
public sealed class ModManifest {public string ID="smart_inventory_arrange",Name="Smart Inventory Arrange";}
public sealed class FontLoader {public static FontLoader? Instance;public TMPro.TMP_FontAsset? simplifiedChineseFont,notoSans;}
public sealed class LoadedMod {public ModManifest Manifest=new();public bool IsEnabled=true;public System.Reflection.Assembly? Assembly;public ulong WorkshopId;}
public sealed class ModConfig
{
    public readonly string ModId; public int Saves;public bool FailSave;
    public readonly Dictionary<string,Func<string>> Labels=new(),Tips=new();
    public readonly Dictionary<string,object> Entries=new();public Dictionary<string,string> Saved=new();
    public ModConfig(string id)
    {
        ModId=id;
        if(ModHelper.ConfigRoot==null)return;
        string file=Path.Combine(ModHelper.ConfigRoot,id+".json");if(!File.Exists(file))return;
        var rows=Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(file))["entries"]!;
        foreach(var row in rows)Saved[(string)row["key"]!]=(string)row["value"]!;
    }
    private ConfigEntry<T> Entry<T>(string key,T fallback)
    {
        // Native Register always replaces a duplicate definition, loads saved
        // raw values, and never saves. The default stays separate from Value.
        var e=new ConfigEntry<T>(fallback,this);
        if(Saved.TryGetValue(key,out var saved))
        {
            if(typeof(T)==typeof(bool)){if(bool.TryParse(saved,out var value))e.Value=(T)(object)value;}
            else e.Value=(T)Convert.ChangeType(saved,typeof(T));
        }
        Entries[key]=e;return e;
    }
    public ConfigEntry<bool> Define(string key,bool fallback,string section,Func<string> label,Func<string>? tip,bool restart){Labels[key]=label;if(tip!=null)Tips[key]=tip;return Entry(key,fallback);}
    public ConfigEntry<string> Define(string key,string fallback,string section,Func<string> label,string[]? options,Func<string>? tip,bool restart){Labels[key]=label;if(tip!=null)Tips[key]=tip;return Entry(key,fallback);}
    public void Save()
    {
        if(FailSave)throw new IOException("simulated disk failure");Saves++;
        foreach(var row in Entries){var f=row.Value.GetType().GetField("Value")!;Saved[row.Key]=f.GetValue(row.Value)?.ToString()??"";}
        if(ModHelper.ConfigRoot!=null)
        {
            Directory.CreateDirectory(ModHelper.ConfigRoot);
            File.WriteAllText(Path.Combine(ModHelper.ConfigRoot,ModId+".json"),Newtonsoft.Json.JsonConvert.SerializeObject(new{entries=Saved.Select(row=>new{key=row.Key,value=row.Value})}));
        }
    }
}
public static class ModHook {public static event Action? OnGameLoadedInit;public static void Load()=>OnGameLoadedInit?.Invoke();}
namespace Il2Cpp
{
    public sealed partial class ItemMouseDragHandler {public static ItemMouseDragHandler? current;public bool IsDraggingItem;}
    public partial class TreeNodeRender {public UnityEngine.GameObject gameObject=new();public TreeNodeRender(){gameObject.Register(this);}public PixelWindow? window;public object? element;public TreeNodeRender? parent;public void OnPointerDown(){}public void OnPointerUp(){}public void OnPointerClick(){}public void OnBeginDrag(){}public void OnDrag(){}public void OnEndDrag(){}public void OnDrop(){}public void OnScroll(){}public void OnPointerDoubleClick(){}public void OnInitializePotentialDrag(){}}
    public sealed class WindowsHandler
    {public static WindowsHandler? current=new();public List<PixelWindow> visibleWindows=new();public bool Cancel()=>true;}
    public sealed class GameSlotInventory:GameInventory
    {
#if GROUP_FIXTURE
        public GameItem? currentItem;
        public override bool Expel(GameItem item)
        {
            if(currentItem!=item)return false;
            item.parentInventory=null; currentItem=null;return true;
        }
#endif
    }
}
namespace UnityEngine
{
    [AttributeUsage(AttributeTargets.Class)]public sealed class DefaultExecutionOrder:Attribute {public DefaultExecutionOrder(int order){}}
    public class Object
    {
      private bool _destroyed;
      public static void DontDestroyOnLoad(Object o){}
      public static void Destroy(Object o){o._destroyed=true;if(o is GameObject g)g.SetActive(false);}
      public static bool operator ==(Object? left,Object? right)=>ReferenceEquals(left,right)||
        (left is null&&right!._destroyed)||(right is null&&left!._destroyed);
      public static bool operator !=(Object? left,Object? right)=>!(left==right);
      public override bool Equals(object? other)=>ReferenceEquals(this,other);
      public override int GetHashCode()=>System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(this);
    }
    public sealed class Transform
    {
        private readonly GameObject _owner;public Transform(GameObject owner){_owner=owner;}
        public bool IsChildOf(Transform root){var seen=new HashSet<GameObject>();for(GameObject? at=_owner;at!=null&&seen.Add(at);at=at.parent)if(ReferenceEquals(at,root._owner))return true;return false;}
    }
    public class GameObject:Object
    {
        public string name,tag="";public bool activeSelf=true;
        public bool activeInHierarchy=>activeSelf&&(parent?.activeInHierarchy??true);
        private GameObject? _parent;public readonly List<GameObject> Children=new();
        public GameObject? parent {get=>_parent;set{_parent?.Children.Remove(this);_parent=value;if(value!=null&&!value.Children.Contains(this))value.Children.Add(this);}}
        public Transform transform;private readonly Dictionary<Type,object> components=new();
        public static int DiscoveryCalls;
        public GameObject(string name="Test"){this.name=name;transform=new(this);}
        public void SetActive(bool b)=>activeSelf=b;
        public void Register(object component){components[component.GetType()]=component;}
        public T AddComponent<T>() where T:new(){var t=new T();if(t is Il2Cpp.TreeNodeRender render)render.gameObject=this;Register(t!);return t;}
        public T? GetComponent<T>() where T:class=>components.Values.OfType<T>().FirstOrDefault();
        public T? GetComponentInParent<T>() where T:class=>GetComponent<T>()??parent?.GetComponentInParent<T>();
        public T[] GetComponentsInChildren<T>(bool includeInactive=false) where T:class
        {DiscoveryCalls++;var list=new List<T>();var seen=new HashSet<GameObject>();var stack=new Stack<GameObject>();stack.Push(this);while(stack.Count>0){var at=stack.Pop();if(!seen.Add(at)||(!includeInactive&&!at.activeInHierarchy))continue;list.AddRange(at.components.Values.OfType<T>());foreach(var child in at.Children)stack.Push(child);}return list.ToArray();}
    }
    public class MonoBehaviour:Object { }
    public enum KeyCode {None=0,Backspace=8,Return=13,Escape=27,Space=32,A=97,B=98,C=99,R=114,Z=122,F1=282,F6=287,F7=288,F8=289,F9=290,F10=291,RightShift=303,LeftShift=304,RightControl=305,LeftControl=306,RightAlt=307,LeftAlt=308,RightCommand=309,LeftCommand=310,LeftWindows=311,RightWindows=312,AltGr=313,Mouse0=323,Mouse1=324,Mouse2=325,Mouse3=326,Mouse4=327,JoystickButton0=330}
    public readonly record struct Vector2(float x,float y);
    public readonly record struct Vector3(float x,float y,float z=0){public static implicit operator Vector2(Vector3 v)=>new(v.x,v.y);}
    public readonly record struct Rect(float x,float y,float width,float height)
    {public bool Contains(Vector2 v)=>v.x>=x&&v.y>=y&&v.x<x+width&&v.y<y+height;}
    public static class Screen {public static int width=1280,height=720;}
    public struct FrameTiming {public ulong cpuTimeFrameComplete;public double cpuFrameTime;}
    public static class FrameTimingManager
    {
        public static void CaptureFrameTimings(){}
        public static uint GetLatestTimings(uint count,FrameTiming[] frames)=>0;
    }
    public static class Time {public static int frameCount;public static float unscaledDeltaTime=1f/60;}
    public enum IMECompositionMode { Auto, On, Off }
    public enum TouchPhase { Began, Moved, Stationary, Ended, Canceled }
    public struct Touch {public int fingerId;public Vector2 position;public TouchPhase phase;}
    public static class Input
    {
        public static HashSet<KeyCode> Held=new(),Down=new();public static Vector3 mousePosition;public static Vector2 mouseScrollDelta;
        public static string inputString="",compositionString="";public static IMECompositionMode imeCompositionMode;public static bool MouseDown,MouseUp;public static bool anyKey=>Held.Count>0||MouseDown;
        public static Touch[] TestTouches=Array.Empty<Touch>();public static int touchCount=>TestTouches.Length;public static Touch GetTouch(int index)=>TestTouches[index];
        public static bool GetKey(KeyCode k)=>Held.Contains(k);public static bool GetKeyDown(KeyCode k)=>Down.Contains(k);
        public static bool GetMouseButton(int b)=>Held.Contains((KeyCode)((int)KeyCode.Mouse0+b));
        public static bool GetMouseButtonDown(int b)=>MouseDown;public static bool GetMouseButtonUp(int b)=>MouseUp;
        public static void Frame(params KeyCode[] keys){Time.frameCount++;Down=new(keys);Held=new(keys);MouseDown=MouseUp=false;}
    }
    public struct Matrix4x4 {public static Matrix4x4 identity=>new();}
    public static partial class GUIUtility {public static int keyboardControl,hotControl;public static string systemCopyBuffer="";}
    public sealed class GUIContent {public string Text;public GUIContent(string s){Text=s;}}
    public enum TextAnchor {MiddleLeft,MiddleCenter,UpperLeft}
    public enum FontStyle {Normal,Bold}
    public sealed class Font:Object {public string name="Fixture Regular";public Func<char,bool>? Covers;public bool HasCharacter(char c)=>Covers?.Invoke(c)??true;}
    public enum TextureFormat {RGBA32}
    public enum HideFlags {HideAndDontSave}
    public readonly record struct Color(float r,float g,float b,float a) {public static Color white=>new(1,1,1,1);}
    public sealed class Texture2D:Object {public static Texture2D whiteTexture=new(1,1,TextureFormat.RGBA32,false);public HideFlags hideFlags;public Texture2D(int w,int h,TextureFormat f,bool mip){}public void SetPixel(int x,int y,Color c){}public void Apply(){}}
    public sealed class GUIStyleState {public Color textColor=Color.white;}
    public sealed class RectOffset {public int left,right,top,bottom;public RectOffset(int left,int right,int top,int bottom){this.left=left;this.right=right;this.top=top;this.bottom=bottom;}}
    public sealed partial class GUIStyle
    {public TextAnchor alignment;public FontStyle fontStyle;public Font? font;public GUIStyleState normal=new(),focused=new();public int fontSize;public bool wordWrap,richText;public RectOffset? padding;public GUIStyle(){}public GUIStyle(GUIStyle s){font=s.font;fontStyle=s.fontStyle;}public void Draw(Rect r,GUIContent c,bool hover,bool pressed,bool on,bool focus){GUI.Draws++;GUI.Texts.Add(c.Text);}}
    public sealed class GUISkin {public GUIStyle label=new(),button=new(),box=new(),toggle=new();}
    public static partial class GUI
    {public static Color color=Color.white,contentColor=Color.white;public static List<object> Operations=new();public static void DrawTexture(Rect r,Texture2D texture){Draws++;Operations.Add(new {kind="fill",r=Global(r),color,circle=!ReferenceEquals(texture,Texture2D.whiteTexture),clip=Groups.Count>0?(Rect?)Groups.Peek():null});}public static void BeginGroup(Rect r){Groups.Push(r);}public static void EndGroup(){Groups.Pop();}private static readonly Stack<Rect> Groups=new();private static Rect Global(Rect r){foreach(var g in Groups)r=new(r.x+g.x,r.y+g.y,r.width,r.height);return r;}public static GUISkin skin=new();public static bool enabled=true,changed;public static int depth,Draws;public static Matrix4x4 matrix;public static List<string> Texts=new();public static void Box(Rect r,string s,GUIStyle? style){Draws++;Texts.Add(s);}public static void Label(Rect r,string s,GUIStyle? style){Draws++;Texts.Add(s);Operations.Add(new {kind="text",r=Global(r),text=s,size=style?.fontSize??14,color=style?.normal.textColor??Color.white,center=style?.alignment==TextAnchor.MiddleCenter,top=style?.alignment==TextAnchor.UpperLeft,wrap=style?.wordWrap??false,rich=style?.richText??false,bold=style?.fontStyle==FontStyle.Bold,clip=Groups.Count>0?(Rect?)Groups.Peek():null});}}
    public enum EventType {Repaint,Layout,MouseDown,MouseUp,KeyDown,ExecuteCommand,Used}
    public sealed class Event {public static Event? current=new(){type=EventType.Repaint};public EventType type;public KeyCode keyCode;public Vector2 mousePosition;public void Use()=>type=EventType.Used;}
}
namespace UnityEngine.UI {public sealed class InputField {public bool isFocused;}}
namespace UnityEngine.TextCore {public struct FaceInfo {public string styleName;}}
namespace TMPro {public sealed class TMP_FontAsset:UnityEngine.Object {public UnityEngine.Font? sourceFontFile;public UnityEngine.TextCore.FaceInfo faceInfo=new(){styleName="Regular"};} public sealed class TMP_InputField {public bool isFocused;}}
namespace UnityEngine.EventSystems {
 public sealed class PointerEventData {public PointerEventData(EventSystem e){}public UnityEngine.Vector2 position;}
 public struct RaycastResult {public UnityEngine.GameObject gameObject;}
 public sealed class EventSystem {public static EventSystem? current;public UnityEngine.GameObject? currentSelectedGameObject;public List<RaycastResult> Hits=new();public int Raycasts;public UnityEngine.Vector2 LastPosition;public void RaycastAll(PointerEventData p,List<RaycastResult> hits){Raycasts++;LastPosition=p.position;hits.AddRange(Hits);}}
}
namespace UnityEngine.SceneManagement
{
    public struct Scene { }
    public static class SceneManager {public static event Action<Scene,Scene>? activeSceneChanged;public static void Change()=>activeSceneChanged?.Invoke(new(),new());}
}

namespace UnityEngine.Localization.Settings
{
 public sealed class LocalizationSettings
 {
  private static LocalizationSettings? s_Instance;
  private Handle m_SelectedLocaleAsync=new();
  public static int DangerousReads,AsyncReads,HasSettingsReads;
  public static bool ThrowAsync;
  public static bool HasSettings {get{HasSettingsReads++;return s_Instance!=null;}}
  public static Handle SelectedLocaleAsync {get{AsyncReads++;if(ThrowAsync)throw new Exception("selection unavailable");return s_Instance?.m_SelectedLocaleAsync??new Handle{Valid=false};}}
  public static NativeNameTableDatabase StringDatabase {get;}=new();
  public static object InitializationOperation {get{DangerousReads++;throw new Exception("must not initialize synchronously");}}
  public static object SelectedLocale {get{DangerousReads++;throw new Exception("must not initialize");}}
  public static void Set(string code,bool valid=true,bool done=true,string status="Succeeded") {s_Instance=new LocalizationSettings();s_Instance.m_SelectedLocaleAsync=new Handle {Valid=valid,IsDone=done,Status=Enum.TryParse<UnityEngine.ResourceManagement.AsyncOperations.AsyncOperationStatus>(status,out var parsed)?parsed:UnityEngine.ResourceManagement.AsyncOperations.AsyncOperationStatus.None,Result=new Locale(code)};}
  public static void Clear()=>s_Instance=null;
 }
 public sealed class Handle {public bool Valid=true;public bool IsValid()=>Valid;public bool IsDone {get;set;}=true;public UnityEngine.ResourceManagement.AsyncOperations.AsyncOperationStatus Status {get;set;}=UnityEngine.ResourceManagement.AsyncOperations.AsyncOperationStatus.Succeeded;private Locale? _result;
 public static int ResultReads;
 public Locale? Result {get{ResultReads++;if(!Valid||!IsDone||Status!=UnityEngine.ResourceManagement.AsyncOperations.AsyncOperationStatus.Succeeded)throw new Exception("Result read before success");return _result;}set=>_result=value;}}
 public sealed class Locale {public Locale(string code){Identifier=new Identifier(code);}public Identifier Identifier {get;}}
 public sealed class Identifier {public Identifier(string code){Code=code;}public string Code {get;}}
}

namespace UnityEngine.ResourceManagement.AsyncOperations { public enum AsyncOperationStatus {None,Succeeded,Failed} }

public static class TypeHelper
{
 public static List<string> ALL_TYPES_LIST=new(){"STORAGE","MACHINE","ENERGY_CELL","FOOD","MEDICAL","TOOL","HOUSEHOLD_GOOD","WATER_PURIFICATION_SUPPLY","ARMOR","SEED","SUPPLY_CRATE","DOCUMENT","ALCOHOL","BREVAGE","SUBSTANCE","CONTRABAND"};
 public static string GetTypeDisplayName(string s)=>s switch {"STORAGE"=>SmartInventoryArrange.FixedRules.L("储藏","Storage","Хранилище"),"MACHINE"=>SmartInventoryArrange.FixedRules.L("机器","Machine","Устройство"),"ENERGY_CELL"=>SmartInventoryArrange.FixedRules.L("能量电池","Energy Cell","Энергоэлемент"),"FARMING_SUPPLIES"=>SmartInventoryArrange.FixedRules.L("农用物资","Farming supplies","Припасы для выращивания"),"WATER_PURIFICATION_SUPPLY"=>SmartInventoryArrange.FixedRules.L("净水用品","Water purification supplies","Средства очистки воды"),"CONTRABAND"=>SmartInventoryArrange.FixedRules.L("违禁品","Contraband","Контрабанда"),"ARMOR"=>SmartInventoryArrange.FixedRules.L("护具","Armor","Броня"),"DOCUMENT"=>SmartInventoryArrange.FixedRules.L("文档","Documents","Документы"),"SUPPLY_CRATE"=>SmartInventoryArrange.FixedRules.L("物资箱","Supply Crate","Ящик с припасами"),"ALCOHOL"=>SmartInventoryArrange.FixedRules.L("酒精饮品","Alcohol","Алкоголь"),"BREVAGE"=>SmartInventoryArrange.FixedRules.L("饮料","Beverages","Напитки"),"SUBSTANCE"=>SmartInventoryArrange.FixedRules.L("化学品","Substances","Вещества"),"SEED"=>SmartInventoryArrange.FixedRules.L("种子","Seeds","Семена"),"FOOD"=>SmartInventoryArrange.FixedRules.L("食物","Food","Еда"),"TOOL"=>SmartInventoryArrange.FixedRules.L("工具","Tool","Инструменты"),"HOUSEHOLD_GOOD"=>SmartInventoryArrange.FixedRules.L("日用品","Household goods","Бытовые товары"),_=>s.Replace('_',' ')};
}
