using UnityEngine;
using static SmartInventoryArrange.SettingsVisualStyle;

namespace SmartInventoryArrange;

internal sealed partial class UnifiedSettingsGui
{
    private static readonly Dictionary<SettingsAction,Rect> _mainBounds=new();
    private static readonly Dictionary<string,Rect> _view=new();
    private static readonly List<Rect> _treeStrokes=new();
    private static readonly Dictionary<string,string[]> _helpRows=new();
    private static float _helpLineHeight;
    private static float _panelScale;
    private static float? _panelTop;
    private static int _panelWidth=-1,_panelHeight=-1;
    private static float _height=RuleMaxHeight;
    internal static float LayoutHeight=>_height;
    private static string? _displayVersion;
    private FontLoader? _titleLoader;
    private string? _fontCaption;
    private (bool Chinese,bool Russian,float HelpLine)? _defaultSpacingKey;
    private float _standardDefaultHeight;

    private static string WindowCaption=>T("智能仓库排列设置","Smart Inventory Arrange Settings");
    private static string SortSection=>R("整理","Arrange","Сортировка");
    private static string SortWhy=>R("按快捷键或右键菜单整理一个容器","Arrange a container using a shortcut or its right-click menu","Горячая клавиша или меню сортирует один контейнер");
    private static string InsertSection=>R("放入物品时","When placing items","При переносе");
    private static string InsertWhy=>R("拖东西进容器时自动处理","Options that apply when dropping items into a container","Автоматически при переносе вещей в контейнер");
    private static string WindowSection=>R("窗口与提示","Window and prompts","Окно и подсказки");
    private static string SmartCaption=>T("智能排列","Smart Arrange");
    private static string SmartHint=>R("所有物品重新排列","Rearrange all items","Перестроить все вещи");
    private static string ModeName=>R("保留原位排列","Keep-in-Place Arrange","Сортировка с сохранением мест");
    private static string PreserveHint=>R("选中的物品不动，","Leave chosen items in place.","Выбранные вещи остаются на месте.");
    private static string SelectItems=>R("选择物品","Choose items","Выбрать вещи");
    private static string OpenCaption=>R("打开本窗口","Open this window","Открыть окно");
    private static string ArrangeCaption=>R("整理快捷键","Arrange shortcut","Клавиша сортировки");
    private static string UndoCaption=>R("撤销","Undo","Отмена");
    private static string UndoHint=>R("也能撤销放入时的腾位和整理","Also undoes room-making and sorting on drop","Отменяет также освобождение места и сортировку при переносе");
    private static string ScopeCaption=>R("作用于","Applies to","Область");
    private static string MenuCaption=>R("右键菜单","Right-click menu","Контекстное меню");
    private static string PromptCaption=>R("显示提示：","Show prompts:","Показывать:");
    private static string ReplayNoticeCaption=>R("查看最近一次更新说明","View latest update notes","Последние изменения");
    private static string ExperimentalCaption=>R("实验","Experimental","Эксперимент");
    private static string ScopeEditCaption(bool expanded)=>expanded?R("收起","Collapse","Свернуть"):R("编辑","Edit","Изменить");

    // These are labels for the F6 surface, not the registered config names.
    private static string MainCaption(SettingsAction action)=>action switch
    {
        SettingsAction.DefaultOrientation=>R("物品不旋转，保持原版方向","Do not rotate items; keep vanilla orientation","Не вращать предметы: исходная ориентация"),
        SettingsAction.PreserveEnabled=>R("显示\"保留原位排列\"","Show “Keep-in-Place Arrange”","Показывать «Сортировка с сохранением мест»"),
        SettingsAction.MenuTop=>R("模组功能置顶","Mod options at top","Пункты мода в начале меню"),
        SettingsAction.AutoInsert=>T("拖入放不下时自动腾位","Make room if dropped items don't fit"),
        SettingsAction.AutoInsertHidden=>SettingsRuntime.HiddenInsertCaption,
        SettingsAction.ContentRouting=>SettingsRuntime.ContentRoutingCaption,
        SettingsAction.ReferenceTabNames=>SettingsRuntime.ReferenceTabNamesCaption,
        SettingsAction.BatchPageRoom=>R("跨页归类","Sort across tabs","Распределение между вкладками"),
        SettingsAction.AfterInsert=>T("放入后自动整理","Arrange after putting items in"),
        SettingsAction.AfterInsertWait=>PostInsertScopes.WaitCaption,
        SettingsAction.FixedPlacement=>T("按住 Alt 强制放置","Hold Alt to force placement"),
        SettingsAction.ScopeMouse=>R("鼠标所在容器","Container under cursor","Под курсором"),
        SettingsAction.ScopeAll=>R("所有打开的","All open containers","Все открытые"),
        SettingsAction.Notifications=>R("整理时","Arranging","Сортировка"),
        SettingsAction.AutoInsertStatus=>R("自动腾位时","Making room","При тесноте"),
        SettingsAction.ReleaseNotices=>R("有新功能时","New features","О новом"),
        _=>"",
    };

