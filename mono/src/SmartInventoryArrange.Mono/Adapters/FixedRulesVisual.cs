using UnityEngine;
using static SmartInventoryArrange.SettingsVisualStyle;

namespace SmartInventoryArrange;

internal sealed partial class UnifiedSettingsGui
{
    private Rect? _ruleClip;
    private bool _ruleCompact;
    private GUIStyle? _ruleSearchLabel,_ruleBadgeLabel,_ruleSegmentLabel;
    private readonly List<(string Type,string Caption,Rect Bounds)> _ruleChips=new();
    private readonly List<RuleRow> _ruleRows=new();
    private readonly Dictionary<string,RuleRowText> _ruleRowText=new(StringComparer.Ordinal);
    private (float Scale,float Width,bool Chinese,bool Russian) _ruleRowMeasureKey;

    private sealed record RuleRowText(string Name,string Category,string[] NameLines,string[] CategoryLines,
        bool Inline,float NameWidth,float BadgeWidth,float NameLine,float BadgeLine,float BlockHeight);
    private readonly record struct RuleRow(FixedRules.Item Item,RuleRowText Text,float Top,float Height);

    private void PlaceRulePanel()
    {
        _ruleScale=MainScale;
        _ruleScreenWidth=Screen.width;_ruleScreenHeight=Screen.height;
        float available=Math.Max(1,Screen.height-2*ScreenMargin),width=F6Width*_ruleScale;
        float height=Math.Min(RuleF6Height*_ruleScale,available);
        _ruleCompact=Screen.height<F6ReferenceHeight&&_ruleScale==F6MinScale&&RuleF6Height>available;
        _rulePanel=new((Screen.width-width)/2,(Screen.height-height)/2,width,height);
    }

    private Rect RuleRect(float x,float y,float w,float h)
        =>new(_rulePanel.x-(_ruleClip?.x??0)+x*_ruleScale,_rulePanel.y-(_ruleClip?.y??0)+y*_ruleScale,
            Math.Max(0,w)*_ruleScale,Math.Max(0,h)*_ruleScale);

    private bool RuleHover(Rect r)
    {
        var mouse=Mouse();
        if(_ruleClip is not Rect clip)return r.Contains(mouse);
        return clip.Contains(mouse)&&r.Contains(new Vector2(mouse.x-clip.x,mouse.y-clip.y));
    }
    private void RuleHit(string key,Rect rect,Action click)
    {
        if(_ruleClip is Rect clip)
            rect=ClipHit(new Rect(rect.x+clip.x,rect.y+clip.y,rect.width,rect.height),clip);
        rect=ClipHit(rect,_rulePanel);
        if(rect.width>0&&rect.height>0)_ruleHits.Add((key,rect,click));
    }
    private void RuleClip(Rect rect,Action draw)
    {
        if(rect.width<=0||rect.height<=0)return;
        GUI.BeginGroup(rect);_ruleClip=rect;
        try{draw();}finally{_ruleClip=null;GUI.EndGroup();}
    }

