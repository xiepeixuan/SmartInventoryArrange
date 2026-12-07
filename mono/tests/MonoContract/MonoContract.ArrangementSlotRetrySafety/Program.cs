using Il2Cpp;
using MelonLoader;
using SmartInventoryArrange;
using UnityEngine;

public static class ArrangementSlotRetryChecks
{
    private sealed class Inventory
    {
        internal readonly GameGridInventory Grid=new(10,8);
        internal readonly GameItem[] Items;
        internal readonly Dictionary<GameItem,string> Original;
        internal Inventory()
        {
            // Same ItemId, different instance IDs; a pin must not become a rule for the entire type.
            Items=Enumerable.Range(0,7).Select(i=>new GameItem
            {
                uniqueId=31000+i,unitCount=i+1,identifier="wine_fixture",Name="Wine fixture",itemTypes=new(){"MATERIAL"},
                modifiedShape=GridShape.Rect(1,1,9-i,7)
            }).ToArray();
            foreach(var item in Items)Grid.Add(item);
            Original=Items.ToDictionary(i=>i,i=>UndoInventory.Geometry(i.modifiedShape));
        }
        internal bool OriginalPose(GameItem item,GridShape pose)=>Original[item]==UndoInventory.Geometry(pose);
        internal bool AtHome(GameItem item)=>OriginalPose(item,item.modifiedShape);
        internal bool Restored=>Grid.childItems.SequenceEqual(Items)&&Items.All(i=>ReferenceEquals(i.parentInventory,Grid)&&AtHome(i)&&i.unitCount==i.uniqueId-30999);
        internal void RejectMoved(int count)
        {
            Grid.SlotAllows=(item,pose)=>item.uniqueId>=31000+count||OriginalPose(item,pose);
        }
    }

