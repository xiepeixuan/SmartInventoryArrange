using System.Threading;
using SmartInventoryArrange.Core;

namespace SmartInventoryArrange;

internal static partial class FixedPlacementController
{
    internal static IEnumerable<GameItem> Blockers(GameGridInventory grid,GameItem item,GridShape shape)
    {
        var cells=new List<(int X,int Y)>();
        for(int y=shape.minY;y<shape.minY+shape.globalHeight;y++)
        for(int x=shape.minX;x<shape.minX+shape.globalWidth;x++)if(shape.Get(x,y)!=0)cells.Add((x,y));
        return grid.childItems.Where(i=>!ReferenceEquals(i,item)&&cells.Any(c=>i.modifiedShape.Get(c.X,c.Y)!=0));
    }
    private static bool Supported(GameGridInventory grid)=>
        OpenInventories.Contains(grid,requireSortable:false)&&!BatchInventoryPolicy.IsMachineModuleArea(grid);

    internal static bool ProtectedResident(GameItem item)=>item.contentWindow!=null||
        item.identifier=="powerblock"||item.itemTypes?.Any(t=>t is "MACHINE" or "MACHINERY" or "ENERGY_ARRAY")==true;

    // Walk actual ownership, including planned transfers, never window visibility.
    internal static bool WouldNest(GameItem item,GameGridInventory destination,
        IReadOnlyDictionary<GameItem,GameGridInventory>? proposed=null)
    {
        var visited=new HashSet<IntPtr>{NativeIdentity.Of(item)};
        GameInventory? next=destination;
        while(next?.GetParentItem() is {} owner)
        {
            if(!visited.Add(NativeIdentity.Of(owner)))return true;
            next=proposed!=null&&proposed.TryGetValue(owner,out var pending)?pending:owner.parentInventory;
        }
        return false;
    }

    private static IEnumerator<int> ExecuteCross(Request r,CancellationToken requestToken)
    {
        try
        {
            var source=new InsertInventorySnapshot(r.Source);var target=new InsertInventorySnapshot(r.Inventory);
            InventoryTransaction? src=null,dst=null;
            var steps=source.Capture().Concat(target.Capture())
                .Concat(InventoryTransaction.CaptureSteps(r.Source,r.Preserve,t=>src=t,altPressed:new()))
                .Concat(InventoryTransaction.CaptureSteps(r.Inventory,r.Preserve,t=>dst=t,altPressed:r.Pressed));
            using var capture=steps.GetEnumerator();
            var budget=new CaptureFrameBudget();bool done=false;
            while(!done)
            {
                Exception? failure=null;
                try
                {
                    if(!Eligible(r))throw new OperationCanceledException();
                    if(budget.BeginFrame(UnityEngine.Time.unscaledDeltaTime*1000d,false,UnityEngine.Input.mouseScrollDelta.y!=0))
                    {
                        try{do{done=!capture.MoveNext();}while(!done&&capture.Current!=1&&budget.CanContinue());}
                        finally{budget.EndFrame();}
                    }
                }
                catch(Exception ex){failure=ex;}
                if(failure!=null){Failed(failure);yield break;}
                if(!done)yield return 0;
            }
            System.Threading.Tasks.Task<AltCrossPlan?>? task=null;
            AltCrossTransfer? transfer=null;
            Exception? prep=null;
            try
            {
                source.AssertOriginal();target.AssertOriginal();
                transfer=InventoryTransaction.PrepareAltCross(src!,dst!,r.Item,r.Target,source,target);
                if(transfer!=null)
                {
                    var input=transfer.Input;bool vanilla=r.VanillaOrientation;
                    task=GameWork.Run(host=>
                    {
                        using var linked=CancellationTokenSource.CreateLinkedTokenSource(host,requestToken);
                        return input.Solve(vanilla,linked.Token);
                    });
                    _worker=task;
                }
            }
            catch(Exception ex){prep=ex;}
            if(prep!=null){Failed(prep);yield break;}
            if(task==null){NoLayout();yield break;}
            while(!task.IsCompleted)yield return 0;
            try
            {
                var plan=task.GetAwaiter().GetResult();
                if(!Eligible(r))throw new OperationCanceledException();
                if(plan==null){NoLayout();yield break;}
                transfer!.Commit(plan,()=>Eligible(r));
                ArrangeFeedback.Notice("已按指定位置摆放。","Placed at the requested position.");
            }
            catch(Exception ex){Failed(ex);}
        }
        finally
        {
            _requestCancellation=null;_running=false;
            if(_worker?.IsCompleted==true){if(_worker.IsFaulted)_=_worker.Exception;_worker=null;}
        }
    }
}

