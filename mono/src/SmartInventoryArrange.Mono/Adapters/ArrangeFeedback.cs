using System.Diagnostics;
using UnityEngine;
namespace SmartInventoryArrange;

internal enum ArrangeOutcome { Running, Applied, Unchanged, NoCandidate, Empty, InventoryChanged, Cancelled, NotSortable, Failed }
// Only transient toast state: no diagnostic history, timings or game objects.
internal sealed class ArrangeNotice
{
    internal long Id;
    internal long DisplayOrder;
    internal double Started;
    internal int BatchIndex,BatchTotal,RestrictedCount;
    internal bool CanContinue,Silent;
    internal ArrangeOutcome Outcome=ArrangeOutcome.Running;
}
internal static class ArrangeFeedback
{
    private static long _serial;
    internal static ArrangeNotice? CurrentNotice {get;private set;}
    private static string _noticeCn="",_noticeEn="",_noticeRu="";
    private static long _until;
    private static long _noticeOrder;
    private static bool _undoRejected,_placementNotice;
    internal static bool ExplicitUndoNotice=>_undoRejected&&HasNotice;
    internal static bool ExplicitPlacementNotice=>_placementNotice&&HasNotice;
    private static bool HasNotice=>_noticeCn.Length>0&&Stopwatch.GetTimestamp()<_until;
    internal static long DisplayOrder=>HasNotice?_noticeOrder:CurrentNotice?.DisplayOrder??0;
    internal static bool Running=>!HasNotice&&CurrentNotice?.Outcome==ArrangeOutcome.Running;
    internal static double Started=>CurrentNotice?.Started??0;
    private static bool Chinese=>GameLanguage.Chinese;
    internal static ArrangeNotice Begin(int index=0,int total=0,bool silent=false)
    {
        NativeIdentity.AssertMainThread();
        if(silent)return new ArrangeNotice{Silent=true};
        var r=new ArrangeNotice{Id=++_serial,DisplayOrder=SmartInsertStatusGui.NewOrder(),Started=SmartInsertFeedback.Now,BatchIndex=index,BatchTotal=total};
        CurrentNotice=r;_noticeCn=_noticeEn=_noticeRu="";_undoRejected=_placementNotice=false;return r;
    }
    internal static bool Current(ArrangeNotice r)=>ReferenceEquals(CurrentNotice,r)&&r.Id==_serial;
    internal static void Finish(ArrangeNotice r,ArrangeOutcome outcome)
    {
        NativeIdentity.AssertMainThread();
        if(r.Outcome!=ArrangeOutcome.Running)return;
        if(r.Silent){r.Outcome=outcome;return;}
        if(!Current(r))return;
        r.Outcome=outcome;_noticeCn=_noticeEn=_noticeRu="";_undoRejected=_placementNotice=false;_until=SettingsRuntime.ShowArrangeNotifications?Stopwatch.GetTimestamp()+(long)((outcome==ArrangeOutcome.Failed||ShowRestriction(r)?5:outcome==ArrangeOutcome.Applied?1.5:3)*Stopwatch.Frequency):0;
    }
    internal static void Notice(string cn,string en)
    {
        if(!SettingsRuntime.ShowArrangeNotifications){ClearOverlay();return;}
        SetNotice(cn,en,false);
    }
    private static bool ShowRestriction(ArrangeNotice r)=>r.RestrictedCount>0&&r.Outcome is ArrangeOutcome.Applied or ArrangeOutcome.Unchanged;
    internal static string WithRestriction(string text,int count,bool cn,bool ru=false)
    {
        if(count==0)return text;
        return text+"\n"+(cn?$"{count} 件物品因游戏或其他模组的限制留在原位。":
            ru?$"Предметы, оставленные на месте из-за ограничений игры или других модов: {count}.":
            count==1?"1 item stayed in place due to a restriction from the game or another mod.":
            $"{count} items stayed in place due to restrictions from the game or other mods.");
    }
    internal static void NoticeRestricted(string cn,string en,string ru,int count)
    {
        Notice(WithRestriction(cn,count,true),WithRestriction(en,count,false));
        if(!SettingsRuntime.ShowArrangeNotifications)return;
        _noticeRu=WithRestriction(ru,count,false,true);
        _until=Stopwatch.GetTimestamp()+5*Stopwatch.Frequency;
    }
    internal static void UndoRejected(string cn,string en,string ru=""){SetNotice(cn,en,true);_noticeRu=ru;}
    internal static void PlacementNotice(string cn,string en){SetNotice(cn,en,false);_placementNotice=true;}
    internal static void CompatibilityNotice(string cn,string en,string ru)
    {SetNotice(cn,en,false);_noticeRu=ru;_placementNotice=true;_until=Stopwatch.GetTimestamp()+6*Stopwatch.Frequency;}
    private static void SetNotice(string cn,string en,bool undoRejected)
    {
        _undoRejected=undoRejected;_placementNotice=false;
        _noticeOrder=CurrentNotice?.Outcome==ArrangeOutcome.Running?CurrentNotice.DisplayOrder:SmartInsertStatusGui.NewOrder();_noticeCn=cn;_noticeEn=en;_noticeRu="";_until=Stopwatch.GetTimestamp()+3*Stopwatch.Frequency;
    }
    // Clear visual text only, not the active transaction's identity/outcome.
    internal static void ClearOverlay(){_noticeCn=_noticeEn=_noticeRu="";_until=0;_undoRejected=_placementNotice=false;}
    internal static void ResetTransient()
    {
        if(CurrentNotice is {Outcome:ArrangeOutcome.Running} r)r.Outcome=ArrangeOutcome.Cancelled;
        SmartInsertStatusGui.Reset();_serial++;CurrentNotice=null;ClearOverlay();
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
    internal static string ToastText(bool cn)=>ToastText(cn,false);
    private static string ToastText(bool cn,bool ru)
    {
        if(!SettingsRuntime.ShowArrangeNotifications&&!ExplicitUndoNotice&&!ExplicitPlacementNotice)return "";
        if(HasNotice)return cn?_noticeCn:ru?(_noticeRu.Length>0?_noticeRu:RussianText.Translate(_noticeEn)):_noticeEn;
        var r=CurrentNotice;if(r==null)return "";
        if(r.Outcome!=ArrangeOutcome.Running&&Stopwatch.GetTimestamp()>=_until)return "";
        string prefix=r.BatchTotal>0?(cn?$"容器 {r.BatchIndex}/{r.BatchTotal}：":$"Container {r.BatchIndex}/{r.BatchTotal}: "):"";
        string text=prefix+OutcomeText(r,cn);
        return WithRestriction(ru?RussianText.Translate(text):text,ShowRestriction(r)?r.RestrictedCount:0,cn,ru);
    }
    internal static string OverlayText(double now)
    {
        if(Running&&now-Started<.15)return "";
        if(SettingsRuntime.ShowArrangeNotifications&&!HasNotice&&CurrentNotice is {} r)
        {
            if(r.Outcome==ArrangeOutcome.Running&&r.BatchTotal>0)
                return string.Format(GameLanguage.Text("正在整理容器 {0}/{1}…","Arranging container {0}/{1}…"),r.BatchIndex,r.BatchTotal);
            if(r.Outcome==ArrangeOutcome.Applied&&Stopwatch.GetTimestamp()<_until)
                return WithRestriction(GameLanguage.Text("已完成","Completed"),r.RestrictedCount,Chinese,GameLanguage.Russian);
        }
        return ToastText(Chinese,GameLanguage.Russian);
    }
    internal static void Draw()=>SmartInsertStatusGui.Draw();
}