    private void RuleStyles()
    {
        SetVisualFonts(_ruleScale);
        _ruleSearchLabel??=new GUIStyle(_heading!){fontStyle=FontStyle.Normal,wordWrap=false,alignment=TextAnchor.MiddleLeft};
        _ruleBadgeLabel??=new GUIStyle(_heading!){fontStyle=FontStyle.Normal,wordWrap=false,alignment=TextAnchor.MiddleCenter};
        _ruleSegmentLabel??=new GUIStyle(_auxCenter!){fontStyle=FontStyle.Bold,wordWrap=false,alignment=TextAnchor.MiddleCenter};
        _ruleSearchLabel.fontSize=F6FontPixels(RuleF6SearchFont,_ruleScale);
        _ruleBadgeLabel.fontSize=F6FontPixels(RuleF6BadgeFont,_ruleScale);
        _ruleSegmentLabel.fontSize=_auxCenter!.fontSize;
    }
    private float RuleWidth(string text,GUIStyle style)=>style.CalcSize(new GUIContent(text)).x/_ruleScale+F6TextSlack;
    private float RuleLine(GUIStyle style,float minimum)=>Math.Max(minimum,style.CalcSize(new GUIContent("Mg")).y/_ruleScale);
    private string[] RuleLines(string text,float width,GUIStyle style)
    {
        float Measure(string value)=>RuleWidth(value,style);
        if(Measure(text)<=width)return new[]{text};
        return SplitVisualLines(text,width,Measure,Chinese)
            .SelectMany(line=>Measure(line)<=width?(IEnumerable<string>)new[]{line}:SplitVisualLines(line,width,Measure,true)).ToArray();
    }
    private void RuleLinesAt(float x,float y,float width,float lineHeight,IReadOnlyList<string> lines,Color color,GUIStyle style)
    {
        for(int i=0;i<lines.Count;i++)Label(RuleRect(x,y+i*lineHeight,width,lineHeight),lines[i],color,style);
    }
    private float RuleParagraph(float x,float y,float width,string text,Color color,GUIStyle style,float minLine)
    {
        var lines=RuleLines(text,width,style);float line=RuleLine(style,minLine);
        RuleLinesAt(x,y,width,line,lines,color,style);
        return y+lines.Length*line;
    }

    private void DrawRuleHeader()
    {
        const string topClose="rule-close";
        string title=R("保留原位的物品","Items kept in place","Предметы, оставляемые на месте");
        RefreshMainTitleFace(title);
        var close=RuleRect(F6Width-F6HeaderRight-F6HeaderClose,(F6TitleHeight-F6HeaderClose)/2,F6HeaderClose,F6HeaderClose);
        var titleRect=RuleRect(F6HeaderLeft,0,F6Width-F6HeaderLeft-F6HeaderRight-F6HeaderClose-F6Gap,F6TitleHeight);
        FitLabel(titleRect,title,F6Ink,_mainTitle!);
        bool hover=RuleHover(close);
        Fill(close,hover?F6Path:F6Bg);DrawMainCross(close,hover?F6Bright:F6Link);
        RuleHit(topClose,close,Close);
    }
    private void RuleLink(string key,float x,float y,float width,float height,string text,Action click,bool muted=false)
    {
        var r=RuleRect(x,y,width,height);
        DrawF6Link(r,text,muted);RuleHit(key,r,click);
    }
    private float DrawRuleSection(float y,string caption,string hint,int? count)
    {
        float tabW=RuleWidth(caption,_mainSection!)+2*F6RibbonInset+F6RibbonCut;
        var tab=RuleRect(F6Padding,y,tabW,F6SectionHeight);
        CutFill(tab,F6Teal,F6RibbonCut*_ruleScale,false);
        FitLabel(Inset(tab,F6RibbonInset*_ruleScale,0),caption,F6Ink,_mainSection!);
        float after=F6Padding+tabW+F6Gap;
        if(count.HasValue)
        {
            string number=count.Value.ToString(System.Globalization.CultureInfo.InvariantCulture);
            float w=RuleWidth(number,_auxCenter!)+2*RuleF6CountPad,height=RuleLine(_auxCenter!,RuleF6Count);
            var badge=RuleRect(after,y+(F6SectionHeight-height)/2,w,height);
            FrameF6(badge,F6Branch,F6Bg);FitLabel(badge,number,F6Link,_auxCenter!);
            after+=w+F6Gap;
        }
        float hintW=RuleWidth(hint,_heading!),remaining=F6Right-after;
        bool useInline=hintW+F6Gap<=remaining;
        float ruleW=useInline?remaining-hintW-F6Gap:remaining;
        var rule=RuleRect(after,y+F6SectionHeight/2,ruleW,F6LineStroke);
        Fill(new Rect(rule.x,rule.y,rule.width,F6LinePixels(_ruleScale)),F6Rule);
        if(useInline)Label(RuleRect(F6Right-hintW,y,hintW,F6SectionHeight),hint,F6Muted,_heading);
        y+=F6SectionHeight;
        if(!useInline)y=RuleParagraph(F6Padding,y,F6Right-F6Padding,hint,F6Muted,_heading!,F6HelpRow);
        return y+(_ruleCompact?F6CompactSectionBelow:F6SectionBelow);
    }

