using UnityEngine;
using static SmartInventoryArrange.SettingsVisualStyle;

namespace SmartInventoryArrange;

internal sealed partial class UnifiedSettingsGui
{
    private static readonly Dictionary<string,Rect> _afterScopeBounds=new(StringComparer.Ordinal);
    private bool _scopesExpanded;
    private string _afterScopePressed="";
    private int _afterScopePressWidth,_afterScopePressHeight;
    internal static Rect AfterScopeBounds(string key)
    =>_afterScopeBounds.TryGetValue(key,out var r)?Local(r.x,r.y,r.width,r.height):default;

    private static float LayoutAfterScopes(float y,float left,float right,Func<string,float> width)
    {
        string places=R("地点","Places","Места"),containers=R("容器","Containers","Контейнеры");
        float labelWidth=Math.Max(width(places),width(containers))+TagGap,start=left+labelWidth;
        foreach(bool group in new[]{false,true})
        {
            _view[group?"after-containers":"after-places"]=new(left,y,labelWidth-TagGap,TagHeight);
            float x=start;
            foreach(var d in PostInsertScopes.Definitions.Where(d=>d.Container==group))
            {
                float w=Math.Min(right-start,width(d.Name())+TagLeft+TagCheck+TagTextGap+TagRight);
                if(x>start&&x+w>right){x=start;y+=TagStep;}
                _afterScopeBounds[d.Key]=new(x,y,w,TagHeight);
                x+=w+TagGap;
            }
            y+=TagStep;
        }
        return y;
    }

    private string ScopeSummary(float width)
    {
        var excluded=PostInsertScopes.Definitions.Where(d=>!PostInsertScopes.Enabled(d.Key)).ToArray();
        int enabled=PostInsertScopes.Definitions.Length-excluded.Length;
        string summary=R($"整理范围 {enabled} 处",$"Arrange in: {enabled} areas",$"Зоны сортировки: {enabled}");
        if(excluded.Length==0)return summary;

        // Keep the count visible even if the viewport or a long localized name
        // leaves insufficient space to list three names. Expand for the full list.
        var style=_heading!;
        int size=style.fontSize;
        style.fontSize=MinimumFontSize;
        try
        {
            for(int shown=Math.Min(3,excluded.Length);shown>0;shown--)
            {
                string names=string.Join(R("、",", ",", "),excluded.Take(shown).Select(d=>d.Name()));
                string label=summary+(shown<excluded.Length
                    ?R($"，{names}等 {excluded.Length} 处除外",$" (except {names}; {excluded.Length} in all)",$" (кроме: {names} и др., всего {excluded.Length})")
                    :R($"，{names}除外",$" (except {names})",$" (кроме: {names})"));
                if(style.CalcSize(new GUIContent(label)).x<=width)return label;
            }
            return summary+R($"，{excluded.Length} 处除外",$" ({excluded.Length} excluded)",$" (исключено: {excluded.Length})");
        }
        finally {style.fontSize=size;}
    }
    private void DrawAfterScopes()
    {
        var summary=ViewRect("ScopeSummary");
        FitLabel(summary,ScopeSummary(summary.width),F6Text,_heading!);
        MainLink(SettingsAction.AfterScopeToggle,ScopeEditCaption(_scopesExpanded));
        if(!_scopesExpanded)return;
        ViewLabel("after-places",R("地点","Places","Места"),F6Muted,_heading);
        ViewLabel("after-containers",R("容器","Containers","Контейнеры"),F6Muted,_heading);
        foreach(var d in PostInsertScopes.Definitions)
            DrawF6ScopeTag(AfterScopeBounds(d.Key),d.Name(),PostInsertScopes.Enabled(d.Key));
    }

    private bool ProcessAfterScopePointer()
    {
        if(!Model.IsOpen||!SettingsRuntime.ArrangeAfterInsert||!_scopesExpanded){_afterScopePressed="";return false;}
        var at=Mouse();
        string? hit=MainBodyPanel().Contains(at)?PostInsertScopes.Definitions.FirstOrDefault(d=>AfterScopeBounds(d.Key).Contains(at))?.Key:null;
        if(Input.GetMouseButtonDown(0))
        {_afterScopePressed=hit??"";_afterScopePressWidth=Screen.width;_afterScopePressHeight=Screen.height;}
        if(!Input.GetMouseButtonUp(0))return false;
        string pressed=_afterScopePressed;_afterScopePressed="";
        if(pressed.Length==0||pressed!=hit||Screen.width!=_afterScopePressWidth||Screen.height!=_afterScopePressHeight)return false;
        _blockedPointerFrame=Time.frameCount;
        try{PostInsertScopes.Set(pressed,!PostInsertScopes.Enabled(pressed));Save();}
        catch(Exception ex){_status=T("保存失败；本次会话仍生效。","Save failed; session settings remain active.");MonoLog.Warning("Post-insert scope: "+ex.Message);}
        return true;
    }
}
