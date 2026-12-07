using UnityEngine;
namespace SmartInventoryArrange;

// All settings presentation tokens are in logical pixels at Width=570, except
// Border/ScrollbarWidth/ScrollbarMinThumb, which are actual screen pixels.
internal enum SettingsTextRole { Title, Parent, Child, Auxiliary, Experiment, Section }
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
    // Main F6 tokens are in 1080p reference pixels. The native canvas uses
    // 540 design units at that height, so its factor is 2 at the same reference.
    internal const float F6Width=584, F6Padding=22, F6Right=F6Width-F6Padding,
        F6ReferenceHeight=1080, F6NativeReferenceFactor=2, F6MinScale=1, F6MaxScale=2,
        F6TitleHeight=46, F6HeaderLeft=24, F6HeaderRight=10, F6HeaderClose=28, F6Cut=18, F6Stroke=2, F6LineStroke=1,
        F6BodyTop=12, F6SectionHeight=26, F6SectionBelow=8, F6SectionGap=15, F6RibbonCut=8, F6RibbonInset=8,
        F6Row=26, F6ChildRow=24, F6HelpRow=16, F6Indent=26, F6BranchX=12, F6Dash=3, F6DashGap=3,
        F6Marker=13, F6MarkerDot=5, F6MarkerStroke=2, F6MarkerGutter=21, F6PromptGutter=18,
        F6Gap=7, F6InlineGap=9, F6PromptGap=9, F6TextSlack=1,
        F6ModeGap=10, F6ModePadX=9, F6ModePadY=7, F6ModeNameRow=20, F6ModeMinHeight=52, F6ModeBelow=3, F6SelectedStroke=2,
        F6PathRow=24, F6PathChipHeight=20, F6PathPad=11, F6PathPadY=7, F6PathLaneGap=6, F6PathChipPad=7, F6PathMinimumLabel=75,
        F6ArrowWidth=17, F6PathBelow=4,
        F6KeyPad=8, F6KeyMin=30, F6KeyHeight=20,
        F6FooterGap=8, F6FooterInsetTop=8, F6CloseWidth=108, F6CloseHeight=32, F6DoubleGap=3,
        F6Bottom=13, F6CrossSize=12, F6CrossStroke=1.5f;
    // Use only when the unscaled default page exceeds a sub-1080p viewport.
    internal const float F6CompactRow=22, F6CompactChildRow=20, F6CompactSectionGap=10,
        F6CompactSectionBelow=6, F6CompactPathLaneGap=4;
    internal const int F6TitleFont=26, F6SectionFont=17, F6ParentFont=14, F6ChildFont=13, F6HelpFont=12, F6CloseFont=16;
    internal static float F6LinePixels(float scale)=>Math.Max(Border,F6LineStroke*scale);
    internal static int F6FontPixels(int size,float scale)=>Math.Max(MinimumFontSize,(int)Math.Round(size*scale,MidpointRounding.AwayFromZero));
    // Keep-in-place page shares the F6 reference scale, shell and typography.
    internal const float RuleF6Height=720, RuleF6BodyInset=10, RuleF6IntroGap=8, RuleF6IntroLine=20,
        RuleF6BannerX=10, RuleF6BannerY=5, RuleF6Chip=28, RuleF6CompactChip=24, RuleF6ChipGap=8,
        RuleF6CompactChipGap=6, RuleF6ChipLeft=8, RuleF6ChipRight=10, RuleF6ChipLabelGap=7,
        RuleF6MaxChipRows=3, RuleF6Search=32, RuleF6CompactSearch=28, RuleF6SearchPad=10,
        RuleF6SearchIcon=14, RuleF6Lens=10, RuleF6LensStroke=1.5f, RuleF6IconGap=8, RuleF6SearchAfter=4,
        RuleF6Item=34, RuleF6CompactItem=30, RuleF6ItemInset=4, RuleF6ItemGap=10, RuleF6ItemPad=3,
        RuleF6ItemLine=18, RuleF6Badge=16, RuleF6BadgePad=5, RuleF6BadgeBelow=2,
        RuleF6Count=18, RuleF6CountPad=6, RuleF6Segment=24, RuleF6SegmentPad=10,
        RuleF6Remove=22, RuleF6RemoveGap=8, RuleF6HintGap=8, RuleF6PickerWidth=440,
        RuleF6PickerMax=280, RuleF6PickerMin=80, RuleF6PickerPad=10, RuleF6PickerGap=4;
    internal const int RuleF6SearchFont=F6ChildFont, RuleF6BadgeFont=11;
    internal const float RuleF6SearchTextInset=RuleF6SearchPad+RuleF6SearchIcon+RuleF6IconGap;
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
        RemoveHover=new(40/255f,48/255f,58/255f,1);
    internal static readonly Color F6Bg=Rgb(0x1b1d2b), F6Teal=Rgb(0x76a8a5), F6Link=Rgb(0x9fd1cc), F6Bright=Rgb(0xd4f0ec),
        F6Text=Rgb(0xe6ecef), F6Muted=Rgb(0x8a93a6), F6CaptionMuted=Rgb(0xa8b1c0), F6Inactive=Rgb(0x677188),
        F6Ink=Rgb(0x1b1d2b), F6VersionInk=Rgb(0x26303d), F6Rule=Rgb(0x3b4660), F6Branch=Rgb(0x46536d),
        F6Path=Rgb(0x181a27), F6ModeSelect=Rgb(0x22303a), F6SelectedHint=Rgb(0xa9c8c5),
        F6MarkIdle=Rgb(0x697992), F6KeyBg=Rgb(0x23263a), F6Amber=Rgb(0xe3a64a);
    internal static readonly Color RuleF6IntroColor=Rgb(0xc9d1dc), RuleF6Banner=Rgb(0x232331),
        RuleF6BannerText=Rgb(0xd9c49a), RuleF6ChipSelected=Rgb(0x1f2a33), RuleF6DashEdge=Rgb(0x5d6a85),
        RuleF6SearchBg=Rgb(0x15171f), RuleF6Placeholder=Rgb(0x78839b), RuleF6RowLine=Rgb(0x2a3044),
        RuleF6RowHover=Rgb(0x222535), RuleF6Movable=Rgb(0x839b98);
    private static Color Rgb(int rgb)=>new(((rgb>>16)&255)/255f,((rgb>>8)&255)/255f,(rgb&255)/255f,1);
    internal static int FontSize(SettingsTextRole role,float scale,bool chinese)=>Math.Max(MinimumFontSize,(int)(scale*(role switch
    {SettingsTextRole.Title=>TitleFont,SettingsTextRole.Parent=>chinese?ParentChineseFont:ParentOtherFont,
     SettingsTextRole.Child=>chinese?ChildChineseFont:ChildOtherFont,SettingsTextRole.Experiment=>ExperimentFont,SettingsTextRole.Section=>F6SectionFont,_=>AuxiliaryFont})));
}

