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
    private static string ModeName=>R("保留原位排列","Keep-in-Place Arrange","Сортировка с сохранением мест");
    private static string SelectItems=>R("选择保留原位的物品 ›","Choose items to keep in place ›","Выбрать оставляемые предметы ›");
    private static string OldModeName=>R("原\"保留容器和机器排列\"","Formerly “Keep Containers & Machines”","Ранее «Сохранять контейнеры и машины»");
    private static string PreserveDescription=>R("你指定的物品留在原位", "Your chosen items stay in place", "Выбранные предметы остаются на месте")+
        (FixedRules.Customized?R("（已自定义）"," (customized)"," (настроено)"):R("（默认是储藏、机器、电池）"," (storage, machines and batteries by default)"," (по умолчанию: хранилища, машины и батареи)"))+
        R("，其他物品绕开它们整理。","; other items are arranged around them.","; остальные вещи сортируются вокруг них.");
    private static string OrientationHint=>R("关闭时会把物品竖放来省空间。枪械除外。","When off, items are placed upright to save space. Firearms are excluded.","Если выключено, предметы ставятся вертикально для экономии места. Огнестрельное оружие — исключение.");
    private static string InsertHint=>R("把东西拖到已打开容器的任意位置，放不下会自动重排腾出位置。可以撤销。","Drop items anywhere in an open container. If they do not fit, it rearranges to make room. Can be undone.","Отпустите предметы в любом месте открытого контейнера. Если места не хватит, вещи перестроятся. Действие можно отменить.");
    private static string AfterInsertHint=>R("放入物品后，自动整理放入的地方，不会跨页移动。容器关着也有效。","After placing items, arranges the receiving area without moving items between pages. Also works with closed containers.","После помещения предметов сортируется место, куда они попали, без переноса между вкладками. Работает и с закрытыми контейнерами.");
    private static string FixedPlacementHint=>R("按住 Alt 松手，物品放在你指定的位置，挡路的东西自动让开。","Hold Alt when releasing an item to place it at your chosen position; blocking items move aside.","Удерживайте Alt при отпускании: предмет займёт выбранное место, а мешающие вещи сдвинутся.");
    private static string SaveInventoryCaption=>R("保存当前库存","Save current inventory","Сохранить текущий инвентарь");
    private static string LayoutCaption=>R("排法","Layout","Раскладка");
    private static string TidyCaption=>R("整齐","Tidy","Аккуратная");
    private static string CompactCaption=>R("紧凑，空隙更少","Compact, fewer gaps","Компактная, меньше пустот");
    private static string NewBadge=>R("新","New","Новое");
    private static string OrientationCaption=>R("物品不旋转，保持原版方向","Do not rotate items; keep vanilla orientation","Не вращать предметы: исходная ориентация");
    private static string InsertCaption=>T("拖入放不下时自动腾位","Make room if dropped items don't fit");
    private static string AfterInsertCaption=>T("放入后自动整理","Arrange after putting items in");
    private static string AltCaption=>T("按住 Alt 强制放置","Hold Alt to force placement");
    private static string KeepMenuCaption=>R("显示\"保留原位排列\"","Show “Keep-in-Place Arrange”","Показывать «Сортировка с сохранением мест»");
    private static string MenuTopCaption=>R("模组功能置顶","Mod options at top","Пункты мода в начале меню");
    private static void BuildMainLayout(Func<string,float,float>? measure,Func<string,SettingsTextRole,float>? width=null,SettingsHotkeys? keys=null)
    {
        _mainBounds.Clear();_view.Clear();
        float W(string text,SettingsTextRole role=SettingsTextRole.Auxiliary)=>width?.Invoke(text,role)??text.Sum(c=>c>='\u2E80'?FontSize(role,1,Chinese):FontSize(role,1,Chinese)*.55f);
        float H(string text,float w)=>measure?.Invoke(text,w)??Math.Max(DescriptionLine,(float)Math.Ceiling(W(text)/Math.Max(1,w))*DescriptionLine);
        void A(SettingsAction a,float x,float y,float w,float h=RowHeight)=>_mainBounds[a]=new(x,y,w,h);
        void V(string name,float x,float y,float w,float h=RowHeight)=>_view[name]=new(x,y,w,h);
        float y=TopPadding+TitleHeight;
        void G(string name,bool first=false){y+=first?FirstGroupGap:GroupGap;V(name,Padding,y,ContentWidth,GroupHeight);y+=GroupHeight+GroupAfter;}
        G("mode-group",true);
        float markX=Padding+CardPaddingX, textX=markX+MarkerGutter, textWidth=Right-CardPaddingX-textX;
        float start=y;string smart=T("智能排列","Smart Arrange"),smartHint=R("所有物品重新排列。","All items are rearranged.","Все предметы перестраиваются.");
        V("smart-name",textX,y+CardPaddingY,W(smart,SettingsTextRole.Parent));
        float hintX=textX+W(smart,SettingsTextRole.Parent)+InlineGap;
        bool smartInline=hintX+W(smartHint)<=Right-CardPaddingX;
        V("smart-inline",smartInline?hintX:textX,y+CardPaddingY+(smartInline?0:RowHeight),smartInline?Right-CardPaddingX-hintX:textWidth,RowHeight);
        y+=CardPaddingY*2+RowHeight*(smartInline?1:2);A(SettingsAction.ModeSmart,Padding,start,ContentWidth,y-start);y+=CardGap;
        start=y;float top=y+CardPaddingY,buttonWidth=W(SelectItems)+2*ButtonPadding;
        bool buttonInline=W(ModeName,SettingsTextRole.Parent)+LinkGap+buttonWidth<=textWidth;
        V("mode-name",textX,top,buttonInline?textWidth-buttonWidth-LinkGap:textWidth);
        float oldX=textX+W(ModeName,SettingsTextRole.Parent)+InlineGap;
        bool oldInline=buttonInline&&oldX+W(OldModeName)+LinkGap<=Right-CardPaddingX-buttonWidth;
        V("mode-old",oldInline?oldX:textX,top+(oldInline?0:RowHeight),oldInline?Right-CardPaddingX-buttonWidth-LinkGap-oldX:textWidth);
        float buttonY=buttonInline?top:top+RowHeight*(oldInline?1:2);
        A(SettingsAction.FixedRulesLink,Right-CardPaddingX-buttonWidth,buttonY,buttonWidth,SelectHeight);
        float descriptionY=Math.Max(top+RowHeight*(oldInline?1:2),buttonY+SelectHeight)+HintGap;
        V("mode-description",textX,descriptionY,textWidth,H(PreserveDescription,textWidth));
        y=descriptionY+H(PreserveDescription,textWidth)+CardPaddingY;A(SettingsAction.ModePreserve,Padding,start,ContentWidth,y-start);y+=FunctionGap;
        void Feature(SettingsAction a,string hint,string name)
        {A(a,Padding,y,ContentWidth);y+=RowHeight+HintGap;V(name,ChildX,y,ChildWidth,H(hint,ChildWidth));y+=H(hint,ChildWidth);}
        Feature(SettingsAction.DefaultOrientation,OrientationHint,"orientation-hint");
        y+=ChildGap;
        float layoutCaptionWidth=W(LayoutCaption)+HintGap;
        float tidyX=ChildX+layoutCaptionWidth+LinkGap;
        float tidyWidth=MarkerGutter+W(TidyCaption,SettingsTextRole.Child)+HintGap;
        float compactWidth=MarkerGutter+W(CompactCaption,SettingsTextRole.Child)+HintGap,badgeWidth=W(NewBadge,SettingsTextRole.Experiment)+BadgePadding*2;
        V("layout-caption",ChildX,y,layoutCaptionWidth);
        A(SettingsAction.DefaultLayoutTidy,tidyX,y,tidyWidth);
        float compactX=tidyX+tidyWidth+LinkGap;
        if(compactX+compactWidth+InlineGap+badgeWidth>Right){compactX=tidyX;y+=RowHeight+OptionGap;}
        A(SettingsAction.DefaultLayoutCompact,compactX,y,compactWidth+InlineGap+badgeWidth);
        V("layout-new",compactX+compactWidth+InlineGap,y+(RowHeight-BadgeHeight)/2,badgeWidth,BadgeHeight);
        y+=RowHeight;
        G("auto-group");
        Feature(SettingsAction.AutoInsert,InsertHint,"insert-hint");y+=FunctionGap;
        Feature(SettingsAction.AfterInsert,AfterInsertHint,"after-hint");y+=ChildGap;
        y=LayoutAfterScopes(y,s=>W(s));y+=FunctionGap;
        Feature(SettingsAction.FixedPlacement,FixedPlacementHint,"alt-hint");G("keys-group");
        float KeyWidth(SettingsHotkey key,SettingsBinding binding)=>Math.Max(KeyMinWidth,W(keys?.Capture==binding?T("按键…","Press key…"):Display(key),SettingsTextRole.Child)+KeyPadding*2);
        float ChangeWidth=W(T("修改","Change")),clearWidth=W(T("清除","Clear")),resetWidth=W(T("重置","Reset"));
        float x=Padding;string openLabel=R("打开本窗口","Open this window","Открыть окно");float labelWidth=W(openLabel,SettingsTextRole.Parent);
        V("open-label",x,y,labelWidth);x+=labelWidth+LinkGap;float keyWidth=KeyWidth(keys?.Open??SettingsHotkey.DefaultOpen,SettingsBinding.Open);
        V("open-key",x,y,keyWidth,KeyHeight);x+=keyWidth+LinkGap;A(SettingsAction.OpenModify,x,y,ChangeWidth);x+=ChangeWidth+LinkGap;A(SettingsAction.OpenDefault,x,y,resetWidth);y+=RowHeight+OptionGap;
        A(SettingsAction.BatchEnabled,Padding,y,ContentWidth);y+=RowHeight+ChildGap;
        float ShortcutWidth(string caption,SettingsHotkey key,SettingsBinding binding)=>W(caption,SettingsTextRole.Child)+LinkGap+KeyWidth(key,binding)+LinkGap+ChangeWidth+LinkGap+clearWidth;
        string arrange=R("整理","Arrange","Сортировка"),undo=R("撤销","Undo","Отмена");
        var arrangeKey=keys?.Arrange??SettingsHotkey.None;var undoKey=keys?.Undo??SettingsHotkey.None;
        float arrangeWidth=ShortcutWidth(arrange,arrangeKey,SettingsBinding.Arrange),undoWidth=ShortcutWidth(undo,undoKey,SettingsBinding.Undo);
        bool keysInline=Chinese&&arrangeWidth+ShortcutGroupGap+undoWidth<=ChildWidth;
        void Shortcut(string name,string caption,SettingsHotkey key,SettingsBinding binding,SettingsAction change,SettingsAction clear,float left,float rowY)
        {
            float w=W(caption,SettingsTextRole.Child);V(name+"-label",left,rowY,w);left+=w+LinkGap;w=KeyWidth(key,binding);V(name+"-key",left,rowY,w,KeyHeight);left+=w+LinkGap;
            A(change,left,rowY,ChangeWidth);left+=ChangeWidth+LinkGap;A(clear,left,rowY,clearWidth);
        }
        Shortcut("arrange",arrange,arrangeKey,SettingsBinding.Arrange,SettingsAction.ArrangeModify,SettingsAction.ArrangeClear,ChildX,y);
        Shortcut("undo",undo,undoKey,SettingsBinding.Undo,SettingsAction.UndoModify,SettingsAction.UndoClear,keysInline?ChildX+arrangeWidth+ShortcutGroupGap:ChildX,keysInline?y:y+RowHeight+OptionGap);
        y+=(RowHeight+OptionGap)*(keysInline?1:2);
        string scope=R("范围","Scope","Область");V("scope-label",ChildX,y,W(scope,SettingsTextRole.Child));x=ChildX+W(scope,SettingsTextRole.Child)+LinkGap;
        float firstWidth=MarkerGutter+W(T("鼠标所在容器","Container under cursor"),SettingsTextRole.Child),secondWidth=MarkerGutter+W(T("所有打开的容器","All open containers"),SettingsTextRole.Child);
        bool scopeInline=x+firstWidth+LinkGap+secondWidth<=Right;A(SettingsAction.ScopeMouse,x,y,firstWidth);A(SettingsAction.ScopeAll,scopeInline?x+firstWidth+LinkGap:x,scopeInline?y:y+RowHeight+OptionGap,secondWidth);
        y+=RowHeight+(scopeInline?0:RowHeight+OptionGap)+OptionGap;
        Shortcut("inventory-save",SaveInventoryCaption,keys?.SaveInventory??SettingsHotkey.DefaultSaveInventory,SettingsBinding.SaveInventory,SettingsAction.SaveInventoryModify,SettingsAction.SaveInventoryClear,Padding,y);
        y+=RowHeight;G("menu-group");
        float menuWidth=MarkerGutter+W(KeepMenuCaption,SettingsTextRole.Parent),topWidth=MarkerGutter+W(MenuTopCaption,SettingsTextRole.Parent);
        bool menuInline=menuWidth+InlineGap+topWidth<=ContentWidth;A(SettingsAction.PreserveEnabled,Padding,y,menuInline?menuWidth:ContentWidth);A(SettingsAction.MenuTop,menuInline?Padding+menuWidth+InlineGap:Padding,menuInline?y:y+RowHeight+OptionGap,menuInline?topWidth:ContentWidth);
        y+=RowHeight+(menuInline?0:RowHeight+OptionGap);G("prompts-group");
        A(SettingsAction.Notifications,Padding,y,ContentWidth);y+=RowHeight+OptionGap;A(SettingsAction.AutoInsertStatus,Padding,y,ContentWidth);y+=RowHeight+OptionGap;
        string release=R("有新功能时显示提示","Show new-feature notices","Подсказки о новых возможностях"),once=R("每条只显示一次","Each appears only once","Каждая — только один раз");
        float releaseWidth=MarkerGutter+W(release,SettingsTextRole.Parent),onceX=Padding+releaseWidth+InlineGap;bool onceInline=onceX+W(once)<=Right;
        A(SettingsAction.ReleaseNotices,Padding,y,onceInline?releaseWidth:ContentWidth);V("once",onceInline?onceX:ChildX,onceInline?y:y+RowHeight+HintGap,onceInline?Right-onceX:ChildWidth,onceInline?RowHeight:H(once,ChildWidth));y+=RowHeight+(onceInline?0:HintGap+H(once,ChildWidth));
        y+=FooterGap;float restoreWidth=W(T("恢复默认","Reset All"));A(SettingsAction.Defaults,Padding,y,restoreWidth);V("saved",Padding+restoreWidth+LinkGap,y,ContentWidth-restoreWidth-LinkGap-CloseWidth-LinkGap);A(SettingsAction.Close,Right-CloseWidth,y,CloseWidth,CloseHeight);_height=y+CloseHeight+BottomPadding;
    }
    private void MeasureLayout()
    {
        BuildMainLayout((text,width)=>UiLines(text,width).Count*DescriptionLine,TextWidth,Model);
        _mainScroll=Math.Max(0,Math.Min(_mainScroll,Math.Max(0,LayoutHeight-Panel().height/MainScale)));
        if(_panelTop==null||_panelWidth!=Screen.width||_panelHeight!=Screen.height){_panelTop=Panel().y;_panelWidth=Screen.width;_panelHeight=Screen.height;}
    }
    // Explicit wrapping prevents a closing punctuation mark from starting a line
    // regardless of Unity's font-dependent word-break implementation.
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
    private void ViewLabel(string name,string text,Color color,GUIStyle? style=null)
    {var r=_view[name];FitLabel(Local(r.x,r.y,r.width,r.height),text,color,style??_label!);}
    private void TextLink(SettingsAction action,string text)=>DrawLink(Bounds(action),text,ActionEnabled(action),false,MainScale);
    private void SmallKey(string name,SettingsHotkey key,SettingsBinding binding,Color foreground)
    {
        var v=_view[name];var r=Local(v.x,v.y,v.width,v.height);bool active=binding is SettingsBinding.Open or SettingsBinding.SaveInventory||SettingsRuntime.ArrangeHotkeyEnabled;
        Frame(r,!active?Disabled:Model.Capture==binding?Accent:Edge,KeyBackground);
        FitLabel(new Rect(r.x+KeyPadding*MainScale,r.y,r.width-2*KeyPadding*MainScale,r.height),Model.Capture==binding?(Chinese?"按键…":T("按键…","Press key…")):Display(key),!active?Disabled:Model.Capture==binding?Accent:foreground,_button!);
    }
    private void Experiment(SettingsAction action,string caption,bool value)
    {
        Control(action,"",value);var r=_mainBounds[action];float badge=TextWidth(T("实验","Experimental"),SettingsTextRole.Experiment)+2*BadgePadding;
        float captionWidth=Math.Min(ChildWidth-badge-InlineGap,TextWidth(caption,SettingsTextRole.Parent));FitLabel(Local(ChildX,r.y,captionWidth,RowHeight),caption,TextColor,_label!);
        var b=Local(ChildX+captionWidth+InlineGap,r.y+(RowHeight-BadgeHeight)/2,badge,BadgeHeight);Frame(b,Gold,Background);FitLabel(Inset(b,BadgePadding*MainScale,0),T("实验","Experimental"),Gold,_experiment!);
    }
    private void ModeCard(SettingsAction action,bool selected)
    {
        var r=Bounds(action);bool hover=Hovered(r);Frame(r,selected||hover?Accent:Edge,selected?CardSelected:Background);
        var v=_mainBounds[action];DrawMark(Local(Padding+CardPaddingX,v.y+CardPaddingY+(RowHeight-MarkerSize)/2,MarkerSize,MarkerSize),selected,true,true,hover);
        if(action==SettingsAction.ModeSmart){ViewLabel("smart-name",T("智能排列","Smart Arrange"),TextColor);ViewLabel("smart-inline",R("所有物品重新排列。","All items are rearranged.","Все предметы перестраиваются."),Muted,_heading);return;}
        ViewLabel("mode-name",ModeName,TextColor);ViewLabel("mode-old",OldModeName,Muted,_heading);
        var link=Bounds(SettingsAction.FixedRulesLink);Frame(link,Accent,Background);DrawLink(Inset(link,ButtonPadding*MainScale,0),SelectItems,true,true,MainScale,Hovered(link));Hint("mode-description",PreserveDescription);
    }
    private float VersionWidth()
    {
        _displayVersion??=((System.Reflection.AssemblyInformationalVersionAttribute?)Attribute.GetCustomAttribute(typeof(UnifiedSettingsGui).Assembly,typeof(System.Reflection.AssemblyInformationalVersionAttribute)))?.InformationalVersion.Split('+')[0]??typeof(UnifiedSettingsGui).Assembly.GetName().Version?.ToString()??"";
        return TextWidth("v"+_displayVersion,SettingsTextRole.Auxiliary);
    }
    private void DrawMainPage()
    {
        _title!.alignment=TextAnchor.MiddleLeft;FitLabel(Local(Padding,TopPadding,ContentWidth-VersionWidth()-LinkGap,TitleHeight),T("智能仓库排列设置","Smart Inventory Arrange Settings"),TextColor,_title);_title.alignment=TextAnchor.MiddleCenter;
        _displayVersion??=((System.Reflection.AssemblyInformationalVersionAttribute?)Attribute.GetCustomAttribute(typeof(UnifiedSettingsGui).Assembly,typeof(System.Reflection.AssemblyInformationalVersionAttribute)))?.InformationalVersion.Split('+')[0]??typeof(UnifiedSettingsGui).Assembly.GetName().Version?.ToString()??"";
        FitLabel(Local(Right-VersionWidth(),TopPadding,VersionWidth(),TitleHeight),"v"+_displayVersion,Muted,_heading!);
        Group(_view["mode-group"].y,"整理方式","Arrange mode");ModeCard(SettingsAction.ModeSmart,!SettingsRuntime.ShortcutPreserve);ModeCard(SettingsAction.ModePreserve,SettingsRuntime.ShortcutPreserve);
        Experiment(SettingsAction.DefaultOrientation,OrientationCaption,SettingsRuntime.DefaultOrientation);Hint("orientation-hint",OrientationHint);
        bool layoutEnabled=SettingsRuntime.DefaultOrientation;
        ViewLabel("layout-caption",LayoutCaption,layoutEnabled?Muted:Disabled,_heading);
        Control(SettingsAction.DefaultLayoutTidy,TidyCaption,!SettingsRuntime.CompactDefaultLayout,true);
        Control(SettingsAction.DefaultLayoutCompact,CompactCaption,SettingsRuntime.CompactDefaultLayout,true);
        var badge=_view["layout-new"];var badgeRect=Local(badge.x,badge.y,badge.width,badge.height);
        var newColor=layoutEnabled?Accent:Disabled;
        Frame(badgeRect,newColor,Background);FitLabel(Inset(badgeRect,BadgePadding*MainScale,0),NewBadge,newColor,_experiment!);
        Group(_view["auto-group"].y,"自动功能","Automatic features");
        Experiment(SettingsAction.AutoInsert,InsertCaption,SettingsRuntime.AutoInsert);Hint("insert-hint",InsertHint);
        Experiment(SettingsAction.AfterInsert,AfterInsertCaption,SettingsRuntime.ArrangeAfterInsert);Hint("after-hint",AfterInsertHint);
        DrawAfterScopes();
        Experiment(SettingsAction.FixedPlacement,AltCaption,SettingsRuntime.FixedPlacement);Hint("alt-hint",FixedPlacementHint);
        Group(_view["keys-group"].y,"快捷键","Hotkey");ViewLabel("open-label",R("打开本窗口","Open this window","Открыть окно"),TextColor);SmallKey("open-key",Model.Open,SettingsBinding.Open,TextColor);TextLink(SettingsAction.OpenModify,T("修改","Change"));TextLink(SettingsAction.OpenDefault,T("重置","Reset"));
        Control(SettingsAction.BatchEnabled,T("启用整理快捷键","Enable arrange hotkey"),SettingsRuntime.ArrangeHotkeyEnabled);var child=SettingsRuntime.ArrangeHotkeyEnabled?ChildColor:Disabled;
        ViewLabel("arrange-label",R("整理","Arrange","Сортировка"),child,_child);SmallKey("arrange-key",Model.Arrange,SettingsBinding.Arrange,child);TextLink(SettingsAction.ArrangeModify,T("修改","Change"));TextLink(SettingsAction.ArrangeClear,T("清除","Clear"));
        ViewLabel("undo-label",R("撤销","Undo","Отмена"),child,_child);SmallKey("undo-key",Model.Undo,SettingsBinding.Undo,child);TextLink(SettingsAction.UndoModify,T("修改","Change"));TextLink(SettingsAction.UndoClear,T("清除","Clear"));
        ViewLabel("scope-label",R("范围","Scope","Область"),child,_child);bool mouse=SettingsRuntime.ShortcutScope==ArrangeShortcutScope.UnderMouse;Control(SettingsAction.ScopeMouse,T("鼠标所在容器","Container under cursor"),mouse,true);Control(SettingsAction.ScopeAll,T("所有打开的容器","All open containers"),!mouse,true);
        ViewLabel("inventory-save-label",SaveInventoryCaption,TextColor,_child);SmallKey("inventory-save-key",Model.SaveInventory,SettingsBinding.SaveInventory,TextColor);TextLink(SettingsAction.SaveInventoryModify,T("修改","Change"));TextLink(SettingsAction.SaveInventoryClear,T("清除","Clear"));
        Group(_view["menu-group"].y,"右键菜单","Right-click Menu");Control(SettingsAction.PreserveEnabled,KeepMenuCaption,SettingsRuntime.PreserveMenuEnabled);Control(SettingsAction.MenuTop,MenuTopCaption,SettingsRuntime.MenuOnTop);
        Group(_view["prompts-group"].y,"提示","Prompts");Control(SettingsAction.Notifications,T("整理时显示提示","Show arrange prompts"),SettingsRuntime.ShowArrangeNotifications);Control(SettingsAction.AutoInsertStatus,R("自动腾位时显示提示","Show make-room prompts","Подсказки при освобождении места"),SettingsRuntime.ShowSmartInsertStatus);
        Control(SettingsAction.ReleaseNotices,R("有新功能时显示提示","Show new-feature notices","Подсказки о новых возможностях"),SettingsRuntime.ShowReleaseNotices);var once=_view["once"];FitLabel(Local(once.x,once.y,once.width,once.height),R("每条只显示一次","Each appears only once","Каждая — только один раз"),Muted,_heading!);
        TextLink(SettingsAction.Defaults,T("恢复默认","Reset All"));ViewLabel("saved",Model.Capture!=SettingsBinding.None?T("请按键… Esc 取消","Press key… Esc cancels"):T("修改后自动保存","Changes are saved automatically"),Muted,_heading);Control(SettingsAction.Close,T("关闭","Close"));
        if(_status.Length>0&&_status!=T("修改后自动保存","Changes are saved automatically")){var saved=_view["saved"];Fill(Local(saved.x,saved.y,saved.width,saved.height),Background);FitLabel(Local(saved.x,saved.y,saved.width,saved.height),_status,Muted,_heading!);}
    }
}