    private static string MainHint(SettingsAction action)=>action switch
    {
        SettingsAction.DefaultOrientation=>R("关闭后竖放物品更省空间，枪械除外","When off, saves space by standing items upright, except firearms","Выкл.: вертикально для экономии места, кроме огнестрельного оружия"),
        SettingsAction.PreserveEnabled=>R("不切换方式也能用另一种整理","Use the other sort mode without switching settings","Второй режим доступен без смены настройки"),
        SettingsAction.MenuTop=>R("SIA 的选项排在菜单最上面","Lists SIA actions at the top","Команды SIA вверху меню"),
        SettingsAction.AutoInsert=>R("重排腾出位置，可撤销","Rearranges items to make room. Undoable.","Сдвигает вещи, чтобы освободить место. Отмена."),
        SettingsAction.AutoInsertHidden=>R("拖到容器图标或其他页上时也腾位","Also makes room on container icons or other tabs","Также при переносе на значок контейнера или другую вкладку"),
        SettingsAction.ContentRouting=>R("拖到多页仓库图标时自动挑页","Picks a tab when you drop onto a multi-tab storage icon","Выбирает вкладку при переносе на значок хранилища"),
        SettingsAction.ReferenceTabNames=>R("名叫「食物」的页优先放食物","Prefers a tab named “Food” for food","Еда — прежде всего на вкладку «Еда»"),
        SettingsAction.BatchPageRoom=>R("顺手把放错页的少量物品挪回去","Moves a few misplaced items back to suitable tabs","Возвращает несколько вещей на подходящие вкладки"),
        SettingsAction.AfterInsert=>R("只整理放入的地方，按上面的整理方式","Sorts only the receiving area, using the mode above","Сортирует только место назначения в выбранном режиме"),
        SettingsAction.AfterInsertWait=>R("免得东西在眼前跳动","Keeps items from jumping while you look at them","Чтобы вещи не прыгали на глазах"),
        SettingsAction.FixedPlacement=>R("放在指定位置，挡路的东西让开","Places items where you drop them and moves blockers aside","Предмет встаёт на выбранное место, помехи сдвигаются"),
        _=>"",
    };

    private static string PathOpen=>R("拖进打开的容器","Into an open container","В открытый контейнер");
    private static string PathIcon=>R("拖到容器图标上","Onto a container icon","На значок контейнера");
    private static string PathRoute=>R("按内容选页","Pick by contents","Выбор вкладки");
    private static string PathRoom=>R("放不下就腾位","Make room if needed","Освободить место");
    private static string PathArrange=>R("放入后整理","Arrange after drop","Автосортировка");