internal sealed record AltCrossPlan(IReadOnlyList<Placement> Source,IReadOnlyList<Placement> Target,string[] Returned);
internal sealed record AltCrossInput(LayoutProblem Source,Placement[] SourceOriginal,LayoutProblem Target,
    Placement[] TargetOriginal,Placement Anchor,LayoutItem[] Blockers)
{
    internal static LayoutProblem Without(LayoutProblem p,HashSet<string> ids)=>new(){Width=p.Width,Height=p.Height,Usable=p.Usable,
        Fixed=p.Fixed.Where(f=>!ids.Contains(f.StableId)).ToArray(),Items=p.Items.Where(i=>!ids.Contains(i.StableId)).ToArray(),CategoryOrder=p.CategoryOrder};
    internal AltCrossPlan? Solve(bool vanilla,CancellationToken token)
    {
        var local=FixedPlacementSearch.Incoming(Target,TargetOriginal,Anchor);
        if(local==null)return null; // An original fixed item or a disabled cell cannot move.
        if(local.Solve(vanilla,token) is {} fitted)return new(SourceOriginal,fitted.Movables,Array.Empty<string>());
        token.ThrowIfCancellationRequested();
        if(Blockers.Length==0)return null;
        var ids=Blockers.Select(x=>x.StableId).ToHashSet(StringComparer.Ordinal);
        var leaving=ids.Select(id=>id.Substring("alt-return:".Length)).ToHashSet(StringComparer.Ordinal);
        var remaining=TargetOriginal.Where(p=>!leaving.Contains(p.StableId)).ToArray();
        var reduced=FixedPlacementSearch.Incoming(Without(Target,leaving),remaining,Anchor);
        if(reduced==null||!Native34Solver.ValidateLayout(reduced.Problem,remaining))return null;
        var source=InsertPlanner.Plan(Source,SourceOriginal,Blockers,()=>token.IsCancellationRequested);
        return source.Complete&&source.IncomingIds.Length==ids.Count&&ids.SetEquals(source.IncomingIds)
            ?new(source.Placements,remaining,source.IncomingIds):null;
    }
}

internal sealed partial class InventoryTransaction
{
    internal static AltCrossTransfer? PrepareAltCross(InventoryTransaction source,InventoryTransaction target,GameItem dragged,
        GridShape shape,InsertInventorySnapshot originalSource,InsertInventorySnapshot originalTarget)
    {
        var draggedMember=source._capturedModels.Single(x=>ReferenceEquals(x.Item,dragged));
        string id=draggedMember.Model.StableId;
        var excluded=new HashSet<string>(StringComparer.Ordinal){id};
        var mask=ReadNativeMask(shape);
        string anchorId="alt-drag:"+id;
        var anchor=new Placement(anchorId,shape.minX+mask.OffsetX-target._originX,shape.minY+mask.OffsetY-target._originY,
            shape.orientation,mask.Mask,"~fixed",mask.Mask.Width>mask.Mask.Height);
        var blocking=FixedPlacementController.Blockers(target._inventory,dragged,shape).ToHashSet();
        var transferItems=new Dictionary<string,GameItem>(StringComparer.Ordinal);
        var blockers=new List<LayoutItem>();
        foreach(var m in target._capturedModels.Where(m=>blocking.Contains(m.Item)))
        {
            if(!m.Movable)return null;
            string incomingId="alt-return:"+m.Model.StableId;
            var captured=m.Model;
            blockers.Add(new LayoutItem{StableId=incomingId,ItemId=captured.ItemId,PrimaryCategory=captured.PrimaryCategory,
                Categories=captured.Categories,Orientations=new[]{new Orientation(captured.OriginalOrientation,captured.OriginalMask!,false)}});
            transferItems.Add(incomingId,m.Item);
        }
        var input=new AltCrossInput(AltCrossInput.Without(source.Problem,excluded),source.OriginalPlacements.Where(p=>p.StableId!=id).ToArray(),
            target.Problem,target.OriginalPlacements.ToArray(),anchor,blockers.ToArray());
        var sourceItems=source._capturedModels.Where(m=>m.Movable&&!ReferenceEquals(m.Item,dragged))
            .ToDictionary(m=>m.Model.StableId,m=>m.Item,StringComparer.Ordinal);
        foreach(var p in transferItems)sourceItems.Add(p.Key,p.Value);
        var targetItems=target._capturedModels.Where(m=>m.Movable).ToDictionary(m=>m.Model.StableId,m=>m.Item,StringComparer.Ordinal);
        return new(input,originalSource,originalTarget,sourceItems,targetItems,dragged,shape.Clone());
    }
}
