using UnityEngine;
namespace SmartInventoryArrange;

// All settings presentation tokens are in logical pixels at Width=570, except
// Border/ScrollbarWidth/ScrollbarMinThumb, which are actual screen pixels.
internal enum SettingsTextRole { Title, Parent, Child, Auxiliary, Experiment }
internal static class SettingsVisualStyle
{
    internal const float Width=570, Padding=20, TopPadding=14, BottomPadding=20, ScreenMargin=10;
    internal const float ContentWidth=Width-2*Padding, Right=Width-Padding, MinimumScale=.1f;
    internal const int MinimumFontSize=10, TitleFont=18, ParentChineseFont=15, ParentOtherFont=14,
        ChildChineseFont=14, ChildOtherFont=13, AuxiliaryFont=12, ExperimentFont=11;
    internal const float TitleHeight=30, GroupHeight=20, FirstGroupGap=12, GroupGap=18, GroupAfter=8,
        GroupLineGap=12, RowHeight=24, OptionGap=6, HintGap=2, DescriptionLine=18, FunctionGap=12,
        ChildGap=6, MarkerSize=14, MarkerDot=6, MarkerTextGap=9, MarkerGutter=MarkerSize+MarkerTextGap,
        ChildX=Padding+MarkerGutter, ChildWidth=Right-ChildX;
    internal const float CardPaddingX=12, CardPaddingY=8, CardGap=8, InlineGap=8,
        LinkGap=10, KeyPadding=10, KeyMinWidth=48, KeyHeight=24, ShortcutGroupGap=28,
        ButtonPadding=10, SelectHeight=24, CloseWidth=96, CloseHeight=28, FooterGap=22;
    internal const float TagHeight=24, TagLeft=4, TagRight=6, TagCheck=8, TagTextGap=4, TagGap=4,
        TagStep=TagHeight+TagGap, BadgeHeight=16, BadgePadding=5, Border=1,
        ScrollbarWidth=4, ScrollbarMinThumb=20, ScrollbarInset=4, ScrollbarHitWidth=10,
        LinkUnderlineOffset=4, DashLength=4, DashGap=3, SearchPadding=7, SearchHeight=28;
    internal const float RuleMaxHeight=600, RuleMinHeight=120, BackHeight=24, BackTitleGap=4,
        TitleHintGap=6, ListRowHeight=32, ListButtonInset=4, RemoveSize=20, RemoveGap=8,
        ListColumnGap=6, NameFraction=.62f, ChipViewportHeight=3*TagHeight+2*TagGap,
        PickerWidth=440, PickerMaxHeight=280, PickerMinHeight=80, PickerPadding=10,
        MainWheelStep=40;
    internal const float MainCardGap=7, MainCardInset=10, MainCardPadY=5, MainCardTitleHeight=18, MainCardTitleGap=2,
        MainModeInset=8, MainModePadY=2, MainFeatureGap=4, MainOptionGap=3, MainChildGap=3, MainMenuGap=6,
        MainFooterGap=8, MainDescriptionLine=16, MainTextSlack=1, FlowHeight=22, FlowArrowWidth=15, FlowSpacing=7, FlowTextInset=2,
        MainPromptGap=6, MainPromptMarker=12, MainPromptMarkerGutter=17, MainPromptSeparatorWidth=10,
        ScopeToggleInset=6;
    internal const int SearchMaxLength=120, PickerWheelRows=3, CircleTextureSize=32;
    internal static readonly Color TextColor=new(.92f,.94f,.96f,1), Muted=new(145/255f,156/255f,168/255f,1),
        ChildColor=new(110/255f,120/255f,132/255f,1), Disabled=new(.36f,.39f,.43f,1), Accent=new(.38f,.78f,.91f,1),
        Background=new(19/255f,23/255f,29/255f,1), Edge=new(64/255f,74/255f,87/255f,1),
        CardSelected=new(.055f,.09f,.115f,1), TagSelected=new(22/255f,35/255f,43/255f,1),
        RowHover=new(23/255f,28/255f,35/255f,1), MarkBackground=new(.08f,.10f,.13f,1),
        KeyBackground=new(.12f,.15f,.19f,1), Gold=new(.95f,.70f,.38f,1),
        ButtonBackground=new(.13f,.16f,.20f,1), ButtonPressed=new(.15f,.30f,.36f,1),
        SearchBackground=new(.10f,.12f,.15f,1), TrackColor=new(.16f,.19f,.23f,1),
        MovableSelected=new(58/255f,66/255f,77/255f,1), SelectedText=new(.05f,.12f,.15f,1),
        RemoveHover=new(40/255f,48/255f,58/255f,1), MainCardBackground=new(23/255f,28/255f,35/255f,1);
    internal static int FontSize(SettingsTextRole role,float scale,bool chinese)=>Math.Max(MinimumFontSize,(int)(scale*(role switch
    {SettingsTextRole.Title=>TitleFont,SettingsTextRole.Parent=>chinese?ParentChineseFont:ParentOtherFont,
     SettingsTextRole.Child=>chinese?ChildChineseFont:ChildOtherFont,SettingsTextRole.Experiment=>ExperimentFont,_=>AuxiliaryFont})));
}