    private static void BuildMainLayout(Func<string,float,float>? measure,Func<string,SettingsTextRole,float>? width=null,
        SettingsHotkeys? keys=null,bool scopesExpanded=false,float measuredHelpLine=0,bool compact=false,bool measureDefault=false)
    {
        float rowHeight=compact?F6CompactRow:F6Row,childHeight=compact?F6CompactChildRow:F6ChildRow,
            sectionGap=compact?F6CompactSectionGap:F6SectionGap,sectionBelow=compact?F6CompactSectionBelow:F6SectionBelow,
            laneGap=compact?F6CompactPathLaneGap:F6PathLaneGap;
        _mainBounds.Clear();
        _view.Clear();
        _treeStrokes.Clear();
        _afterScopeBounds.Clear();
        _helpRows.Clear();
        _helpLineHeight=Math.Max(F6HelpRow,measuredHelpLine);
        const float left=F6Padding,right=F6Right,available=right-left,child=left+F6Indent;
        float y=F6TitleHeight+F6BodyTop;
        float W(string text,SettingsTextRole role=SettingsTextRole.Auxiliary)=>
            width?.Invoke(text,role)??text.Sum(c=>c>='\u2E80'?FontSize(role,1,Chinese):FontSize(role,1,Chinese)*.55f);
        float H(string text,float w)=>measure?.Invoke(text,w)??Math.Max(DescriptionLine,(float)Math.Ceiling(W(text)/Math.Max(1,w))*DescriptionLine);
        void A(SettingsAction action,float x,float row,float w,float? h=null)=>_mainBounds[action]=new(x,row,w,h??rowHeight);
        void V(string name,float x,float row,float w,float? h=null)=>_view[name]=new(x,row,w,h??rowHeight);
        void Section(string id,string title,string rightText,SettingsAction action=SettingsAction.None)
        {
            float tab=W(title,SettingsTextRole.Section)+F6RibbonInset*2+F6RibbonCut;
            float hint=W(rightText)+F6TextSlack;
            V(id+"-tab",left,y,tab,F6SectionHeight);
            V(id+"-rule",left+tab+F6Gap,y,Math.Max(0,available-tab-hint-2*F6Gap),F6SectionHeight);
            if(action==SettingsAction.None)V(id+"-why",right-hint,y,hint,F6SectionHeight);
            else A(action,right-hint,y,hint,F6SectionHeight);
            y+=F6SectionHeight+sectionBelow;
        }
        string[] WrapHelp(string text,float maxWidth)
            =>SplitVisualLines(text,maxWidth,t=>W(t),Chinese).ToArray();
        void Help(string name,string text,float inlineX,float row,float rowH,float nextX)
        {
            if(inlineX+W(text)+F6TextSlack<=right)
            {
                _helpRows[name]=new[]{text};
                V(name,inlineX,row,right-inlineX,rowH);
                return;
            }
            var lines=WrapHelp(text,right-nextX);
            _helpRows[name]=lines;
            float height=_helpLineHeight*lines.Length;
            V(name,nextX,y,right-nextX,height);
            y+=height;
        }
        float Option(SettingsAction a,bool nested=false,bool experiment=false)
        {
            float x=nested?child:left,row=y,h=nested?childHeight:rowHeight;
            var role=nested?SettingsTextRole.Child:SettingsTextRole.Parent;
            float textX=x+F6MarkerGutter,badge=experiment?W(ExperimentalCaption,SettingsTextRole.Experiment)+BadgePadding*2:0;
            float titleWidth=Math.Min(right-textX-(experiment?badge+F6Gap:0),W(MainCaption(a),role)+F6TextSlack);
            A(a,x,row,right-x,h);
            V(a+"-caption",textX,row,titleWidth,h);
            float next=textX+titleWidth+F6InlineGap;
            if(experiment)
            {
                V("experiment",next,row+(h-BadgeHeight)/2,badge,BadgeHeight);
                next+=badge+F6InlineGap;
            }
            y+=h;
            Help(a+"-hint",MainHint(a),next,row,h,textX);
            return row+h/2;
        }
        void Branch(float from,float first,float second=-1)
        {
            float start=left+F6BranchX,last=Math.Max(first,second);
            _treeStrokes.Add(new Rect(start,from,0,Math.Max(0,last-from)));
            _treeStrokes.Add(new Rect(start,first,child-start,0));
            if(second>=0)_treeStrokes.Add(new Rect(start,second,child-start,0));
        }

        if(!measureDefault&&StartupCompatibility.HasDiagnostics)
        {
            V("compatibility-group",Padding,y,ContentWidth,GroupHeight);
            y=LayoutCompatibility(y+GroupHeight+GroupAfter,H,s=>W(s,SettingsTextRole.Child))+sectionGap;
        }
        Section("sort",SortSection,SortWhy);
        float cardsY=y,cardW=(available-F6ModeGap)/2,keepX=left+cardW+F6ModeGap;
        float smartX=left+F6ModePadX+F6MarkerGutter,keepLabelX=keepX+F6ModePadX+F6MarkerGutter;
        float cardText=cardW-2*F6ModePadX-F6MarkerGutter, linkW=Math.Min(cardText,W(SelectItems)+F6TextSlack);
        float hintW=W(PreserveHint)+F6TextSlack;
        bool pickInline=hintW+F6InlineGap+linkW<=cardText;
        float nameY=cardsY+F6ModePadY,hintY=nameY+F6ModeNameRow;
        _helpRows["smart-help"]=WrapHelp(SmartHint,cardText);
        _helpRows["keep-help"]=pickInline?new[]{PreserveHint}:WrapHelp(PreserveHint,cardText);
        float smartHelp=_helpLineHeight*_helpRows["smart-help"].Length,keepHelp=_helpLineHeight*_helpRows["keep-help"].Length;
        float cardsH=Math.Max(F6ModeMinHeight,F6ModePadY*2+F6ModeNameRow+
            Math.Max(smartHelp,keepHelp+(pickInline?0:_helpLineHeight)));
        A(SettingsAction.ModeSmart,left,cardsY,cardW,cardsH);
        A(SettingsAction.ModePreserve,keepX,cardsY,cardW,cardsH);
        A(SettingsAction.FixedRulesLink,pickInline?keepLabelX+hintW+F6InlineGap:keepLabelX,pickInline?hintY:hintY+keepHelp,linkW,_helpLineHeight);
        V("smart-name",smartX,nameY,cardText,F6ModeNameRow);
        V("keep-name",keepLabelX,nameY,cardText,F6ModeNameRow);
        V("smart-help",smartX,hintY,cardText,smartHelp);
        V("keep-help",keepLabelX,hintY,pickInline?hintW:cardText,keepHelp);
        y+=cardsH+F6ModeBelow;

        Option(SettingsAction.DefaultOrientation);

        float KeyWidth(SettingsHotkey key,SettingsBinding binding)=>Math.Max(F6KeyMin,W(keys?.Capture==binding?T("按键…","Press key…"):Display(key))+2*F6KeyPad);
        float changeW=W(T("修改","Change"))+F6TextSlack,clearW=W(T("清除","Clear"))+F6TextSlack,resetW=W(T("重置","Reset"))+F6TextSlack;
        float Key(string name,SettingsHotkey key,SettingsBinding binding,float x,float row,float h)
        {
            float w=KeyWidth(key,binding);
            V(name+"-key",x,row+(h-F6KeyHeight)/2,w,F6KeyHeight);
            return x+w+F6Gap;
        }
        float KeyActions(SettingsBinding binding,float x,float row,float h,SettingsAction modify,SettingsAction other,bool alwaysOther=false)
        {
            A(modify,x,row,changeW,h);
            x+=changeW+F6Gap;
            if(alwaysOther||keys?.Capture==binding)
            {
                float w=alwaysOther?resetW:clearW;
                A(other,x,row,w,h);
                x+=w+F6Gap;
            }
            return x;
        }
        float arrangeWidth=W(ArrangeCaption,SettingsTextRole.Parent)+F6TextSlack,arrangeY=y;
        A(SettingsAction.BatchEnabled,left,y,F6MarkerGutter+arrangeWidth);
        V("arrange-label",left+F6MarkerGutter,y,arrangeWidth);
        float afterKey=Key("arrange",keys?.Arrange??SettingsHotkey.None,SettingsBinding.Arrange,left+F6MarkerGutter+arrangeWidth+F6InlineGap,y,rowHeight);
        y+=rowHeight;
        if(!measureDefault&&SettingsRuntime.ArrangeHotkeyEnabled)
        {
            float scopeX=KeyActions(SettingsBinding.Arrange,afterKey,arrangeY,rowHeight,SettingsAction.ArrangeModify,SettingsAction.ArrangeClear);
            float scopeWidth=W(ScopeCaption)+F6TextSlack,scopeMouse=F6MarkerGutter+W(MainCaption(SettingsAction.ScopeMouse),SettingsTextRole.Child)+F6TextSlack,
                scopeAll=F6MarkerGutter+W(MainCaption(SettingsAction.ScopeAll),SettingsTextRole.Child)+F6TextSlack;
            float scopeStart=scopeX+F6InlineGap,scopeY=arrangeY;
            if(scopeStart+scopeWidth+scopeMouse+scopeAll+2*F6Gap>right){scopeStart=child;scopeY=y;y+=childHeight;}
            V("scope-label",scopeStart,scopeY,scopeWidth,childHeight);
            A(SettingsAction.ScopeMouse,scopeStart+scopeWidth+F6Gap,scopeY,scopeMouse,childHeight);
            A(SettingsAction.ScopeAll,scopeStart+scopeWidth+scopeMouse+2*F6Gap,scopeY,scopeAll,childHeight);
            Help("scope-hint",R("鼠标所在容器只整理指针下的一页；所有打开的会逐个整理可整理的窗口。",
                "Under cursor: just that page. All open: each open container that can be sorted.",
                "Под курсором — одна вкладка. Все открытые — каждое окно, где доступна сортировка."),
                right,scopeY,childHeight,child);
            float undoy=y,undoW=W(UndoCaption,SettingsTextRole.Child)+F6TextSlack;
            V("undo-label",child,y,undoW,childHeight);
            float undoX=Key("undo",keys?.Undo??SettingsHotkey.None,SettingsBinding.Undo,child+undoW+F6Gap,y,childHeight);
            undoX=KeyActions(SettingsBinding.Undo,undoX,y,childHeight,SettingsAction.UndoModify,SettingsAction.UndoClear);
            y+=childHeight;
            Help("undo-hint",UndoHint,undoX,undoy,childHeight,child);
            if(scopeY==arrangeY)
                Branch(arrangeY+rowHeight,undoy+childHeight/2);
            else Branch(arrangeY+rowHeight,scopeY+childHeight/2,undoy+childHeight/2);
        }
        V("menu-heading",left,y,available,childHeight);
        y+=childHeight;
        float menu=Option(SettingsAction.PreserveEnabled,true);
        float top=Option(SettingsAction.MenuTop,true);
        Branch(menu-childHeight,menu,top);

        y+=sectionGap;
        Section("insert",InsertSection,InsertWhy);
        float pathTop=y,pathEnd=right-F6PathPad,pathLeft=left+F6PathPad;
        string[] openSteps={PathRoom,PathArrange},iconSteps={PathRoute,PathRoom,PathArrange};
        float StepWidth(string text)=>W(text)+F6TextSlack+2*F6PathChipPad;
        float wideLane=iconSteps.Sum(StepWidth)+(iconSteps.Length-1)*F6ArrowWidth;
        float leftLabel=Math.Min(Math.Max(W(PathOpen),W(PathIcon))+F6TextSlack,
            Math.Max(F6PathMinimumLabel,pathEnd-pathLeft-wideLane-F6Gap));
        float pathStart=pathLeft+leftLabel+F6Gap;
        y+=F6PathPadY;
        void PathRow(string id,string caption,string[] texts)
        {
            string label=id+"-label";
            var lines=WrapHelp(caption,leftLabel);
            _helpRows[label]=lines;
            float height=Math.Max(F6PathRow,lines.Length*_helpLineHeight);
            V(label,pathLeft,y,leftLabel,height);
            float at=pathStart;
            float labels=texts.Sum(t=>W(t)+F6TextSlack);
            float reserved=texts.Length*2*F6PathChipPad+(texts.Length-1)*F6ArrowWidth;
            float ratio=Math.Min(1,(pathEnd-at-reserved)/labels);
            for(int i=0;i<texts.Length;i++)
            {
                if(i>0){V(id+"-arrow"+i,at,y,F6ArrowWidth,height);at+=F6ArrowWidth;}
                float w=(W(texts[i])+F6TextSlack)*ratio+2*F6PathChipPad;
                V(id+"-step"+i,at,y+(height-F6PathChipHeight)/2,w,F6PathChipHeight);
                at+=w;
            }
            y+=height;
        }
        PathRow("path-open",PathOpen,openSteps);
        y+=laneGap;
        PathRow("path-icon",PathIcon,iconSteps);
        y+=F6PathPadY;
        V("paths",left,pathTop,available,y-pathTop);
        y+=F6PathBelow;

        float parent=Option(SettingsAction.AutoInsert);
        if(!measureDefault&&SettingsRuntime.AutoInsert)Branch(parent+rowHeight/2,Option(SettingsAction.AutoInsertHidden,true));

        parent=Option(SettingsAction.ContentRouting);
        if(!measureDefault&&SettingsRuntime.RouteByContents)
        {
            float names=Option(SettingsAction.ReferenceTabNames,true);
            float experimental=Option(SettingsAction.BatchPageRoom,true,true);
            Branch(parent+rowHeight/2,names,experimental);
        }

        parent=Option(SettingsAction.AfterInsert);
        if(!measureDefault&&SettingsRuntime.ArrangeAfterInsert)
        {
            float row=y, edit=W(ScopeEditCaption(scopesExpanded))+F6TextSlack;
            float summarySpace=right-child-edit-F6InlineGap;
            _scopeSummary=ScopeSummary(summarySpace,t=>W(t)+F6TextSlack);
            float summaryWidth=Math.Min(summarySpace,W(_scopeSummary)+F6TextSlack);
            V("ScopeSummary",child,y,summaryWidth,childHeight);
            A(SettingsAction.AfterScopeToggle,child+summaryWidth+F6InlineGap,y,edit,childHeight);
            y+=childHeight;
            if(scopesExpanded)y=LayoutAfterScopes(y,child,right,s=>W(s));
            float wait=Option(SettingsAction.AfterInsertWait,true);
            Branch(parent+rowHeight/2,row+childHeight/2,wait);
        }
        Option(SettingsAction.FixedPlacement);

        y+=sectionGap;
        Section("window",WindowSection,ReplayNoticeCaption,SettingsAction.ReplayReleaseNotice);
        float openW=W(OpenCaption,SettingsTextRole.Parent)+F6TextSlack;
        V("open-label",left,y,openW);
        float openX=Key("open",keys?.Open??SettingsHotkey.DefaultOpen,SettingsBinding.Open,left+openW+F6Gap,y,rowHeight);
        KeyActions(SettingsBinding.Open,openX,y,rowHeight,SettingsAction.OpenModify,SettingsAction.OpenDefault,true);
        y+=rowHeight;

        float promptW=W(PromptCaption)+F6TextSlack;
        float total=promptW+F6Gap;
        foreach(var a in PromptActions)total+=F6PromptGutter+W(MainCaption(a),SettingsTextRole.Parent)+F6TextSlack+F6PromptGap;
        float ratio=Math.Min(1,available/total),promptX=left;
        V("prompt-label",promptX,y,promptW*ratio);
        promptX+=promptW*ratio+F6Gap;
        foreach(var a in PromptActions)
        {
            float w=F6PromptGutter+(W(MainCaption(a),SettingsTextRole.Parent)+F6TextSlack)*ratio;
            A(a,promptX,y,w);
            promptX+=w+F6PromptGap*ratio;
        }
        y+=rowHeight+F6FooterGap;
        V("footer-line",left,y,available,0);
        y+=F6FooterInsetTop;
        float restore=W(T("恢复默认","Reset All"))+F6TextSlack;
        A(SettingsAction.Defaults,left,y,restore,F6CloseHeight);
        V("saved",left+restore+F6InlineGap,y,available-restore-F6CloseWidth-2*F6InlineGap,F6CloseHeight);
        A(SettingsAction.Close,right-F6CloseWidth,y,F6CloseWidth,F6CloseHeight);
        _height=y+F6CloseHeight+F6Bottom;
    }

