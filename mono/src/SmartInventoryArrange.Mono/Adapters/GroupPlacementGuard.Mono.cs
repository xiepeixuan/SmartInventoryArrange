using HarmonyLib;
using System.Reflection;

namespace SmartInventoryArrange;

internal static class GroupPlacementGuard
{
    private static readonly MethodBase Lookup=AccessTools.Method(typeof(GameItem),nameof(GameItem.TryFindOneValidInventorySlot),new[]{typeof(GameItem)});
    private static readonly HashSet<string> Notified=new(StringComparer.Ordinal);
    private static readonly SortedSet<string> Participants=new(StringComparer.Ordinal);
    private static readonly Queue<string> Notices=new();
    private static double _until;
    private static int _count;
    private static bool? _defer;
    [ThreadStatic] private static int _depth;
    internal static bool InGroup=>_defer==true;
    internal static bool Nested=>_depth>1;
    internal static void Enter()=>_depth++;
    internal static void Leave(){if(_depth>0)_depth--;}
    internal static bool Unsupported(GameItem[] items)=>items.Length is 0 or >256||
        items.Any(i=>i.parentInventory is not GameGridInventory source||BatchInventoryPolicy.IsOutputArea(source)||
            !GeneralHelper.IsItemOwned(i)||ReferenceEquals(source,EmporiumEntry.Instance?.bazarLeftinvElement)||
            i.unitCount<1||i.MaxNumRemove()<i.unitCount);
    internal static int Revision {get;private set;}
    private static bool _uncertain;
    private static GameItem? _owner,_item;
    private static GameInventory? _origin;
    private static int _before,_amount;
    private static (string Key,string Name)? _actor;
    private static bool _error,_validSlot;
    private static int _accepted;
    private static readonly Dictionary<string,string> Evidence=new(StringComparer.Ordinal);
    private static readonly Queue<string> Safety=new();
    [ThreadStatic] private static Probe? _probe;
    internal sealed class Probe:IDisposable
    {
        private readonly Probe? _prior;
        internal readonly GameItem Owner,Item;
        internal bool Skipped,Failed,ValidSlot;
        internal (string Key,string Name)? Actor;
        internal Probe(GameItem owner,GameItem item)
        {Owner=owner;Item=item;_prior=_probe;_probe=this;}
        public void Dispose()=>_probe=_prior;
        internal void Late(string phase)
        {
            var key=Actor?.Key??"unidentified";
            _uncertain=true;
            Remember(key,$"{(Failed?"EXT-ERR":"EXT-LATE")} · {phase} · {Actor?.Name} · slot={ValidSlot}");
            if(Notified.Add(key))Caution("RECEIPT");
        }
    }
    internal static SlotMarker? Predict(GameItem owner,GameItem item)
    {
        using var p=new Probe(owner,item);
        int count=item.unitCount;var from=item.parentInventory;
        try
        {
            var result=owner.TryFindOneValidInventorySlot(item);
            if(count!=item.unitCount||!ReferenceEquals(from,item.parentInventory))
            {
                p.Failed=true;
                throw new OperationCanceledException("external-lookup-mutated-source");
            }
            if(p.Skipped||p.Failed)throw new OperationCanceledException("group-lookup-ownership-changed");
            return result;
        }
        finally{if(p.Failed)p.Late("prediction");}
    }
    private static void Remember(string key,string state)
    {
        if(Evidence.Count>=64&&!Evidence.ContainsKey(key))return;
        Evidence[key]=state;
        Revision++;
    }
    internal static void Receipt(SlotMarker slot,int units)
    {
        if(_probe==null&&Intervened&&ReferenceEquals(slot.item,_item)&&units>0)_accepted+=units;
    }
    internal static bool Intervened=>_actor!=null||_error;
    internal static CompatText Copy(string key)=>key switch
    {
        "EXT-OK"=>new("本次放入由「{mod}」接管了找位，智能排列未参与。如该模组提供相关开关，可关闭后再由智能排列处理。","This placement was handled by \"{mod}\", which took over slot finding. Smart Arrange did not take part. If that mod has a setting for this, turn it off to let Smart Arrange handle placement.","Размещение выполнил мод «{mod}», он взял на себя поиск места. Умная сортировка не участвовала. Если в моде есть такая настройка, отключите её, чтобы размещением занималась умная сортировка."),
        "EXT-MISS"=>new("「{mod}」接管了找位，未找到位置。","\"{mod}\" handled slot finding but found no position.","Мод «{mod}» взял на себя поиск места, но не нашёл свободной позиции."),
        "EXT-PART"=>new("「{mod}」接管了找位，部分物品已放入。","\"{mod}\" handled slot finding. Some items were placed.","Мод «{mod}» взял на себя поиск места. Размещена часть предметов."),
        "EXT-UNKNOWN"=>new("本次放入由其他模组接管了找位，智能排列未参与。","Another mod handled slot finding for this placement. Smart Arrange did not take part.","Поиск места взял на себя другой мод. Умная сортировка не участвовала."),
        "RECEIPT"=>new("请核对放入结果：来源和目标的物品变化未能确认。","Please check the placement. Changes in the source and destination could not be confirmed.","Проверьте размещение: не удалось подтвердить изменения в исходном и целевом контейнерах."),
        "UNVERIFIED"=>new("未能确认物品已恢复，请核对来源和目标，先不要重复放入。","Restoration could not be verified. Check both inventories before trying again.","Не удалось подтвердить восстановление. Проверьте оба инвентаря, прежде чем повторять перенос."),
        "F6"=>new("检测到其他模组也修改了游戏找位（{mods}）。为避免同一组物品被两个模组分开处理，整组拖放暂时交给游戏。单件拖放不受影响。","Other mods also modify how the game finds space ({mods}). To keep two mods from splitting a group between them, the game handles group drops for now. Single items are unaffected.","Поиск места в игре также изменяют другие моды ({mods}). Чтобы два мода не обрабатывали одну группу по частям, перетаскиванием группы пока занимается игра. Перенос отдельных предметов не меняется."),
        _=>throw new ArgumentOutOfRangeException(nameof(key))
    };
    internal static string Detail=>string.Join(Environment.NewLine,Evidence.Select(e=>"GameItem.TryFindOneValidInventorySlot · "+e.Key+" · "+e.Value));
    internal static IEnumerable<string> Lines()
    {
        if(_count>0)yield return Copy("F6").Current.Replace("{mods}",string.Join(", ",Participants))+
            new CompatText($" 本次启动：{_count} 次。",$" This session: {_count}.",$" За сеанс: {_count}.").Current;
        if(_uncertain)yield return Copy("RECEIPT").Current;
    }
    internal static void ResetDrop()
    {
        _defer=null;_owner=null;_item=null;_origin=null;_actor=null;_error=false;_validSlot=false;_accepted=0;
    }
    // EndGroupDrag has two observers. Count a veto once, not once per
    // observer or per lookup. Merely observing a call is not a veto.
    internal static bool Defer(GameItem? owner,GameItem[] items)
    {
        if(owner==null)return false;
        if(_defer.HasValue)return _defer.Value;
        if(items.Any(i=>i.parentInventory is not GameGridInventory)){_defer=true;return true;}
        var peers=RuntimeConflictEvidence.Writers(Lookup,false);
        _defer=peers.Length!=0;
        if(_defer.Value)
        {
            foreach(var peer in peers)Participants.Add(peer.Name);
            _count++;Revision++;
        }
        return _defer.Value;
    }
    internal static void Watch(GameItem owner,GameItem item,int amount)
    {
        _owner=owner;_item=item;_origin=item.parentInventory;_amount=amount;_before=item.unitCount;
    }
    internal static void Observed(GameItem owner,GameItem item,SlotMarker? slot,Exception? ex)
    {
        if(_probe is {} call)
        {
            if(!ReferenceEquals(call.Owner,owner)||!ReferenceEquals(call.Item,item))return;
            call.Skipped=true;call.Failed=ex!=null;call.ValidSlot=slot?.numTransfer>0;
            var writers=RuntimeConflictEvidence.Writers(Lookup,true);
            if(writers.Length==1)call.Actor=writers[0];
            if(ex!=null)RuntimeConflictEvidence.ScanError("slot-search",ex,null,null);
            return;
        }
        if(!ReferenceEquals(owner,_owner)||!ReferenceEquals(item,_item))return;
        _validSlot|=slot?.numTransfer>0;
        if(ex!=null)
        {
            _actor=RuntimeConflictEvidence.FrameProvider(ex);
            RuntimeConflictEvidence.ScanError("slot-search",ex,null,null);
            _error=true;
            _uncertain=true;Revision++;
        }
        else
        {
            var peers=RuntimeConflictEvidence.Writers(Lookup,true);
            _actor=peers.Length==1?peers[0]:("unknown:"+string.Join("|",peers.Select(x=>x.Key).OrderBy(x=>x,StringComparer.Ordinal)),"");
            RuntimeConflictEvidence.Skipped(Lookup,typeof(PageRouteNativeSlot));
        }
        PostInsertArrange.RoomMakingClaimed();
    }
    internal static void Finish(bool failed)
    {
        try
        {
            if(!Intervened||_item==null)return;
            var actor=_actor??("error","");
            Remember(actor.Key,$"{(_error?"EXT-ERR":"EndDrag")} · {actor.Name} · EndDrag · skipped={_actor!=null&&!_error} · slot={_validSlot} · accepted={_accepted}/{_amount}");
            if(!Notified.Add(actor.Key))return;
            int took=ReferenceEquals(_item.parentInventory,_origin)?_before-_item.unitCount:
                _item.parentInventory!=null?_amount:_before-_item.unitCount;
            if(_accepted>0)took=_accepted;
            string key=failed||_error||took<0||took>_amount||_validSlot&&took==0?"RECEIPT":
                actor.Name.Length==0?"EXT-UNKNOWN":took==0?"EXT-MISS":took<_amount?"EXT-PART":"EXT-OK";
            if(key=="RECEIPT")Caution(key);
            else Notices.Enqueue(Copy(key).Current.Replace("{mod}",actor.Name));
        }
        finally{ResetDrop();}
    }
    internal static void Caution(string key)
    {
        if(Safety.Count<8)Safety.Enqueue(Copy(key).Current);
        _until=0;
    }
    internal static string Notice(double now)
    {
        var queue=Safety.Count>0?Safety:Notices;
        if(queue.Count==0)return "";
        if(_until!=0&&now>=_until){queue.Dequeue();_until=0;if(queue.Count==0)return "";}
        if(_until==0)_until=now+Math.Max(6,queue.Peek().Length/14.0);
        return queue.Peek();
    }
}

