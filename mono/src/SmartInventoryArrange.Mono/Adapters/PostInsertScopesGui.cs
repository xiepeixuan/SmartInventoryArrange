using UnityEngine;
using static SmartInventoryArrange.SettingsVisualStyle;
namespace SmartInventoryArrange;
internal sealed partial class UnifiedSettingsGui
{
    private static readonly Dictionary<string,Rect> _afterScopeBounds=new(StringComparer.Ordinal);
    private string _afterScopePressed="";
    private int _afterScopePressWidth,_afterScopePressHeight;
    internal static Rect AfterScopeBounds(string key)
    {var r=_afterScopeBounds[key];return Local(r.x,r.y,r.width,r.height);}
    private static float LayoutAfterScopes(float y,Func<string,float>? width)
    {
        _afterScopeBounds.Clear();
        float W(string text)=>width?.Invoke(text)??text.Length*AuxiliaryFont;
        string places=R("地点","Places","Места"),containers=R("容器","Containers","Контейнеры");
        float labelWidth=Math.Max(W(places),W(containers))+TagGap,start=ChildX+labelWidth;
        foreach(bool group in new[]{false,true})
        {
            _view[group?"after-containers":"after-places"]=new(ChildX,y,labelWidth-TagGap,TagHeight);
            float x=start;
            foreach(var d in PostInsertScopes.Definitions.Where(d=>d.Container==group))
            {
                float w=Math.Min(Right-start,W(d.Name())+TagLeft+TagCheck+TagTextGap+TagRight);
                if(x>start&&x+w>Right){x=start;y+=TagStep;}
                _afterScopeBounds[d.Key]=new(x,y,w,TagHeight);x+=w+TagGap;
            }
            y+=TagHeight+(group?ChildGap:TagGap);
        }
        _mainBounds[SettingsAction.AfterInsertWait]=new(ChildX,y,ChildWidth,RowHeight);
        return y+RowHeight;
    }
    private void DrawAfterScopes()
    {
        ViewLabel("after-places",R("地点","Places","Места"),SettingsRuntime.ArrangeAfterInsert?Muted:Disabled,_heading);
        ViewLabel("after-containers",R("容器","Containers","Контейнеры"),SettingsRuntime.ArrangeAfterInsert?Muted:Disabled,_heading);
        foreach(var d in PostInsertScopes.Definitions)
        {
            var v=_afterScopeBounds[d.Key];var r=Local(v.x,v.y,v.width,v.height);
            DrawTag(r,d.Name(),PostInsertScopes.Enabled(d.Key),SettingsRuntime.ArrangeAfterInsert,MainScale);
        }
        Control(SettingsAction.AfterInsertWait,PostInsertScopes.WaitCaption,PostInsertScopes.WaitForClose);
    }
    private bool ProcessAfterScopePointer()
    {
        if(!Model.IsOpen||!SettingsRuntime.ArrangeAfterInsert){_afterScopePressed="";return false;}
        string? hit=Panel().Contains(Mouse())?PostInsertScopes.Definitions.FirstOrDefault(d=>AfterScopeBounds(d.Key).Contains(Mouse()))?.Key:null;
        if(Input.GetMouseButtonDown(0))
        {_afterScopePressed=hit??"";_afterScopePressWidth=Screen.width;_afterScopePressHeight=Screen.height;}
        if(_afterScopePressed.Length>0)_blockedPointerFrame=Time.frameCount;
        if(!Input.GetMouseButtonUp(0))return false;
        string pressed=_afterScopePressed;_afterScopePressed="";
        if(pressed.Length==0||pressed!=hit||Screen.width!=_afterScopePressWidth||Screen.height!=_afterScopePressHeight)return false;
        try{PostInsertScopes.Set(pressed,!PostInsertScopes.Enabled(pressed));Save();}
        catch(Exception ex){_status=T("保存失败；本次会话仍生效。","Save failed; session settings remain active.");MonoLog.Warning("Post-insert scope: "+ex.Message);}
        return true;
    }
}