    private void DrawRuleBanner(ref float y)
    {
        if(SettingsRuntime.ShortcutPreserve)return;
        var message=SettingsRuntime.PreserveMenuEnabled
            ?R("当前整理方式是「智能排列」，这里的设置只在右键菜单选「保留原位排列」时生效。",
                "Smart Arrange is selected. These rules only apply when you choose Keep-in-Place Arrange from the right-click menu.",
                "Выбрана умная сортировка. Эти правила действуют только при выборе «Сортировка с сохранением мест» в контекстном меню.")
            :R("当前整理方式是「智能排列」，切换到「保留原位排列」后这里的设置才生效。",
                "Smart Arrange is selected. Switch to Keep-in-Place Arrange to use these rules.",
                "Выбрана умная сортировка. Чтобы применить эти правила, включите «Сортировка с сохранением мест».");
        y+=RuleF6IntroGap;
        float width=F6Right-F6Padding-2*RuleF6BannerX,pixels=width*_ruleScale;
        var style=_heading!;
        var lines=RuleLines(message,width,style);
        var heights=new float[lines.Length];
        float height=2*RuleF6BannerY;
        for(int i=0;i<lines.Length;i++)
        {
            var content=new GUIContent(lines[i]);
            // Measure what will be painted, not a Latin proxy such as "Mg".
            // Round up in physical pixels before placing the next line.
            float needed=Math.Max(style.CalcHeight(content,pixels),style.CalcSize(content).y);
            heights[i]=(float)Math.Ceiling(Math.Max(F6HelpRow*_ruleScale,needed))/_ruleScale;
            height+=heights[i];
        }
        Fill(RuleRect(F6Padding,y,F6Right-F6Padding,height),RuleF6Banner);
        Fill(RuleRect(F6Padding,y,F6Stroke,height),F6Amber);
        float lineY=y+RuleF6BannerY;
        for(int i=0;i<lines.Length;i++)
        {
            Label(RuleRect(F6Padding+RuleF6BannerX,lineY,width,heights[i]),lines[i],RuleF6BannerText,style);
            lineY+=heights[i];
        }
        y+=height;
    }

    private Rect RuleTrack(float y,float height)
        =>RuleRect(F6Right+(F6Padding-ScrollbarWidth)/2,y,ScrollbarWidth,height);

