using UnityEngine;
using static SmartInventoryArrange.SettingsVisualStyle;

namespace SmartInventoryArrange;

internal sealed partial class UnifiedSettingsGui
{
    private static readonly Dictionary<SettingsAction,Rect> _mainBounds=new();
    private static readonly Dictionary<string,Rect> _view=new();
    private static float? _panelTop;
    private static int _panelWidth=-1,_panelHeight=-1;
    private static float _height=RuleMaxHeight;
    internal static float LayoutHeight=>_height;
    private static float ExpandedLayoutHeight=>LayoutHeight;
    private static string? _displayVersion;
    private SettingsAction _jumpHighlight;

    private static string ModeName=>R("保留原位排列","Keep-in-Place Arrange","Сортировка с сохранением мест");
    private static string SelectItems=>R("选择保留原位的物品 ›","Choose items to keep in place ›","Выбрать оставляемые предметы ›");
    private static string SmartName=>T("智能排列","Smart Arrange");
    private static string SmartHint=>R("所有物品重新排列。","All items are rearranged.","Все предметы перестраиваются.");
    private static string PreserveDescription=>FixedRules.Customized
        ?R("指定物品留在原位（已自定义），其余绕开整理。","Chosen items stay put (customized); the rest are arranged around them.","Остальные сортируются вокруг оставленных (свой набор).")
        :R("指定物品留在原位（默认是储藏、机器、电池），其余绕开整理。","The rest are arranged around kept items (storage, machines and batteries by default).","Вокруг оставленных (по умолчанию: хранилища, машины и батареи).");
    private static string OpenCaption=>R("打开本窗口","Open this window","Открыть окно");
    private static string ArrangeCaption=>R("整理","Arrange","Сортировка");
    private static string UndoCaption=>R("撤销","Undo","Отмена");
    private static string ScopeCaption=>R("范围","Scope","Область");
    private static string PromptCaption=>R("显示提示：","Show prompts:","Показывать:");
    private static string ReplayNoticeCaption=>R("查看最近一次更新说明","View latest update notes","Последние изменения");
    private static string ExperimentalCaption=>R("实验","Experimental","Эксперимент");

    // These are F6 presentation strings. The registered configuration labels and hints stay unchanged.
    private static string MainCaption(SettingsAction action)=>action switch
    {
        SettingsAction.DefaultOrientation=>R("物品不旋转，保持原版方向","Do not rotate items; keep vanilla orientation","Не вращать предметы: исходная ориентация"),
        SettingsAction.AutoInsert=>T("拖入放不下时自动腾位","Make room if dropped items don't fit"),
        SettingsAction.AutoInsertHidden=>SettingsRuntime.HiddenInsertCaption,
        SettingsAction.ContentRouting=>SettingsRuntime.ContentRoutingCaption,
        SettingsAction.ReferenceTabNames=>SettingsRuntime.ReferenceTabNamesCaption,
        SettingsAction.BatchPageRoom=>R("跨页归类","Sort across tabs","Распределение между вкладками"),
        SettingsAction.AfterInsert=>T("放入后自动整理","Arrange after putting items in"),
        SettingsAction.FixedPlacement=>T("按住 Alt 强制放置","Hold Alt to force placement"),
        SettingsAction.BatchEnabled=>T("启用整理快捷键","Enable arrange hotkey"),
        SettingsAction.ScopeMouse=>T("鼠标所在容器","Container under cursor"),
        SettingsAction.ScopeAll=>T("所有打开的容器","All open containers"),
        SettingsAction.PreserveEnabled=>R("显示\"保留原位排列\"","Show “Keep-in-Place Arrange”","Показывать «Сортировка с сохранением мест»"),
        SettingsAction.MenuTop=>R("模组功能置顶","Mod options at top","Пункты мода в начале меню"),
        SettingsAction.Notifications=>R("整理时","Arranging","Сортировка"),
        SettingsAction.AutoInsertStatus=>R("自动腾位时","Making room","При тесноте"),
        SettingsAction.ReleaseNotices=>R("有新功能时","New features","О новом"),
        _=>"",
    };

