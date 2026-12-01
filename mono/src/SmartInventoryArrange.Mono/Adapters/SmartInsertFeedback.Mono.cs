using System.Diagnostics;
using UnityEngine;
namespace SmartInventoryArrange;

internal enum InsertPhase { Queued, Capture, Solve, Commit }

// One UI token follows a native-stack continuation. Older workers may finish,
// but can never clear a newer target's marker or publish its result notification.
internal static class SmartInsertFeedback
{
    internal sealed class Attempt
    {
        internal readonly OpenInventories.Target Target;
        internal readonly long Lifecycle;
        internal ClosedInsertScope? Closed;
        internal FacilityDropNotice? Facility;
        internal bool Routing,NamedRoutingResult;
        internal InsertPhase Phase;
        internal long AcceptedUnits;
        internal long RequestedUnits;
        internal readonly long DisplayOrder=SmartInsertStatusGui.NewOrder();
        internal double Duration=1.5;
        internal readonly double Started=Now;
        internal double FirstPaint=-1;
        internal double Finished=-1;
        internal string Result="";
        internal Attempt(OpenInventories.Target target,long lifecycle){Target=target;Lifecycle=lifecycle;}
    }
    internal static double Now=>Stopwatch.GetTimestamp()/(double)Stopwatch.Frequency;
    internal static Attempt? Completed {get;private set;}
    private static (string Text,long Order,double Until)? _facilityFailure;
    internal static void NativeFacilityFailure(string text)=>_facilityFailure=(text,SmartInsertStatusGui.NewOrder(),Now+3);
    internal static bool HasSpecificCancellationReason(string reason)=>
        reason.StartsWith("source-count",StringComparison.Ordinal)||reason.StartsWith("source-pose",StringComparison.Ordinal)||
        reason.StartsWith("source-parent",StringComparison.Ordinal)||reason.StartsWith("source-closed",StringComparison.Ordinal)||
        reason.StartsWith("page-admission",StringComparison.Ordinal)||reason.StartsWith("partial-drag",StringComparison.Ordinal);
    internal static void ShowCancellationReason(string reason)
    {
        string cn,en,ru;
        if(reason.StartsWith("source-count",StringComparison.Ordinal))
            (cn,en,ru)=("来源数量变化","source quantity changed","изменилось количество в исходном контейнере");
        else if(reason.StartsWith("source-pose",StringComparison.Ordinal)||reason.StartsWith("source-parent",StringComparison.Ordinal))
            (cn,en,ru)=("来源位置变化","source position changed","изменилось положение предмета");
        else if(reason.StartsWith("source-closed",StringComparison.Ordinal))
            (cn,en,ru)=("来源容器已关闭","source container closed","исходный контейнер закрыт");
        else if(reason.StartsWith("page-admission",StringComparison.Ordinal))
            (cn,en,ru)=("目标页不接收此物品","target page does not accept this item","вкладка не принимает этот предмет");
        else if(reason.StartsWith("partial-drag",StringComparison.Ordinal))
            (cn,en,ru)=("可取出的数量少于拖动数量","fewer units can be taken than requested","доступно меньше единиц, чем было выбрано");
        else (cn,en,ru)=("物品或容器状态变化","item or container state changed","изменилось состояние предмета или контейнера");
        NativeFacilityFailure(GameLanguage.Chinese?"放入已取消："+cn+"。":GameLanguage.Russian?"Перемещение отменено: "+ru+".":"Placement cancelled: "+en+".");
    }
    internal static void RouteFallback(bool inserted)
    {
        NativeFacilityFailure(GameLanguage.Chinese
            ? (inserted?"按内容选页未完成，已按原版放入。":"放不下。")
            : GameLanguage.Russian
            ? (inserted?"Не удалось выбрать вкладку по содержимому. Предметы размещены по правилам игры.":"Нет места.")
            : (inserted?"Content-based tab selection did not complete. Items were placed using the game's rules.":"No room."));
    }
    internal static void OutputReceipt(long accepted,long requested)
    {
        Cancel();
        long left=Math.Max(0,requested-accepted);
        NativeFacilityFailure(GameLanguage.Chinese
            ? (left>0?$"已放入 {accepted} 个，{left} 个留在原处；本次放入不可撤销。":$"已放入 {accepted} 个；本次放入不可撤销。")
            : GameLanguage.Russian
            ? (left>0?$"Помещено: {accepted}; осталось на месте: {left}. Это перемещение нельзя отменить.":$"Помещено: {accepted}. Это перемещение нельзя отменить.")
            : (left>0?$"Placed {accepted}; {left} stayed at the source. This placement cannot be undone.":$"Placed {accepted}. This placement cannot be undone."));
    }
    internal static void ClearFacilityFailure()=>_facilityFailure=null;
    internal static (string Text,long Order)? FacilityFailureText(double now)
    {
        if(_facilityFailure is not {} failure)return null;
        if(now>=failure.Until){_facilityFailure=null;return null;}
        return (failure.Text,failure.Order);
    }
    internal static string StatusText(double now)
    {
        if(!SettingsRuntime.ShowSmartInsertStatus){Completed=null;return "";}
        var a=Current??Completed;
        if(a==null)return "";
        if(a.Finished>=0&&now>=Math.Max(a.Finished+a.Duration,a.FirstPaint+.6)){Completed=null;return "";}
        if(!Visible(a))return "";
        if(a.Finished>=0)
        {
            return a.Result;
        }
        if(now-a.Started<.15)return "";
        return a.Routing?RoutingStageText(a.Phase):StageText(a.Phase);
    }
    internal static void Painted(double now)
    {var a=Current??Completed;if(a!=null&&a.FirstPaint<0)a.FirstPaint=now;}
    internal static Attempt? Current {get;private set;}
    internal static Attempt Queue(OpenInventories.Target target,long lifecycle,long requestedUnits=0,ClosedInsertScope? closed=null,FacilityDropNotice? facility=null,bool routing=false)
    {
        Completed=null;ClearFacilityFailure();
        return Current=new(target,lifecycle){RequestedUnits=requestedUnits,Closed=closed,Facility=facility,Routing=routing};
    }
    internal static void Advance(Attempt? attempt,InsertPhase phase)
    {if(attempt!=null&&ReferenceEquals(Current,attempt))attempt.Phase=phase;}
    internal static void Cancel(Attempt? attempt=null)
    {if(attempt==null){Current=null;Completed=null;ClearFacilityFailure();return;}if(ReferenceEquals(Current,attempt))Current=null;if(ReferenceEquals(Completed,attempt))Completed=null;}
    internal static bool Visible(Attempt attempt)
    {
        var window=attempt.Target.Window;
        return SmartArrangeMod.Lifecycle.IsCurrent(attempt.Lifecycle)&&Application.isFocused&&SettingsRuntime.Gui?.Model.IsOpen!=true&&
            (attempt.Closed?.Current()==true||
             window!=null&&window.IsVisible()&&window.handler!=null&&window.handler.gameObject.activeInHierarchy&&
             ReferenceEquals(window.childElement,attempt.Target.Root)&&attempt.Target.Inventory.handler!=null&&attempt.Target.Inventory.handler.gameObject.activeInHierarchy);
    }
    internal static string? RunningText(bool chinese)
    {
        var attempt=Current;if(attempt==null||!Visible(attempt))return null;
        if(attempt.Routing)return RoutingStageText(attempt.Phase);
        return attempt.Phase switch
        {
            InsertPhase.Queued=>chinese?"等待腾位…":"Waiting to make room…",
            InsertPhase.Commit=>chinese?"正在腾位并放入物品…":"Making room and inserting items…",
            _=>chinese?"正在尝试腾位…":"Trying to make room…"
        };
    }
    private static string RoutingStageText(InsertPhase phase)=>phase==InsertPhase.Commit
        ?(GameLanguage.Russian?"Предметы помещаются…":GameLanguage.Text("正在放入仓库…","Placing items…"))
        :(GameLanguage.Russian?"Выбор вкладки хранилища…":GameLanguage.Text("正在选择仓库页…","Choosing a storage page…"));
    internal static string StageText(InsertPhase phase)=>phase switch
    {
        InsertPhase.Queued=>GameLanguage.Text("等待腾位…","Waiting…"),
        InsertPhase.Capture=>GameLanguage.Text("读取物品…","Reading items…"),
        InsertPhase.Solve=>GameLanguage.Text("寻找布局…","Finding layout…"),
        _=>GameLanguage.Text("放入物品…","Inserting items…")
    };
    internal static void Stacked(Attempt? attempt,long accepted)
    {if(attempt!=null&&ReferenceEquals(Current,attempt))attempt.AcceptedUnits+=accepted;}
    internal static void Success(Attempt? attempt,bool partial)
        {
        if(attempt!=null&&attempt.RequestedUnits>0)
        {
            long left=Math.Max(0,attempt.RequestedUnits-attempt.AcceptedUnits);
            Finish(attempt,string.Format(left>0?"已放入 {0} 个单位，剩余 {1} 个留在原处。":"已放入 {0} 个单位。",attempt.AcceptedUnits,left),
                string.Format((GameLanguage.Russian?RussianText.Translate(left>0?"Inserted {0} units; {1} remain at the source.":"Inserted {0} units."):(left>0?"Inserted {0} units; {1} remain at the source.":"Inserted {0} units.")),attempt.AcceptedUnits,left),left>0?3:1.5);return;
        }
        Finish(attempt,partial?"已放入部分物品，其余留在原处。":"已自动腾位放入物品。",partial?"Some items were inserted; the rest remain at the source.":"Items inserted with automatic room-making.",partial?3:1.5);
    }
    internal static void ClosedSuccess(Attempt? attempt,string name,string tabs,bool madeRoom,bool partial)
    {
        string cn=madeRoom?$"已在「{name}」第 {tabs} 页腾出位置。":$"已放入「{name}」第 {tabs} 页。";
        string en=madeRoom?$"Made room in “{name}”, page {tabs}.":$"Inserted into “{name}”, page {tabs}.";
        string ru=madeRoom?$"Освобождено место в «{name}», стр. {tabs}.":$"Предметы помещены в «{name}», стр. {tabs}.";
        if(partial){cn+="其余物品留在原处。";en+=" The rest remain at the source.";ru+=" Остальные предметы остались на месте.";}
        Finish(attempt,cn,GameLanguage.Russian?ru:en,3,true);
    }
    internal static void CrossPageSuccess(Attempt? attempt,IReadOnlyList<(string Item,int To)> moved)
    {
        string Safe(string text)=>text.Replace('<','＜').Replace('>','＞').Replace('\r',' ').Replace('\n',' ');
        string cn=string.Join("、",moved.Select(x=>$"「{Safe(x.Item)}」→ 第 {x.To} 页"));
        string en=string.Join("; ",moved.Select(x=>$"“{Safe(x.Item)}” → tab {x.To}"));
        string ru=string.Join("; ",moved.Select(x=>$"«{Safe(x.Item)}» → вкладка {x.To}"));
        Finish(attempt,$"已跨页移动：{cn}。可以撤销。",$"Moved across tabs: {en}. You can undo this.",4,true,
            $"Перемещено: {ru}. Действие можно отменить.");
    }

