// Only the screen geometry API boundary is doubled. The production marker,
// settings, lifecycle and scheduling implementations are linked unchanged.
namespace UnityEngine
{
    public enum RenderMode { ScreenSpaceOverlay,ScreenSpaceCamera,WorldSpace }
    public sealed class Camera {public float Scale=1;public Vector2 Offset;}
    public sealed class Canvas:Object {public float scaleFactor=1;public Canvas rootCanvas=>this;public RenderMode renderMode;public Camera? worldCamera;}
    public readonly record struct Bounds(Vector3 min,Vector3 max){public Vector3 size=>new(max.x-min.x,max.y-min.y,max.z-min.z);}
    public sealed class RectTransform
    {
        public Rect WorldRect;
        public static int CornerReads;
        public void GetWorldCorners(Vector3[] result)
        {CornerReads++;result[0]=new(WorldRect.x,WorldRect.y);result[1]=new(WorldRect.x,WorldRect.y+WorldRect.height);result[2]=new(WorldRect.x+WorldRect.width,WorldRect.y+WorldRect.height);result[3]=new(WorldRect.x+WorldRect.width,WorldRect.y);}
        public Vector3 TransformPoint(Vector3 local)=>new(WorldRect.x+local.x,WorldRect.y+local.y,local.z);
    }
    public static class RectTransformUtility
    {public static Vector2 WorldToScreenPoint(Camera? camera,Vector3 p)=>camera==null?new(p.x,p.y):new(p.x*camera.Scale+camera.Offset.x,p.y*camera.Scale+camera.Offset.y);}
    public static partial class GUIUtility {public static int Rotations;public static void RotateAroundPivot(float angle,Vector2 pivot){Rotations++;}}
    public sealed partial class GUIStyle
    {
        public static Func<string,int,float>? MeasureText;public static Func<string,int,bool,float>? MeasureStyledText,MeasureStyledHeight;
        private string Plain(GUIContent text)=>richText?System.Text.RegularExpressions.Regex.Replace(text.Text,"<[^>]*>",""):text.Text;
        public float CalcHeight(GUIContent text,float width)=>Plain(text).Split('\n').Sum(line=>Math.Max(1,(float)Math.Ceiling(CalcSize(new GUIContent(line)).x/Math.Max(1,width)))*(MeasureStyledHeight?.Invoke(line,fontSize,fontStyle==FontStyle.Bold)??fontSize+4))+(padding==null?4:padding.top+padding.bottom);
        public Vector2 CalcSize(GUIContent text)=>new((MeasureStyledText?.Invoke(Plain(text),fontSize,fontStyle==FontStyle.Bold)??MeasureText?.Invoke(Plain(text),fontSize)??Plain(text).Sum(c=>c>='\u2E80'?fontSize:fontSize*.55f))+(padding==null?0:padding.left+padding.right),fontSize+4+(padding==null?0:padding.top+padding.bottom));
    }
}
namespace UnityEngine.UI {public sealed class Image {public bool enabled=true;}}
namespace TMPro {public sealed class TextMeshProUGUI {public bool enabled=true;public UnityEngine.Bounds textBounds;}}
namespace Il2Cpp
{
    public partial class TreeNodeRender
    {
        public UnityEngine.RectTransform rectTransform=new();public UnityEngine.UI.Image image=new();public TMPro.TextMeshProUGUI text=new();
        public T? GetComponentInParent<T>() where T:class=>gameObject.GetComponentInParent<T>();
    }
    public sealed class MachineryButton {public bool isHidden;public TreeNodeRender handler=new();}
    public sealed partial class PixelWindow
    {
        public long focusStamp;
        private readonly TreeNodeRender titleText=new(),topCloseButton=new();
        private readonly List<MachineryButton> headerButtons=new();
        public TreeNodeRender TitleRender=>titleText;
        public TreeNodeRender CloseRender=>topCloseButton;
        public List<MachineryButton> HeaderButtons=>headerButtons;
        public UnityEngine.RectTransform rectTransform=>handler.rectTransform;
    }
}