    private static string MainHint(SettingsAction action)=>action switch
    {
        SettingsAction.DefaultOrientation=>R("关闭时会把物品竖放来省空间，枪械除外。","When off, items stand upright to save space, except firearms.","Выкл.: вертикально для экономии места; кроме огнестрельного оружия."),
        SettingsAction.AutoInsert=>R("拖到打开容器任意处，放不下就重排腾位；可撤销。","Drop anywhere in an open container; it rearranges items if needed. Undoable.","В любую точку открытого контейнера; если тесно, вещи сдвинутся. Отмена."),
        SettingsAction.AutoInsertHidden=>R("拖到容器图标或其他标签上放不下时，也会腾位。","Also makes room on container icons or other tabs.","Освобождает место и при переносе на значок контейнера или другую вкладку."),
        SettingsAction.ContentRouting=>R("优先同种页，其次品类相近页；都不合适时按原版规则。","Prefers the same item, then similar categories; otherwise follows the game's rules.","Сначала тот же предмет, затем близкие категории, иначе — по правилам игры."),
        SettingsAction.ReferenceTabNames=>R("例如命名为“食物”的页会优先放食物。","For example, food goes to a tab named “Food” first.","Например, еда пойдёт в первую очередь на вкладку «Еда»."),
        SettingsAction.BatchPageRoom=>R("同类页腾位、挪动错放物品并合并同种堆叠；最多挪 3 件，可撤销。","Makes room on matching tabs, moves up to 3 stray items & merges stacks. Undo.","На нужных вкладках: сдвиг, до 3 переносов и слияние стопок. Можно отменить."),
        SettingsAction.AfterInsert=>R("只整理放入的地方，不跨页；关着的容器也有效。","Sorts where items land without crossing tabs, even in closed containers.","Без переноса между вкладками, даже если контейнер закрыт."),
        SettingsAction.FixedPlacement=>R("按住 Alt 松手，按指定位置放置，挡路的物品自动让开。","Release with Alt held to use the chosen spot and move blocking items aside.","Отпустите с Alt: предмет встанет на место, мешающие вещи сдвинутся."),
        _=>"",
    };

    private static string FlowStatus(bool on)=>on?R("开","On","вкл"):R("关","Off","выкл");
    private static bool FlowOn(SettingsAction action)=>action switch
    {
        SettingsAction.FlowRoute=>SettingsRuntime.RouteByContents,
        SettingsAction.FlowRoom=>SettingsRuntime.AutoInsert,
        SettingsAction.FlowArrange=>SettingsRuntime.ArrangeAfterInsert,
        _=>true,
    };
    private static SettingsAction FlowTarget(SettingsAction action)=>action switch
    {
        SettingsAction.FlowRoute=>SettingsAction.ContentRouting,
        SettingsAction.FlowRoom=>SettingsAction.AutoInsert,
        SettingsAction.FlowArrange=>SettingsAction.AfterInsert,
        _=>SettingsAction.None,
    };
    private static bool FlowAvailable(SettingsAction action)=>action switch
    {
        SettingsAction.FlowRoute=>SettingsRuntime.ContentRoutingAvailable,
        SettingsAction.FlowRoom=>StartupCompatibility.Available(CompatFeature.MakeRoom),
        SettingsAction.FlowArrange=>StartupCompatibility.Available(CompatFeature.AfterInsert),
        _=>false,
    };
    private static readonly SettingsAction[] FlowActions={SettingsAction.FlowRoute,SettingsAction.FlowRoom,SettingsAction.FlowArrange};
    private static string FlowLabel(SettingsAction action)
    {
        string caption=action switch
    {
        SettingsAction.FlowRoute=>R("选页","Choose tab","Выбор вкладки"),
        SettingsAction.FlowRoom=>R("放不下就腾位","Make room if needed","Освободить место"),
        SettingsAction.FlowArrange=>R("放入后整理","Arrange after drop","Сортировка"),
        _=>R("拖入","Drop","Перенос"),
        };
        string status=FlowStatus(FlowOn(action));
        return caption+R("（"+status+"）"," ("+status+")",": "+status);
    }

