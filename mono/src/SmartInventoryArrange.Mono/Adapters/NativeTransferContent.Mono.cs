using System.Reflection;
using SmartInventoryArrange.Core;

namespace SmartInventoryArrange;

// Main-thread integrity check, not an admission rule. The transaction supplies
// its verified native destination, and still independently verifies quantity,
// pose, membership and native slot acceptance. No game state is written here.
internal sealed class NativeTransferContent
{
    // A journaled split/consumed stack has no parent at one endpoint. In
    // those cases Peer is the grid from/to which the units actually transferred.
    internal readonly record struct Landing(GameGridInventory? Parent,GameGridInventory? Peer=null);
    private readonly Dictionary<GameGridInventory,bool> _counters;
    private readonly Dictionary<GameItem,State> _items=new();
    private readonly HashSet<GameItem> _roots=new(),_created=new();

    private NativeTransferContent(Dictionary<GameGridInventory,bool> counters)
    {_counters=counters;}

    private static bool InCounter(GameGridInventory grid)=>GameItem.FindParentWithIdentifier(grid,"backInv")!=null;

    // Handoff is all-or-nothing, before hiding native feedback or staging residents.
    // Do not instantiate the store, sort its event list, probe customer delegates or
    // run any appraisal. Unknown trade effects belong to the game.
    internal static bool CanStage(GameItem item,GameGridInventory source,GameGridInventory destination)
    {
        if(ReferenceEquals(source,destination))return true;
        try
        {
            if(!InCounter(source)&&!InCounter(destination))return true;
            return KnownTransition(item,source,destination);
        }
        catch(Exception){return false;}
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static bool KnownTransition(GameItem item,GameGridInventory source,GameGridInventory destination)
    {
        if(item.uniqueId==0||!GeneralHelper.IsItemOwned(item)||item.itemFeatures==null||
            item.itemTypes==null||item.itemTypes.Any(t=>t is "RESTRICTED_1" or "RESTRICTED_2" or "RESTRICTED_3"))return false;
        bool surface=source.identifier=="backInv"||destination.identifier=="backInv";
        foreach(var f in item.itemFeatures)
        {
            if(f==null||(int)f.featureType is 1 or 3 or 4 or 6||f.category=="restritedMarkUp")return false;
            if(source.identifier=="backInv"&&(int)f.featureType==5&&
                (f.parentItemUniqueId!=item.uniqueId||!SaleMatches(f.identifier,Freeze(f))))return false;
        }
        // A nested container can reprice its descendants. They are not credited
        // as the moved item and must continue to pass the strict dependent check.
        if(Trade.Store?.GetValue(null) is not PlayerStore store)return false;
        var client=store.currentClientInstance?.GetClientBlueprint();
        if(store.currentClientInstance!=null&&client==null)return false;
        if((client!=null||InCounter(source))&&ChildrenOf(item) is {Length:>0} children)
        {
            // Only an idle exit. Recheck the whole tree at commit; children never
            // inherit the root's permission to gain or lose a price feature.
            // DismissCurrentClient clears currentClientInstance, not the arrival
            // animation flag. Native pricing and callbacks use the former.
            return store.currentClientInstance==null&&item.unitCount==1&&!InCounter(destination)&&
                ReferenceEquals(item.parentInventory,source)&&IdleExit(item,children);
        }
        if(!surface)return true;
        if(Trade.Station?.GetValue(null) is not StoreStation station||station.storeEventManager==null||
            Trade.Events?.GetValue(station.storeEventManager) is not List<StoreEvent> events||
            events.Any(e=>e.IsItemAffectedByThisEvent(item)))return false;
        if(client==null)return true;
        return (int)client.clientIntent is 1 or 3&&client.clientItemFeatureBuying is {Count:0}&&
            client.onItemAddedToWeighted==null&&client.onItemRemovedToWeighted==null&&
            client.onItemAddedToCounters==null&&client.onItemRemovedToCounters==null&&
            !item.itemFeatures.Any(f=>f.useCondition&&f.isExposable&&!f.IsExposed());
    }

    private static bool IdleExit(GameItem root,GameItem[] children)
    {
        if(Trade.Station?.GetValue(null) is not StoreStation station||station.storeEventManager==null||
            Trade.Events?.GetValue(station.storeEventManager) is not List<StoreEvent> events)return false;

        var seen=new HashSet<int>();
        var pending=new Stack<GameItem>();
        pending.Push(root);
        while(pending.Count>0)
        {
            var node=pending.Pop();
            if(node.uniqueId==0||!seen.Add(node.uniqueId)||node.unitCount<1||!GeneralHelper.IsItemOwned(node)||
                node.itemTypes==null||node.itemTypes.Any(t=>t is "RESTRICTED_1" or "RESTRICTED_2" or "RESTRICTED_3")||
                node.state?.dict==null||node.modifiedState?.dict==null||node.IsTag("CONTRABAND_ITEM_TAG")||
                node.itemFeatures==null||events.Any(e=>e.IsItemAffectedByThisEvent(node)))return false;
            // OnRemovedFromWeightedArea and the generic placement callback
            // remove some features by type, others by category or identifier.
            foreach(var feature in node.itemFeatures)
                if(feature==null||feature.category==null||(int)feature.featureType is not (0 or 2)||
                    feature.category is "contrabandMarkUp" or "restritedMarkUp"||
                    feature.identifier is "retailMarkUp" or "discountedBuy" or "discountedBuy20" or "merchantDiscountBuy"||
                    feature.useCondition&&feature.isExposable&&!feature.IsExposed())return false;
            foreach(var child in ReferenceEquals(node,root)?children:ChildrenOf(node))
            {
                if(child.parentInventory==null||!ReferenceEquals(child.parentInventory.GetParentItem(),node))return false;
                pending.Push(child);
            }
        }
        return true;
    }

    private static class Trade
    {
        internal static readonly FieldInfo? Store=typeof(PlayerStore).GetField("instance",BindingFlags.Static|BindingFlags.NonPublic);
        internal static readonly FieldInfo? Station=typeof(StoreStation).GetField("instance",BindingFlags.Static|BindingFlags.NonPublic);
        internal static readonly FieldInfo? Events=typeof(StoreEventManager).GetField("activeEvents",BindingFlags.Instance|BindingFlags.NonPublic);
    }

    internal static NativeTransferContent? Capture(InsertInventorySnapshot[] snapshots)
    {
        foreach(var scope in snapshots)
            if(InCounter(scope.Inventory))
                return Capture(snapshots.Select(s=>s.Inventory),snapshots.SelectMany(s=>s.Entries).Select(e=>e.Item));
        return null;
    }

    internal static NativeTransferContent? Capture(IEnumerable<GameGridInventory> grids,IEnumerable<GameItem> items)
    {
        // Keep the ordinary non-counter path on the established raw guard.
        // Read the real native ancestry, never UI names or customer state.
        Dictionary<GameGridInventory,bool>? counters=null;
        foreach(var grid in grids)
        {
            if(!InCounter(grid))continue;
            counters??=new();
            counters[grid]=true;
        }
        if(counters==null)return null;
        foreach(var grid in grids)counters.TryAdd(grid,false);
        var guard=new NativeTransferContent(counters);
        foreach(var item in items)guard._roots.Add(item);
        foreach(var item in guard._roots)guard.Track(item);
        return guard;
    }

    internal void TrackSplit(GameItem item)
    {
        if(item.parentInventory!=null||!_roots.Add(item))
            throw new InvalidOperationException("Counter transfer split identity was not new and detached.");
        _created.Add(item);
        Track(item);
    }

    private void Track(GameItem item)
    {
        var pending=new Stack<GameItem>();pending.Push(item);
        while(pending.Count!=0)
        {
            var next=pending.Pop();
            if(_items.ContainsKey(next))continue;
            var state=new State(next);
            _items.Add(next,state);
            foreach(var child in state.Children)pending.Push(child);
        }
    }

    internal State Before(GameItem item)=>_items[item];

    internal static CapturedNativeState Assert(GameItem item,CapturedNativeState before,
        NativeTransferContent? guard=null,Landing? landing=null)
    {
        var after=InstanceOrderNative.CaptureRaw(item);
        bool valid=guard==null?before.SameContent(after):guard.Matches(item,before,after,landing);
        if(!valid)throw new InvalidOperationException("Transfer changed native item content: "+item.identifier+Diagnose(item,before,after,guard));
        return after;
    }

    internal void AssertSplit(GameItem item,Landing landing)
        =>Assert(item,Before(item).Raw,this,landing);

    private bool Matches(GameItem item,CapturedNativeState before,CapturedNativeState after,Landing? landing)
    {
        var prior=Before(item);
        if(!prior.SameIdentityAndTags(item)||!prior.Raw.SameContent(before))return false;
        var features=ReadFeatures(item);
        if(SameFeatures(prior.Features,features))return before.SameContent(after);
        if(landing is not {} move||!_roots.Contains(item)||
            ReferenceEquals(prior.Parent,move.Parent)||!ReferenceEquals(item.parentInventory,move.Parent))return false;

        var source=prior.Parent as GameGridInventory??move.Peer;
        var destination=move.Parent??move.Peer;
        if(source==null||destination==null||!_counters.TryGetValue(source,out bool from)||
            !_counters.TryGetValue(destination,out bool to)||InCounter(source)!=from||InCounter(destination)!=to||
            item.IsRootedInBackInv()!=(move.Parent!=null&&to))return false;
        if(move.Parent==null&&item.unitCount!=0)return false; // only a fully consumed source

        // The original owns price calculation. Permit only direction-correct,
        // factory-identical deltas on the actual crossing instance. A sale can
        // add both a temporary price and one contraband premium in the same call.
        bool surfaceIn=destination.identifier=="backInv"&&move.Parent!=null;
        bool surfaceOut=source.identifier=="backInv"&&prior.Parent!=null;
        bool entering=from!=to?to:surfaceIn;
        var less=entering?prior.Features:features;
        var more=entering?features:prior.Features;
        if(less==null||more==null||more.Length<=less.Length||item.uniqueId==0)return false;
        int index=0;
        string? markup=null;
        var seen=new HashSet<string>(StringComparer.Ordinal);
        foreach(var f in more)
        {
            if(index<less.Length&&SameFeature(f,less[index])){index++;continue;}
            if(f?.Identifier is not {} id||!seen.Add(id)||f.ParentId!=item.uniqueId||
                less.Any(p=>p?.Identifier==id))return false;
            if(f.IsMarkup)
            {
                if(from==to||markup!=null||less.Any(p=>p?.IsMarkup==true)||
                    !prior.Contraband||!item.IsTag("CONTRABAND_ITEM_TAG")||
                    item.modifiedState?.dict is not {} tags||!tags.TryGetValue("CONTRABAND_LEVEL",out var level)||
                    level==null||level.valueString!=prior.Level||
                    id!=MarkupId(prior.Level)||f.Category!="contrabandMarkUp"||f.Kind!=2)return false;
                markup=id;
            }
            else if(surfaceIn==surfaceOut||entering!=surfaceIn||f.Kind!=5||
                    f.Category!=id||!GeneralHelper.IsItemOwned(item))return false;
            try { if(!(f.IsMarkup?FactoryMatches(id,f):SaleMatches(id,f)))return false; }
            catch(Exception ex) when(MissingPrototype(ex)){return false;}
        }
        if(index!=less.Length)return false;
        if(markup==null)return before.SameContent(after);
        return to?before.SameWithoutAddedMarkup(after,markup):after.SameWithoutAddedMarkup(before,markup);
    }

    private static string? MarkupId(string? level)=>level switch
    {
        "CONTRABAND_LEVEL_LOW"=>"contrabandLowMarkUp",
        "CONTRABAND_LEVEL_MID"=>"contrabandMidMarkUp",
        "CONTRABAND_LEVEL_HIGH"=>"contrabandHighMarkUp",
        "CONTRABAND_LEVEL_CRITICAL"=>"contrabandCriticalMarkUp",
        _=>null
    };

    private static bool MissingPrototype(Exception e)
    {
        while((e is TypeInitializationException or System.Reflection.TargetInvocationException)&&e.InnerException is {} cause)e=cause;
        return e is MissingMemberException or TypeLoadException or System.IO.FileLoadException or System.IO.FileNotFoundException;
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static bool FactoryMatches(string identifier,Feature delta)
    {
        // Compare every factory field (including private price/visibility flags).
        // AddItemFeature alone assigns the parent ID; this check never calls it.
        var prototype=identifier switch
        {
            "contrabandLowMarkUp"=>ItemFeatureList.ContrabandLowMarkUp(),
            "contrabandMidMarkUp"=>ItemFeatureList.ContrabandMidMarkUp(),
            "contrabandHighMarkUp"=>ItemFeatureList.ContrabandHighMarkUp(),
            _=>ItemFeatureList.ContrabandCriticalMarkUp()
        };
        if(prototype==null||!SameFields(delta.Fields,ReadFields(prototype),excludeFactoryParent:true))return false;
        return true;
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static bool SaleMatches(string identifier,Feature delta)
    {
        var prototype=identifier switch
        {
            "retailMarkUp"=>ItemFeatureList.RetailMarkUp(),
            "neuroActivePerfumeSelling"=>ItemFeatureList.NeuroActivePerfumeSelling(),
            "pheromonePerfumeSelling"=>ItemFeatureList.PheromonePerfumeSelling(),
            "addictionSellPenalty"=>ItemFeatureList.AddictionSellPenalty(),
            "awfulNegotiatorSellPenalty"=>ItemFeatureList.AwfulNegotiatorSellPenalty(),
            "tips"=>ItemFeatureList.Pourboire(),
            _=>null
        };
        return prototype!=null&&SameFields(delta.Fields,ReadFields(prototype),excludeFactoryParent:true);
    }

    internal void AssertDependents()
    {
        foreach(var scope in _counters)
            if(InCounter(scope.Key)!=scope.Value)
                throw new InvalidOperationException("Transfer changed the negotiation counter ancestry.");
        foreach(var pair in _items)
        {
            var item=pair.Key;var old=pair.Value;
            if(!old.Children.Where(i=>!_roots.Contains(i)).ToHashSet().SetEquals(ChildrenOf(item).Where(i=>!_roots.Contains(i)))||
                (!_roots.Contains(item)&&!old.IsOriginal(item)))
                throw new InvalidOperationException("Transfer changed nested item content or membership: "+item.identifier+
                    " field="+(_roots.Contains(item)?"children":old.Difference(item,true)));
        }
    }

    internal void AssertOriginal()
    {
        foreach(var pair in _items)
            if(_created.Contains(pair.Key)?pair.Key.parentInventory!=null||pair.Key.unitCount!=0:!pair.Value.IsOriginal(pair.Key))
                throw new InvalidOperationException("Transfer did not restore native item state: "+pair.Key.identifier+
                    " field="+(_created.Contains(pair.Key)?"split-parent/count":pair.Value.Difference(pair.Key,true)));
        AssertDependents();
    }

    internal sealed class State
    {
        internal readonly GameInventory? Parent;
        internal readonly CapturedNativeState Raw;
        internal readonly GameItem[] Children;
        private readonly string _identifier,_pose;
        private readonly string[]? _types;
        private readonly int _id,_count;
        private readonly bool _owned,_anchored;
        private readonly StateTag[] _effectiveTags;
        internal readonly bool Contraband;
        internal readonly string? Level;
        internal readonly Feature?[]? Features;

        internal State(GameItem item)
        {
            Parent=item.parentInventory;Raw=InstanceOrderNative.CaptureRaw(item);
            _identifier=item.identifier;_id=item.uniqueId;_count=item.unitCount;_pose=UndoInventory.Geometry(item.modifiedShape);
            _types=item.itemTypes?.ToArray();_owned=GeneralHelper.IsItemOwned(item);_anchored=NativeRules.IsAnchored(item);
            _effectiveTags=Effective(item);
            Contraband=item.IsTag("CONTRABAND_ITEM_TAG");
            Level=item.modifiedState?.dict?.GetValueOrDefault("CONTRABAND_LEVEL")?.valueString;
            Features=ReadFeatures(item);Children=ChildrenOf(item);
        }

        // TagSystem.GetTag creates a disabled TYPE-STRING_ record, even for
        // GetTagReadonly. ValidateShapeState rebuilds just the effective map.
        // Never normalize base tags, nulls, enabled tags, values or modifiers.
        private static StateTag[] Effective(GameItem item)
        {
            var effective=item.modifiedState;
            var tags=InstanceOrderNative.ReadTags(effective);
            if(effective?.dict==null||item.state?.dict is not {} raw)return tags;
            int count=0;
            foreach(var tag in tags)
            {
                if(!tag.Missing&&!tag.Enabled&&tag.Identifier==tag.Key&&tag.Text==""&&
                    tag.Int==0&&tag.Long==0&&tag.FloatBits==0&&tag.DoubleBits==0&&!tag.Bool&&
                    !raw.ContainsKey(tag.Key)&&effective.dict[tag.Key]?.identifierName=="TYPE-STRING_"+tag.Key)continue;
                tags[count++]=tag;
            }
            if(count!=tags.Length)Array.Resize(ref tags,count);
            return tags;
        }

        internal string Difference(GameItem item,bool original=false)
        {
            if(original&&!ReferenceEquals(Parent,item.parentInventory))return "parentInventory";
            if(original&&item.unitCount!=_count)return "unitCount";
            if(original&&UndoInventory.Geometry(item.modifiedShape)!=_pose)return "pose";
            if(item.identifier!=_identifier)return "identifier";
            if(item.uniqueId!=_id)return "uniqueId";
            if(NativeRules.IsAnchored(item)!=_anchored)return "anchored";
            if(GeneralHelper.IsItemOwned(item)!=_owned)return "ownership";
            if(!(_types==null?item.itemTypes==null:item.itemTypes!=null&&_types.SequenceEqual(item.itemTypes)))return "itemTypes";
            var raw=InstanceOrderNative.CaptureRaw(item);
            return TagDifference("state",Raw.Tags,raw.Tags)??TagDifference("modifiedState",_effectiveTags,Effective(item))??
                FeatureDifference(Features,ReadFeatures(item))??"ordering/landing";
        }

        internal bool SameIdentityAndTags(GameItem item)=>item.identifier==_identifier&&item.uniqueId==_id&&
            NativeRules.IsAnchored(item)==_anchored&&GeneralHelper.IsItemOwned(item)==_owned&&
            (_types==null?item.itemTypes==null:item.itemTypes!=null&&_types.SequenceEqual(item.itemTypes))&&
            _effectiveTags.AsSpan().SequenceEqual(Effective(item));

        internal bool IsOriginal(GameItem item)=>ReferenceEquals(Parent,item.parentInventory)&&item.unitCount==_count&&
            UndoInventory.Geometry(item.modifiedShape)==_pose&&MatchesContent(item);

        internal bool MatchesContent(GameItem item)=>SameIdentityAndTags(item)&&
            Raw.SameContent(InstanceOrderNative.CaptureRaw(item))&&SameFeatures(Features,ReadFeatures(item));
    }

    private static GameItem[] ChildrenOf(GameItem item)
    {
        // Walk the in-memory storage graph, not the UI. Stop at a child item;
        // its own state and descendants are captured separately.
        var direct=item.children;
        var window=item.contentWindow;
        if((direct==null||direct.Count==0)&&window==null)return Array.Empty<GameItem>();
        var pending=new Stack<GraphNodeStorage>();
        if(direct!=null)foreach(var node in direct)if(node!=null)pending.Push(node);
        if(window!=null)pending.Push(window);
        var seen=new HashSet<GraphNodeStorage>{item};
        var items=new List<GameItem>();
        while(pending.Count!=0)
        {
            var node=pending.Pop();
            if(!seen.Add(node))continue;
            if(node is GameItem child){items.Add(child);continue;}
            if(node.children is {} children)foreach(var next in children)if(next!=null)pending.Push(next);
        }
        return items.ToArray();
    }

    // Declared native instance fields only. On an unsupported field layout
    // the exact comparison fails closed instead of guessing at hidden values.
    private static readonly FieldInfo[] FeatureFields=typeof(ItemFeature).GetFields(BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic);
    private static readonly FieldInfo[] ConditionFields=typeof(ItemCondition).GetFields(BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic);
    internal sealed record Feature(string? Identifier,string? Category,int Kind,int ParentId,object?[]? Fields)
    {
        internal bool IsMarkup=>Category=="contrabandMarkUp"||Identifier is
            "contrabandLowMarkUp" or "contrabandMidMarkUp" or "contrabandHighMarkUp" or "contrabandCriticalMarkUp";
    }

    private static Feature Freeze(ItemFeature f)=>new(f.identifier,f.category,(int)f.featureType,f.parentItemUniqueId,ReadFields(f));
    private static Feature?[]? ReadFeatures(GameItem item)=>item.itemFeatures?.Select(f=>f==null?null:
        Freeze(f)).ToArray();

    private static object?[]? ReadFields(object instance)
    {
        var type=instance.GetType();
        if(type!=typeof(ItemFeature)&&type!=typeof(ItemCondition))return null;
        var fields=type==typeof(ItemFeature)?FeatureFields:ConditionFields;
        var values=new object?[fields.Length];
        for(int i=0;i<fields.Length;i++)
        {
            var field=fields[i];
            var kind=field.FieldType;
            var value=field.GetValue(instance);
            if(kind==typeof(ItemCondition)&&type==typeof(ItemFeature))
            {
                if(value!=null&&(value=ReadFields(value))==null)return null;
            }
            else if(!kind.IsPrimitive&&!kind.IsEnum&&kind!=typeof(string))return null;
            values[i]=value switch{double d=>BitConverter.DoubleToInt64Bits(d),float f=>BitConverter.SingleToInt32Bits(f),_=>value};
        }
        return values;
    }

    private static string? TagDifference(string name,ReadOnlySpan<StateTag> original,ReadOnlySpan<StateTag> current)
    {
        for(int n=0;n<Math.Max(original.Length,current.Length);n++)
        {
            if(n==original.Length)return name+"."+current[n].Key+" added";
            if(n==current.Length)return name+"."+original[n].Key+" removed";
            var a=original[n];var b=current[n];
            if(a==b)continue;
            int c=string.CompareOrdinal(a.Key,b.Key);
            if(c!=0)return name+"."+(c<0?a.Key+" removed":b.Key+" added");
            return name+"."+a.Key+"."+(a.Missing!=b.Missing?"missing":a.Identifier!=b.Identifier?"identifier":
                a.Enabled!=b.Enabled?"valueEnabled":a.Int!=b.Int?"valueInt":a.Long!=b.Long?"valueLong":
                a.FloatBits!=b.FloatBits?"valueFloat":a.DoubleBits!=b.DoubleBits?"valueDouble":
                a.Bool!=b.Bool?"valueBool":"valueString");
        }
        return null;
    }

    private static string? FeatureDifference(Feature?[]? original,Feature?[]? current)
    {
        if(original==null||current==null)return original==current?null:"itemFeatures";
        for(int n=0;n<Math.Max(original.Length,current.Length);n++)
        {
            var a=n<original.Length?original[n]:null;
            var b=n<current.Length?current[n]:null;
            if(SameFeature(a,b))continue;
            string name=$"itemFeatures[{n}] "+(b?.Identifier??a?.Identifier);
            if(a?.Fields is not {} left||b?.Fields is not {} right)return name+(a==null?" added":b==null?" removed":" layout");
            for(int k=0;k<left.Length;k++)
            {
                if(left[k] is object?[] x&&right[k] is object?[] y)
                {
                    for(int j=0;j<x.Length;j++)if(!Equals(x[j],y[j]))return name+"."+FeatureFields[k].Name+"."+ConditionFields[j].Name;
                }
                else if(!Equals(left[k],right[k]))return name+"."+FeatureFields[k].Name;
            }
        }
        return null;
    }

    private static string Diagnose(GameItem item,CapturedNativeState before,CapturedNativeState after,NativeTransferContent? guard)
    {
        // Diagnostics must not interrupt a rollback, and never print tag values.
        try
        {
            return " field="+(guard?.Before(item).Difference(item)??TagDifference("state",before.Tags,after.Tags)??"ordering/features");
        }
        catch(Exception e){return " field=unavailable:"+e.GetType().Name;}
    }

    private static bool SameFeatures(Feature?[]? left,Feature?[]? right)
    {
        if(left==null||right==null)return left==right;
        if(left.Length!=right.Length)return false;
        for(int i=0;i<left.Length;i++)if(!SameFeature(left[i],right[i]))return false;
        return true;
    }

    private static bool SameFeature(Feature? old,Feature? fresh)
        =>old==null||fresh==null?old==fresh:SameFields(old.Fields,fresh.Fields);

    private static bool SameFields(object?[]? left,object?[]? right,bool excludeFactoryParent=false)
    {
        if(left==null||right==null||left.Length!=right.Length)return false;
        for(int i=0;i<left.Length;i++)
        {
            if(excludeFactoryParent&&FeatureFields[i].Name==nameof(ItemFeature.parentItemUniqueId))continue;
            if(left[i] is object?[] nested)
            {
                if(right[i] is not object?[] other||!SameFields(nested,other))return false;
            }
            else if(!Equals(left[i],right[i]))return false;
        }
        return true;
    }
}