    internal static void RoutedSuccess(Attempt? attempt,string tabs,char layer,bool partial)
    {
        string cn=layer=='S'?"已有同种物品":layer=='C'?"品类相近":"按仓库内容";
        string en=layer=='S'?"same item already there":layer=='C'?"similar categories":"matched by contents";
        string ru=layer=='S'?"там уже есть такие предметы":layer=='C'?"похожие категории":"по содержимому";
        Finish(attempt,$"已放入第 {tabs} 页（{cn}）。"+(partial?"其余物品留在原处。":""),
            GameLanguage.Russian?$"Помещено на вкладку {tabs} ({ru}).":$"Placed on page {tabs} ({en}).",3,true);
    }
    internal static void NamedRoutedSuccess(Attempt? attempt,List<(int Tab,char Layer)> pages,string[] captions,bool partial)
    {
        if(attempt!=null)attempt.NamedRoutingResult=true;
        var sorted=pages.Distinct().OrderBy(x=>x.Tab).ThenBy(x=>"STCFN".IndexOf(x.Layer)).ToArray();
        string Line((int Tab,char Layer) choice,int language)
        {
            var (tab,layer)=choice;
            // Captions are user text, not Unity rich-text markup.
            string name=captions[tab-1].Replace('<','＜').Replace('>','＞').Replace('\r',' ').Replace('\n',' ');
            return language switch
            {
                0=>$"第 {tab} 页（"+(layer switch{'S'=>"已有同种物品",'T'=>$"标签页名字「{name}」",'C'=>"品类相近",'F'=>"兜底页",_=>"原版规则"})+"）",
                1=>$"page {tab} ("+(layer switch{'S'=>"same item already there",'T'=>$"tab name “{name}”",'C'=>"similar categories",'F'=>"fallback tab",_=>"game rules"})+")",
                _=>$"вкладка {tab} ("+(layer switch{'S'=>"такие же предметы",'T'=>$"название «{name}»",'C'=>"похожие категории",'F'=>"запасная вкладка",_=>"правила игры"})+")"
            };
        }
        Finish(attempt,"已放入"+string.Join("、",sorted.Select(x=>Line(x,0)))+"。"+(partial?"其余物品留在原处。":""),
            "Placed on "+string.Join("; ",sorted.Select(x=>Line(x,1)))+"."+(partial?" The rest remain at the source.":""),3,true,
            "Помещено: "+string.Join("; ",sorted.Select(x=>Line(x,2)))+"."+(partial?" Остальные предметы остались на месте.":""));
    }
    private static bool FacilityFailure(Attempt? attempt)
    {
        if(attempt?.Facility is not {} facility||!ReferenceEquals(Current,attempt))return false;
        Cancel(attempt);
        facility.ShowFailure();
        return true;
    }
    internal static void NoLayout(Attempt? attempt)
    {
        if(FacilityFailure(attempt))return;
        if(attempt?.AcceptedUnits>0){Success(attempt,true);return;}
        Finish(attempt,"本次未找到可用布局，物品留在原处。","No layout found in this attempt; items remain at the source.",3);
    }
    internal static void Failed(Attempt? attempt,bool restored)
    {
        if(FacilityFailure(attempt))return;
        if(attempt?.Routing==true)
        {
            Finish(attempt,"仓库放入未完成。","Storage placement could not be completed.",3,true,"Не удалось завершить размещение в хранилище.");
            return;
        }
        Finish(attempt,restored?"腾位失败，已恢复该步骤操作前状态；请在日志搜索 SIA_SORT_ERROR。":"腾位失败，请在日志搜索 SIA_SORT_ERROR。",
            restored?"Insertion failed; this step was rolled back. Search the log for SIA_SORT_ERROR.":"Insertion failed; search the log for SIA_SORT_ERROR.",5);
    }
    internal static void Cancelled(Attempt? attempt,bool partial=false)
    {
        if(attempt?.Routing==true)
        {
            Finish(attempt,partial?"仓库状态有变化：已放入的物品保留，其余留在原处。":"仓库或物品状态有变化，本次选页放入已取消。",
                partial?"Storage changed: placed items were kept; the rest remain at the source.":"Storage or item state changed; page placement cancelled.",3,true,
                partial?"Хранилище изменилось: размещённые предметы сохранены, остальные остались на месте.":"Хранилище или предметы изменились: размещение на вкладке отменено.");
            return;
        }
        Finish(attempt,"库存或状态发生变化，本次腾位已取消。","Inventory or state changed; automatic insertion cancelled.",3);
    }
    private static void Finish(Attempt? attempt,string chinese,string english,double duration=1.5,bool alwaysShow=false,string? russian=null)
    {
        if(attempt==null||!ReferenceEquals(Current,attempt))return;
        bool visible=Visible(attempt);Current=null;
        if(!visible||!SettingsRuntime.ShowSmartInsertStatus)return;
        attempt.Finished=Now;attempt.Duration=duration;
        // A quick successful operation stays silent; failures/partial results remain useful.
        if(!alwaysShow&&attempt.Finished-attempt.Started<.15&&attempt.FirstPaint<0&&attempt.RequestedUnits>0&&attempt.AcceptedUnits>=attempt.RequestedUnits)return;
        attempt.Result=GameLanguage.Chinese?chinese:GameLanguage.Russian?(russian??RussianText.Translate(english)):english;
        Completed=attempt;
    }
}