    private static void BuildMainLayout(Func<string,float,float>? measure,Func<string,SettingsTextRole,float>? width=null,SettingsHotkeys? keys=null,bool scopesExpanded=false)
    {
        _mainBounds.Clear();
        _view.Clear();
        _afterScopeBounds.Clear();
        float W(string text,SettingsTextRole role=SettingsTextRole.Auxiliary)=>width?.Invoke(text,role)??text.Sum(c=>c>='\u2E80'?FontSize(role,1,Chinese):FontSize(role,1,Chinese)*.55f);
        float H(string text,float w)=>measure?.Invoke(text,w)??Math.Max(DescriptionLine,(float)Math.Ceiling(W(text)/Math.Max(1,w))*DescriptionLine);
        void A(SettingsAction a,float x,float y,float w,float h=RowHeight)=>_mainBounds[a]=new(x,y,w,h);
        void V(string name,float x,float y,float w,float h=RowHeight)=>_view[name]=new(x,y,w,h);
        const float left=Padding+MainCardInset,right=Right-MainCardInset,available=right-left,childX=left+MarkerGutter;
        float y=TopPadding+TitleHeight;

        if(StartupCompatibility.HasDiagnostics)
        {
            y+=FirstGroupGap;
            V("compatibility-group",Padding,y,ContentWidth,GroupHeight);
            y=LayoutCompatibility(y+GroupHeight+GroupAfter,H,s=>W(s,SettingsTextRole.Child));
        }
        float Section(string name)
        {
            y+=MainCardGap;
            float start=y;
            y+=MainCardPadY;
            V(name+"-title",left,y,available,MainCardTitleHeight);
            y+=MainCardTitleHeight+MainCardTitleGap;
            return start;
        }
        void EndSection(string name,float start)
        {
            y+=MainCardPadY;
            V(name,Padding,start,ContentWidth,y-start);
        }
        void InlineHint(string key,string hint,float x,float end,float lineY,float fallbackX)
        {
            if(x+W(hint)<=end)
            {
                V(key,x,lineY,end-x);
                return;
            }
            V(key,fallbackX,y,end-fallbackX,MainDescriptionLine);
            y+=MainDescriptionLine;
        }
        void Option(SettingsAction a,bool child=false,bool experimental=false,SettingsTextRole role=SettingsTextRole.Parent)
        {
            float start=child?childX:left, textX=start+MarkerGutter;
            if(child)role=SettingsTextRole.Child;
            A(a,start,y,right-start);
            float badge=experimental?W(ExperimentalCaption,SettingsTextRole.Experiment)+2*BadgePadding:0;
            float label=Math.Min(W(MainCaption(a),role)+MainTextSlack,right-textX-(experimental?badge+InlineGap:0));
            V(a+"-caption",textX,y,label);
            float next=textX+label+InlineGap;
            if(experimental)
            {
                V("experiment",next,y+(RowHeight-BadgeHeight)/2,badge,BadgeHeight);
                next+=badge+InlineGap;
            }
            float row=y;
            y+=RowHeight;
            string hint=MainHint(a);
            if(hint.Length>0)InlineHint(a+"-hint",hint,next,right,row,textX);
        }

        float start=Section("sort-card");
        float modeX=left+MainModeInset,textX=modeX+MarkerGutter,modeRight=right-MainModeInset;
        float modeStart=y;
        y+=MainModePadY;
        float smartWidth=Math.Min(modeRight-textX,W(SmartName,SettingsTextRole.Parent)+MainTextSlack);
        V("smart-name",textX,y,smartWidth);
        y+=RowHeight;
        InlineHint("smart-inline",SmartHint,textX+smartWidth+InlineGap,modeRight,y-RowHeight,textX);
        y+=MainModePadY;
        A(SettingsAction.ModeSmart,left,modeStart,available,y-modeStart);
        y+=MainOptionGap;

        modeStart=y;
        y+=MainModePadY;
        float nameWidth=W(ModeName,SettingsTextRole.Parent)+MainTextSlack, buttonWidth=Math.Min(modeRight-textX,W(SelectItems)+2*ButtonPadding);
        bool buttonInline=textX+nameWidth+LinkGap+buttonWidth<=modeRight;
        V("mode-name",textX,y,Math.Min(nameWidth,modeRight-textX));
        y+=RowHeight;
        A(SettingsAction.FixedRulesLink,modeRight-buttonWidth,buttonInline?y-RowHeight:y,buttonWidth,SelectHeight);
        if(!buttonInline)y+=SelectHeight;
        InlineHint("mode-description",PreserveDescription,modeRight,modeRight,y-RowHeight,textX);
        y+=MainModePadY;
        A(SettingsAction.ModePreserve,left,modeStart,available,y-modeStart);
        y+=MainFeatureGap;
        Option(SettingsAction.DefaultOrientation);
        EndSection("sort-card",start);

        start=Section("insert-card");
        float flowX=left, stepSpace=available-FlowArrowWidth*FlowActions.Length;
        float flowText=W(FlowLabel(SettingsAction.None));
        foreach(var flow in FlowActions)flowText+=W(FlowLabel(flow));
        int stepCount=1+FlowActions.Length;
        float pad=Math.Max(FlowTextInset,Math.Min(FlowSpacing,(stepSpace-flowText)/(2*stepCount)));
        float fraction=Math.Min(1,(stepSpace-2*stepCount*pad)/flowText);
        float FlowWidth(SettingsAction a)=>W(FlowLabel(a))*fraction+2*pad;
        V("flow-drop",flowX,y,FlowWidth(SettingsAction.None),FlowHeight);
        flowX+=FlowWidth(SettingsAction.None);
        foreach(var flow in FlowActions)
        {
            V(flow+"-arrow",flowX,y,FlowArrowWidth,FlowHeight);
            flowX+=FlowArrowWidth;
            float size=FlowWidth(flow);
            A(flow,flowX,y,size,FlowHeight);
            flowX+=size;
        }
        y+=FlowHeight+MainFeatureGap;
        Option(SettingsAction.AutoInsert);
        if(SettingsRuntime.AutoInsert) {y+=MainChildGap;Option(SettingsAction.AutoInsertHidden,true);}
        y+=MainFeatureGap;
        Option(SettingsAction.ContentRouting);
        if(SettingsRuntime.RouteByContents)
        {
            y+=MainChildGap;Option(SettingsAction.ReferenceTabNames,true);
            y+=MainChildGap;Option(SettingsAction.BatchPageRoom,true,true);
        }
        y+=MainFeatureGap;
        Option(SettingsAction.AfterInsert);
        if(SettingsRuntime.ArrangeAfterInsert)
        {
            y+=MainChildGap;
            A(SettingsAction.AfterScopeToggle,childX,y,right-childX);
            y+=RowHeight;
            if(scopesExpanded)y=LayoutAfterScopes(y,childX,right,s=>W(s));
            y+=MainChildGap;
            A(SettingsAction.AfterInsertWait,childX,y,right-childX);
            y+=RowHeight;
        }
        y+=MainFeatureGap;
        Option(SettingsAction.FixedPlacement);
        EndSection("insert-card",start);

        start=Section("keys-card");
        float KeyWidth(SettingsHotkey key,SettingsBinding binding)=>Math.Max(KeyMinWidth,W(keys?.Capture==binding?T("按键…","Press key…"):Display(key),SettingsTextRole.Child)+KeyPadding*2);
        float changeWidth=W(T("修改","Change")),clearWidth=W(T("清除","Clear")),resetWidth=W(T("重置","Reset"));
        float x=left,labelWidth=W(OpenCaption,SettingsTextRole.Parent);
        V("open-label",x,y,labelWidth);x+=labelWidth+LinkGap;
        float keyWidth=KeyWidth(keys?.Open??SettingsHotkey.DefaultOpen,SettingsBinding.Open);
        V("open-key",x,y,keyWidth,KeyHeight);x+=keyWidth+LinkGap;
        A(SettingsAction.OpenModify,x,y,changeWidth);x+=changeWidth+LinkGap;
        A(SettingsAction.OpenDefault,x,y,resetWidth);y+=RowHeight+MainOptionGap;
        Option(SettingsAction.BatchEnabled);
        if(SettingsRuntime.ArrangeHotkeyEnabled)
        {
            y+=MainChildGap;
            float ShortcutWidth(string caption,SettingsHotkey key,SettingsBinding binding)=>W(caption,SettingsTextRole.Child)+LinkGap+KeyWidth(key,binding)+LinkGap+changeWidth+LinkGap+clearWidth;
            var arrangeKey=keys?.Arrange??SettingsHotkey.None;
            var undoKey=keys?.Undo??SettingsHotkey.None;
            float arrangeWidth=ShortcutWidth(ArrangeCaption,arrangeKey,SettingsBinding.Arrange);
            bool keysInline=arrangeWidth+ShortcutGroupGap+ShortcutWidth(UndoCaption,undoKey,SettingsBinding.Undo)<=right-childX;
            void Shortcut(string name,string caption,SettingsHotkey key,SettingsBinding binding,SettingsAction change,SettingsAction clear,float at)
            {
                float w=W(caption,SettingsTextRole.Child);V(name+"-label",at,y,w);at+=w+LinkGap;
                w=KeyWidth(key,binding);V(name+"-key",at,y,w,KeyHeight);at+=w+LinkGap;
                A(change,at,y,changeWidth);at+=changeWidth+LinkGap;A(clear,at,y,clearWidth);
            }
            Shortcut("arrange",ArrangeCaption,arrangeKey,SettingsBinding.Arrange,SettingsAction.ArrangeModify,SettingsAction.ArrangeClear,childX);
            if(!keysInline)y+=RowHeight+MainOptionGap;
            Shortcut("undo",UndoCaption,undoKey,SettingsBinding.Undo,SettingsAction.UndoModify,SettingsAction.UndoClear,keysInline?childX+arrangeWidth+ShortcutGroupGap:childX);
            y+=RowHeight+MainOptionGap;

            V("scope-label",childX,y,W(ScopeCaption,SettingsTextRole.Child));
            x=childX+W(ScopeCaption,SettingsTextRole.Child)+LinkGap;
            float first=MarkerGutter+W(MainCaption(SettingsAction.ScopeMouse),SettingsTextRole.Child);
            float second=MarkerGutter+W(MainCaption(SettingsAction.ScopeAll),SettingsTextRole.Child);
            bool sameLine=x+first+LinkGap+second<=right;
            A(SettingsAction.ScopeMouse,x,y,first);
            A(SettingsAction.ScopeAll,sameLine?x+first+LinkGap:x,sameLine?y:y+RowHeight+MainOptionGap,second);
            y+=RowHeight+(sameLine?0:RowHeight+MainOptionGap);
        }
        y+=MainMenuGap;
        float menuWidth=MarkerGutter+W(MainCaption(SettingsAction.PreserveEnabled),SettingsTextRole.Parent);
        float topWidth=MarkerGutter+W(MainCaption(SettingsAction.MenuTop),SettingsTextRole.Parent);
        bool menuInline=menuWidth+InlineGap+topWidth<=available;
        A(SettingsAction.PreserveEnabled,left,y,menuInline?menuWidth:available);
        A(SettingsAction.MenuTop,menuInline?left+menuWidth+InlineGap:left,menuInline?y:y+RowHeight+MainOptionGap,menuInline?topWidth:available);
        y+=RowHeight+(menuInline?0:RowHeight+MainOptionGap);
        EndSection("keys-card",start);

        start=Section("prompt-card");
        float promptWidth=W(PromptCaption);
        var prompts=new[]{SettingsAction.Notifications,SettingsAction.AutoInsertStatus,SettingsAction.ReleaseNotices};
        float total=promptWidth+W(ReplayNoticeCaption);
        foreach(var a in prompts)total+=W(MainCaption(a));
        float fixedWidth=MainPromptGap*(prompts.Length+1)+MainPromptMarkerGutter*prompts.Length+MainPromptSeparatorWidth;
        float promptScale=Math.Min(1,(available-fixedWidth)/total);
        x=left;
        V("prompt-label",x,y,promptWidth*promptScale);
        x+=promptWidth*promptScale+MainPromptGap;
        foreach(var a in prompts)
        {
            float w=MainPromptMarkerGutter+W(MainCaption(a))*promptScale;
            A(a,x,y,w);
            x+=w+MainPromptGap;
        }
        V("prompt-separator",x,y,MainPromptSeparatorWidth);
        x+=MainPromptSeparatorWidth;
        A(SettingsAction.ReplayReleaseNotice,x,y,right-x);
        y+=RowHeight;
        EndSection("prompt-card",start);

        y+=MainFooterGap;
        float restoreWidth=W(T("恢复默认","Reset All"));
        A(SettingsAction.Defaults,Padding,y,restoreWidth);
        V("saved",Padding+restoreWidth+LinkGap,y,ContentWidth-restoreWidth-LinkGap-CloseWidth-LinkGap);
        A(SettingsAction.Close,Right-CloseWidth,y,CloseWidth,CloseHeight);
        _height=y+CloseHeight+BottomPadding;
    }

