using SmartInventoryArrange.Migration.Runtime;
using SmartInventoryArrange.Core;

namespace SmartInventoryArrange;

internal sealed class InventoryTransaction
{
    private sealed record Snap(GameItem Item, string StableId, GridShape OriginalShape, string Fingerprint, LayoutItem Model);
    private sealed record DiagnosticItem(string StableId, string Name, string ItemId, int Width, int Height, string Type, string[] Categories, int Orientation, bool CanRotate, bool Movable, int OriginalX, int OriginalY);
    private readonly GameGridInventory _inventory;
    private readonly bool _keepContainers;
    private readonly bool _defaultOrientation;
    private readonly IReadOnlyDictionary<IntPtr,bool> _capturedWindowPresence;
    public int PreservedContainerCount { get; }
    private InventoryObservation _capturedObservation;
    private Dictionary<IntPtr,ItemStateSnapshot> _stateBaseline;
    private readonly Dictionary<IntPtr,string> _inputBaseline;
    private readonly InstanceOrderInfo[] _instanceOrder;
    private double _instanceOrderingMs;
    private string _instanceOrderingNotes="";
    private readonly List<Snap> _movable;
    private readonly List<(GameItem item, GridShape shape)> _allOriginal;
    private readonly int _originX;
    private readonly int _originY;
    private IReadOnlyList<DiagnosticItem>? _diagnostics;
    private readonly DetailedExport? _export=MonoDiagnostics.CreateExport();
    internal bool DetailedEnabled=>_export!=null;
    private readonly IReadOnlyList<(LayoutItem Model,bool Movable,GameItem Item)> _capturedModels;
    public string SessionContext { get; }
    public LayoutProblem Problem { get; }
    public IReadOnlyList<Placement> OriginalPlacements { get; }
    public int Width => Problem.Width;
    public int Height => Problem.Height;
    public int MovableCount => _movable.Count;
    public int FixedCount => Problem.Fixed.Count;
    public int CategoryCount => Problem.Items.Select(i => i.PrimaryCategory).Distinct(StringComparer.Ordinal).Count();
    public int MultiCategoryCount => Problem.Items.Count(i => i.Categories.Count > 1);
    public int UnknownCategoryCount => Problem.Items.Count(i => i.PrimaryCategory == "~unknown");

    private InventoryTransaction(GameGridInventory inventory, List<Snap> movable, List<(GameItem, GridShape)> allOriginal,
        LayoutProblem problem, IReadOnlyList<Placement> originals, int originX, int originY, IReadOnlyList<(LayoutItem Model,bool Movable,GameItem Item)> capturedModels, InventoryObservation capturedObservation, bool keepContainers, IReadOnlyDictionary<IntPtr,bool> windowPresence, int preservedContainerCount, Dictionary<IntPtr,ItemStateSnapshot> states, Dictionary<IntPtr,string> inputs)
    { _defaultOrientation=SettingsRuntime.DefaultOrientation; _inventory = inventory; _capturedObservation=capturedObservation; _stateBaseline=states; _inputBaseline=inputs;
        _keepContainers=keepContainers; _capturedWindowPresence=windowPresence; PreservedContainerCount=preservedContainerCount;
        _instanceOrder=movable.Select(s=>InstanceOrderNative.Read(s.Item,s.StableId)).ToArray(); _movable = movable; _allOriginal = allOriginal; Problem = problem; OriginalPlacements = originals; _originX = originX; _originY = originY; _capturedModels=capturedModels;
        // Runtime identity is used only for invalidation, never layout ordering.
        SessionContext=SmartInventoryArrange.Migration.Compatibility.FingerprintHashCompat.UpperHex(SmartInventoryArrange.Migration.Compatibility.FingerprintHashCompat.Sha256(SmartInventoryArrange.Serialization.GameJson.SerializeToUtf8Bytes(
            new { defaultOrientation=_defaultOrientation, inventory=NativeIdentity.Of(inventory).ToString(), originX, originY, keepContainers,
                windows=windowPresence.OrderBy(x=>x.Key.ToInt64()).Select(x=>new { pointer=x.Key.ToString(), exists=x.Value }),
                instances=allOriginal.Select(x=>new{pointer=NativeIdentity.Of(x.Item1).ToString(),state=states[NativeIdentity.Of(x.Item1)].SessionToken}).OrderBy(x=>x.pointer,StringComparer.Ordinal),
                movableIdentity=movable.Select(x=>new{x.StableId,pointer=NativeIdentity.Of(x.Item).ToString()}).OrderBy(x=>x.StableId,StringComparer.Ordinal) })));
    }

