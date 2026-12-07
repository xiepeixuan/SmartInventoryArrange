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
    private float _ruleScale=F6MinScale,_chipStep,_ruleRowStep;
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
        PlaceRulePanel();_rulePressed="";_removedRows.Clear();_shownTypes.Clear();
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
    private string[] TypeChoices()=>FixedRules.AvailableTypes
        .Where(t=>FixedRules.TypeName(t).IndexOf(_typeSearch,StringComparison.CurrentCultureIgnoreCase)>=0)
        .OrderBy(FixedRules.TypeName,StringComparer.CurrentCultureIgnoreCase).ToArray();
    private void UpdateFixedPage(InputModifiers mods)
    {
        if(Model.Capture!=SettingsBinding.None){CaptureKey(mods);return;}
        if(Pressed(Model.Open)&&mods.Matches(Model.Open)){InputRecovery.ClearHint();Close();return;}
        ReportIgnored("modifiers-mismatch",mods);
        if(!Input.GetKey(KeyCode.Escape))_imeEscapeConsumed=false;
        if(Input.GetKeyDown(KeyCode.Escape)&&!OwnsSearchKeyboard){_blockedCancelFrame=Time.frameCount;LeaveFixedPage();return;}
        if(Input.GetMouseButtonDown(0)&&(!_searchFieldReady||!_searchField.Contains(Mouse())))EndSearchInput(keepField:true);
        if(_ruleScale!=MainScale||_ruleScreenWidth!=Screen.width||_ruleScreenHeight!=Screen.height)
        {_rulePressed="";return;}
        if(!(_rulePanel.Contains(Mouse())))return;
        float wheel=Input.mouseScrollDelta.y;
        if(wheel!=0){if(_chooseType)_typeScroll-=wheel*PickerWheelRows;else if(_chipViewport.Contains(Mouse())&&_chipMax>0)_chipScroll=Math.Max(0,Math.Min(_chipMax,_chipScroll-wheel*_chipStep));else _ruleScroll-=wheel*_ruleRowStep;_rulePressed="";}
        var hit=_ruleHits.LastOrDefault(h=>h.Rect.Contains(Mouse()));
        if(Input.GetMouseButtonDown(0)){_rulePressed=hit.Key??"";_pressWidth=Screen.width;_pressHeight=Screen.height;_pressScale=_ruleScale;}
        if(Input.GetMouseButtonUp(0))
        {
            string pressed=_rulePressed;_rulePressed="";
            if(pressed.Length==0||pressed!=hit.Key||Screen.width!=_pressWidth||Screen.height!=_pressHeight||_ruleScale!=_pressScale)return;
            _blockedPointerFrame=Time.frameCount;
            try{hit.Click();}catch(Exception ex){_status=T("保存失败；本次会话仍生效。","Save failed; session settings remain active.");MonoLog.Warning("Fixed settings: "+ex.Message);}
        }
    }
}