    private static readonly SettingsAction[] PromptActions={SettingsAction.Notifications,SettingsAction.AutoInsertStatus,SettingsAction.ReleaseNotices};

    private void MeasureLayout()
    {
        float scale=MainScale;
        float lineHeight=_heading!.CalcSize(new GUIContent("Mg")).y/scale;
        bool compact=false;
        if(Screen.height<F6ReferenceHeight&&scale==F6MinScale)
        {
            var key=(Chinese,GameLanguage.Russian,lineHeight);
            if(_defaultSpacingKey!=key)
            {
                // Measure the same layout with default keys and all default-off
                // subtrees hidden. Never toggle or persist the player's settings.
                BuildMainLayout(null,TextWidth,measuredHelpLine:lineHeight,measureDefault:true);
                _standardDefaultHeight=LayoutHeight;
                _defaultSpacingKey=key;
            }
            compact=_standardDefaultHeight>Screen.height-2*ScreenMargin;
        }
        BuildMainLayout((text,width)=>UiLines(text,width).Count*DescriptionLine,TextWidth,Model,_scopesExpanded,lineHeight,compact);
        _mainScroll=ClampMainScroll(_mainScroll);
        if(_panelTop==null||_panelWidth!=Screen.width||_panelHeight!=Screen.height||_panelScale!=scale)
        {_panelTop=Panel().y;_panelWidth=Screen.width;_panelHeight=Screen.height;_panelScale=scale;}
    }

