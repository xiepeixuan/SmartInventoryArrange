namespace UnityEngine;
public static partial class GUI
{
    private static readonly Dictionary<string,int> FieldIds=new();
    private static string _nextName="";
    public static string? NextCommittedText;
    public static int TextFieldCalls;
    public static void SetNextControlName(string name)=>_nextName=name;
    public static void FocusControl(string name)=>GUIUtility.keyboardControl=FieldIds.GetValueOrDefault(name);
    public static string GetNameOfFocusedControl()=>FieldIds.FirstOrDefault(p=>p.Value==GUIUtility.keyboardControl).Key??"";
    public static string TextField(Rect r,string text,int limit,GUIStyle style)
    {
        TextFieldCalls++;
        if(!FieldIds.TryGetValue(_nextName,out int id))FieldIds[_nextName]=id=100+FieldIds.Count;
        _nextName="";
        var evt=Event.current;
        if(evt?.type==EventType.MouseDown&&r.Contains(evt.mousePosition))GUIUtility.keyboardControl=GUIUtility.hotControl=id;
        if(evt?.type==EventType.MouseUp&&GUIUtility.hotControl==id)GUIUtility.hotControl=0;
        if(GUIUtility.keyboardControl==id&&evt?.type is EventType.KeyDown or EventType.ExecuteCommand&&NextCommittedText is string value)
        {
            NextCommittedText=null;
            return value.Substring(0,Math.Min(value.Length,limit));
        }
        if(evt?.type==EventType.Repaint)Label(r,text,style);
        return text;
    }
}
