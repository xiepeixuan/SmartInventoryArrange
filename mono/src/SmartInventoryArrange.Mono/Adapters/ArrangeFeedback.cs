using System.Diagnostics;
using UnityEngine;
namespace SmartInventoryArrange;

internal enum ArrangeOutcome { Running, Applied, Unchanged, NoCandidate, Empty, InventoryChanged, Cancelled, NotSortable, Failed }
// Only transient toast state: no diagnostic history, timings or game objects.
internal sealed class ArrangeNotice
{
    internal long Id;
    internal int BatchIndex,BatchTotal;
    internal bool CanContinue;
    internal ArrangeOutcome Outcome=ArrangeOutcome.Running;
}
internal static class ArrangeFeedback
{
    private static long _serial;
    internal static ArrangeNotice? CurrentNotice {get;private set;}
    private static string _noticeCn="",_noticeEn="";
    private static long _until;
    private static GUIStyle? _box;
    private static bool _drawErrorLogged;
    private static bool Chinese=>GameLanguage.Chinese;
    internal static ArrangeNotice Begin(int index=0,int total=0)
    {
        NativeIdentity.AssertMainThread();
        var r=new ArrangeNotice{Id=++_serial,BatchIndex=index,BatchTotal=total};
        CurrentNotice=r;_noticeCn=_noticeEn="";return r;
    }
    internal static bool Current(ArrangeNotice r)=>ReferenceEquals(CurrentNotice,r)&&r.Id==_serial;
    internal static void Finish(ArrangeNotice r,ArrangeOutcome outcome)
    {
        NativeIdentity.AssertMainThread();
        if(!Current(r)||r.Outcome!=ArrangeOutcome.Running)return;
        r.Outcome=outcome;_noticeCn=_noticeEn="";_until=SettingsRuntime.ShowArrangeNotifications?Stopwatch.GetTimestamp()+6*Stopwatch.Frequency:0;
    }
    internal static void Notice(string cn,string en)
    {
        if(!SettingsRuntime.ShowArrangeNotifications){ClearOverlay();return;}
        _noticeCn=cn;_noticeEn=en;_until=Stopwatch.GetTimestamp()+4*Stopwatch.Frequency;
    }
    // Clear visual text only, not the active transaction's identity/outcome.
    internal static void ClearOverlay(){_noticeCn=_noticeEn="";_until=0;}
    internal static void ResetTransient()
    {
        if(CurrentNotice is {Outcome:ArrangeOutcome.Running} r)r.Outcome=ArrangeOutcome.Cancelled;
        _serial++;CurrentNotice=null;_noticeCn=_noticeEn="";_until=0;
    }
    internal static string OutcomeText(ArrangeNotice r,bool cn)=>r.Outcome switch
    {
        ArrangeOutcome.Running=>cn?"正在整理…":"Arranging…",
        ArrangeOutcome.Applied=>cn?"排列完成":"Arrangement applied",
        ArrangeOutcome.Unchanged=>r.CanContinue?(cn?"本轮布局未变化，可继续搜索":"Layout unchanged; more search is available"):(cn?"本轮布局未变化，当前搜索已结束":"Layout unchanged; current search finished"),
        ArrangeOutcome.NoCandidate=>cn?"本轮未找到新的完整布局，已保留原布局":"No fresh complete layout; original retained",
        ArrangeOutcome.Empty=>cn?"没有可移动物品，布局保持不变":"No movable items; layout unchanged",
        ArrangeOutcome.InventoryChanged=>cn?"库存或状态发生变化，本次已取消":"Inventory/state changed; operation cancelled",
        ArrangeOutcome.Cancelled=>cn?"目标关闭或操作已失效，本次已取消":"Target closed or operation invalidated; cancelled",
        ArrangeOutcome.NotSortable=>cn?"当前容器不允许整理":"This inventory cannot be sorted",
        _=>cn?"排列执行失败，请在游戏日志搜索 SIA_SORT_ERROR":"Arrangement failed; search game log for SIA_SORT_ERROR"
    };
    internal static string ToastText(bool cn)
    {
        if(!SettingsRuntime.ShowArrangeNotifications)return "";
        if(_noticeCn.Length>0&&Stopwatch.GetTimestamp()<_until)return cn?_noticeCn:_noticeEn;
        var r=CurrentNotice;if(r==null)return "";
        if(r.Outcome!=ArrangeOutcome.Running&&Stopwatch.GetTimestamp()>=_until)return "";
        string prefix=r.BatchTotal>0?(cn?$"容器 {r.BatchIndex}/{r.BatchTotal}：":$"Container {r.BatchIndex}/{r.BatchTotal}: "):"";
        return prefix+OutcomeText(r,cn);
    }
    internal static void Draw()
    {
        if(!SettingsRuntime.ShowArrangeNotifications||!SmartArrangeMod.Lifecycle.Enabled||!Application.isFocused||SettingsRuntime.Gui?.Model.IsOpen==true)return;
        var text=GameLanguage.Russian?RussianText.Translate(ToastText(false)):ToastText(Chinese);if(text.Length==0)return;
        bool enabled=GUI.enabled;var matrix=GUI.matrix;int depth=GUI.depth;
        try
        {
            if(Event.current?.type!=EventType.Repaint)return;
            GUI.enabled=true;GUI.matrix=Matrix4x4.identity;GUI.depth=-19999;
            _box??=new GUIStyle(GUI.skin.box){fontSize=16,wordWrap=true};
            float w=Math.Max(1,Math.Min(570,Screen.width-20)),h=Math.Max(1,Math.Min(64,Screen.height-20));
            GUI.Box(new Rect((Screen.width-w)/2f,Math.Max(0,Screen.height-h-20),w,h),text,_box);
        }
        catch(Exception ex){if(!_drawErrorLogged){_drawErrorLogged=true;MonoLog.Warning("Result overlay: "+ex.GetType().Name);}}
        finally{GUI.enabled=enabled;GUI.matrix=matrix;GUI.depth=depth;}
    }
}