    private static float ClampMainScroll(float scroll)=>Math.Max(0,Math.Min(scroll,Math.Max(0,LayoutHeight-Panel().height/MainScale)));

    private List<string> UiLines(string text,float width)
        =>SplitVisualLines(text,width,t=>_hint!.CalcSize(new GUIContent(t)).x/TextScale,Chinese);
    internal static List<string> SplitVisualLines(string text,float width,Func<string,float> measure,bool useCharacters)
    {
        var tokens=useCharacters?text.Select(c=>c.ToString()).ToList():System.Text.RegularExpressions.Regex.Matches(text,@"\S+\s*").Cast<System.Text.RegularExpressions.Match>().Select(m=>m.Value).ToList();
        const string closing="，。；：！？、）】》”’.,;:!?)]}»";
        for(int i=tokens.Count-1;i>0;i--)if(tokens[i].Length>0&&closing.Contains(tokens[i][0])){tokens[i-1]+=tokens[i];tokens.RemoveAt(i);}
        var lines=new List<string>();string line="";
        foreach(string token in tokens)
        {if(line.Length>0&&measure(line+token)>width){lines.Add(line.TrimEnd());line=token.TrimStart();}else line+=token;}
        if(line.Length>0)lines.Add(line.TrimEnd());return lines;
    }
    private void Hint(string name,string text)
    {var r=_view[name];int i=0;foreach(string line in UiLines(text,r.width))Label(Local(r.x,r.y+i++*DescriptionLine,r.width,DescriptionLine),line,Muted,_heading);}
    private void FitLabel(Rect r,string text,Color color,GUIStyle style)
    {int size=style.fontSize;while(style.fontSize>MinimumFontSize&&style.CalcSize(new GUIContent(text)).x>r.width)style.fontSize--;Label(r,text,color,style);style.fontSize=size;}
    private Rect ViewRect(string name)
    {var r=_view[name];return Local(r.x,r.y,r.width,r.height);}
    private void ViewLabel(string name,string text,Color color,GUIStyle? style=null)
    =>FitLabel(ViewRect(name),text,color,style??_label!);
    private void DrawHelp(string name,Color color)
    {
        var logical=_view[name];
        var lines=_helpRows[name];
        if(lines.Length==1){Label(ViewRect(name),lines[0],color,_heading);return;}
        for(int i=0;i<lines.Length;i++)
            Label(Local(logical.x,logical.y+i*_helpLineHeight,logical.width,_helpLineHeight),lines[i],color,_heading);
    }
    private void MainLink(SettingsAction action,string text,bool muted=false)
    {
        if(!_mainBounds.ContainsKey(action))return;
        DrawF6Link(Bounds(action),text,muted);
    }