    public static InventoryTransaction Capture(GameGridInventory inventory, bool keepContainers = false)
    {
        NativeIdentity.AssertMainThread();
        if (!InventorySortHelper.MaySort(inventory) || !InventorySortHelper.CanSort(inventory)) throw new InvalidOperationException("Game reports this inventory cannot be sorted.");
        var container = inventory.inventoryShape ?? throw new InvalidOperationException("Inventory has no grid shape.");
        int width = container.width, height = container.height;
        var usable = new bool[width, height];
        for (int y = 0; y < height; y++) for (int x = 0; x < width; x++) usable[x, y] = container.Get(x + container.minX, y + container.minY) == 0;

        var windowPresence=new Dictionary<IntPtr,bool>();
        int preservedContainerCount=0;
        var capturedModels=new List<(LayoutItem Model,bool Movable,GameItem Item)>();
        var observedItems=new List<SnapshotItem>();
        var states=new Dictionary<IntPtr,ItemStateSnapshot>();var inputs=new Dictionary<IntPtr,string>();
        string capturedGeometry=Geometry(inventory);
        var movable = new List<Snap>(); var fixedItems = new List<Placement>(); var allOriginal = new List<(GameItem, GridShape)>();
        var raw = new List<(GameItem item, string id, GridShape shape, List<string> categories, bool movable)>();
        var children = inventory.childItems;
        var idCounts=new Dictionary<string,int>(StringComparer.Ordinal);
        for(int k=0;k<children.Count;k++){var item=children[k];if(item==null||item.modifiedShape==null)continue;string key=$"{item.identifier}\u001f{item.uniqueId:D10}";idCounts[key]=idCounts.GetValueOrDefault(key)+1;}
        for (int i = 0; i < children.Count; i++)
        {
            var item = children[i];
            if(item==null||item.modifiedShape==null)throw new InvalidOperationException($"Snapshot capture: missing item or shape at child={i}.");
            string id = StableId(item, i, idCounts); var cats = Categories(item);
            bool canMove = !NativeRules.IsAnchored(item) && item.MayRemove() && SnapshotConsistency.SameNativeObject(NativeIdentity.Of(item.parentInventory), NativeIdentity.Of(inventory));
            // Only the explicitly selected mode adds this rule. powerblock is
            // the explicit non-window exception; never match a broad category. No
            // contents count, visibility, or native object access on the worker.
            if (keepContainers)
            {
                bool hasContentWindow = item.contentWindow != null;
                windowPresence.Add(NativeIdentity.Of(item), hasContentWindow);
                if (hasContentWindow || string.Equals(item.identifier, "powerblock", StringComparison.Ordinal))
                { if (canMove) preservedContainerCount++; canMove=false; }
            }
            var state=InstanceOrderNative.CaptureState(item);states.Add(NativeIdentity.Of(item),state);
            observedItems.Add(Observe(item,id,canMove,state)); // Before Clone or direction enumeration.
            inputs.Add(NativeIdentity.Of(item),InputContext(item));
            var shape = item.modifiedShape.Clone(); allOriginal.Add((item, shape));
            raw.Add((item, id, shape, cats, canMove));
        }
        var order = raw.SelectMany(r => r.categories).Distinct(StringComparer.Ordinal).OrderBy(CategoryRank).ThenBy(x => x, StringComparer.Ordinal)
            .Select((c, i) => (c, i)).ToDictionary(x => x.c, x => x.i, StringComparer.Ordinal);
        if (!order.ContainsKey("~unknown")) order["~unknown"] = order.Count;

        foreach (var r in raw.OrderBy(x => x.id, StringComparer.Ordinal))
        {
            string primary = r.categories.OrderBy(CategoryRank).ThenBy(x => x, StringComparer.Ordinal).FirstOrDefault() ?? "~unknown";
            var orientations = DefaultOrientationPolicy.Allowed(SettingsRuntime.DefaultOrientation, SupplyCrateOrientationPolicy.Allowed(r.categories, BuildOrientations(r.shape)));
            var model = new LayoutItem { StableId = r.id, ItemId = r.item.identifier, PrimaryCategory = primary, Categories = r.categories,
                Orientations = orientations, OriginalMask = Mask(r.shape), OriginalOrientation = r.shape.orientation, OriginalX = r.shape.minX - container.minX, OriginalY = r.shape.minY - container.minY,
                VisualPriority = VisualPriority(primary) };
            capturedModels.Add((model,r.movable,r.item));
            if (r.movable) movable.Add(new Snap(r.item, r.id, r.shape, states[NativeIdentity.Of(r.item)].Fingerprint, model));
            else fixedItems.Add(new Placement(r.id, r.shape.minX - container.minX, r.shape.minY - container.minY, r.shape.orientation, Mask(r.shape), "~fixed", false));
        }
        var originals = movable.Select(s =>
        {
            // Equivalent collision masks are deduplicated, so a saved numeric
            // orientation may not exist in Model.Orientations. Preserve the
            // actual captured shape and its game orientation directly.
            var originalMask = Mask(s.OriginalShape);
            return new Placement(s.StableId, s.OriginalShape.minX - container.minX, s.OriginalShape.minY - container.minY,
                s.OriginalShape.orientation, originalMask, s.Model.PrimaryCategory, originalMask.Width > originalMask.Height);
        }).ToArray();
        var problem = new LayoutProblem { Width = width, Height = height, Usable = usable, Fixed = fixedItems,
            Items = movable.Select(s => s.Model).ToArray(), CategoryOrder = order };
        DeterministicSolver.ValidateProblem(problem);
        var observation=new InventoryObservation(NativeIdentity.Of(inventory),capturedGeometry,Array.AsReadOnly(observedItems.ToArray()));
        var transaction=new InventoryTransaction(inventory, movable, allOriginal, problem, originals, container.minX, container.minY, capturedModels,observation,keepContainers,windowPresence,preservedContainerCount,states,inputs);
        transaction.AssertSnapshotCurrent("capture-complete");
        return transaction;
    }

