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
        if(!valid)throw new InvalidOperationException("Transfer changed native item content: "+item.identifier);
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
            !_counters.TryGetValue(destination,out bool to)||from==to||InCounter(source)!=from||InCounter(destination)!=to||
            item.IsRootedInBackInv()!=(move.Parent!=null&&to))return false;
        if(move.Parent==null&&item.unitCount!=0)return false; // only a fully consumed source

        var less=to?prior.Features:features;
        var more=to?features:prior.Features;
        if(less==null||more==null||more.Length!=less.Length+1||
            !prior.Contraband||!item.IsTag("CONTRABAND_ITEM_TAG")||
            item.modifiedState?.dict is not {} tags||!tags.TryGetValue("CONTRABAND_LEVEL",out var level)||
            level==null||level.valueString!=prior.Level)return false;

        string? identifier=level.valueString switch
        {
            "CONTRABAND_LEVEL_LOW"=>"contrabandLowMarkUp",
            "CONTRABAND_LEVEL_MID"=>"contrabandMidMarkUp",
            "CONTRABAND_LEVEL_HIGH"=>"contrabandHighMarkUp",
            "CONTRABAND_LEVEL_CRITICAL"=>"contrabandCriticalMarkUp",
            _=>null
        };
        if(identifier==null||less.Any(f=>f?.IsMarkup==true))return false;
        int index=0;
        Feature? delta=null;
        foreach(var f in more)
        {
            if(f?.IsMarkup==true)
            {
                if(delta!=null||f.Identifier!=identifier||f.Category!="contrabandMarkUp"||f.Kind!=2||
                    item.uniqueId==0||f.ParentId!=item.uniqueId)return false;
                delta=f;
            }
            else if(index==less.Length||!SameFeature(f,less[index++]))return false;
        }
        if(delta==null||index!=less.Length)return false;

        // A missing factory can fail at JIT time, before the first instruction of its caller.
        // The strict content comparison above is the only remaining path in that case.
        try { if(!FactoryMatches(identifier,delta))return false; }
        catch(Exception ex) when(MissingPrototype(ex)){return SameFeatures(prior.Features,features)&&before.SameContent(after);}
        return to?before.SameWithoutAddedMarkup(after,identifier):after.SameWithoutAddedMarkup(before,identifier);
    }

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
                throw new InvalidOperationException("Transfer changed nested item content or membership: "+item.identifier);
        }
    }

    internal void AssertOriginal()
    {
        foreach(var pair in _items)
            if(_created.Contains(pair.Key)?pair.Key.parentInventory!=null||pair.Key.unitCount!=0:!pair.Value.IsOriginal(pair.Key))
                throw new InvalidOperationException("Transfer did not restore native item state: "+pair.Key.identifier);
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
            _effectiveTags=InstanceOrderNative.ReadTags(item.modifiedState);
            Contraband=item.IsTag("CONTRABAND_ITEM_TAG");
            Level=item.modifiedState?.dict?.GetValueOrDefault("CONTRABAND_LEVEL")?.valueString;
            Features=ReadFeatures(item);Children=ChildrenOf(item);
        }

        internal bool SameIdentityAndTags(GameItem item)=>item.identifier==_identifier&&item.uniqueId==_id&&
            NativeRules.IsAnchored(item)==_anchored&&GeneralHelper.IsItemOwned(item)==_owned&&
            (_types==null?item.itemTypes==null:item.itemTypes!=null&&_types.SequenceEqual(item.itemTypes))&&
            _effectiveTags.AsSpan().SequenceEqual(InstanceOrderNative.ReadTags(item.modifiedState));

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

    private static Feature?[]? ReadFeatures(GameItem item)=>item.itemFeatures?.Select(f=>f==null?null:
        new Feature(f.identifier,f.category,(int)f.featureType,f.parentItemUniqueId,ReadFields(f))).ToArray();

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