    private void MeasureLayout()
    {
        BuildMainLayout((text,width)=>UiLines(text,width).Count*DescriptionLine,TextWidth,Model,_scopesExpanded);
        _mainScroll=ClampMainScroll(_mainScroll);
        if(_panelTop==null||_panelWidth!=Screen.width||_panelHeight!=Screen.height){_panelTop=Panel().y;_panelWidth=Screen.width;_panelHeight=Screen.height;}
    }

    private static float ClampMainScroll(float scroll)=>Math.Max(0,Math.Min(scroll,Math.Max(0,LayoutHeight-Panel().height/MainScale)));
    private void ScrollToFlowOption(SettingsAction target)
    {
        if(!_mainBounds.TryGetValue(target,out var r))return;
        _mainScroll=ClampMainScroll(r.y-TopPadding);
        _jumpHighlight=target;
    }

    // The compatibility panel and the rule page still wrap their unrestricted paragraphs.
    private List<string> UiLines(string text,float width)
    {
        var tokens=Chinese?text.Select(c=>c.ToString()).ToList():System.Text.RegularExpressions.Regex.Matches(text,@"\S+\s*").Cast<System.Text.RegularExpressions.Match>().Select(m=>m.Value).ToList();
        const string closing="，。；：！？、）】》”’.,;:!?)]}»";
        for(int i=tokens.Count-1;i>0;i--)if(tokens[i].Length>0&&closing.Contains(tokens[i][0])){tokens[i-1]+=tokens[i];tokens.RemoveAt(i);}
        var lines=new List<string>();string line="";
        foreach(string token in tokens)
        {if(line.Length>0&&_hint!.CalcSize(new GUIContent(line+token)).x>width*MainScale){lines.Add(line.TrimEnd());line=token.TrimStart();}else line+=token;}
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
    private void TextLink(SettingsAction action,string text)=>DrawLink(Bounds(action),text,ActionEnabled(action),false,MainScale);

    private void SmallKey(string name,SettingsHotkey key,SettingsBinding binding)
    {
        var r=ViewRect(name);
        bool capture=Model.Capture==binding;
        Frame(r,capture?Accent:Edge,KeyBackground);
        FitLabel(Inset(r,KeyPadding*MainScale,0),capture?T("按键…","Press key…"):Display(key),capture?Accent:TextColor,_button!);
    }
    private void DrawOption(SettingsAction action,bool selected,bool child=false)
    {
        if(!_mainBounds.ContainsKey(action))return;
        var r=Bounds(action);
        bool active=ActionEnabled(action);
        if(action==_jumpHighlight)Frame(r,Accent,TagSelected);
        float size=MarkerSize*MainScale;
        DrawMark(new Rect(r.x,r.y+(r.height-size)/2,size,size),selected,active,false,active&&Hovered(r));
        ViewLabel(action+"-caption",MainCaption(action),active?TextColor:Disabled,child?_child:_label);
        if(_view.ContainsKey(action+"-hint"))ViewLabel(action+"-hint",MainHint(action),active?Muted:Disabled,_heading);
        if(action==SettingsAction.BatchPageRoom)
        {
            var badge=ViewRect("experiment");
            Frame(badge,Gold,Background);
            FitLabel(Inset(badge,BadgePadding*MainScale,0),ExperimentalCaption,Gold,_experiment!);
        }
    }
    private void DrawModeCard(SettingsAction action,bool selected)
    {
        var r=Bounds(action);
        bool hover=Hovered(r);
        Frame(r,selected||hover?Accent:Edge,selected?CardSelected:Background);
        var v=_mainBounds[action];
        DrawMark(Local(v.x+MainModeInset,v.y+MainModePadY+(RowHeight-MarkerSize)/2,MarkerSize,MarkerSize),selected,true,true,hover);
        if(action==SettingsAction.ModeSmart)
        {
            ViewLabel("smart-name",SmartName,TextColor);
            ViewLabel("smart-inline",SmartHint,Muted,_heading);
            return;
        }
        ViewLabel("mode-name",ModeName,TextColor);
        var link=Bounds(SettingsAction.FixedRulesLink);
        Frame(link,Accent,Background);
        DrawLink(Inset(link,ButtonPadding*MainScale,0),SelectItems,true,true,MainScale,Hovered(link));
        ViewLabel("mode-description",PreserveDescription,Muted,_heading);
    }
    private void DrawFlow()
    {
        ViewLabel("flow-drop",FlowLabel(SettingsAction.None),Muted,_auxCenter);
        foreach(var flow in FlowActions)
        {
            ViewLabel(flow+"-arrow","→",Muted,_auxCenter);
            var r=Bounds(flow);
            bool canJump=FlowAvailable(flow),on=FlowOn(flow);
            Frame(r,!canJump?Disabled:on||Hovered(r)?Accent:Edge,on?TagSelected:Background);
            FitLabel(Inset(r,FlowTextInset*MainScale,0),FlowLabel(flow),canJump?TextColor:Disabled,_auxCenter!);
        }
    }
    private void DrawMainCard(string name,string title)
    {
        Frame(ViewRect(name),Edge,MainCardBackground);
        GroupAt(ViewRect(name+"-title"),title,MainScale);
    }
    private void DrawPrompt(SettingsAction action,bool selected)
    {
        var r=Bounds(action);
        bool active=ActionEnabled(action);
        float s=MainPromptMarker*MainScale,gutter=MainPromptMarkerGutter*MainScale;
        DrawMark(new Rect(r.x,r.y+(r.height-s)/2,s,s),selected,active,false,active&&Hovered(r));
        FitLabel(new Rect(r.x+gutter,r.y,r.width-gutter,r.height),MainCaption(action),active?TextColor:Disabled,_heading!);
    }
    private void DrawMainPage()
    {
        _displayVersion??=SortErrorRecord.BuildVersion;
        string version="v"+_displayVersion;
        float versionWidth=TextWidth(version,SettingsTextRole.Auxiliary);
        _title!.alignment=TextAnchor.MiddleLeft;
        FitLabel(Local(Padding,TopPadding,ContentWidth-versionWidth-LinkGap,TitleHeight),T("智能仓库排列设置","Smart Inventory Arrange Settings"),TextColor,_title);
        _title.alignment=TextAnchor.MiddleCenter;
        FitLabel(Local(Right-versionWidth,TopPadding,versionWidth,TitleHeight),version,Muted,_heading!);
        DrawCompatibility();

        DrawMainCard("sort-card",R("整理时","When arranging","При сортировке"));
        DrawModeCard(SettingsAction.ModeSmart,!SettingsRuntime.ShortcutPreserve);
        DrawModeCard(SettingsAction.ModePreserve,SettingsRuntime.ShortcutPreserve);
        DrawOption(SettingsAction.DefaultOrientation,SettingsRuntime.DefaultOrientation);

        DrawMainCard("insert-card",R("放入物品时","When placing items","При помещении предметов"));
        DrawFlow();
        DrawOption(SettingsAction.AutoInsert,SettingsRuntime.AutoInsert);
        DrawOption(SettingsAction.AutoInsertHidden,SettingsRuntime.IncludeHiddenPages,true);
        DrawOption(SettingsAction.ContentRouting,SettingsRuntime.RouteByContents);
        DrawOption(SettingsAction.ReferenceTabNames,SettingsRuntime.ReferenceTabNames,true);
        DrawOption(SettingsAction.BatchPageRoom,SettingsRuntime.BatchPageRoom,true);
        DrawOption(SettingsAction.AfterInsert,SettingsRuntime.ArrangeAfterInsert);
        if(SettingsRuntime.ArrangeAfterInsert)DrawAfterScopes();
        DrawOption(SettingsAction.FixedPlacement,SettingsRuntime.FixedPlacement);

        DrawMainCard("keys-card",R("快捷键与菜单","Shortcuts and menu","Горячие клавиши и меню"));
        ViewLabel("open-label",OpenCaption,TextColor);
        SmallKey("open-key",Model.Open,SettingsBinding.Open);
        TextLink(SettingsAction.OpenModify,T("修改","Change"));
        TextLink(SettingsAction.OpenDefault,T("重置","Reset"));
        DrawOption(SettingsAction.BatchEnabled,SettingsRuntime.ArrangeHotkeyEnabled);
        if(SettingsRuntime.ArrangeHotkeyEnabled)
        {
            ViewLabel("arrange-label",ArrangeCaption,TextColor,_child);
            SmallKey("arrange-key",Model.Arrange,SettingsBinding.Arrange);
            TextLink(SettingsAction.ArrangeModify,T("修改","Change"));
            TextLink(SettingsAction.ArrangeClear,T("清除","Clear"));
            ViewLabel("undo-label",UndoCaption,TextColor,_child);
            SmallKey("undo-key",Model.Undo,SettingsBinding.Undo);
            TextLink(SettingsAction.UndoModify,T("修改","Change"));
            TextLink(SettingsAction.UndoClear,T("清除","Clear"));
            ViewLabel("scope-label",ScopeCaption,TextColor,_child);
            bool mouse=SettingsRuntime.ShortcutScope==ArrangeShortcutScope.UnderMouse;
            Control(SettingsAction.ScopeMouse,MainCaption(SettingsAction.ScopeMouse),mouse,true);
            Control(SettingsAction.ScopeAll,MainCaption(SettingsAction.ScopeAll),!mouse,true);
        }
        Control(SettingsAction.PreserveEnabled,MainCaption(SettingsAction.PreserveEnabled),SettingsRuntime.PreserveMenuEnabled);
        Control(SettingsAction.MenuTop,MainCaption(SettingsAction.MenuTop),SettingsRuntime.MenuOnTop);

        DrawMainCard("prompt-card",R("提示","Prompts","Подсказки"));
        ViewLabel("prompt-label",PromptCaption,Muted,_heading);
        DrawPrompt(SettingsAction.Notifications,SettingsRuntime.ShowArrangeNotifications);
        DrawPrompt(SettingsAction.AutoInsertStatus,SettingsRuntime.ShowSmartInsertStatus);
        DrawPrompt(SettingsAction.ReleaseNotices,SettingsRuntime.ShowReleaseNotices);
        ViewLabel("prompt-separator","·",Muted,_heading);
        TextLink(SettingsAction.ReplayReleaseNotice,ReplayNoticeCaption);

        TextLink(SettingsAction.Defaults,T("恢复默认","Reset All"));
        ViewLabel("saved",Model.Capture!=SettingsBinding.None?T("请按键… Esc 取消","Press key… Esc cancels"):T("修改后自动保存","Changes are saved automatically"),Muted,_heading);
        Control(SettingsAction.Close,T("关闭","Close"));
        var status=FooterStatus;
        if(status.Length>0&&status!=T("修改后自动保存","Changes are saved automatically"))
        {
            var saved=ViewRect("saved");
            Fill(saved,Background);
            FitLabel(saved,status,Muted,_heading!);
        }
    }
}
