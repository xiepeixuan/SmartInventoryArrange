using SmartInventoryArrange.Core;
using SmartInventoryArrange.Core.BatchRouting;

namespace SmartInventoryArrange;

internal sealed partial class ClosedInsertOperation
{
    // The planner supplies coordinates and object references, never permission.
    // A move from a warehouse page is a whole existing instance; an incoming
    // item is accepted only in the exact requested amount.
    internal sealed record CrossPageLanding(GameItem Item,GameGridInventory From,GameGridInventory To,
        int Units,Placement? Pose,GameItem? Receiver);
    internal sealed record CrossPageReceipt(InsertUndo Undo,IReadOnlyList<CrossPageLanding> Existing,
        IReadOnlyList<CrossPageLanding> Arrivals);

    internal void FinishCrossPageWitness(CrossPageReceipt receipt)
    {
        if(_request.ContentRoute is not {} route||route.Posted)return;
        route.CrossPageChanges=receipt.Existing.Select(x=>(Display(x.Item),_scope.Pages.Single(p=>ReferenceEquals(p.Grid,x.To)).Tab)).ToArray();
        foreach(var incoming in receipt.Arrivals)
        {
            route.Received(incoming.To,false);
            route.AcceptedUnits+=incoming.Units;
        }
        route.UndoSealed=true;
        CompleteRouting(route,_request with{Undo=receipt.Undo},true);
        Success=true;
        static string Display(GameItem item)
        {
            try{return item.GetDisplayName(false)??item.identifier;} catch{return item.identifier;}
        }
    }

    internal CrossPageReceipt? TryCommitCrossPageWitness(CrossPageNativeAdmission admission,
        IReadOnlyList<CrossPageLanding> relocations,IReadOnlyList<CrossPageLanding> arrivals,
        InsertInventorySnapshot[] before,int fixedRevision,Func<bool> eligible,Func<bool> charge,long allowance)
        =>TryCommitCrossPageWitnessCore(admission,relocations,arrivals,before,fixedRevision,eligible,charge,allowance,null);

    private CrossPageReceipt? TryCommitCrossPageWitnessCore(CrossPageNativeAdmission admission,
        IReadOnlyList<CrossPageLanding> relocations,IReadOnlyList<CrossPageLanding> arrivals,
        InsertInventorySnapshot[] before,int fixedRevision,Func<bool> eligible,Func<bool> charge,long allowance,Page[]? planningPages)
    {
        NativeIdentity.AssertMainThread();
        if(allowance<=0||allowance>2_000_000||relocations.Count>3||arrivals.Count!=_request.Items.Length||
            arrivals.Count is <1 or >CrossPageBoard.MaxRequests||_scope.Pages.Length is <2 or >CrossPageBoard.MaxPages||
            _scope.Pages.Sum(p=>(long)p.Grid.inventoryShape.width*p.Grid.inventoryShape.height)>CrossPageBoard.MaxCells||
            _scope.Pages.Sum(p=>p.Grid.childItems.Count)>CrossPageBoard.MaxObjects-arrivals.Count||
            !_scope.Current(requireReady:true)||!admission.AllowsWarehouse(_scope)||!admission.TopologyCurrent(charge)||
            fixedRevision!=FixedRules.Revision||!eligible())return null;

        var targets=_scope.Pages.ToDictionary(p=>p.Grid);
        var touched=new HashSet<GameGridInventory>();
        var sources=new HashSet<GameItem>();
        var owners=new HashSet<GameItem>();
        var actions=new List<Landing>(relocations.Count+arrivals.Count);
        var pages=new Dictionary<GameGridInventory,Page>();
        var dummy=new InsertWork(0);
        int weight=0,ink=0;
        foreach(var move in relocations)
        {
            if(!charge()||!targets.ContainsKey(move.From)||!targets.ContainsKey(move.To)||
                !owners.Add(move.Item)||move.Units!=move.Item.unitCount||!admission.AllowsItemMove(move.Item,move.From,move.To,charge)||
                !CrossPageNativeAdmission.MayMoveWhole(move.Item,move.From,move.To))return null;
            if(move.Pose is {} pose&&pose.GameOrientation!=move.Item.modifiedShape.orientation)return null;
            weight+=move.Item.itemTypes.Contains("FIREARM")?3:1;ink+=move.Item.GetModifiedItemSize();
            touched.Add(move.From);touched.Add(move.To);
            var item=new SmartInsertItem(move.Item,move.From,move.Units,move.Units,UndoInventory.Geometry(move.Item.modifiedShape),
                "cross:"+move.Item.uniqueId,new OpenInventories.Target(move.From,""));
            if(!ToAction(move,item))return null;
        }
        if(relocations.Any(m=>m.Receiver!=null&&owners.Contains(m.Receiver)))return null;
        foreach(var move in arrivals)
        {
            if(!charge()||owners.Contains(move.Item)||!sources.Add(move.Item)||!targets.ContainsKey(move.To))return null;
            var item=_request.Items.FirstOrDefault(i=>ReferenceEquals(i.Item,move.Item));
            if(item==null||targets.ContainsKey(move.From)||!ReferenceEquals(item.Source,move.From)||move.Units!=item.Amount||
                !GeneralHelper.MayPlayerInsertInto(move.To)||!move.To.MayHaveValidInventorySlot(move.Item)||!ToAction(move,item))return null;
            touched.Add(move.To);
        }
        if(weight>3||touched.Count>3||ink<0||touched.Count==0)return null;
        int min=int.MaxValue;
        foreach(var grid in touched)
        {
            var s=grid.inventoryShape;
            if(!charge())return null;
            int usable=0;
            for(int y=0;y<s.height;y++)for(int x=0;x<s.width;x++)
            {
                if(!charge())return null;
                if(s.Get(x+s.minX,y+s.minY)==0)usable++;
            }
            min=Math.Min(min,usable);
        }
        if(ink*100L>min*15L)return null;
        var needed=touched.Concat(_request.Items.Select(i=>i.Source)).ToHashSet();
        if(before.Length!=needed.Count||before.Any(x=>!needed.Remove(x.Inventory)))return null;
        foreach(var snapshot in before)snapshot.AssertOriginal("cross-page-witness");
        if(!eligible()||fixedRevision!=FixedRules.Revision)return null;
        var journal=new InsertUndo{SuppressPublication=_request.Undo.SuppressPublication};
        journal.RequireMemberOrder(before);
        var op=new ClosedInsertOperation(_request with{Undo=journal});
        try
        {
            op.Commit(actions,null,before,eligible,experimentalBytes:allowance,crossing:owners);
            return new CrossPageReceipt(journal,relocations,arrivals);
        }
        catch(BatchRestored){return null;}

        bool ToAction(CrossPageLanding landing,SmartInsertItem item)
        {
            if(landing.Units<=0||landing.Pose==null&&landing.Receiver==null||landing.Pose!=null&&landing.Receiver!=null)return false;
            if(landing.Receiver!=null&&(owners.Contains(landing.Receiver)||ReferenceEquals(landing.Receiver,landing.Item)))return false;
            if(!pages.TryGetValue(landing.To,out var page))
            {
                page=planningPages?.FirstOrDefault(x=>ReferenceEquals(x.Target.Grid,landing.To))??
                    new Page(targets[landing.To],dummy,arrivals.Count);
                pages.Add(landing.To,page);
            }
            // Commit validates the explicit Pose against the actual native slot;
            // it never consumes a search model or asks for another orientation.
            actions.Add(new Landing(page,new Incoming(item,null!,item.Amount),landing.Units,landing.Pose,landing.Receiver));
            return true;
        }
    }
}