    private float DrawRuleChips(float top)
    {
        float left=F6Padding+RuleF6ItemInset,x=left,y=top;
        float chipHeight=_ruleCompact?RuleF6CompactChip:RuleF6Chip,gap=_ruleCompact?RuleF6CompactChipGap:RuleF6ChipGap;
        _chipStep=chipHeight+gap;
        _ruleChips.Clear();
        void Chip(string type,string caption)
        {
            float marker=type.Length==0?0:F6Marker+RuleF6ChipLabelGap;
            float width=Math.Min(F6Right-left,RuleWidth(caption,type.Length==0?_heading!:_child!)+RuleF6ChipLeft+RuleF6ChipRight+marker);
            if(x>left&&x+width>F6Right){x=left;y+=_chipStep;}
            _ruleChips.Add((type,caption,new Rect(x,y,width,chipHeight)));x+=width+gap;
        }
        foreach(string type in _shownTypes.OrderBy(t=>Array.IndexOf(FixedRules.DefaultTypes,t)<0?99:Array.IndexOf(FixedRules.DefaultTypes,t)).ThenBy(FixedRules.TypeName))
            Chip(type,FixedRules.TypeName(type));
        Chip("",R("＋ 添加类别","+ Add category","+ Добавить категорию"));
        float total=y+chipHeight-top,shown=Math.Min(total,RuleF6MaxChipRows*_chipStep-gap);
        _chipMax=Math.Max(0,total-shown);
        _chipScroll=Math.Clamp(_chipScroll,0,_chipMax);
        _chipViewport=RuleRect(F6Padding,top,F6Right-F6Padding,shown);
        RuleClip(_chipViewport,()=>{
            foreach(var entry in _ruleChips)
            {
                float at=entry.Bounds.y-_chipScroll;
                if(at+chipHeight<=top||at>=top+shown)continue;
                var chip=RuleRect(entry.Bounds.x,at,entry.Bounds.width,chipHeight);
                bool hover=RuleHover(chip);
                if(entry.Type.Length==0)
                {
                    DrawRuleDashes(chip,hover?F6Teal:RuleF6DashEdge);
                    FitLabel(Inset(chip,RuleF6ChipLeft*_ruleScale,0),entry.Caption,hover?F6Bright:F6Link,_heading!);
                    RuleHit("add",chip,()=>{EndSearchInput();_chooseType=!_chooseType;_requestSearchFocus=_chooseType;_typeSearch="";_typeScroll=0;});
                    continue;
                }
                bool on=FixedRules.Categories.Contains(entry.Type);
                FrameF6(chip,on||hover?F6Teal:F6Rule,on?RuleF6ChipSelected:F6Bg);
                float mark=F6Marker*_ruleScale;
                var box=new Rect(chip.x+RuleF6ChipLeft*_ruleScale,chip.y+(chip.height-mark)/2,mark,mark);
                DrawF6Mark(box,on,true,false,hover);
                float textX=(RuleF6ChipLeft+F6Marker+RuleF6ChipLabelGap)*_ruleScale;
                FitLabel(new Rect(chip.x+textX,chip.y,chip.width-textX-RuleF6ChipRight*_ruleScale,chip.height),entry.Caption,on?F6Text:F6CaptionMuted,_child!);
                string type=entry.Type;RuleHit("cat:"+type,chip,()=>FixedRules.ToggleCategory(type));
            }
        });
        if(_chipMax>0)ScrollVisual(RuleTrack(top,shown),total*_ruleScale,_chipScroll*_ruleScale,_ruleScale);
        return top+shown;
    }
    private void DrawRuleDashes(Rect r,Color color)
    {
        float dash=DashLength*_ruleScale,step=(DashLength+DashGap)*_ruleScale,line=F6LinePixels(_ruleScale);
        for(float x=0;x<r.width;x+=step)
        {
            float w=Math.Min(dash,r.width-x);
            Fill(new Rect(r.x+x,r.y,w,line),color);Fill(new Rect(r.x+x,r.y+r.height-line,w,line),color);
        }
        for(float y=0;y<r.height;y+=step)
        {
            float h=Math.Min(dash,r.height-y);
            Fill(new Rect(r.x,r.y+y,line,h),color);Fill(new Rect(r.x+r.width-line,r.y+y,line,h),color);
        }
    }
    private void DrawRuleSearch(string key,Rect rect,string placeholder)
    {
        FrameF6(rect,RuleHover(rect)||OwnsSearchKeyboard?F6Teal:F6Branch,RuleF6SearchBg);
        float s=_ruleScale,icon=RuleF6SearchIcon*s,lens=RuleF6Lens*s,stroke=Math.Max(Border,RuleF6LensStroke*s);
        float x=rect.x+RuleF6SearchPad*s,y=rect.y+(rect.height-icon)/2;
        var circle=new Rect(x,y,lens,lens);
        Fill(circle,F6Teal,_circle);Fill(Inset(circle,stroke,stroke),RuleF6SearchBg,_circle);
        for(float d=0;d<icon-lens;d+=Border)
            Fill(new Rect(x+lens-stroke+d,y+lens-stroke+d,stroke,stroke),F6Teal);
        RegisterSearch(rect,placeholder);RuleHit(key,rect,()=>{});
    }

