using UnityEngine;
using static SmartInventoryArrange.SettingsVisualStyle;
namespace SmartInventoryArrange;

internal sealed partial class UnifiedSettingsGui
{
    private const string ItemSearchControl="SIA.ItemSearch", CategorySearchControl="SIA.CategorySearch";
    private Rect _searchField;
    private bool _searchFieldReady,_requestSearchFocus,_searchWasComposing,_imeEscapeConsumed;
    private int _searchControl;
    private IMECompositionMode? _previousIme;
    private string _searchPlaceholder="";
    private GUIStyle? _searchStyle;
    private bool OwnsSearchKeyboard=>_searchControl!=0&&GUIUtility.keyboardControl==_searchControl;

    private void RegisterSearch(Rect field,string placeholder)
    {
        _searchField=field;_searchFieldReady=true;_searchPlaceholder=placeholder;
    }

    // Register the same native control on every event, with geometry from the
    // repaint pass. Keep the rest of the settings window draw-only.
    private void DrawSearchInput(Event evt)
    {
        if(!_searchFieldReady||_ruleScreenWidth!=Screen.width||_ruleScreenHeight!=Screen.height||_ruleScale!=MainScale||Model.Capture!=SettingsBinding.None)return;
        if(OwnsSearchKeyboard&&evt.type==EventType.KeyDown&&evt.keyCode==KeyCode.Escape)
        {
            // The OS IME may have cleared its composition before Unity delivers
            // Escape. Also remember whether the previous GUI event was composing.
            bool composing=!string.IsNullOrEmpty(Input.compositionString);
            evt.Use();_blockedCancelFrame=Time.frameCount;
            if(!composing&&!_searchWasComposing&&!_imeEscapeConsumed){LeaveFixedPage();return;}
            _imeEscapeConsumed=true;
            _searchWasComposing=composing;
        }

        string control=_chooseType?CategorySearchControl:ItemSearchControl;
        string query=_chooseType?_typeSearch:_search;
        int left=(int)Math.Ceiling(RuleF6SearchTextInset*TextScale),right=(int)Math.Ceiling(RuleF6SearchPad*TextScale);
        _searchStyle??=new GUIStyle(GUI.skin.label){wordWrap=false,alignment=TextAnchor.MiddleLeft,fontStyle=FontStyle.Normal};
        _searchStyle.padding=new RectOffset(left,right,0,0);
        _searchStyle.fontSize=_ruleSearchLabel!.fontSize;
        _searchStyle.normal.textColor=F6Text;
        _searchStyle.focused.textColor=F6Text;
        bool repaint=evt.type==EventType.Repaint;
        GUI.SetNextControlName(control);
        string updated=GUI.TextField(_searchField,query,SearchMaxLength,_searchStyle);
        if(_requestSearchFocus&&repaint){_requestSearchFocus=false;GUI.FocusControl(control);}
        if(GUI.GetNameOfFocusedControl()==control&&GUIUtility.keyboardControl!=0)
        {
            _searchControl=GUIUtility.keyboardControl;
            if(!_previousIme.HasValue){_previousIme=Input.imeCompositionMode;Input.imeCompositionMode=IMECompositionMode.On;}
            _searchWasComposing=!string.IsNullOrEmpty(Input.compositionString);
        }
        else if(_searchControl!=0)EndSearchInput(keepField:true);

        if(updated!=query)
        {
            if(_chooseType){_typeSearch=updated;_typeScroll=0;}
            else Search=updated;
        }
        if(repaint&&updated.Length==0&&!OwnsSearchKeyboard)
            FitLabel(new Rect(_searchField.x+left,_searchField.y,Math.Max(0,_searchField.width-left-right),_searchField.height),_searchPlaceholder,RuleF6Placeholder,_ruleSearchLabel);
    }

    internal void SearchFocusLost()=>EndSearchInput();

    private void EndSearchInput(bool keepField=false)
    {
        if(OwnsSearchKeyboard)GUIUtility.keyboardControl=0;
        if(_searchControl!=0&&GUIUtility.hotControl==_searchControl)GUIUtility.hotControl=0;
        if(_previousIme.HasValue){Input.imeCompositionMode=_previousIme.Value;_previousIme=null;}
        _searchControl=0;_requestSearchFocus=_searchWasComposing=_imeEscapeConsumed=false;
        if(!keepField)_searchFieldReady=false;
    }
}
