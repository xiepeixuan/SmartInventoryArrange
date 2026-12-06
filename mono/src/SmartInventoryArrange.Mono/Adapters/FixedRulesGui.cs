using UnityEngine;
using static SmartInventoryArrange.SettingsVisualStyle;
namespace SmartInventoryArrange;

internal sealed partial class UnifiedSettingsGui
{
    private bool _fixedPage,_chooseType,_resetConfirm;
    private string _search="",_typeSearch="",_rulePressed="";
    private float _ruleScroll,_typeScroll,_chipScroll,_chipMax;
    private Rect _chipViewport;
    private Rect _rulePanel;
    private int _ruleScreenWidth,_ruleScreenHeight;
    private readonly HashSet<string> _removedRows=new(StringComparer.Ordinal),_shownTypes=new(StringComparer.Ordinal);
    private readonly List<(string Key,Rect Rect,Action Click)> _ruleHits=new();
    private static float _mainScroll;
    private static bool _drawingClip;
    private static string R(string cn,string en,string ru)=>FixedRules.L(cn,en,ru);
    internal bool FixedPage=>_fixedPage;
    internal string Search {get=>_search;set{if(_search!=value)_removedRows.Clear();_search=value;_ruleScroll=0;}}
    internal float RuleScroll=>_ruleScroll;
    internal static float MainScroll=>_mainScroll;
    internal void OpenFixedPage()
    {
        Model.Capture=SettingsBinding.None;EndSearchInput();GUIUtility.keyboardControl=0;
        _fixedPage=true;_search="";_typeSearch="";_ruleScroll=_typeScroll=_chipScroll=0;_chooseType=_resetConfirm=false;
        _rulePanel=StartRulePanel();_ruleScreenWidth=Screen.width;_ruleScreenHeight=Screen.height;_rulePressed="";_removedRows.Clear();_shownTypes.Clear();
        GameLanguage.Refresh();FixedRules.RefreshCatalog();_shownTypes.UnionWith(FixedRules.DefaultTypes);_shownTypes.UnionWith(FixedRules.Categories);
    }
    internal void LeaveFixedPage()
    {
        EndSearchInput();_fixedPage=false;_chooseType=_resetConfirm=false;_rulePressed="";_removedRows.Clear();_shownTypes.Clear();GUIUtility.keyboardControl=0;
    }
    internal IReadOnlyList<FixedRules.Item> RuleRows()=>FixedRules.Items.Values
        .Where(i=>!i.SystemProtected&&!_removedRows.Contains(i.Id))
        .Where(i=>_search.Length>0?(ItemNameResolver.SearchName(i)+" "+i.Id+" "+string.Join(" ",i.Types.Select(FixedRules.TypeName))).IndexOf(_search,StringComparison.CurrentCultureIgnoreCase)>=0:
            FixedRules.Overrides.ContainsKey(i.Id))
        .OrderBy(FixedRules.Name,StringComparer.CurrentCultureIgnoreCase).ThenBy(i=>i.Id,StringComparer.Ordinal).ToArray();
    private static float MainScale=>Math.Max(MinimumScale,Panel().width/F6Width);
    private static Rect StartRulePanel()
    {
        var p=Panel();
        float width=Math.Max(1,Math.Min(Width,Screen.width-2*ScreenMargin));
        return new((Screen.width-width)/2,p.y,width,p.height);
    }
    private Rect RuleRect(float x,float y,float w,float h)
    {float scale=_rulePanel.width/Width;return new(_rulePanel.x+x*scale,_rulePanel.y+y*scale,w*scale,h*scale);}
    private void RuleHit(string key,Rect rect,Action click)=>_ruleHits.Add((key,rect,click));
    private void RuleText(float x,float y,float w,float h,string text,Color color,GUIStyle? style=null)=>FitLabel(RuleRect(x,y,w,h),text,color,style??_label!);
    private void RuleLink(string key,float x,float y,float w,string text,Action click,bool jump=true)
    {var r=RuleRect(x,y,w,RowHeight);DrawLink(r,text,true,jump,_rulePanel.width/Width);RuleHit(key,r,click);}
    private void RuleButton(string key,Rect rect,string text,bool selected,Action click,bool active=true,bool movableChoice=false)
    {
        bool hover=active&&rect.Contains(Mouse());Frame(rect,!active?Disabled:hover||(selected&&!movableChoice)?Accent:Edge,selected?(movableChoice?MovableSelected:Accent):Background);
        FitLabel(Inset(rect,ButtonPadding*(_rulePanel.width/Width),0),text,!active?Disabled:selected&&!movableChoice?SelectedText:TextColor,_auxCenter!);
        if(active)RuleHit(key,rect,click);
    }
    private float RulesBodyTop=>_typesBottom+GroupGap+GroupHeight+GroupAfter+SearchHeight+ChildGap;
    private float _typesBottom,_listHeight;
    private void RuleHint(float x,float y,float w,string text)
    {int line=0;foreach(var t in UiLines(text,w))Label(RuleRect(x,y+line++*DescriptionLine,w,DescriptionLine),t,Muted,_heading);}
    private void DrawFixedPage()
    {
        _ruleHits.Clear();_searchFieldReady=false;
        if(_ruleScreenWidth!=Screen.width||_ruleScreenHeight!=Screen.height){_rulePanel=StartRulePanel();_ruleScreenWidth=Screen.width;_ruleScreenHeight=Screen.height;_rulePressed="";}
        float scale=_rulePanel.width/Width,height=Math.Min(RuleMaxHeight*scale,Screen.height-_rulePanel.y-ScreenMargin);
        _rulePanel=new Rect(_rulePanel.x,_rulePanel.y,_rulePanel.width,Math.Max(RuleMinHeight,height));SetVisualFonts(scale,true);Frame(_rulePanel,Edge,Background);
        string back=R("‹ 返回设置","‹ Back to settings","‹ К настройкам");RuleLink("back",Padding,TopPadding,TextWidth(back,SettingsTextRole.Auxiliary),back,LeaveFixedPage);
        float titleY=TopPadding+BackHeight+BackTitleGap;_title!.alignment=TextAnchor.MiddleLeft;
        RuleText(Padding,titleY,ContentWidth,TitleHeight,R("保留原位的物品","Items kept in place","Предметы, оставляемые на месте"),TextColor,_title);_title.alignment=TextAnchor.MiddleCenter;
        string subtitle=R("用\"保留原位排列\"整理时，下面这些东西会留在原位，其他物品绕开它们。","When using Keep-in-Place Arrange, these items stay in place while other items are arranged around them.","При сортировке с сохранением мест эти предметы остаются на месте, а остальные размещаются вокруг них.");
        float descriptionY=titleY+TitleHeight+TitleHintGap;RuleHint(Padding,descriptionY,ContentWidth,subtitle);
        float groupY=descriptionY+UiLines(subtitle,ContentWidth).Count*DescriptionLine+FirstGroupGap;
        GroupAt(RuleRect(Padding,groupY,ContentWidth,GroupHeight),R("整类保留","Categories kept in place","Оставлять категории"),scale);
        float x=Padding,y=groupY+GroupHeight+GroupAfter,chipTop=y;
        float TagWidth(string t,bool add=false)=>TextWidth(t,SettingsTextRole.Auxiliary)+TagLeft+TagRight+(add?0:TagCheck+TagTextGap);
        foreach(string type in _shownTypes.OrderBy(t=>Array.IndexOf(FixedRules.DefaultTypes,t)<0?99:Array.IndexOf(FixedRules.DefaultTypes,t)).ThenBy(FixedRules.TypeName))
        {
            string caption=FixedRules.TypeName(type);float width=Math.Min(ContentWidth,TagWidth(caption));
            if(x+width>Right){x=Padding;y+=TagStep;}
            float drawY=y-_chipScroll;
            if(drawY>=chipTop&&drawY+TagHeight<=chipTop+ChipViewportHeight)
            {var chip=RuleRect(x,drawY,width,TagHeight);DrawTag(chip,caption,FixedRules.Categories.Contains(type),true,scale);RuleHit("cat:"+type,chip,()=>FixedRules.ToggleCategory(type));}
            x+=width+TagGap;
        }
        string add=R("＋ 类别","+ Category","+ Категория");float addWidth=TagWidth(add,true);
        if(x+addWidth>Right){x=Padding;y+=TagStep;}
        if(y-_chipScroll>=chipTop&&y-_chipScroll+TagHeight<=chipTop+ChipViewportHeight)
        {
            var chip=RuleRect(x,y-_chipScroll,addWidth,TagHeight);DrawTag(chip,add,false,true,scale,true);
            RuleHit("add",chip,()=>{EndSearchInput();_chooseType=!_chooseType;_requestSearchFocus=_chooseType;_typeSearch="";_typeScroll=0;});
        }
        float chipContent=y+TagHeight-chipTop,chipHeight=Math.Min(ChipViewportHeight,chipContent);_chipMax=Math.Max(0,chipContent-chipHeight);_chipScroll=Math.Max(0,Math.Min(_chipScroll,_chipMax));
        _typesBottom=chipTop+chipHeight;_chipViewport=RuleRect(Padding,chipTop,ContentWidth,chipHeight);
        if(_chipMax>0)ScrollVisual(new Rect(_rulePanel.x+_rulePanel.width-ScrollbarInset-ScrollbarWidth,_chipViewport.y,ScrollbarWidth,_chipViewport.height),chipContent*scale,_chipScroll*scale);
        var rows=RuleRows();
        GroupAt(RuleRect(Padding,_typesBottom+GroupGap,ContentWidth,GroupHeight),(_search.Length==0?R("单独设置","Individual settings","Отдельные настройки"):R("搜索结果","Search results","Результаты поиска"))+" · "+rows.Count,scale);
        var search=RuleRect(Padding,_typesBottom+GroupGap+GroupHeight+GroupAfter,ContentWidth,SearchHeight);Frame(search,search.Contains(Mouse())||OwnsSearchKeyboard?Accent:Edge,SearchBackground);
        if(!_chooseType)
        {RegisterSearch(search,R("搜索物品，单独保留或放开…","Search items to keep in place or allow movement…","Поиск предметов: оставить на месте или разрешить перемещение…"));RuleHit("search",search,()=>{});}
        float bodyY=RulesBodyTop,footer=_rulePanel.height/scale-BottomPadding-RowHeight;
        _listHeight=Math.Max(0,footer-bodyY-FooterGap);_ruleScroll=Math.Max(0,Math.Min(_ruleScroll,rows.Count*ListRowHeight-_listHeight));
        int first=(int)Math.Ceiling(_ruleScroll/ListRowHeight);
        string fix=R("保留原位","In place","На месте"),move=R("可移动","Movable","Двигать");
        float fixWidth=TextWidth(fix,SettingsTextRole.Auxiliary)+2*ButtonPadding,moveWidth=TextWidth(move,SettingsTextRole.Auxiliary)+2*ButtonPadding;
        float removeX=Right-RemoveSize,moveX=removeX-RemoveGap-moveWidth,fixX=moveX-fixWidth;
        for(int n=first;n<rows.Count;n++)
        {
            float rowY=bodyY+n*ListRowHeight-_ruleScroll;if(rowY+ListRowHeight>bodyY+_listHeight)break;
            var row=RuleRect(Padding,rowY,ContentWidth,ListRowHeight);if(!_chooseType&&row.Contains(Mouse()))Fill(row,RowHover);
            var item=rows[n];bool value=FixedRules.Effective(item);float available=fixX-ListColumnGap-Padding;
            float nameWidth=Math.Min(available*NameFraction,TextWidth(FixedRules.Name(item),SettingsTextRole.Child));
            RuleText(Padding,rowY,nameWidth,ListRowHeight,FixedRules.Name(item),TextColor,_child);
            float categoryX=Padding+nameWidth+ListColumnGap;
            RuleText(categoryX,rowY,Math.Max(0,fixX-ListColumnGap-categoryX),ListRowHeight,!item.MetadataKnown?R("类别待获取","Category pending","Категория ещё неизвестна"):item.Types.Length==0?R("未分类","Unclassified","Без категории"):string.Join(" / ",item.Types.Select(FixedRules.TypeName).Distinct()),Muted,_heading);
            if(FixedRules.Overrides.ContainsKey(item.Id))
            {
                var remove=RuleRect(removeX,rowY+(ListRowHeight-RemoveSize)/2,RemoveSize,RemoveSize);bool hover=remove.Contains(Mouse());if(hover)Fill(remove,RemoveHover);
                Label(remove,"×",hover?TextColor:ChildColor,_auxCenter);RuleHit("remove:"+item.Id,remove,()=>{FixedRules.RemoveItem(item);_removedRows.Add(item.Id);});
            }
            if(!item.MetadataKnown)RuleText(fixX,rowY,fixWidth+moveWidth,ListRowHeight,R("请先查看实物","View item first","Сначала осмотрите"),Disabled,_heading);
            else
            {
                void Set(bool v){FixedRules.SetItem(item,v);}
                RuleButton("fix:"+item.Id,RuleRect(fixX,rowY+ListButtonInset,fixWidth,RowHeight),fix,value,()=>Set(true));
                RuleButton("move:"+item.Id,RuleRect(moveX,rowY+ListButtonInset,moveWidth,RowHeight),move,!value,()=>Set(false),movableChoice:true);
            }
            var bottom=RuleRect(Padding,rowY+ListRowHeight,ContentWidth,0);Fill(new Rect(bottom.x,bottom.y-Border,bottom.width,Border),TrackColor);
        }
        float max=rows.Count*ListRowHeight-_listHeight;
        if(max>0&&_listHeight>0)
        {
            var track=new Rect(_rulePanel.x+_rulePanel.width-ScrollbarInset-ScrollbarWidth,_rulePanel.y+bodyY*scale,ScrollbarWidth,_listHeight*scale);ScrollVisual(track,rows.Count*ListRowHeight*scale,_ruleScroll*scale);
            RuleHit("scrollbar",new Rect(track.x-(ScrollbarHitWidth-ScrollbarWidth)/2,track.y,ScrollbarHitWidth,track.height),()=>_ruleScroll=Math.Max(0,Math.Min(max,((Mouse().y-_rulePanel.y)/scale-bodyY)/_listHeight*max)));
        }
        float savedX;
        if(!_resetConfirm)
        {
            string text=R("恢复默认","Restore defaults","По умолчанию");float width=TextWidth(text,SettingsTextRole.Auxiliary);RuleLink("reset",Padding,footer,width,text,()=>_resetConfirm=true,false);savedX=Padding+width+LinkGap;
        }
        else
        {
            string question=R("确定恢复？","Restore defaults?","Сбросить?"),yes=R("是","Yes","Да"),no=R("否","No","Нет");float width=TextWidth(question,SettingsTextRole.Auxiliary);RuleText(Padding,footer,width,RowHeight,question,TextColor,_heading);
            float yesX=Padding+width+LinkGap,yesWidth=TextWidth(yes,SettingsTextRole.Auxiliary),noX=yesX+yesWidth+LinkGap,noWidth=TextWidth(no,SettingsTextRole.Auxiliary);
            RuleLink("yes",yesX,footer,yesWidth,yes,()=>{FixedRules.Reset();_removedRows.Clear();_shownTypes.Clear();_shownTypes.UnionWith(FixedRules.DefaultTypes);_resetConfirm=false;});
            RuleLink("no",noX,footer,noWidth,no,()=>_resetConfirm=false,false);savedX=noX+noWidth+LinkGap;
        }
        RuleText(savedX,footer,Right-savedX,RowHeight,FooterStatus.Length>0?FooterStatus:T("修改后自动保存","Changes are saved automatically"),Muted,_heading);
        if(_chooseType)DrawTypePicker(groupY+GroupHeight+GroupAfter);
    }
    private string[] TypeChoices()=>FixedRules.AvailableTypes
        .Where(t=>FixedRules.TypeName(t).IndexOf(_typeSearch,StringComparison.CurrentCultureIgnoreCase)>=0)
        .OrderBy(FixedRules.TypeName,StringComparer.CurrentCultureIgnoreCase).ToArray();
    private void DrawTypePicker(float y)
    {
        float scale=_rulePanel.width/Width,available=Math.Max(PickerMinHeight,_rulePanel.height/scale-y-BottomPadding-RowHeight);
        float height=Math.Min(PickerMaxHeight,available),left=Right-PickerWidth;var panel=RuleRect(left,y,PickerWidth,height);
        _ruleHits.Clear();Frame(panel,Edge,Background);
        string close=R("关闭","Close","Закрыть");float closeWidth=TextWidth(close,SettingsTextRole.Auxiliary);
        var field=RuleRect(left+PickerPadding,y+PickerPadding,PickerWidth-3*PickerPadding-closeWidth,SearchHeight);Frame(field,field.Contains(Mouse())||OwnsSearchKeyboard?Accent:Edge,SearchBackground);
        RegisterSearch(field,R("搜索类别…","Search categories…","Поиск категорий…"));RuleHit("type-search",field,()=>{});
        RuleLink("type-close",Right-PickerPadding-closeWidth,y+PickerPadding,closeWidth,close,()=>{EndSearchInput();_chooseType=false;});
        var choices=TypeChoices();float body=PickerPadding+SearchHeight+OptionGap;int count=Math.Max(1,(int)((height-body-PickerPadding)/(RowHeight+OptionGap)));
        _typeScroll=Math.Max(0,Math.Min(_typeScroll,Math.Max(0,choices.Length-count)));
        for(int n=(int)_typeScroll;n<Math.Min(choices.Length,(int)_typeScroll+count);n++)
        {
            string type=choices[n];float lineY=y+body+(n-(int)_typeScroll)*(RowHeight+OptionGap);
            RuleButton("type:"+type,RuleRect(left+PickerPadding,lineY,PickerWidth-2*PickerPadding,RowHeight),FixedRules.TypeName(type),FixedRules.Categories.Contains(type),()=>{
                _shownTypes.Add(type);if(!FixedRules.Categories.Contains(type))FixedRules.ToggleCategory(type);EndSearchInput();_chooseType=false;});
        }
    }
    private void UpdateFixedPage(InputModifiers mods)
    {
        if(Model.Capture!=SettingsBinding.None){CaptureKey(mods);return;}
        if(Pressed(Model.Open)&&mods.Matches(Model.Open)){InputRecovery.ClearHint();Close();return;}
        ReportIgnored("modifiers-mismatch",mods);
        if(!Input.GetKey(KeyCode.Escape))_imeEscapeConsumed=false;
        if(Input.GetKeyDown(KeyCode.Escape)&&!OwnsSearchKeyboard){_blockedCancelFrame=Time.frameCount;LeaveFixedPage();return;}
        if(Input.GetMouseButtonDown(0)&&(!_searchFieldReady||!_searchField.Contains(Mouse())))EndSearchInput(keepField:true);
        if(!(_rulePanel.Contains(Mouse())))return;
        float wheel=Input.mouseScrollDelta.y;
        if(wheel!=0){if(_chooseType)_typeScroll-=wheel*PickerWheelRows;else if(_chipViewport.Contains(Mouse())&&_chipMax>0)_chipScroll=Math.Max(0,Math.Min(_chipMax,_chipScroll-wheel*TagStep));else _ruleScroll-=wheel*ListRowHeight;_rulePressed="";}
        var hit=_ruleHits.LastOrDefault(h=>h.Rect.Contains(Mouse()));
        if(Input.GetMouseButtonDown(0)){_rulePressed=hit.Key??"";_pressWidth=Screen.width;_pressHeight=Screen.height;}
        if(Input.GetMouseButtonUp(0))
        {
            string pressed=_rulePressed;_rulePressed="";
            if(pressed.Length==0||pressed!=hit.Key||Screen.width!=_pressWidth||Screen.height!=_pressHeight)return;
            _blockedPointerFrame=Time.frameCount;
            try{hit.Click();}catch(Exception ex){_status=T("保存失败；本次会话仍生效。","Save failed; session settings remain active.");MonoLog.Warning("Fixed settings: "+ex.Message);}
        }
    }
}