    public static int Run()
    {
        var mod=new SmartArrangeMonoMod();mod.Init(new());mod.OnEnable();
        int checks=0;
        void Check(bool ok,string name){checks++;if(!ok)throw new Exception(name);Console.WriteLine("PASS "+name);}
        void Reset(bool preserve=false,bool noRotate=false)
        {
            PostInsertArrange.Clear();ArrangeUndo.Clear();ArrangeFeedback.ResetTransient();MelonLogger.Lines.Clear();
            SettingsRuntime.SetDefaultOrientation(noRotate);SettingsRuntime.SetShortcutPreserve(preserve);
            SettingsRuntime.SetNotifications(true);SettingsRuntime.SetArrangeAfterInsert(true);
            Application.isFocused=true;Application.systemLanguage=SystemLanguage.English;GameLanguage.Reset();
            EmporiumEntry.Instance=null;ItemMouseDragHandler.current=null;
        }
        ArrangeOutcome Sort(Inventory f,bool preserve=false)
        {
            SmartArrangeMod.Run(f.Grid,preserve);
            MelonCoroutines.Drain();
            if(SmartArrangeMod.Busy)throw new Exception("A completed sort retained Busy.");
            return ArrangeFeedback.CurrentNotice?.Outcome??ArrangeOutcome.Running;
        }
        int Log(string name)=>MelonLogger.Lines.Count(l=>l.Contains(name,StringComparison.Ordinal));
        try
        {
            foreach(bool preserve in new[]{false,true})
            {
                Reset(preserve,noRotate:preserve);
                var f=new Inventory();f.RejectMoved(1);
                Check(Sort(f,preserve)==ArrangeOutcome.Applied, preserve?"keep-in-place retries":"smart arrangement retries");
                Check(f.AtHome(f.Items[0])&&f.Items.Skip(1).Any(i=>!f.AtHome(i)),"pin preserves exact instance; same ItemId siblings still move");
                Check(Log("SIA_SORT_SLOT_REJECT")==1&&Log("SIA_SORT_ERROR")==0&&
                    MelonLogger.Lines.Any(l=>l.Contains("item=wine_fixture")&&l.Contains("target=")&&l.Contains("decision=pinned")),
                    "native denial reports item ID and target; no terminal error");
                Check(f.Grid.Recomputes==2,"verified rollback refresh and one successful commit refresh");
                Check(ArrangeFeedback.ToastText(true).Contains("1 件物品因游戏或其他模组的限制留在原位")&&
                    ArrangeFeedback.ToastText(false).Contains("1 item stayed in place"),"Chinese and English success notice");
                Application.systemLanguage=SystemLanguage.Russian;
                Check(ArrangeFeedback.OverlayText(SmartInsertFeedback.Now+1).Contains("Предметы, оставленные на месте"),"Russian success notice");
                f.Grid.SlotAllows=null;
                Check(ArrangeUndo.Start(f.Grid),"successful retry produces normal undo");MelonCoroutines.Drain();
                Check(f.Restored,"undo jointly restores all captured poses and quantities");
            }

            Reset();var multiple=new Inventory();multiple.RejectMoved(3);
            Check(Sort(multiple)==ArrangeOutcome.Applied&&Log("decision=pinned")==3&&multiple.Items.Take(3).All(multiple.AtHome)&&
                multiple.Items.Skip(3).Any(i=>!multiple.AtHome(i)),"three consecutive denials are retried and pinned");
            Check(multiple.Grid.Recomputes==4,"three rollback refreshes and one successful commit refresh");

            Reset();var cap=new Inventory();cap.RejectMoved(4);
            Check(Sort(cap)==ArrangeOutcome.Failed&&Log("decision=pinned")==3&&Log("decision=limit")==1&&cap.Restored&&
                cap.Grid.Recomputes==4&&!ArrangeUndo.Start(cap.Grid),"fourth denial stops and leaves a verified original layout and no undo entry");

            Reset();var rollbackFailure=new Inventory();rollbackFailure.RejectMoved(1);
            rollbackFailure.Grid.OnValidate=()=>throw new Exception("injected rollback Validate failure");
            Check(Sort(rollbackFailure)==ArrangeOutcome.Failed&&Log("decision=rollback-not-verified")==1&&
                Log("decision=pinned")==0&&rollbackFailure.Grid.Validations==1,"failed rollback stops without retry");

            Reset();var preflight=new Inventory();
            preflight.Grid.ShapeAllows=(_,_)=>false;
            Check(Sort(preflight)==ArrangeOutcome.Failed&&Log("SIA_SORT_SLOT_REJECT")==0&&preflight.Restored&&
                preflight.Grid.SlotChecks==0&&preflight.Grid.Validations==0,"collision precheck is ineligible for retry");

            Reset();var exception=new Inventory();
            exception.Grid.OnSlotCheck=()=>throw new Exception("injected native slot exception");
            Check(Sort(exception)==ArrangeOutcome.Failed&&exception.Restored&&Log("SIA_SORT_SLOT_REJECT")==0&&
                exception.Grid.Recomputes==1,"exception is not a negative slot answer");

            Reset();var originalDenied=new Inventory();
            originalDenied.Grid.SlotAllows=(item,_)=>item!=originalDenied.Items[0];
            Check(Sort(originalDenied)==ArrangeOutcome.Failed&&originalDenied.Restored&&Log("decision=original-slot-rejected")==1,
                "existing pose failing the same native check is not silently protected");

            Reset();var changed=new Inventory();changed.RejectMoved(1);
            changed.Grid.OnValidate=()=>changed.Items[1].unitCount++;
            Check(Sort(changed)==ArrangeOutcome.Failed&&Log("decision=restored-guard-rejected")==1&&Log("decision=pinned")==0&&
                changed.Items.All(changed.AtHome)&&changed.Items[1].unitCount==3,"external count change during recovery stops retry without reverting external quantity");

            Reset();var stale=new Inventory();
            stale.Grid.OnShapeCheck=()=>{stale.Grid.OnShapeCheck=null;stale.Items[^1].unitCount++;};
            Check(Sort(stale)==ArrangeOutcome.Failed&&stale.Grid.SlotChecks==0&&Log("SIA_SORT_SLOT_REJECT")==0&&
                stale.Items.All(stale.AtHome),"pre-stage snapshot expiry is not a slot rejection");

            Reset();var nativeInsert=new Inventory();nativeInsert.RejectMoved(1);
            var tx=InventoryTransaction.Capture(nativeInsert.Grid);
            var shifted=tx.OriginalPlacements.Select(p=>p with{Y=p.Y-1}).ToArray();
            try{tx.Apply(shifted);throw new Exception("ordinary insertion apply unexpectedly passed");}
            catch(InvalidOperationException ex)
            {
                Check(ex.GetType()==typeof(InvalidOperationException)&&nativeInsert.Restored&&tx.RollbackStatus=="restored-verified",
                    "insertion entry preserves its original failure and rollback, without arrangement retry");
            }

            Reset();var after=new Inventory();after.RejectMoved(1);
            EmporiumEntry.Instance=new(){invElement=after.Grid};
            SettingsRuntime.SetAfterInsertInventory(true);
            PostInsertArrange.RoutedReceipt(after.Grid,SmartArrangeMod.Lifecycle.Generation);
            for(int frame=0;frame<12&&(PostInsertArrange.PendingCount>0||PostInsertArrange.Active);frame++)
            {
                PostInsertArrange.Tick(SmartInsertFeedback.Now+1);
                MelonCoroutines.Drain();
            }
            Check(!PostInsertArrange.Active&&PostInsertArrange.PendingCount==0&&after.AtHome(after.Items[0])&&
                after.Items.Skip(1).Any(i=>!after.AtHome(i))&&Log("decision=pinned")==1&&Log("SIA_SORT_ERROR")==0,
                "automatic receiving page uses bounded retry and commits once");
            Check(ArrangeFeedback.ToastText(true).Contains("已整理 1 个容器")&&ArrangeFeedback.ToastText(false).Contains("1 item stayed in place"),
                "automatic batch success includes a restriction count");
            after.Grid.SlotAllows=null;
            Check(ArrangeUndo.Start(after.Grid),"automatic retry retains undo");MelonCoroutines.Drain();
            Check(after.Restored,"automatic undo restores exact post-receipt capture");
            Console.WriteLine($"ARRANGEMENT_SLOT_RETRY PASS checks={checks}");
            return 0;
        }
        finally{mod.OnDisable();}
    }
}