    private static string RuleCategory(FixedRules.Item item)=>!item.MetadataKnown
        ?R("类别待获取","Category pending","Категория ещё неизвестна")
        :item.Types.Length==0?R("未分类","Unclassified","Без категории"):string.Join(" / ",item.Types.Select(FixedRules.TypeName).Distinct());

    private float MeasureRuleRows(IReadOnlyList<FixedRules.Item> items,float textWidth)
    {
        var key=(_ruleScale,textWidth,Chinese,GameLanguage.Russian);
        if(_ruleRowMeasureKey!=key){_ruleRowText.Clear();_ruleRowMeasureKey=key;}
        _ruleRows.Clear();
        float total=0;
        foreach(var item in items)
        {
            string name=FixedRules.Name(item),cat=RuleCategory(item);
            if(!_ruleRowText.TryGetValue(item.Id,out var row)||row.Name!=name||row.Category!=cat)
            {
                float badgeTextW=Math.Max(1,textWidth-2*RuleF6BadgePad),nameW=RuleWidth(name,_label!),catW=RuleWidth(cat,_ruleBadgeLabel!);
                float badgeW=Math.Min(textWidth,catW+2*RuleF6BadgePad);
                bool inline=nameW+RuleF6ItemGap+badgeW<=textWidth&&catW<=badgeTextW;
                var nameLines=RuleLines(name,textWidth,_label!);var catLines=RuleLines(cat,badgeTextW,_ruleBadgeLabel!);
                float nameLine=RuleLine(_label!,RuleF6ItemLine),badgeLine=RuleLine(_ruleBadgeLabel!,RuleF6Badge);
                float block=inline?Math.Max(nameLine,badgeLine):nameLines.Length*nameLine+RuleF6BadgeBelow+catLines.Length*badgeLine;
                row=new(name,cat,nameLines,catLines,inline,Math.Min(nameW,textWidth),badgeW,nameLine,badgeLine,block);
                _ruleRowText[item.Id]=row;
            }
            float height=Math.Max(_ruleRowStep,row.BlockHeight+2*RuleF6ItemPad+F6LineStroke);
            _ruleRows.Add(new RuleRow(item,row,total,height));total+=height;
        }
        return total;
    }
    private void DrawRuleRows(IReadOnlyList<FixedRules.Item> items,float y,float available)
    {
        var fix=R("保留原位","In place","На месте");var move=R("可移动","Movable","Двигать");
        float fixW=RuleWidth(fix,_ruleSegmentLabel!)+2*RuleF6SegmentPad,moveW=RuleWidth(move,_ruleSegmentLabel!)+2*RuleF6SegmentPad;
        float removeX=F6Right-RuleF6Remove,moveX=removeX-RuleF6RemoveGap-moveW,fixX=moveX-fixW,
            left=F6Padding+RuleF6ItemInset,textWidth=Math.Max(1,fixX-RuleF6ItemGap-left);
        float total=MeasureRuleRows(items,textWidth),height=Math.Max(0,Math.Min(total,available));
        float max=Math.Max(0,total-height);
        _ruleScroll=Math.Clamp(_ruleScroll,0,max);
        var viewport=RuleRect(F6Padding,y,F6Right-F6Padding,height);
        RuleClip(viewport,()=>{
            foreach(var entry in _ruleRows)
            {
                float at=y+entry.Top-_ruleScroll,h=entry.Height;
                if(at+h<=y)continue;
                if(at>=y+height)break;
                var coords=RuleRect(F6Padding,at,F6Right-F6Padding,h);
                if(!_chooseType&&RuleHover(coords))Fill(coords,RuleF6RowHover);
                var item=entry.Item;var text=entry.Text;
                float textY=at+(h-text.BlockHeight)/2;
                float nameY=textY+(text.Inline?(text.BlockHeight-text.NameLine)/2:0);
                RuleLinesAt(left,nameY,text.NameWidth,text.NameLine,text.NameLines,F6Text,_label!);
                float badgeX=text.Inline?left+text.NameWidth+RuleF6ItemGap:left;
                float badgeY=text.Inline?textY+(text.BlockHeight-text.BadgeLine)/2:textY+text.NameLines.Length*text.NameLine+RuleF6BadgeBelow;
                var badge=RuleRect(badgeX,badgeY,text.BadgeWidth,text.CategoryLines.Length*text.BadgeLine);
                FrameF6(badge,F6Rule,F6Bg);
                RuleLinesAt(badgeX+RuleF6BadgePad,badgeY,text.BadgeWidth-2*RuleF6BadgePad,text.BadgeLine,text.CategoryLines,F6Muted,_ruleBadgeLabel!);
                if(FixedRules.Overrides.ContainsKey(item.Id))
                {
                    var remove=RuleRect(removeX,at+(h-RuleF6Remove)/2,RuleF6Remove,RuleF6Remove);bool hover=RuleHover(remove);
                    if(hover)Fill(remove,RemoveHover);
                    Label(remove,"×",hover?F6Text:F6Muted,_auxCenter);
                    RuleHit("remove:"+item.Id,remove,()=>{FixedRules.RemoveItem(item);_removedRows.Add(item.Id);});
                }
                if(!item.MetadataKnown)
                    FitLabel(RuleRect(fixX,at,fixW+moveW,h),R("请先查看实物","View item first","Сначала осмотрите"),F6Inactive,_heading!);
                else
                {
                    bool keep=FixedRules.Effective(item);
                    float midY=at+(h-RuleF6Segment)/2;
                    var pair=RuleRect(fixX,midY,fixW+moveW,RuleF6Segment);
                    FrameF6(pair,F6Branch,F6Bg);
                    void Segment(string key,float x,float w,string text,bool selected,Color selectedColor,bool value)
                    {
                        var rect=RuleRect(x,midY,w,RuleF6Segment);
                        bool hover=RuleHover(rect);
                        if(selected||hover)Fill(Inset(rect,F6LinePixels(_ruleScale),F6LinePixels(_ruleScale)),selected?selectedColor:F6ModeSelect);
                        FitLabel(Inset(rect,RuleF6SegmentPad*_ruleScale,0),text,selected?F6Ink:hover?F6Bright:F6CaptionMuted,
                            selected?_ruleSegmentLabel!:_auxCenter!);
                        RuleHit(key+item.Id,rect,()=>FixedRules.SetItem(item,value));
                    }
                    Segment("fix:",fixX,fixW,fix,keep,F6Teal,true);
                    Segment("move:",moveX,moveW,move,!keep,RuleF6Movable,false);
                }
                var edge=RuleRect(F6Padding,at+h-F6LineStroke,F6Right-F6Padding,F6LineStroke);
                Fill(new Rect(edge.x,edge.y,edge.width,F6LinePixels(_ruleScale)),RuleF6RowLine);
            }
        });
        if(max>0&&height>0)
        {
            var track=RuleTrack(y,height);
            ScrollVisual(track,total*_ruleScale,_ruleScroll*_ruleScale,_ruleScale);
            RuleHit("scrollbar",new Rect(track.x-(ScrollbarHitWidth-ScrollbarWidth)*_ruleScale/2,track.y,ScrollbarHitWidth*_ruleScale,track.height),
                ()=>_ruleScroll=Math.Clamp((Mouse().y-track.y)/track.height*max,0,max));
        }
        _ruleListBottom=y+height;
    }
    private float _ruleListBottom;