    // Pure managed identity assignment after the existing solver has finished.
    public LayoutResult OrderInstances(LayoutResult result)
    {
        if(!result.Complete||result.UsedFallback||_instanceOrder.Length<2)return result;
        var watch=System.Diagnostics.Stopwatch.StartNew();
        var metadata=_instanceOrder.ToDictionary(i=>i.StableId,StringComparer.Ordinal);
        _instanceOrderingNotes=string.Join(";",Problem.Items.GroupBy(i=>(i.ItemId,Shape:InstanceOrder.ShapeClass(i)))
            .Where(g=>g.Select(i=>metadata[i.StableId].Profile).Where(x=>x!="name").Distinct(StringComparer.Ordinal).Skip(1).Any())
            .Select(g=>g.Key.ItemId+":profile-conflict-name-only").OrderBy(x=>x,StringComparer.Ordinal));
        var sorted=InstanceOrder.Apply(Problem,result.Placements,_instanceOrder);
        DefaultOrientationPolicy.Validate(_defaultOrientation,sorted);
        var score=ReferenceEquals(sorted,result.Placements)?result.Score:DeterministicSolver.Evaluate(Problem,sorted);
        watch.Stop();_instanceOrderingMs=watch.Elapsed.TotalMilliseconds;
        return result with{Placements=sorted,Score=score,Elapsed=result.Elapsed+watch.Elapsed};
    }
    private IReadOnlyList<DiagnosticItem> DiagnosticItems => _diagnostics ??= _capturedModels.Select(x =>
    {
        var m=x.Model;var mask=m.OriginalMask!;
        return new DiagnosticItem(m.StableId,x.Item.GetDisplayName(true)??"",m.ItemId,mask.Width,mask.Height,m.PrimaryCategory,
            m.Categories.ToArray(),m.OriginalOrientation,m.Orientations.Count>1,x.Movable,m.OriginalX,m.OriginalY);
    }).ToArray();
    public string WriteExactInput()
    {
        if(_export==null)return "";
        return WriteExactInputCore();
    }
    private string WriteExactInputCore()
    {
        var state=_movable.ToDictionary(s=>s.StableId,s=>SmartInventoryArrange.Migration.Compatibility.FingerprintHashCompat.UpperHex(SmartInventoryArrange.Migration.Compatibility.FingerprintHashCompat.Sha256(System.Text.Encoding.UTF8.GetBytes(s.Fingerprint))),StringComparer.Ordinal);
        var disabled=new List<int[]>();for(int y=0;y<Height;y++)for(int x=0;x<Width;x++)if(!Problem.Usable[x,y])disabled.Add(new[]{x,y});
        var data=new{schemaVersion=2,version="3.17.22-mono.1",defaultOrientation=_defaultOrientation,diagnosticSessionId=_export!.SessionId,capturedAt=DateTimeOffset.Now,keepContainers=_keepContainers,preservedContainers=PreservedContainerCount,instanceOrderPolicy=InstanceOrder.Policy,instanceOrder=_instanceOrder,
            wineOrder=_instanceOrder.Where(i=>i.ItemId==WineBottleOrder.TargetItemId).Select(i=>new WineBottleInfo(i.StableId,i.CurrentName,i.WineState,i.AgeDays)),
            provenance=new{nativeMasks=true,nativeStableIds=true,nativeStateVerified=false},
            @case=new{input=new{width=Width,height=Height,disabled,items=_capturedModels.Select(s=>new{
                stableId=s.Model.StableId,itemId=s.Model.ItemId,category=s.Movable?s.Model.PrimaryCategory:"~fixed",categories=s.Model.Categories,
                priority=s.Model.VisualPriority,@fixed=!s.Movable,orientations=s.Model.Orientations.Select(o=>new{orientation=o.GameOrientation,cells=o.Mask.Cells.Select(c=>new[]{c.X,c.Y})})})},
                baseline=_capturedModels.Select(s=>new{stableId=s.Model.StableId,itemId=s.Model.ItemId,x=s.Model.OriginalX,y=s.Model.OriginalY,orientation=s.Model.OriginalOrientation,
                    category=s.Movable?s.Model.PrimaryCategory:"~fixed",@fixed=!s.Movable,stateToken=state.GetValueOrDefault(s.Model.StableId,"fixed-snapshot"),
                    cells=s.Model.OriginalMask!.Cells.Select(c=>new{x=c.X,y=c.Y})})}};
        return _export!.WriteInput(SmartInventoryArrange.Serialization.GameJson.Serialize(data));
    }