internal sealed partial class UnifiedSettingsGui
{
    private GUIStyle? _child,_auxCenter,_experiment,_mainTitle,_mainSection,_mainCloseLabel;
    private float TextScale=>_fixedPage?_ruleScale:MainScale;
    private static int _scaleFrame=int.MinValue,_scaleWidth,_scaleHeight;
    private static float _resolvedScale;

    internal static float MainScale
    {
        get
        {
            int width=Screen.width,height=Screen.height,frame=Time.frameCount;
            if(frame==_scaleFrame&&width==_scaleWidth&&height==_scaleHeight)return _resolvedScale;
            float native=0;
            // Read the applied result of the native scaler, not the
            // CanvasScaler configuration property (which can differ in match modes).
            var render=RenderHandler.current;
            if(render!=null&&render.windowUICanvas!=null)native=render.windowUICanvas.scaleFactor;
            float ratio=native>0&&!float.IsNaN(native)&&!float.IsInfinity(native)?
                native/SettingsVisualStyle.F6NativeReferenceFactor:height/SettingsVisualStyle.F6ReferenceHeight;
            float bounded=Math.Clamp(ratio,SettingsVisualStyle.F6MinScale,SettingsVisualStyle.F6MaxScale);
            // Width is the only exception to the ordinary scale floor (very narrow windowed viewports).
            _resolvedScale=Math.Min(bounded,Math.Max(1,width-2*SettingsVisualStyle.ScreenMargin)/SettingsVisualStyle.F6Width);
            _scaleFrame=frame;_scaleWidth=width;_scaleHeight=height;
            return _resolvedScale;
        }
    }
    // DrawMainPage runs inside GUI.BeginGroup; input remains screen-relative.
    private static bool Hovered(Rect r)
    {
        var at=Mouse();
        if(_drawingClip)
        {
            var p=MainBodyPanel();
            if(!p.Contains(at))return false;
            r=new Rect(r.x+p.x,r.y+p.y,r.width,r.height);
        }
        return r.Contains(at);
    }
    private void SetVisualFonts(float scale,bool items=false)
    {
        _label!.fontSize=SettingsVisualStyle.FontSize(items?SettingsTextRole.Child:SettingsTextRole.Parent,scale,Chinese);
        _child!.fontSize=SettingsVisualStyle.FontSize(SettingsTextRole.Child,scale,Chinese);
        _button!.fontSize=_child.fontSize;
        _heading!.fontSize=SettingsVisualStyle.FontSize(SettingsTextRole.Auxiliary,scale,Chinese);
        _hint!.fontSize=_heading.fontSize;_auxCenter!.fontSize=_heading.fontSize;
        _experiment!.fontSize=SettingsVisualStyle.FontSize(SettingsTextRole.Experiment,scale,Chinese);
        _title!.fontSize=SettingsVisualStyle.FontSize(SettingsTextRole.Title,scale,Chinese);
        if(items)
        {
            _label.fontStyle=GUI.skin.label.fontStyle;
            _child.fontStyle=GUI.skin.label.fontStyle;
        }
        else
        {
            _label.fontSize=SettingsVisualStyle.F6FontPixels(SettingsVisualStyle.F6ParentFont,scale);
            _child.fontSize=SettingsVisualStyle.F6FontPixels(SettingsVisualStyle.F6ChildFont,scale);
            _label.fontStyle=_child.fontStyle=FontStyle.Bold;
            _heading.fontStyle=_hint.fontStyle=_auxCenter.fontStyle=FontStyle.Normal;
            _heading.fontSize=_hint.fontSize=_auxCenter.fontSize=SettingsVisualStyle.F6FontPixels(SettingsVisualStyle.F6HelpFont,scale);
            _mainTitle!.fontSize=SettingsVisualStyle.F6FontPixels(SettingsVisualStyle.F6TitleFont,scale);
            _mainSection!.fontSize=SettingsVisualStyle.F6FontPixels(SettingsVisualStyle.F6SectionFont,scale);
            _mainCloseLabel!.fontSize=SettingsVisualStyle.F6FontPixels(SettingsVisualStyle.F6CloseFont,scale);
            _experiment.fontSize=SettingsVisualStyle.F6FontPixels(SettingsVisualStyle.ExperimentFont,scale);
        }
    }
    private GUIStyle RoleStyle(SettingsTextRole role)=>role switch
    {SettingsTextRole.Title=>_title!,SettingsTextRole.Parent=>_label!,SettingsTextRole.Child=>_child!,SettingsTextRole.Experiment=>_experiment!,SettingsTextRole.Section=>_mainSection!,_=>_heading!};
    private float TextWidth(string text,SettingsTextRole role)=>RoleStyle(role).CalcSize(new GUIContent(text)).x/TextScale;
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
    private void ScrollVisual(Rect track,float content,float offset,float scale=1)
    {
        Fill(track,SettingsVisualStyle.TrackColor);float thumb=Math.Min(track.height,Math.Max(SettingsVisualStyle.ScrollbarMinThumb*scale,track.height*track.height/Math.Max(track.height,content)));
        float max=Math.Max(0,content-track.height);Fill(new Rect(track.x,track.y+(max==0?0:(track.height-thumb)*Math.Min(max,offset)/max),track.width,thumb),SettingsVisualStyle.Muted);
    }

