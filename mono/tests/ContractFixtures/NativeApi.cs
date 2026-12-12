
// Headless managed API doubles. Production menu, transaction and state reader
// sources are linked unchanged; this does NOT run Unity or the game-native DLL.
using System.Collections;
namespace MelonLoader {
 [AttributeUsage(AttributeTargets.Assembly)] public class MelonInfoAttribute:Attribute {public MelonInfoAttribute(Type t,string name,string version,string author){}}
 [AttributeUsage(AttributeTargets.Assembly)] public class MelonGameAttribute:Attribute {public MelonGameAttribute(string? dev,string game){}}
 public class MelonMod {public Logger LoggerInstance=new();public virtual void OnInitializeMelon(){}}
 public class Logger {public void Msg(string s)=>MelonLogger.Msg(s);}
 public static class MelonLogger {public static List<string> Lines=new();public static Action<string>? BeforeMsg;public static void Msg(string s){BeforeMsg?.Invoke(s);Lines.Add(s);}public static void Warning(string s)=>Lines.Add(s);public static void Error(string s)=>Lines.Add(s);}
 public sealed class MelonPreferences_Entry<T> {public T Value;public MelonPreferences_Entry(T value){Value=value;}}
 public sealed class Category {public string Name;public Category(string name){Name=name;}public MelonPreferences_Entry<T> CreateEntry<T>(string id,T value,string label){MelonPreferences.Keys.Add(Name+"/"+id);return new(value);}}
 public static class MelonPreferences {public static List<string> Keys=new();public static Category CreateCategory(string name)=>new(name);}
 public static class MelonCoroutines {
  public static List<IEnumerator> Jobs=new();public static object Start(IEnumerator job){Jobs.Add(job);return job;}
  public static void Drain(){foreach(var job in Jobs.ToArray()){int max=30000;while(job.MoveNext()){Thread.Sleep(1);if(--max==0)throw new Exception("Coroutine test timeout");}}Jobs.Clear();}
 }
}
namespace UnityEngine {public enum SystemLanguage {English,Chinese,ChineseSimplified,ChineseTraditional,Russian};public static class Application {public static string version="0.46D";public static SystemLanguage systemLanguage=SystemLanguage.English;public static bool isFocused=true;}}
namespace Il2CppSystem.Collections.Generic {public class List<T>:System.Collections.Generic.List<T>{}}
namespace Il2Cpp {
 public interface GraphNodeStorage {List<GraphNodeStorage> children{get;}}
 public class GameInventory:PixelElement {
 public Action<GameItem,GameInventory,SlotMarker>? onSlotChangeAmountItemFunc;
 public SlotMarker GetIncompleteItemInventorySlot(GameItem item)=>new(){item=item,inventory=this,itemGridShape=item.modifiedShape};
 public string identifier="";public virtual bool Expel(GameItem item)=>false;public GameItem? Owner;public Func<GameItem,GameInventory,SlotMarker,int>? slotPriorityFunc;public GameItem? GetParentItem()=>Owner;}
 public class PixelElement:GraphNodeStorage {
 public virtual List<GraphNodeStorage> children{get;}=new();
  static long next=100;public IntPtr Pointer=new(Interlocked.Increment(ref next));public int widthPixels,heightPixels; public Handler handler=new();
  public T Cast<T>() where T:class=>(this as T)??throw new InvalidCastException();
 }
 public sealed class RichTextElement:PixelElement {
  public int leftPadding,rightPadding,topPadding,bottomPadding,maxCharWidth;public string Text="";
  public RichTextElement(bool a,int width,int height,bool b){widthPixels=width;heightPixels=height;}
  public void SetPadding(int a,int b,int c,int d){leftPadding=a;rightPadding=b;topPadding=c;bottomPadding=d;}
  public void SetText(string text,int max,object color){Text=text;maxCharWidth=max;}
  public void Validate(){}
 }
 public sealed class GridPixelElement:PixelElement {
  public int gridWidth,gridHeight,_xSpacing,_ySpacing;public bool justifyWidth,searchUsingPriority;
  public Dictionary<(int,int),PixelElement> Children=new();public static int FailRow=-1;
  public GridPixelElement(int w,int h,bool a){gridWidth=w;gridHeight=h;}
  public GridPixelElement SetSpacing(int x,int y){_xSpacing=x;_ySpacing=y;return this;}
  public bool AttachPos(PixelElement child,int x,int y){if(FailRow==y){FailRow=-1;return false;}return Children.TryAdd((x,y),child);}
  public override List<GraphNodeStorage> children=>Children.OrderBy(k=>k.Key.Item2).ThenBy(k=>k.Key.Item1).Select(k=>(GraphNodeStorage)k.Value).ToList();public void DetachAll()=>Children.Clear(); public PixelElement? GetElement(int x,int y)=>Children.GetValueOrDefault((x,y));
 }
 public sealed partial class PixelWindow:PixelElement {
  public PixelElement? childElement;public List<GraphNodeStorage>? CollectedRoots;public override List<GraphNodeStorage> children=>CollectedRoots??(childElement==null?new():new(){childElement});public GraphNodeStorage? child=>children.FirstOrDefault();public string titleString="Test container";public bool IsVisible()=>Visible;public bool Visible;public int ContentCount;
  public bool Detach(PixelElement p){if(childElement?.Pointer!=p.Pointer)return false;childElement=null;return true;}
  public bool Attach(PixelElement p){if(childElement!=null)return false;childElement=p;return true;}
  public void ResizePixels(int w,int h){widthPixels=w;heightPixels=h;}public void Validate(){}public void Hide()=>Visible=false;
 }
 public static class EmporiumOption {public static bool Disabled;public static bool SortMenuDisabled=>Disabled;}
 public sealed class ItemContextHandler {
 public static ItemContextHandler? current;
 public UnityEngine.KeyCode triggerKey=UnityEngine.KeyCode.Mouse1,sortMenuKey=UnityEngine.KeyCode.F1;
 public bool Equipped,ClicksBlocked,Dragging,DisplayOnly;public GameItem? HoveredItem;
 public GameGridInventory? HoveredInventory;public int ItemMenuOpens,SortMenuOpens;public bool delayFrame;
 [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
 public void OnEventPress(ISet<UnityEngine.KeyCode> keys){
  if(keys.Contains(triggerKey)){
   if(Equipped||ClicksBlocked||Dragging||DisplayOnly)return;
   if(HoveredItem!=null){ItemMenuOpens++;return;}
   if(EmporiumOption.SortMenuDisabled)return;
   TryOpenSortMenu(new UnityEngine.Vector2(20,30));return;
  }
  if(keys.Contains(sortMenuKey)&&!ClicksBlocked&&HoveredItem==null)TryOpenSortMenu(new UnityEngine.Vector2(20,30));
 }
 [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
 public bool TryOpenSortMenu(UnityEngine.Vector2 position){
  if(HoveredInventory==null||!InventorySortHelper.MaySort(HoveredInventory))return false;
  currentInventory=HoveredInventory;sortWindow.Visible=true;delayFrame=true;SortMenuOpens++;return true;
 }

  public PixelWindow sortWindow=new();public RichTextElement buttonSortBigStart=new(false,120,17,true),buttonSortSmallStart=new(false,120,17,true),buttonSortBigEnd=new(false,120,17,true),buttonSortSmallEnd=new(false,120,17,true),buttonSortUndo=new(false,120,17,true);
  public RenderHandler.ColorPalette textColor;public GameGridInventory? currentInventory;
  [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]public bool OnEventInit()=>true;[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]public void TriggerButton(RichTextElement button){if(button==buttonSortUndo&&currentInventory!=null&&InventorySortHelper.CanUndo(currentInventory)){sortWindow.Hide();InventorySortHelper.Undo(currentInventory);}}public void OnEventReset(){}
  public ItemContextHandler(){var grid=new GridPixelElement(1,5,false).SetSpacing(0,1);var a=new[]{buttonSortBigStart,buttonSortSmallStart,buttonSortBigEnd,buttonSortSmallEnd,buttonSortUndo};for(int k=0;k<a.Length;k++)grid.AttachPos(a[k],0,k);sortWindow.Attach(grid);sortWindow.ResizePixels(120,71);}
 }
 public sealed class GridShape {
  public int minX,minY,orientation;public bool Container,flipped;public (int X,int Y)[] DefaultCells=Array.Empty<(int,int)>();
  public int BaseWidth,BaseHeight;public int globalWidth=>orientation%2==0?BaseWidth:BaseHeight;public int globalHeight=>orientation%2==0?BaseHeight:BaseWidth;
  public int width=>globalWidth;public int height=>globalHeight;public HashSet<(int,int)> Disabled=new();
  // Match the current game's GridShape.ForwardTransform: flip locally first,
  // then rotate clockwise in the game's 0/1/2/3 coordinate convention.
  public IEnumerable<(int X,int Y)> Cells=>DefaultCells.Select(c=>{int x=flipped?BaseWidth-1-c.X:c.X;return orientation switch{0=>(x,c.Y),1=>(c.Y,BaseWidth-1-x),2=>(BaseWidth-1-x,BaseHeight-1-c.Y),3=>(BaseHeight-1-c.Y,x),_=>throw new Exception("Orientation")};});
  public int Get(int x,int y){int xx=x-minX,yy=y-minY;return Container?(xx<0||yy<0||xx>=width||yy>=height||Disabled.Contains((xx,yy))?1:0):(Cells.Contains((xx,yy))?1:0);}
  public GridShape Clone()=>new(){minX=minX,minY=minY,orientation=orientation,Container=Container,flipped=flipped,DefaultCells=DefaultCells.ToArray(),BaseWidth=BaseWidth,BaseHeight=BaseHeight,Disabled=new(Disabled)};
  public static GridShape Rect(int w,int h,int x=0,int y=0,int o=0,bool container=false)=>new(){minX=x,minY=y,orientation=o,BaseWidth=w,BaseHeight=h,Container=container,DefaultCells=Enumerable.Range(0,h).SelectMany(yy=>Enumerable.Range(0,w).Select(xx=>(xx,yy))).ToArray()};
 }
 public sealed class GridShapeBuilder {
  GridShape shape;public GridShapeBuilder(GridShape shape){this.shape=shape.Clone();}public GridShapeBuilder SetOrientation(int o){shape.orientation=o;return this;}public GridShapeBuilder SetFlipped(bool value){shape.flipped=value;return this;}public GridShapeBuilder SetPosition(int x,int y){shape.minX=x;shape.minY=y;return this;}public GridShape Build()=>shape.Clone();
 }
 public partial class GameItem:GraphNodeStorage {
 public GameGridInventory? ModuleGrid;public bool ModuleLookupThrows;
 public List<GraphNodeStorage> children{get;}=new();
  static long next=10000;public IntPtr Pointer=new(Interlocked.Increment(ref next));public int uniqueId;public int unitCount=1;
#if GROUP_FIXTURE
  public GameInventory? parentInventory;
#else
  public GameGridInventory? parentInventory;
#endif
public GridShape modifiedShape=GridShape.Rect(1,1);public bool Removable=true;
  PixelWindow? window;public static int NativeThread=Environment.CurrentManagedThreadId;public static int WindowReads;
  public PixelWindow? contentWindow {get{if(Environment.CurrentManagedThreadId!=NativeThread)throw new Exception("Native window read from worker");WindowReads++;return window;}set{window=value;}}
  public Action? MayRemoveCallback;
  public bool MayRemove(){if(Environment.CurrentManagedThreadId!=NativeThread)throw new Exception("Native MayRemove read from worker");MayRemoveCallback?.Invoke();return Removable;}
  public int MaxRemovable=int.MaxValue;public int MaxNumRemove()=>MaxRemovable;
 }
 public partial class GameGridInventory:GameInventory {
 public new Handler handler=new();public override List<GraphNodeStorage> children=>childItems.Cast<GraphNodeStorage>().ToList();
  static long next=20000;public new IntPtr Pointer=new(Interlocked.Increment(ref next));public GridShape inventoryShape;public List<GameItem> childItems=new();public bool CanSort=true,RejectSlot;public readonly TreeNodeRender insideBorder=new();public int Validations;public Action? OnValidate,OnShapeCheck,OnSlotCheck;public Func<GameItem,GridShape,bool>? SlotAllows,ShapeAllows;public int SlotChecks,ShapeChecks;public List<GameItem> LastIgnored=new();
  public GameGridInventory(int w=12,int h=8){inventoryShape=GridShape.Rect(w,h,container:true);handler.element=this;}
  public void Add(GameItem i){i.parentInventory=this;childItems.Add(i);}
  bool Overlap(GridShape a,GridShape b)=>a.Cells.Any(c=>b.Get(a.minX+c.X,a.minY+c.Y)!=0);
  public bool CheckShapePlacement(GameItem i,GridShape s,System.Collections.Generic.List<GameItem> ignored){ShapeChecks++;OnShapeCheck?.Invoke();LastIgnored=ignored.ToList();return (ShapeAllows?.Invoke(i,s)??true)&&s.Cells.All(c=>inventoryShape.Get(s.minX+c.X,s.minY+c.Y)==0)&&!childItems.Any(j=>j!=i&&!ignored.Contains(j)&&Overlap(s,j.modifiedShape));}
  public bool CheckInventorySlotStillValid(GameItem i,GridShape s,TagSystem state){SlotChecks++;OnSlotCheck?.Invoke();return !RejectSlot&&(SlotAllows?.Invoke(i,s)??true)&&!childItems.Any(j=>j!=i&&Overlap(s,j.modifiedShape));}
  public void Validate(){Validations++;var callback=OnValidate;OnValidate=null;callback?.Invoke();}public int Recomputes;public void ForceRecomputeDynamicBackground(){Recomputes++;}
 }
 public static class InventorySortHelper {
  private static readonly Dictionary<GameGridInventory,List<(GameItem item,GridShape shape)>> undoSnapshots=new();
  public static Action<GameGridInventory>? SortCallback;public static int OriginalUndoCalls;
  public static bool IsAnchored(GameItem item)=>item.Pinned;[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]public static bool MaySort(GameGridInventory i)=>i.CanSort;
  [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]public static bool CanSort(GameGridInventory i)=>i.CanSort;
  [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
  public static bool Sort(GameGridInventory inventory,bool bigFirst,bool fromEnd){if(!CanSort(inventory))return false;undoSnapshots[inventory]=inventory.childItems.Select(i=>(i,i.modifiedShape.Clone())).ToList();if(SortCallback!=null)SortCallback(inventory);else{int x=0;foreach(var i in inventory.childItems){i.modifiedShape=new GridShapeBuilder(i.modifiedShape).SetPosition(x++,0).Build();}}return true;}
  [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]public static bool MayUndo(GameGridInventory inventory)=>undoSnapshots.ContainsKey(inventory);
  [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]public static bool CanUndo(GameGridInventory inventory)=>undoSnapshots.ContainsKey(inventory);
  [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]public static bool Undo(GameGridInventory inventory){OriginalUndoCalls++;if(!undoSnapshots.TryGetValue(inventory,out var entries))return false;foreach(var e in entries)e.item.modifiedShape=e.shape.Clone();undoSnapshots.Remove(inventory);return true;}
 }
}

namespace Il2Cpp {
 public sealed class MachineryPanel:PixelElement {public string role="";public bool isHidden;public PixelElement? content;public MachineryPanel(string role,PixelElement? content=null){this.role=role;this.content=content;handler.element=this;}}
 public static class MachineHelper {public static int ModuleLookups;public static GameGridInventory? GetModuleInv(GameItem item){ModuleLookups++;if(item.ModuleLookupThrows)throw new InvalidOperationException("unknown custom machine layout");return item.ModuleGrid;}}
}

namespace Il2Cpp {
 public sealed class MachineryPanelRow:PixelElement
 {
  public bool searchUsingPriority;
  public Dictionary<string,MachineryPanel> Panels=new();
  public List<GraphNodeStorage>? NativePanelOrder;
  public override List<GraphNodeStorage> children=>NativePanelOrder??Panels.Values.SelectMany(p=>p.content switch{
   MachineryTabs tabs=>tabs.Tabs.Select(t=>(GraphNodeStorage)t),
   GameInventory grid=>new GraphNodeStorage[]{grid},
   _=>Array.Empty<GraphNodeStorage>()}).ToList();
  public MachineryPanel? GetPanel(string role)=>Panels.TryGetValue(role,out var panel)?panel:null;
 }
 public sealed class MachineryTabs:PixelElement
 {
  public static GameInventory? DropTarget;
  [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
  public static GameInventory? FindDropInventoryAt(UnityEngine.Vector2 position,TreeNodeRender? ignore,PixelElement? dragged)=>DropTarget;
  public List<GameInventory> Tabs=new();
  public int selected;
  public int count=>Tabs.Count;
  public readonly Dictionary<int,string> Captions=new();
  public string? GetCaption(int index)=>index>=0&&index<count?Captions.GetValueOrDefault(index):null;
  public MachineryTabs SetCaption(int index,string caption){if(index>=0&&index<count)Captions[index]=caption;return this;}
  [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
  public GameInventory? GetTabInventory(int index)=>index>=0&&index<Tabs.Count?Tabs[index]:null;
  [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
  public MachineryTabs Select(int index,bool notify=true){if(index>=0&&index<count)selected=index;return this;}
 }
}