internal sealed partial class UnifiedSettingsGui
{
    private GUIStyle? _child,_auxCenter,_experiment;
    // DrawMainPage runs inside GUI.BeginGroup; input remains screen-relative.
    private static bool Hovered(Rect r)
    {if(_drawingClip){var p=Panel();r=new Rect(r.x+p.x,r.y+p.y,r.width,r.height);}return r.Contains(Mouse());}
    private void SetVisualFonts(float scale,bool items=false)
    {
        _label!.fontSize=SettingsVisualStyle.FontSize(items?SettingsTextRole.Child:SettingsTextRole.Parent,scale,Chinese);
        _child!.fontSize=SettingsVisualStyle.FontSize(SettingsTextRole.Child,scale,Chinese);
        _button!.fontSize=_child.fontSize;
        _heading!.fontSize=SettingsVisualStyle.FontSize(SettingsTextRole.Auxiliary,scale,Chinese);
        _hint!.fontSize=_heading.fontSize;_auxCenter!.fontSize=_heading.fontSize;
        _experiment!.fontSize=SettingsVisualStyle.FontSize(SettingsTextRole.Experiment,scale,Chinese);
        _title!.fontSize=SettingsVisualStyle.FontSize(SettingsTextRole.Title,scale,Chinese);
    }
    private GUIStyle RoleStyle(SettingsTextRole role)=>role switch
    {SettingsTextRole.Title=>_title!,SettingsTextRole.Parent=>_label!,SettingsTextRole.Child=>_child!,SettingsTextRole.Experiment=>_experiment!,_=>_heading!};
    private float TextWidth(string text,SettingsTextRole role)=>RoleStyle(role).CalcSize(new GUIContent(text)).x/MainScale;
    private static Rect Inset(Rect r,float x,float y)=>new(r.x+x,r.y+y,Math.Max(0,r.width-2*x),Math.Max(0,r.height-2*y));
    private static void Frame(Rect r,Color border,Color fill)
    {Fill(r,border);Fill(Inset(r,SettingsVisualStyle.Border,SettingsVisualStyle.Border),fill);}
    private void DrawMark(Rect r,bool selected,bool active,bool radio,bool hover)
    {
        var color=!active?SettingsVisualStyle.Disabled:selected||hover?SettingsVisualStyle.Accent:SettingsVisualStyle.Muted;
        Fill(r,color,radio?_circle:null);Fill(Inset(r,SettingsVisualStyle.Border,SettingsVisualStyle.Border),SettingsVisualStyle.MarkBackground,radio?_circle:null);
        if(selected){float size=r.width*SettingsVisualStyle.MarkerDot/SettingsVisualStyle.MarkerSize;Fill(new Rect(r.x+(r.width-size)/2,r.y+(r.height-size)/2,size,size),active?SettingsVisualStyle.Accent:SettingsVisualStyle.Disabled,radio?_circle:null);}
    }
    private void DrawLink(Rect r,string text,bool active,bool jump,float scale,bool? hovered=null)
    {
        bool hover=active&&(hovered??Hovered(r));var color=!active?SettingsVisualStyle.Disabled:hover?SettingsVisualStyle.TextColor:jump?SettingsVisualStyle.Accent:SettingsVisualStyle.Muted;
        if(jump&&active)color=SettingsVisualStyle.Accent;
        FitLabel(r,text,color,_heading!);
        if(!jump||hover)
        {float w=Math.Min(r.width,_heading!.CalcSize(new GUIContent(text)).x);Fill(new Rect(r.x,r.y+r.height-SettingsVisualStyle.LinkUnderlineOffset*scale,w,SettingsVisualStyle.Border),active?(jump?SettingsVisualStyle.Accent:SettingsVisualStyle.Edge):SettingsVisualStyle.Disabled);}
    }
    private void DrawCheck(Rect slot,Color color)
    {
        float unit=slot.width/SettingsVisualStyle.TagCheck;
        for(int i=0;i<3;i++)Fill(new Rect(slot.x+i*unit,slot.y+(4+i)*unit,unit*2,unit),color);
        for(int i=0;i<6;i++)Fill(new Rect(slot.x+(2+i)*unit,slot.y+(6-i)*unit,unit,unit*2),color);
    }
    private void DrawTag(Rect r,string text,bool selected,bool active,float scale,bool dashed=false,Color? offText=null)
    {
        bool hover=active&&Hovered(r);var edge=!active?SettingsVisualStyle.Disabled:hover||selected?SettingsVisualStyle.Accent:SettingsVisualStyle.Edge;
        Frame(r,edge,selected?SettingsVisualStyle.TagSelected:SettingsVisualStyle.Background);
        if(dashed)
        {
            Fill(r,SettingsVisualStyle.Background);float dash=SettingsVisualStyle.DashLength*scale,step=(SettingsVisualStyle.DashLength+SettingsVisualStyle.DashGap)*scale;
            for(float x=r.x;x<r.x+r.width;x+=step){float w=Math.Min(dash,r.x+r.width-x);Fill(new Rect(x,r.y,w,SettingsVisualStyle.Border),edge);Fill(new Rect(x,r.y+r.height-SettingsVisualStyle.Border,w,SettingsVisualStyle.Border),edge);}
            for(float y=r.y;y<r.y+r.height;y+=step){float h=Math.Min(dash,r.y+r.height-y);Fill(new Rect(r.x,y,SettingsVisualStyle.Border,h),edge);Fill(new Rect(r.x+r.width-SettingsVisualStyle.Border,y,SettingsVisualStyle.Border,h),edge);}
        }
        float left=SettingsVisualStyle.TagLeft;
        if(!dashed)
        {
            if(selected)DrawCheck(new Rect(r.x+left*scale,r.y+(r.height-SettingsVisualStyle.TagCheck*scale)/2,SettingsVisualStyle.TagCheck*scale,SettingsVisualStyle.TagCheck*scale),active?SettingsVisualStyle.Accent:SettingsVisualStyle.Disabled);
            left+=SettingsVisualStyle.TagCheck+SettingsVisualStyle.TagTextGap;
        }
        FitLabel(new Rect(r.x+left*scale,r.y,Math.Max(0,r.width-(left+SettingsVisualStyle.TagRight)*scale),r.height),text,!active?SettingsVisualStyle.Disabled:selected||dashed?SettingsVisualStyle.TextColor:offText??SettingsVisualStyle.ChildColor,_heading!);
    }
    private void ScrollVisual(Rect track,float content,float offset)
    {
        Fill(track,SettingsVisualStyle.TrackColor);float thumb=Math.Min(track.height,Math.Max(SettingsVisualStyle.ScrollbarMinThumb,track.height*track.height/Math.Max(track.height,content)));
        float max=Math.Max(0,content-track.height);Fill(new Rect(track.x,track.y+(max==0?0:(track.height-thumb)*Math.Min(max,offset)/max),SettingsVisualStyle.ScrollbarWidth,thumb),SettingsVisualStyle.Muted);
    }
}