    private static void FrameF6(Rect r,Color border,Color fill)
    {
        float line=SettingsVisualStyle.F6LinePixels(MainScale);
        Fill(r,border);
        Fill(Inset(r,line,line),fill);
    }
    // The chrome is drawn from clipped strips, without loading sprites.
    private static void CutFill(Rect r,Color color,float cut,bool topLeft)
    {
        int edge=Math.Min((int)Math.Min(r.width,r.height),Math.Max(0,(int)Math.Ceiling(cut)));
        if(edge==0){Fill(r,color);return;}
        if(topLeft)
        {
            for(int i=0;i<edge;i++)Fill(new Rect(r.x+edge-i,r.y+i,r.width-edge+i,1),color);
            Fill(new Rect(r.x,r.y+edge,r.width,r.height-edge),color);
        }
        else
        {
            Fill(new Rect(r.x,r.y,r.width,r.height-edge),color);
            for(int i=0;i<edge;i++)Fill(new Rect(r.x,r.y+r.height-edge+i,r.width-i-1,1),color);
        }
    }
    private static void DrawMainShell(Rect rect)
    {
        float s=MainScale,edge=SettingsVisualStyle.F6Stroke*s,cut=SettingsVisualStyle.F6Cut*s;
        CutFill(rect,SettingsVisualStyle.F6Teal,cut,true);
        var inset=Inset(rect,edge,edge);
        CutFill(inset,SettingsVisualStyle.F6Bg,cut-2*edge,true);
        float h=SettingsVisualStyle.F6TitleHeight*s-edge;
        CutFill(new Rect(inset.x,inset.y,inset.width,h),SettingsVisualStyle.F6Teal,cut-2*edge,true);
    }
    private static void DrawMainCross(Rect r,Color color)
    {
        float s=MainScale,size=SettingsVisualStyle.F6CrossSize*s,stroke=SettingsVisualStyle.F6CrossStroke*s;
        float x=r.x+(r.width-size)/2,y=r.y+(r.height-size)/2;
        for(float i=0;i<size;i+=SettingsVisualStyle.Border)
        {
            Fill(new Rect(x+i,y+i,stroke,stroke),color);
            Fill(new Rect(x+size-i-stroke,y+i,stroke,stroke),color);
        }
    }
    private void DrawMainClose(Rect r,string text)
    {
        float s=MainScale;
        bool hover=Hovered(r);
        var color=hover?SettingsVisualStyle.F6Bright:SettingsVisualStyle.F6Teal;
        FrameF6(r,color,SettingsVisualStyle.F6Bg);
        var box=Inset(r,SettingsVisualStyle.F6DoubleGap*s,SettingsVisualStyle.F6DoubleGap*s);
        Fill(box,color);
        Fill(Inset(box,SettingsVisualStyle.F6Stroke*s,SettingsVisualStyle.F6Stroke*s),hover?SettingsVisualStyle.F6ModeSelect:SettingsVisualStyle.F6Bg);
        FitLabel(box,text,hover?SettingsVisualStyle.F6Bright:SettingsVisualStyle.F6Link,_mainCloseLabel!);
    }
    private void DrawF6Mark(Rect r,bool selected,bool active,bool radio,bool hover)
    {
        var edge=!active?SettingsVisualStyle.F6Inactive:selected||hover?SettingsVisualStyle.F6Teal:SettingsVisualStyle.F6MarkIdle;
        var texture=radio?_circle:null;
        float s=MainScale,stroke=SettingsVisualStyle.F6MarkerStroke*s,dot=SettingsVisualStyle.F6MarkerDot*s;
        Fill(r,edge,texture);
        Fill(Inset(r,stroke,stroke),SettingsVisualStyle.F6Bg,texture);
        if(selected)Fill(new Rect(r.x+(r.width-dot)/2,r.y+(r.height-dot)/2,dot,dot),active?SettingsVisualStyle.F6Link:SettingsVisualStyle.F6Inactive,texture);
    }
    private void DrawF6Link(Rect r,string text,bool muted=false)
    {
        bool hover=Hovered(r);
        var color=hover?SettingsVisualStyle.F6Bright:muted?SettingsVisualStyle.F6Muted:SettingsVisualStyle.F6Link;
        FitLabel(r,text,color,_heading!);
        float w=Math.Min(r.width,_heading!.CalcSize(new GUIContent(text)).x);
        Fill(new Rect(r.x,r.y+r.height/2+_heading.fontSize/2f,w,SettingsVisualStyle.F6LinePixels(MainScale)),color);
    }
    private void DrawTreeStroke(Rect r)
    {
        float s=MainScale,dash=SettingsVisualStyle.F6Dash*s,step=(SettingsVisualStyle.F6Dash+SettingsVisualStyle.F6DashGap)*s;
        float length=r.height>0?r.height:r.width,stroke=SettingsVisualStyle.F6LinePixels(s);
        for(float x=0;x<length;x+=step)
        {
            float piece=Math.Min(dash,length-x);
            Fill(r.height>0?new Rect(r.x,r.y+x,stroke,piece):new Rect(r.x+x,r.y,piece,stroke),SettingsVisualStyle.F6Branch);
        }
    }
    private void DrawF6ScopeTag(Rect r,string text,bool selected)
    {
        float s=MainScale;
        FrameF6(r,selected||Hovered(r)?SettingsVisualStyle.F6Teal:SettingsVisualStyle.F6Rule,selected?SettingsVisualStyle.F6ModeSelect:SettingsVisualStyle.F6Bg);
        if(selected)DrawCheck(new Rect(r.x+SettingsVisualStyle.TagLeft*s,r.y+(r.height-SettingsVisualStyle.TagCheck*s)/2,
            SettingsVisualStyle.TagCheck*s,SettingsVisualStyle.TagCheck*s),SettingsVisualStyle.F6Link);
        float labelX=(SettingsVisualStyle.TagLeft+SettingsVisualStyle.TagCheck+SettingsVisualStyle.TagTextGap)*s;
        FitLabel(new Rect(r.x+labelX,r.y,r.width-labelX-SettingsVisualStyle.TagRight*s,r.height),text,SettingsVisualStyle.F6Text,_heading!);
    }
}