    private void RefreshMainTitleFace(string caption)
    {
        var loader=FontLoader.Instance;
        if(ReferenceEquals(loader,_titleLoader)&&caption==_fontCaption)return;
        _titleLoader=loader;
        _fontCaption=caption;
        // PixelWindow titles use TreeNodeRender's locale-specific Noto Sans
        // TMP asset. Only borrow an already loaded Unity font from that asset.
        // Static atlases may have no source font; no loading or locale calls.
        Font? inherited=GUI.skin.label.font;
        try
        {
            var asset=loader==null?null:Chinese?loader.simplifiedChineseFont:loader.notoSans;
            var font=asset==null?null:asset.sourceFontFile;
            string? face=asset==null?null:asset.faceInfo.styleName?.Trim();
            bool regular=face!=null&&(face.Equals("Regular",StringComparison.OrdinalIgnoreCase)||
                face.Equals("Normal",StringComparison.OrdinalIgnoreCase)||face.Equals("Roman",StringComparison.OrdinalIgnoreCase));
            _mainTitle!.font=font!=null&&regular&&font.name.IndexOf("Bold",StringComparison.OrdinalIgnoreCase)<0&&
                caption.All(c=>font.HasCharacter(c))?font:inherited;
        }
        catch { _mainTitle!.font=inherited; }
    }
    private void DrawMainHeader()
    {
        string title=WindowCaption,version="v"+(_displayVersion??=SortErrorRecord.BuildVersion);
        RefreshMainTitleFace(title);
        var p=Panel();var close=Bounds(SettingsAction.TopClose);float scale=MainScale;
        float x=p.x+F6HeaderLeft*scale,h=F6TitleHeight*scale,w=_heading!.CalcSize(new GUIContent(version)).x+F6TextSlack*scale;
        float titleWidth=Math.Min(_mainTitle!.CalcSize(new GUIContent(title)).x+F6TextSlack*scale,close.x-x-w-F6InlineGap*2*scale);
        FitLabel(new Rect(x,p.y,titleWidth,h),title,F6Ink,_mainTitle!);
        FitLabel(new Rect(x+titleWidth+F6InlineGap*scale,p.y,w,h),version,F6VersionInk,_heading!);
        Fill(close,Hovered(close)?F6Path:F6Bg);
        DrawMainCross(close,Hovered(close)?F6Bright:F6Link);
    }
    private void DrawSection(string id,string text,string? why)
    {
        var tab=ViewRect(id+"-tab");
        CutFill(tab,F6Teal,F6RibbonCut*MainScale,false);
        FitLabel(Inset(tab,F6RibbonInset*MainScale,0),text,F6Ink,_mainSection!);
        var line=ViewRect(id+"-rule");
        Fill(new Rect(line.x,line.y+line.height/2,line.width,F6LinePixels(MainScale)),F6Rule);
        if(why!=null)ViewLabel(id+"-why",why,F6Muted,_heading);
    }
    private void DrawPaths()
    {
        FrameF6(ViewRect("paths"),F6Rule,F6Path);
        void One(string id,(string Text,bool On)[] steps)
        {
            DrawHelp(id+"-label",F6CaptionMuted);
            for(int i=0;i<steps.Length;i++)
            {
                if(i>0)ViewLabel(id+"-arrow"+i,"→",F6Teal,_auxCenter);
                var step=ViewRect(id+"-step"+i);
                var (text,on)=steps[i];
                FrameF6(step,on?F6Teal:F6Rule,on?F6ModeSelect:F6Path);
                FitLabel(Inset(step,F6PathChipPad*MainScale,0),text,on?F6Bright:F6Inactive,_auxCenter!);
            }
        }
        One("path-open",new[]{(PathRoom,SettingsRuntime.AutoInsert),(PathArrange,SettingsRuntime.ArrangeAfterInsert)});
        One("path-icon",new[]{(PathRoute,SettingsRuntime.RouteByContents),(PathRoom,SettingsRuntime.AutoInsert&&SettingsRuntime.IncludeHiddenPages),(PathArrange,SettingsRuntime.ArrangeAfterInsert)});
    }
    private void SmallKey(string name,SettingsHotkey key,SettingsBinding binding)
    {
        var r=ViewRect(name+"-key");bool capture=Model.Capture==binding;
        FrameF6(r,capture?F6Bright:F6Teal,F6KeyBg);
        FitLabel(Inset(r,F6KeyPad*MainScale,0),capture?T("按键…","Press key…"):Display(key),capture?F6Bright:F6Text,_auxCenter!);
    }
    private void DrawModeCard(SettingsAction action,bool selected)
    {
        var r=Bounds(action);
        float s=MainScale;
        var edge=selected||Hovered(r)?F6Teal:F6Rule;
        if(selected){Fill(r,edge);Fill(Inset(r,F6SelectedStroke*s,F6SelectedStroke*s),F6ModeSelect);}
        else FrameF6(r,edge,F6Bg);
        DrawF6Mark(new Rect(r.x+F6ModePadX*s,r.y+(F6ModePadY+(F6ModeNameRow-F6Marker)/2)*s,F6Marker*s,F6Marker*s),selected,true,true,Hovered(r));
        bool preserve=action==SettingsAction.ModePreserve;
        ViewLabel(preserve?"keep-name":"smart-name",preserve?ModeName:SmartCaption,F6Text);
        DrawHelp(preserve?"keep-help":"smart-help",selected?F6SelectedHint:F6Muted);
        if(preserve)MainLink(SettingsAction.FixedRulesLink,SelectItems);
    }
    private void DrawMainOption(SettingsAction action,bool selected,bool nested=false)
    {
        if(!_mainBounds.ContainsKey(action))return;
        DrawF6Check(action,selected);
        var active=ActionEnabled(action);
        ViewLabel(action+"-caption",MainCaption(action),active?F6Text:F6Inactive,nested?_child:_label);
        DrawHelp(action+"-hint",active?F6Muted:F6Inactive);
        if(action==SettingsAction.BatchPageRoom)
        {
            var badge=ViewRect("experiment");
            FrameF6(badge,F6Amber,F6Bg);
            FitLabel(Inset(badge,BadgePadding*MainScale,0),ExperimentalCaption,F6Amber,_experiment!);
        }
    }
    private void DrawF6Check(SettingsAction action,bool selected,bool radio=false)
    {
        var r=Bounds(action);bool on=ActionEnabled(action);
        float size=F6Marker*MainScale;
        DrawF6Mark(new Rect(r.x,r.y+(r.height-size)/2,size,size),selected,on,radio,on&&Hovered(r));
    }
    private void DrawCompactOption(SettingsAction action,bool selected,bool radio=false)
    {
        var r=Bounds(action);bool active=ActionEnabled(action);
        DrawF6Check(action,selected,radio);
        float gutter=(radio?F6MarkerGutter:F6PromptGutter)*MainScale;
        FitLabel(new Rect(r.x+gutter,r.y,r.width-gutter,r.height),MainCaption(action),active?F6Text:F6Inactive,radio?_child!:_label!);
    }
    private void DrawMainPage()
    {
        DrawCompatibility();
        foreach(var stroke in _treeStrokes)DrawTreeStroke(Local(stroke.x,stroke.y,stroke.width,stroke.height));

        DrawSection("sort",SortSection,SortWhy);
        DrawModeCard(SettingsAction.ModeSmart,!SettingsRuntime.ShortcutPreserve);
        DrawModeCard(SettingsAction.ModePreserve,SettingsRuntime.ShortcutPreserve);
        DrawMainOption(SettingsAction.DefaultOrientation,SettingsRuntime.DefaultOrientation);
        DrawF6Check(SettingsAction.BatchEnabled,SettingsRuntime.ArrangeHotkeyEnabled);
        ViewLabel("arrange-label",ArrangeCaption,F6Text);
        SmallKey("arrange",Model.Arrange,SettingsBinding.Arrange);
        if(SettingsRuntime.ArrangeHotkeyEnabled)
        {
            MainLink(SettingsAction.ArrangeModify,T("修改","Change"));
            MainLink(SettingsAction.ArrangeClear,T("清除","Clear"));
            ViewLabel("scope-label",ScopeCaption,F6Muted,_heading);
            bool mouse=SettingsRuntime.ShortcutScope==ArrangeShortcutScope.UnderMouse;
            DrawCompactOption(SettingsAction.ScopeMouse,mouse,true);
            DrawCompactOption(SettingsAction.ScopeAll,!mouse,true);
            ViewLabel("undo-label",UndoCaption,F6Text,_child);
            SmallKey("undo",Model.Undo,SettingsBinding.Undo);
            MainLink(SettingsAction.UndoModify,T("修改","Change"));
            MainLink(SettingsAction.UndoClear,T("清除","Clear"));
            DrawHelp("scope-hint",F6Muted);
            DrawHelp("undo-hint",F6Muted);
        }
        ViewLabel("menu-heading",MenuCaption,F6Text,_child);
        DrawMainOption(SettingsAction.PreserveEnabled,SettingsRuntime.PreserveMenuEnabled,true);
        DrawMainOption(SettingsAction.MenuTop,SettingsRuntime.MenuOnTop,true);

        DrawSection("insert",InsertSection,InsertWhy);
        DrawPaths();
        DrawMainOption(SettingsAction.AutoInsert,SettingsRuntime.AutoInsert);
        DrawMainOption(SettingsAction.AutoInsertHidden,SettingsRuntime.IncludeHiddenPages,true);
        DrawMainOption(SettingsAction.ContentRouting,SettingsRuntime.RouteByContents);
        DrawMainOption(SettingsAction.ReferenceTabNames,SettingsRuntime.ReferenceTabNames,true);
        DrawMainOption(SettingsAction.BatchPageRoom,SettingsRuntime.BatchPageRoom,true);
        DrawMainOption(SettingsAction.AfterInsert,SettingsRuntime.ArrangeAfterInsert);
        if(SettingsRuntime.ArrangeAfterInsert)
        {
            DrawAfterScopes();
            DrawMainOption(SettingsAction.AfterInsertWait,PostInsertScopes.WaitForClose,true);
        }
        DrawMainOption(SettingsAction.FixedPlacement,SettingsRuntime.FixedPlacement);

        DrawSection("window",WindowSection,null);
        MainLink(SettingsAction.ReplayReleaseNotice,ReplayNoticeCaption);
        ViewLabel("open-label",OpenCaption,F6Text);
        SmallKey("open",Model.Open,SettingsBinding.Open);
        MainLink(SettingsAction.OpenModify,T("修改","Change"));
        MainLink(SettingsAction.OpenDefault,T("重置","Reset"));

        ViewLabel("prompt-label",PromptCaption,F6Muted,_heading);
        DrawCompactOption(SettingsAction.Notifications,SettingsRuntime.ShowArrangeNotifications);
        DrawCompactOption(SettingsAction.AutoInsertStatus,SettingsRuntime.ShowSmartInsertStatus);
        DrawCompactOption(SettingsAction.ReleaseNotices,SettingsRuntime.ShowReleaseNotices);

        var rule=ViewRect("footer-line");
        Fill(new Rect(rule.x,rule.y,rule.width,F6LinePixels(MainScale)),F6Rule);
        MainLink(SettingsAction.Defaults,T("恢复默认","Reset All"),true);
        string status=FooterStatus,autoSave=T("修改后自动保存","Changes are saved automatically");
        string saved=status.Length>0&&status!=autoSave?status:Model.Capture!=SettingsBinding.None?
            T("请按键… Esc 取消","Press key… Esc cancels"):autoSave;
        ViewLabel("saved",saved,F6Muted,_heading);
        DrawMainClose(Bounds(SettingsAction.Close),T("关闭","Close"));
    }
}
