using UnityEngine;
namespace SmartInventoryArrange;

// Draw-only content inside the ordinary notice frame. Cache measurement while
// its language, shortcut and screen size stay unchanged; never owns its clock.
internal static class IntroNoticeVisual
{
    private static GUIStyle? _title,_body,_footer;
    private static string _text="",_heading="",_lead="",_action="",_foot="";
    private static bool _settings,_release;
    private static float _width,_available,_height,_headingWidth,_headingHeight,_leadHeight,_actionHeight,_footHeight,_keyX,_keyWidth,_keyHeight;

    internal static float Measure(string text,float width,float available,bool settings=false,bool release=false)
    {
        if(_body!=null&&_text==text&&_width==width&&_available==available&&_settings==settings&&_release==release)return _height;
        _text=text;_width=width;_available=available;_settings=settings;_release=release;
        _title??=Style(false);_body??=Style(true);_footer??=Style(true);
        var lines=text.Split('\n');
        _heading=settings||release?lines[0]:GameLanguage.Text("你知道吗：","Did you know?");
        _lead=release?lines[1]:settings?lines[2]:lines[0].Substring(_heading.Length).TrimStart();
        _action=release?"":lines[1];_foot=string.Join("\n",lines.Skip(settings?3:2));
        float inner=Math.Max(1,width-24);
        string key=SettingsRuntime.Gui?.Model.Open.ToString()??"F6";
        int keyAt=_action.IndexOf(key,StringComparison.Ordinal);
        for(int size=16;size>=10;size--)
        {
            _body.fontSize=size;_title.fontSize=Math.Max(10,size-1);_footer.fontSize=Math.Max(10,size-2);
            _headingWidth=_title.CalcSize(new GUIContent(_heading)).x+10;
            _headingHeight=_title.CalcSize(new GUIContent(_heading)).y+4;
            _leadHeight=_body.CalcHeight(new GUIContent(_lead),inner);
            _actionHeight=_body.CalcHeight(new GUIContent(_action),inner);
            _footHeight=_footer.CalcHeight(new GUIContent(_foot),inner);
            _keyX=keyAt<0?0:_body.CalcSize(new GUIContent(_action.Substring(0,keyAt))).x-3;
            _keyWidth=keyAt<0?0:_body.CalcSize(new GUIContent(key)).x+6;
            _keyHeight=_body.CalcSize(new GUIContent(key)).y;
            _height=10+_headingHeight+8+_leadHeight+8+_footHeight+12+(release?0:_actionHeight+10);
            if(_height<=available&&_keyX+_keyWidth<=inner)break;
        }
        string setting=GameLanguage.Text("物品不旋转，保持原版方向","Do not rotate items; keep vanilla orientation");
        if(!settings&&!release)_action=_action.Replace(setting,"<color=#8AD5EB>"+setting+"</color>");
        _title.normal.textColor=new(242/255f,179/255f,97/255f,1);
        _body.normal.textColor=new(.9f,.94f,.96f,1);
        _footer.normal.textColor=new(194/255f,203/255f,210/255f,1);
        return _height;
    }

    private static GUIStyle Style(bool wrap)=>new(GUI.skin.label)
    {wordWrap=wrap,richText=true,alignment=TextAnchor.UpperLeft,padding=new RectOffset(0,0,0,0)};

    internal static void Draw(Rect rect,float remaining)
    {
        float x=rect.x+12,y=rect.y+10,inner=Math.Max(1,rect.width-24);
        Fill(new(x-1,y,_headingWidth,_headingHeight),new(69/255f,51/255f,33/255f,1));
        GUI.Label(new(x+4,y+2,_headingWidth-10,_headingHeight-4),_heading,_title);
        y+=_headingHeight+8;
        if(!_settings){GUI.Label(new(x,y,inner,_leadHeight),_lead,_body);y+=_leadHeight+8;}
        if(_keyWidth>0)
        {
            Fill(new(x+_keyX,y+1,_keyWidth,_keyHeight-2),new(86/255f,99/255f,113/255f,1));
            Fill(new(x+_keyX+1,y+2,_keyWidth-2,_keyHeight-4),new(37/255f,46/255f,55/255f,1));
        }
        if(!_release){GUI.Label(new(x,y,inner,_actionHeight),_action,_body);y+=_actionHeight+10;}
        if(_settings){GUI.Label(new(x,y-2,inner,_leadHeight),_lead,_body);y+=_leadHeight+8;}
        GUI.Label(new(x,y,inner,_footHeight),_foot,_footer);
        var track=new Rect(rect.x+1,rect.y+rect.height-3,rect.width-2,2);
        Fill(track,new(.20f,.24f,.28f,1));
        Fill(new(track.x,track.y,track.width*remaining,track.height),new(97/255f,199/255f,232/255f,1));
    }
    private static void Fill(Rect rect,Color color){GUI.color=color;GUI.DrawTexture(rect,Texture2D.whiteTexture);GUI.color=Color.white;}
    internal static void Reset(){_title=_body=_footer=null;_text="";}
}