internal static partial class RuntimeConflictEvidence
{
    internal static (string Key,string Name)? FrameProvider(Exception ex)
    {
        foreach(var frame in new System.Diagnostics.StackTrace(ex,false).GetFrames()??Array.Empty<System.Diagnostics.StackFrame>())
            if(frame.GetMethod()?.Module.Assembly is {} asm&&External(asm,out var name))
            {
                var mod=Provider(asm,name);
                return (mod.Id.Length>0?mod.Id:asm.FullName??name,mod.Name);
            }
        return null;
    }
    internal static (string Key,string Name)[] Writers(MethodBase method,bool skipping)
    {
        var info=Harmony.GetPatchInfo(method);
        if(info==null)return Array.Empty<(string,string)>();
        var result=new Dictionary<string,string>();
        foreach(var p in info.Prefixes.Concat(info.Postfixes).Concat(info.Transpilers).Concat(info.Finalizers))
        {
            var m=p.PatchMethod;
            var asm=m.Module.Assembly;
            if(asm==Ours)continue;
            if(skipping)
            {
                if(!info.Prefixes.Contains(p)||m.ReturnType!=typeof(bool))continue;
            }
            else if(!info.Transpilers.Contains(p)&&m.ReturnType==typeof(void)&&
                !m.GetParameters().Any(t=>t.Name=="__args"||t.ParameterType.IsByRef&&t.Name!="__state"))continue;
            if(!External(asm,out var name))name=Clean(p.owner);
            var mod=Provider(asm,name);
            string key=mod.Id.Length>0?mod.Id:p.owner+"|"+(asm.FullName??name);
            result[key]=mod.Name;
        }
        return result.Select(pair=>(pair.Key,pair.Value)).ToArray();
    }
}