    public string WriteDiagnosticSnapshot()
    {
        if(_export==null)return "";
        return WriteDiagnosticSnapshotCore();
    }
    private string WriteDiagnosticSnapshotCore()
    {
        var diagnostics=DiagnosticItems;
        var b = new System.Text.StringBuilder(512 + diagnostics.Count * 160);
        b.AppendLine("========== Smart Arrange Snapshot ==========");
        b.Append("Time: ").AppendLine(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff"));
        b.Append("ContainerSize: ").Append(Width).Append('x').AppendLine(Height.ToString());
        b.Append("TotalItems: ").AppendLine(diagnostics.Count.ToString());
        b.Append("MovableItems: ").AppendLine(MovableCount.ToString());
        b.Append("FixedItems: ").AppendLine(FixedCount.ToString());
        b.Append("KeepContainers: ").AppendLine(_keepContainers.ToString());
        b.Append("PreservedContainers: ").AppendLine(PreservedContainerCount.ToString());
        b.AppendLine("---------- Item Details ----------");
        int index = 0;
        foreach (var item in diagnostics)
        {
            b.Append('[').Append((++index).ToString("D3")).Append("] Name: ").Append(item.Name)
             .Append(" | ItemId: ").Append(item.ItemId)
             .Append(" | Size: ").Append(item.Width).Append('x').Append(item.Height)
             .Append(" | Type: ").Append(item.Type)
             .Append(" | Categories: [").Append(string.Join(",", item.Categories)).Append(']')
             .Append(" | Orientation: ").Append(item.Orientation)
             .Append(" | CanRotate: ").Append(item.CanRotate)
             .Append(" | Movable: ").AppendLine(item.Movable.ToString());
        }
        b.AppendLine("========== Snapshot End ==========");
        b.AppendLine();
        return _export!.WriteSnapshot(b.ToString());
    }
    public void WriteResultSnapshot(IReadOnlyList<Placement> movablePlacements, string outcome)
    {
        if(_export==null)return;
        WriteResultSnapshotCore(movablePlacements,outcome);
    }
    private void WriteResultSnapshotCore(IReadOnlyList<Placement> movablePlacements,string outcome)
    {
        var diagnostics=DiagnosticItems;
        var positions = Problem.Fixed.Concat(movablePlacements)
            .ToDictionary(x => x.StableId, x => x, StringComparer.Ordinal);
        var b = new System.Text.StringBuilder(512 + diagnostics.Count * 150);
        b.AppendLine("========== Smart Arrange Result ==========");
        b.Append("Time: ").AppendLine(DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff"));
        b.Append("Outcome: ").AppendLine(outcome);
        b.Append("ContainerSize: ").Append(Width).Append('x').AppendLine(Height.ToString());
        int index = 0;
        foreach (var item in diagnostics)
        {
            if (positions.TryGetValue(item.StableId, out var q))
            {
                b.Append('[').Append((++index).ToString("D3")).Append("] Name: ").Append(item.Name)
                 .Append(" | ItemId: ").Append(item.ItemId)
                 .Append(" | Coordinate: (").Append(q.X).Append(',').Append(q.Y).Append(')')
                 .Append(" | Size: ").Append(q.Mask.Width).Append('x').Append(q.Mask.Height)
                 .Append(" | Type: ").Append(item.Type)
                 .Append(" | Orientation: ").AppendLine(q.GameOrientation.ToString());
            }
            else
            {
                b.Append('[').Append((++index).ToString("D3")).Append("] Name: ").Append(item.Name)
                 .Append(" | ItemId: ").Append(item.ItemId)
                 .Append(" | Coordinate: (").Append(item.OriginalX).Append(',').Append(item.OriginalY).Append(')')
                 .Append(" | Size: ").Append(item.Width).Append('x').Append(item.Height)
                 .Append(" | Type: ").Append(item.Type)
                 .Append(" | Orientation: ").Append(item.Orientation)
                 .AppendLine(" | Status: original/unresolved");
            }
        }
        if(_instanceOrder.Length>0)
        {
            b.AppendLine("---------- Instance slot order ----------");
            b.Append("Policy: ").AppendLine(InstanceOrder.Policy);
            b.Append("InstanceOrderingNotes: ").AppendLine(_instanceOrderingNotes);
            b.Append("InstanceOrderingMs: ").AppendLine(_instanceOrderingMs.ToString("F3",System.Globalization.CultureInfo.InvariantCulture));
            foreach(var info in _instanceOrder.OrderBy(i=>positions.TryGetValue(i.StableId,out var q)?q.Y:int.MaxValue).ThenBy(i=>positions.TryGetValue(i.StableId,out var q)?q.X:int.MaxValue).ThenBy(i=>i.StableId,StringComparer.Ordinal))
                b.Append("InstanceOrder: ").AppendLine(SmartInventoryArrange.Serialization.GameJson.Serialize(info));
        }
        b.AppendLine("========== Result End ==========");
        b.AppendLine();
        _export!.WriteResult(b.ToString());
    }
    // Observe native state only on the main thread. Compare immutable values,
    // not CLR wrapper identity or a potentially reconstructed Clone wrapper.
    private static string Geometry(GameGridInventory inventory)
    {
        var shape=inventory.inventoryShape??throw new InvalidOperationException("Snapshot guard: container shape missing.");
        var b=new System.Text.StringBuilder().Append(shape.minX).Append(',').Append(shape.minY).Append(',').Append(shape.width).Append(',').Append(shape.height).Append(':');
        for(int y=0;y<shape.height;y++)for(int x=0;x<shape.width;x++)b.Append(shape.Get(x+shape.minX,y+shape.minY)==0?'1':'0');
        return b.ToString();
    }
    private static SnapshotItem Observe(GameItem item,string stableId,bool movable,ItemStateSnapshot? state=null)
    {
        var shape=item.modifiedShape;
        var pose=shape==null?null:new SnapshotPose(shape.minX,shape.minY,shape.orientation,shape.globalWidth,shape.globalHeight,Mask(shape).Signature);
        return new(NativeIdentity.Of(item),NativeIdentity.Of(item.parentInventory),stableId,movable,(state??InstanceOrderNative.CaptureState(item)).Fingerprint,pose);
    }
    // Deliberately fail closed if catalogue/native shape reads fail. These are
    // search inputs even when no currently used ordering feature changed.
    private static string InputContext(GameItem item)=>SmartInventoryArrange.Serialization.GameJson.Serialize(new {
        categories=item.itemTypes==null?Array.Empty<string>():Enumerable.Range(0,item.itemTypes.Count).Select(k=>item.itemTypes[k]).OrderBy(x=>x,StringComparer.Ordinal).ToArray(),
        mayRemove=item.MayRemove(),
        orientations=BuildOrientations(item.modifiedShape).Select(o=>new{o.GameOrientation,mask=o.Mask.Signature}) });
    private (InventoryObservation Observation,Dictionary<IntPtr,ItemStateSnapshot> States) ReadCurrent(string stage)
    {
        if(!InventorySortHelper.MaySort(_inventory)||!InventorySortHelper.CanSort(_inventory))
            throw new InvalidOperationException($"Snapshot guard rejected stage={stage}; inventory sorting eligibility changed.");
        var captured=_capturedObservation.Items.ToDictionary(x=>x.Pointer);var states=new Dictionary<IntPtr,ItemStateSnapshot>();
        var items=new List<SnapshotItem>();int wrapperAliases=0;
        for(int k=0;k<_inventory.childItems.Count;k++)
        {
            var item=_inventory.childItems[k];
            if(item==null){items.Add(new(0,0,$"child-{k}",false,"null",null));continue;}
            bool hasWindow=false;
            if(_keepContainers)
            {
                hasWindow=item.contentWindow!=null;
                if(_capturedWindowPresence.TryGetValue(NativeIdentity.Of(item),out bool hadWindow)&&hasWindow!=hadWindow)
                    throw new InvalidOperationException($"Snapshot guard rejected stage={stage}; contentWindow presence changed for {item.identifier}.");
            }
            captured.TryGetValue(NativeIdentity.Of(item),out var old);
            if(item.modifiedShape==null)throw new InvalidOperationException($"Snapshot guard rejected stage={stage}; missing shape for {old?.StableId??item.identifier}.");
            if(_inputBaseline.TryGetValue(NativeIdentity.Of(item),out var expectedInput)&&InputContext(item)!=expectedInput)
                throw new InvalidOperationException($"Snapshot guard rejected stage={stage}; categories/native orientations/movement eligibility changed for {old?.StableId??item.identifier}.");
            var parent=item.parentInventory;
            if(parent!=null&&!ReferenceEquals(parent,_inventory)&&SnapshotConsistency.SameNativeObject(NativeIdentity.Of(parent),NativeIdentity.Of(_inventory)))wrapperAliases++;
            bool movable=!NativeRules.IsAnchored(item)&&item.MayRemove()&&SnapshotConsistency.SameNativeObject(NativeIdentity.Of(parent),NativeIdentity.Of(_inventory))&&!(_keepContainers&&(hasWindow||string.Equals(item.identifier,"powerblock",StringComparison.Ordinal)));
            var state=InstanceOrderNative.CaptureState(item);
            if(!states.TryAdd(NativeIdentity.Of(item),state))throw new InvalidOperationException($"Snapshot guard rejected stage={stage}; duplicate native member {NativeIdentity.Of(item)}.");
            items.Add(Observe(item,old?.StableId??item.identifier,movable,state));
        }
        return (new(NativeIdentity.Of(_inventory),Geometry(_inventory),Array.AsReadOnly(items.ToArray())),states);
    }
    private void LogStateDifferences(Dictionary<IntPtr,ItemStateSnapshot> current,string stage,string decision)
    {
        foreach(var pair in current)
            if(_stateBaseline.TryGetValue(pair.Key,out var before)&&before.Fingerprint!=pair.Value.Fingerprint)
            {
                string id=_capturedObservation.Items.Single(s=>s.Pointer==pair.Key).StableId;
                MonoLog.Msg($"Smart arrange state delta: stage={stage}, decision={decision}, item={id}, oldHash={before.Integrity}, newHash={pair.Value.Integrity}, fields="+
                    string.Join(" | ",TemperatureDriftGuard.Differences(before,pair.Value)));
            }
    }
    public void AssertSnapshotCurrent(string stage="before-apply")
    {
        NativeIdentity.AssertMainThread();
        var current=ReadCurrent(stage);
        // Compare geometry/membership/movement independently of state. No state
        // exception can waive a real pose, parent, instance, or lock change.
        var expectedByPointer=_capturedObservation.Items.ToDictionary(x=>x.Pointer);
        var geometryOnly=current.Observation with{Items=Array.AsReadOnly(current.Observation.Items.Select(s=>expectedByPointer.TryGetValue(s.Pointer,out var old)?s with{State=old.State}:s).ToArray())};
        SnapshotConsistency.AssertSame(_capturedObservation,geometryOnly,stage);
        var changed=current.States.Where(x=>_stateBaseline[x.Key].Fingerprint!=x.Value.Fingerprint).ToArray();
        if(changed.Length>0)
        {
            if(changed.Any(x=>!TemperatureDriftGuard.IsTemperatureOnly(_stateBaseline[x.Key],x.Value)))
            {
                LogStateDifferences(current.States,stage,"reject-nonthermal");
                SnapshotConsistency.AssertSame(_capturedObservation,current.Observation,stage);
            }
            // Validate original/native slots at the latest state before rebasing.
            foreach(var item in _allOriginal)
                if(!_inventory.CheckInventorySlotStillValid(item.item,item.item.modifiedShape,item.item.state))
                    throw new InvalidOperationException($"Snapshot guard rejected stage={stage}; native current slot/state invalid for {item.item.identifier}.");
            // Native callbacks may change state. A second strict read must agree;
            // no partial baseline is published if any read/check fails.
            var confirmed=ReadCurrent(stage+"-confirm");
            SnapshotConsistency.AssertSame(current.Observation,confirmed.Observation,stage+"-confirm");
            LogStateDifferences(confirmed.States,stage,"temperature-only-rebase");
            _capturedObservation=confirmed.Observation;
            _stateBaseline=confirmed.States;
            for(int i=0;i<_movable.Count;i++)_movable[i]=_movable[i] with{Fingerprint=_stateBaseline[NativeIdentity.Of(_movable[i].Item)].Fingerprint};
        }
        SnapshotConsistency.AssertSame(_capturedObservation,current.Observation,stage);
        MonoLog.Msg($"Smart arrange snapshot guard passed: stage={stage}, members={current.Observation.Items.Count}, temperatureRebased={changed.Length}, changedFields=0");
    }
    private void AssertStrictCurrent(string stage,bool allowMovedPoses=false)
    {
        var actual=ReadCurrent(stage);
        LogStateDifferences(actual.States,stage,"reject-during-commit");
        var expected=_capturedObservation;
        if(allowMovedPoses)
        {
            var captured=expected.Items.ToDictionary(s=>s.Pointer);
            // Only movable poses are intentional. States and fixed poses are
            // always exact, including normal-mode locked objects.
            actual.Observation=actual.Observation with{Items=Array.AsReadOnly(actual.Observation.Items.Select(s=>captured.TryGetValue(s.Pointer,out var old)&&old.Movable?s with{Pose=old.Pose}:s).ToArray())};
        }
        SnapshotConsistency.AssertSame(expected,actual.Observation,stage);
    }
    internal string RollbackStatus {get;private set;}="not-attempted";
    internal Exception? RollbackException {get;private set;}
    public void RestoreCapturedSnapshot()=>Rollback();

    public void Apply(IReadOnlyList<Placement> placements)
    {
        DefaultOrientationPolicy.Validate(_defaultOrientation,placements);
        if (placements.Count != _movable.Count || placements.Select(p => p.StableId).Distinct(StringComparer.Ordinal).Count() != _movable.Count)
            throw new InvalidOperationException("Candidate does not contain every movable item exactly once.");
        AssertSnapshotCurrent("apply-entry");
        VerifyUnchanged();
        var targets = new List<(Snap snap, GridShape target, Placement placement)>();
        var ignored = new System.Collections.Generic.List<GameItem>();
        foreach (var s in _movable) ignored.Add(s.Item);
        foreach (var s in _movable.OrderBy(x => x.StableId, StringComparer.Ordinal))
        {
            var p = placements.Single(x => x.StableId == s.StableId);
            var target = new GridShapeBuilder(s.OriginalShape).SetOrientation(p.GameOrientation).SetPosition(p.X + _originX, p.Y + _originY).Build();
            if (Mask(target).Signature!=p.Mask.Signature)
                throw new InvalidOperationException($"Native target mask differs from immutable candidate for {s.StableId}.");
            if (!_inventory.CheckShapePlacement(s.Item, target, ignored))
                throw new InvalidOperationException($"Game collision precheck rejected {s.StableId} at {p.X},{p.Y} orientation {p.GameOrientation}.");
            targets.Add((s, target, p));
        }
        AssertStrictCurrent("before-stage"); // No rebasing after target prechecks.
        try
        {
            // Slot validity sees the inventory's current occupancy. Validate it
            // only after every target shape is staged, otherwise old positions
            // of other movable items cause false rejections.
            foreach (var entry in targets) entry.snap.Item.modifiedShape = entry.target;
            foreach (var entry in targets)
                if (!_inventory.CheckInventorySlotStillValid(entry.snap.Item, entry.target, entry.snap.Item.state))
                    throw new InvalidOperationException($"Game slot/state validation rejected {entry.snap.StableId} at {entry.placement.X},{entry.placement.Y} orientation {entry.placement.GameOrientation}.");
            _inventory.Validate(); _inventory.ForceRecomputeDynamicBackground();
            AssertStrictCurrent("after-apply",allowMovedPoses:true);
            VerifyUnchanged(ignoreShape: true);
            foreach (var entry in targets) if (entry.snap.Item.modifiedShape.minX != entry.placement.X+_originX || entry.snap.Item.modifiedShape.minY != entry.placement.Y+_originY || entry.snap.Item.modifiedShape.orientation != entry.placement.GameOrientation || Mask(entry.snap.Item.modifiedShape).Signature != entry.placement.Mask.Signature)
                throw new InvalidOperationException("Post-apply shape verification failed for " + entry.snap.Item.identifier);
        }
        catch
        {
            // Keep the original placement error even if recovery itself fails.
            try{Rollback();}catch(Exception recovery){RollbackException=recovery;}
            throw;
        }
    }

    private void Rollback()
    {
        NativeIdentity.AssertMainThread();
        RollbackStatus="in-progress";
        try
        {
            foreach (var x in _allOriginal) x.item.modifiedShape = x.shape.Clone();
            _inventory.Validate(); _inventory.ForceRecomputeDynamicBackground();
            foreach (var x in _allOriginal)
                if (x.item.modifiedShape.minX != x.shape.minX || x.item.modifiedShape.minY != x.shape.minY || x.item.modifiedShape.orientation != x.shape.orientation)
                    throw new InvalidOperationException("Rollback verification failed for " + x.item.identifier);
            RollbackStatus="restored-verified";
        }
        catch(Exception ex){RollbackStatus="failed";RollbackException=ex;throw;}
        MonoLog.Warning("Smart arrange transaction rolled back to the captured layout.");
    }

    private void VerifyUnchanged(bool ignoreShape = false)
    {
        if (_inventory.childItems.Count != _allOriginal.Count) throw new InvalidOperationException("Inventory item count changed during arrangement.");
        foreach (var s in _movable) if (Fingerprint(s.Item) != s.Fingerprint) throw new InvalidOperationException("Item state changed during arrangement: " + s.StableId);
    }

    private static string StableId(GameItem item,int index,IReadOnlyDictionary<string,int> counts)
    {
        string key=$"{item.identifier}\u001f{item.uniqueId:D10}";
        return InstanceIdentity.From(item.identifier,item.uniqueId,index,counts[key]);
    }
    private static string Fingerprint(GameItem i)
    {
        string value=$"{i.identifier}|{i.uniqueId}|{i.unitCount}|{i.state}";
        return value+"|instance-order="+InstanceOrderNative.FingerprintSuffix(i);
    }

    private static List<string> Categories(GameItem item)
    {
        var result = new List<string>();
        try
        {
            // Structured catalogue/type data. Instance state is not category data.
            var types = item.itemTypes;
            if (types != null)
            {
                for (int i = 0; i < types.Count; i++)
                {
                    string value = types[i];
                    if (!string.IsNullOrWhiteSpace(value)) result.Add(value.Trim());
                }
            }
        }
        catch (Exception ex) { MonoLog.Warning("Item type read failed for " + item.identifier + ": " + ex.Message); }
        if (result.Count == 0) result.Add("~unknown");
        return result.Distinct(StringComparer.Ordinal).ToList();
    }

    private static int VisualPriority(string primaryCategory)
    {
        // Keep startup and context-menu code free from new IL2CPP member access.
        // Structured itemTypes still put containers/bags/machines first.
        int rank = CategoryRank(primaryCategory);
        return rank <= 3 ? 10 + rank : 100 + rank;
    }
    private static int CategoryRank(string category)
    {
        if (category == "~unknown") return 3;
        string k = category.ToLowerInvariant();
        string[] stable = {
            "container", "storage", "bag", "backpack",
            "machine", "device", "equipment", "appliance",
            "weapon", "ammo", "armor", "medical", "med",
            "food", "drink", "tool", "material", "component",
            "valuable", "misc"
        };
        for (int i = 0; i < stable.Length; i++)
        {
            if (!k.Contains(stable[i], StringComparison.Ordinal)) continue;
            if (i <= 1) return 0;       // containers/storage
            if (i <= 3) return 1;       // bags/backpacks
            if (i <= 7) return 2;       // machines/devices/equipment
            return 10 + i;              // remaining catalogue groups
        }
        return 1000;
    }

    private static IReadOnlyList<Orientation> BuildOrientations(GridShape shape)
    {
        // Ask GridShapeBuilder for every game orientation, then read the exact
        // resulting global collision mask. This keeps the solver and the target
        // shapes submitted to the game on identical rotation semantics.
        var list = new List<Orientation>();
        var signatures = new HashSet<string>(StringComparer.Ordinal);
        foreach (int o in new[] { 0, 1, 2, 3, shape.orientation }.Distinct())
        {
            var built = new GridShapeBuilder(shape).SetOrientation(o).SetPosition(0, 0).Build();
            var mask = ReadBuiltMask(built);
            if (signatures.Add(mask.Signature))
                list.Add(new Orientation(o, mask, mask.Width > mask.Height));
        }
        return list.OrderByDescending(x => x.Mask.Height > x.Mask.Width)
            .ThenByDescending(x => x.Mask.Height - x.Mask.Width)
            .ThenBy(x => x.GameOrientation).ToArray();
    }

    private static ShapeMask ReadBuiltMask(GridShape shape)
    {
        var cells = new List<Cell>();
        for (int y = 0; y < shape.globalHeight; y++)
        for (int x = 0; x < shape.globalWidth; x++)
            if (shape.Get(shape.minX + x, shape.minY + y) != 0)
                cells.Add(new Cell(x, y));
        if (cells.Count == 0) throw new InvalidOperationException("Item has an empty collision mask.");
        return new ShapeMask(cells);
    }

    private static ShapeMask Mask(GridShape shape) => ReadBuiltMask(shape);

}