    private float DrawRuleFooter()
    {
        string back=R("返回设置","Back to settings","К настройкам");
        float buttonW=Math.Max(F6CloseWidth,RuleWidth(back,_mainCloseLabel!)+2*F6InlineGap);
        float left=F6Padding,savedX=left;
        string reset=R("恢复默认","Restore defaults","По умолчанию"),question=R("确定恢复？","Restore defaults?","Сбросить?");
        string yes=R("是","Yes","Да"),no=R("否","No","Нет");
        float primaryW=RuleWidth(_resetConfirm?question:reset,_heading!),yesW=RuleWidth(yes,_heading!),noW=RuleWidth(no,_heading!);
        savedX+=primaryW+LinkGap+(_resetConfirm?yesW+noW+2*LinkGap:0);
        float savedW=Math.Max(1,F6Right-buttonW-F6InlineGap-savedX);
        string status=FooterStatus.Length>0?FooterStatus:T("修改后自动保存","Changes are saved automatically");
        var statusLines=RuleLines(status,savedW,_heading!);
        float line=RuleLine(_heading!,F6HelpRow),row=Math.Max(F6CloseHeight,statusLines.Length*line);
        float y=_rulePanel.height/_ruleScale-F6Bottom-row,top=y-F6FooterInsetTop;
        var separator=RuleRect(0,top,F6Width,F6LineStroke);
        Fill(new Rect(separator.x,separator.y,separator.width,F6LinePixels(_ruleScale)),F6Rule);
        if(!_resetConfirm)RuleLink("reset",left,y,primaryW,row,reset,()=>_resetConfirm=true,true);
        else
        {
            Label(RuleRect(left,y,primaryW,row),question,F6Text,_heading);
            float yesX=left+primaryW+LinkGap;
            RuleLink("yes",yesX,y,yesW,row,yes,()=>{FixedRules.Reset();_removedRows.Clear();_shownTypes.Clear();_shownTypes.UnionWith(FixedRules.DefaultTypes);_resetConfirm=false;});
            RuleLink("no",yesX+yesW+LinkGap,y,noW,row,no,()=>_resetConfirm=false,true);
        }
        RuleLinesAt(savedX,y+(row-statusLines.Length*line)/2,savedW,line,statusLines,F6Muted,_heading!);
        var button=RuleRect(F6Right-buttonW,y+(row-F6CloseHeight)/2,buttonW,F6CloseHeight);
        DrawMainClose(button,back);RuleHit("back-bottom",button,LeaveFixedPage);
        return top;
    }
    private void DrawTypePicker(float desiredY,float footer)
    {
        var close=_ruleHits.Single(h=>h.Key=="rule-close");_ruleHits.Clear();_ruleHits.Add(close);
        float width=Math.Min(F6Right-F6Padding,RuleF6PickerWidth),left=F6Right-width;
        float y=Math.Max(F6TitleHeight,Math.Min(desiredY,footer-RuleF6PickerMin));
        float height=Math.Min(RuleF6PickerMax,Math.Max(0,footer-y)),searchH=_ruleCompact?RuleF6CompactSearch:RuleF6Search;
        var panel=RuleRect(left,y,width,height);
        FrameF6(panel,F6Teal,F6Bg);
        string closeText=R("关闭","Close","Закрыть");float closeWidth=RuleWidth(closeText,_heading!);
        var field=RuleRect(left+RuleF6PickerPad,y+RuleF6PickerPad,width-3*RuleF6PickerPad-closeWidth,searchH);
        DrawRuleSearch("type-search",field,R("搜索类别…","Search categories…","Поиск категорий…"));
        RuleLink("type-close",F6Right-RuleF6PickerPad-closeWidth,y+RuleF6PickerPad,closeWidth,searchH,closeText,()=>{EndSearchInput();_chooseType=false;});
        var choices=TypeChoices();
        float top=y+RuleF6PickerPad+searchH+RuleF6PickerGap,row=_ruleCompact?F6CompactRow:F6Row,step=row+RuleF6PickerGap;
        int visible=Math.Max(0,(int)((y+height-RuleF6PickerPad-top+RuleF6PickerGap)/step));
        _typeScroll=Math.Clamp(_typeScroll,0,Math.Max(0,choices.Length-visible));
        for(int n=(int)_typeScroll;n<Math.Min(choices.Length,(int)_typeScroll+visible);n++)
        {
            string type=choices[n];
            var option=RuleRect(left+RuleF6PickerPad,top+(n-(int)_typeScroll)*step,width-2*RuleF6PickerPad,row);
            bool on=FixedRules.Categories.Contains(type),hover=RuleHover(option);
            FrameF6(option,on||hover?F6Teal:F6Rule,on||hover?F6ModeSelect:F6Bg);
            FitLabel(Inset(option,RuleF6ChipLeft*_ruleScale,0),FixedRules.TypeName(type),F6Text,_heading!);
            RuleHit("type:"+type,option,()=>{
                _shownTypes.Add(type);if(!FixedRules.Categories.Contains(type))FixedRules.ToggleCategory(type);EndSearchInput();_chooseType=false;});
        }
    }
    private void DrawFixedPage()
    {
        _ruleHits.Clear();_searchFieldReady=false;
        if(_ruleScreenWidth!=Screen.width||_ruleScreenHeight!=Screen.height||_ruleScale!=MainScale)
        {PlaceRulePanel();_rulePressed="";}
        RuleStyles();DrawMainShell(_rulePanel);DrawRuleHeader();
        _ruleRowStep=_ruleCompact?RuleF6CompactItem:RuleF6Item;
        float row=_ruleCompact?F6CompactRow:F6Row,gap=_ruleCompact?F6CompactSectionGap:F6SectionGap;
        float x=F6Padding,w=F6Right-x,y=F6TitleHeight+RuleF6BodyInset;
        string back=R("‹ 返回设置","‹ Back to settings","‹ К настройкам");
        RuleLink("back",x,y,RuleWidth(back,_heading!),row,back,LeaveFixedPage);
        y=RuleParagraph(x,y+row+RuleF6IntroGap,w,
            R("用「保留原位排列」整理时，下面这些东西留在原位，其他物品绕开它们。",
                "When using Keep-in-Place Arrange, these items stay in place while other items are arranged around them.",
                "При сортировке с сохранением мест эти предметы остаются на месте, а остальные размещаются вокруг них."),
            RuleF6IntroColor,_ruleSearchLabel!,RuleF6IntroLine);
        DrawRuleBanner(ref y);
        float chipTop=DrawRuleSection(y+gap,R("整类保留","Categories kept in place","Оставлять категории"),
            R("勾选的类别整类不动","Checked categories stay in place","Отмеченные категории остаются на месте"),null);
        y=DrawRuleChips(chipTop);
        var items=RuleRows();
        y=DrawRuleSection(y+gap,_search.Length==0?R("单独设置","Individual settings","Отдельные настройки"):
            R("搜索结果","Search results","Результаты поиска"),
            R("单独设置优先于类别","Individual rules override categories","Отдельные правила важнее категорий"),items.Count);
        float searchH=_ruleCompact?RuleF6CompactSearch:RuleF6Search;
        if(!_chooseType)
            DrawRuleSearch("search",RuleRect(x+RuleF6ItemInset,y,w-RuleF6ItemInset,searchH),
                R("搜索物品，单独保留或放开…","Search items to keep in place or allow movement…","Поиск предметов: оставить на месте или разрешить перемещение…"));
        y+=searchH+RuleF6SearchAfter;
        float footer=DrawRuleFooter();
        string reminder=R("点 × 删掉单独设置，这件物品改回按类别处理。",
            "Click × to remove an individual rule and use the category rule again.",
            "Нажмите ×, чтобы удалить отдельное правило и вернуться к правилу категории.");
        float noteW=w-RuleF6ItemInset,line=RuleLine(_heading!,F6HelpRow);
        var lines=RuleLines(reminder,noteW,_heading!);
        DrawRuleRows(items,y,footer-F6FooterGap-y-RuleF6HintGap-lines.Length*line);
        RuleLinesAt(x+RuleF6ItemInset,_ruleListBottom+RuleF6HintGap,noteW,line,lines,F6Muted,_heading!);
        if(_chooseType)DrawTypePicker(chipTop,footer);
    }
}
