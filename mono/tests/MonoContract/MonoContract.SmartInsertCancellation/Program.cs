using HarmonyLib;
using Il2Cpp;
using MelonLoader;
using SmartInventoryArrange;
using SmartInventoryArrange.Core;
using UnityEngine;

public static class InsertCancellationProbe
{
    public static int Run()
    {
        var harmony=new Harmony("codex.sia.insert-cancel.probe");
        try
        {
            bool modified=Environment.GetEnvironmentVariable("SIA_CANCEL_FIXED")!="0";
            var mod=new SmartArrangeMonoMod();mod.Init(new());mod.OnEnable();SettingsRuntime.SetAutoInsert(true);
            foreach(var patch in new[]{typeof(SmartInsertSingleDrop),typeof(SmartInsertDragStart),typeof(SmartInsertSplitBegin),typeof(SmartInsertSplitCreated),typeof(SmartInsertWorkerBarrier),typeof(SmartInsertCaptureBarrier)})harmony.CreateClassProcessor(patch).Patch();
            int id=70000;var results=new List<object>();
            GameItem Item(string name,int w,int h,int x=0,int y=0)=>new(){identifier=name,Name=name,uniqueId=++id,modifiedShape=GridShape.Rect(w,h,x,y),itemTypes=new(){"MATERIAL"}};
            int checks=0;void Check(bool condition,string label){checks++;if(!condition)throw new Exception(label);}
            foreach(string change in new[]{"stable","source-temperature","target-temperature","source-quantity","source-durability","temperature-confirmation-race","source-temperature-before-commit","target-temperature-before-commit","temperature-plus-durability","temperature-disabled","temperature-NaN","source-pose","source-anchored","source-categories","source-parent","source-identity","source-member-replacement","temperature-native-slot-rejected"})
            {
                MelonLogger.Lines.Clear();ArrangeUndo.Clear();ItemMouseDragHandler.current=null;
                var source=new GameGridInventory(8,8);var target=new GameGridInventory(4,2);
                target.Add(Item("bar",2,1,1,0));target.Add(Item("bar",2,1,1,1));
                var incoming=Item("pistol",2,2);source.Add(incoming);
                var passive=Item("unrelated-bottle",1,1,6,6);source.Add(passive);
                var observed=change.StartsWith("target-temperature",StringComparison.Ordinal)?target.childItems[0]:passive;
                observed.state.dict[TemperatureDriftGuard.TemperatureTag]=new(){identifier=TemperatureDriftGuard.TemperatureTag,valueDouble=20};
                observed.state.dict["DURABILITY_TAG"]=new(){identifier="DURABILITY_TAG",valueInt=10};
                WindowsHandler.current=new();foreach(var inv in new[]{source,target})WindowsHandler.current.visibleWindows.Add(new(){Visible=true,childElement=inv});
                bool injected=false;
                MelonLogger.BeforeMsg=line=>
                {
                    string trigger=change.EndsWith("before-commit",StringComparison.Ordinal)?"Smart insert transfer snapshots before commit.":"Smart insert transfer snapshots captured.";
                    if(injected||line!=trigger)return;
                    injected=true;
                    if(change.Contains("temperature"))observed.state.dict[TemperatureDriftGuard.TemperatureTag].valueDouble=21;
                    if(change=="source-quantity")passive.unitCount=2;
                    if(change is "source-durability" or "temperature-plus-durability")observed.state.dict["DURABILITY_TAG"].valueInt=9;
                    if(change=="temperature-confirmation-race")source.OnSlotCheck=()=>observed.state.dict[TemperatureDriftGuard.TemperatureTag].valueDouble++;
                    if(change=="temperature-disabled")observed.state.dict[TemperatureDriftGuard.TemperatureTag].valueEnabled=false;
                    if(change=="temperature-NaN")observed.state.dict[TemperatureDriftGuard.TemperatureTag].valueDouble=double.NaN;
                    if(change=="source-pose")passive.modifiedShape.minX--;
                    if(change=="source-anchored")passive.Pinned=true;
                    if(change=="source-categories")passive.itemTypes.Add("ENERGY_CELL");
                    if(change=="source-parent")passive.parentInventory=null;
                    if(change=="source-identity")passive.uniqueId++;
                    if(change=="source-member-replacement"){source.childItems.Remove(passive);source.Add(Item("replacement",1,1,6,6));}
                    if(change=="temperature-native-slot-rejected")source.RejectSlot=true;
                };
                ItemMouseDragHandler.current=new(){currentItem=incoming,lastInventory=target,currentRemove=1,IsDraggingItem=true};ItemMouseDragHandler.current.EndDrag();
                SmartInsertController.Tick();MelonCoroutines.Drain();MelonLogger.BeforeMsg=null;
                bool inserted=ReferenceEquals(incoming.parentInventory,target),expected=change=="stable"||modified&&(change is "source-temperature" or "target-temperature" or "source-temperature-before-commit" or "target-temperature-before-commit");
                if(!injected||inserted!=expected)throw new Exception($"{change}: injected={injected}, inserted={inserted}, expected={expected}; "+string.Join("\n",MelonLogger.Lines));
                if(change.Contains("temperature")&&observed.state.dict[TemperatureDriftGuard.TemperatureTag].valueDouble<21)throw new Exception("Temperature overwritten");
                results.Add(new{change,inserted,outcome=SmartInsertController.LastOutcome,logs=MelonLogger.Lines.ToArray(),apiDoubles=true,UnityGameLaunched=false});
                Check(source.childItems.Contains(passive)||change=="source-member-replacement","unrelated source instance not removed");
                if(!inserted)
                {
                    Check(MelonLogger.Lines.Any(l=>l.Contains("SIA_SORT_ERROR BEGIN")&&l.Contains("category=cancelled")&&l.Contains("SIA_SORT_ERROR END")),"all cancellation reasons in complete searchable block "+change);
                    Check(MelonLogger.Lines.Any(l=>l.StartsWith("SIA_INSERT_CANCEL",StringComparison.Ordinal)&&l.Contains("stage=")&&l.Contains("reason=")&&l.Contains("field=")),"cancel summary names stage/field "+change);
                    Check(target.childItems.Count==2,"rejected state changes never move residents "+change);
                }
                if(change.EndsWith("before-commit",StringComparison.Ordinal))Check(MelonLogger.Lines.Any(l=>l.Contains("stage=insert-before-plan")&&l.Contains("decision=temperature-only-rebase")),"post-capture thermal drift revalidated at commit boundary");
                Console.WriteLine($"INSERT_CANCEL_CASE change={change} inserted={inserted} outcome={SmartInsertController.LastOutcome} expected={expected} exit=0");
            }
            // A deterministic barrier pauses only the detached worker. Native
            // reads, planning, cancellation and queue ownership stay production.
            MelonLogger.Lines.Clear();ArrangeUndo.Clear();var firstSource=new GameGridInventory(8,8);var sharedTarget=new GameGridInventory(4,2);
            sharedTarget.Add(Item("bar",2,1,1,0));sharedTarget.Add(Item("bar",2,1,1,1));
            var first=Item("first",2,2);var newest=Item("newest",1,1,6,0);firstSource.Add(first);firstSource.Add(newest);
            WindowsHandler.current=new();foreach(var inv in new[]{firstSource,sharedTarget})WindowsHandler.current.visibleWindows.Add(new(){Visible=true,childElement=inv});
            using(var gate=new System.Threading.ManualResetEventSlim())
            {
                SmartInsertWorkerBarrier.Gate=gate;SmartInsertWorkerBarrier.Entered.Reset();
                try
                {
                    ItemMouseDragHandler.current=new(){currentItem=first,lastInventory=sharedTarget,currentRemove=1};ItemMouseDragHandler.current.EndDrag();SmartInsertController.Tick();
                    var firstJob=MelonCoroutines.Jobs.Single();var wait=System.Diagnostics.Stopwatch.StartNew();
                    while(!SmartInsertWorkerBarrier.Entered.IsSet&&wait.ElapsedMilliseconds<15000){if(!firstJob.MoveNext())throw new Exception("Worker finished before barrier");System.Threading.Thread.Sleep(1);}
                    if(!SmartInsertWorkerBarrier.Entered.IsSet)throw new Exception("Detached worker did not reach barrier");
                    ItemMouseDragHandler.current=new(){currentItem=newest,lastInventory=sharedTarget,currentRemove=1};ItemMouseDragHandler.current.EndDrag();
                    if(SmartInsertController.PendingCount!=1)throw new Exception("Newest drop was not queued");
                    if(!firstJob.MoveNext())throw new Exception("Blocked worker unexpectedly completed");
                    int pending=SmartInsertController.PendingCount;
                    if(pending!=(modified?1:0))throw new Exception("Expired worker pending ownership mismatch: "+pending);
                    gate.Set();SmartInsertWorkerBarrier.Gate=null;MelonCoroutines.Drain();
                    if(!ReferenceEquals(first.parentInventory,firstSource))throw new Exception("Expired first drop was committed");
                    SmartInsertController.Tick();MelonCoroutines.Drain();bool latestInserted=ReferenceEquals(newest.parentInventory,sharedTarget);
                    if(latestInserted!=modified||SmartInsertController.PendingCount!=0||SmartInsertController.Busy)throw new Exception("Newest drop result mismatch");
                    results.Add(new{change="newest-drop-supersedes-worker",pendingPreserved=pending==1,latestInserted,logs=MelonLogger.Lines.ToArray(),apiDoubles=true,UnityGameLaunched=false});
                    Console.WriteLine($"INSERT_SUPERSESSION PASS pendingPreserved={pending==1} latestInserted={latestInserted} expiredFirstUntouched=True checks=6/6 exit=0");
                }
                finally{gate.Set();SmartInsertWorkerBarrier.Gate=null;}
            }
            File.WriteAllText(Environment.GetEnvironmentVariable("SIA_MONO_TEST_OUTPUT")!,SmartInventoryArrange.Serialization.GameJson.Serialize(results));
            // Rejections before a coroutine starts used to disappear entirely.
            MelonLogger.Lines.Clear();var queuedSource=new GameGridInventory(4,4);var queuedTarget=new GameGridInventory(4,4);var queuedItem=Item("queued",1,1);queuedSource.Add(queuedItem);
            WindowsHandler.current=new();var sourceWindow=new PixelWindow{Visible=true,childElement=queuedSource};var targetWindow=new PixelWindow{Visible=true,childElement=queuedTarget};WindowsHandler.current.visibleWindows.AddRange(new[]{sourceWindow,targetWindow});
            SmartInsertController.Queue(SmartInsertController.Capture(queuedTarget,new[]{(queuedItem,1)})!);targetWindow.Hide();SmartInsertController.Tick();
            Check(ReferenceEquals(queuedItem.parentInventory,queuedSource)&&!SmartInsertController.Busy,"queued closed target untouched");
            Check(MelonLogger.Lines.Any(l=>l.Contains("stage=queued")&&l.Contains("target-closed-or-rebound")),"queued expiry includes exact reason");
            targetWindow.Visible=true;MelonLogger.Lines.Clear();SmartInsertController.Queue(SmartInsertController.Capture(queuedTarget,new[]{(queuedItem,1)})!);SmartInsertController.Cancel("new-drag");
            Check(SmartInsertController.PendingCount==0&&MelonLogger.Lines.Any(l=>l.Contains("stage=queued")&&l.Contains("reason=new-drag")),"pending supersession logged even without Tick or coroutine");
            // Enough total cells but no legal shape: actual search statistics
            // must survive a no-layout result rather than being replaced by 0.
            MelonLogger.Lines.Clear();var blocked=new GameGridInventory(3,3);var divider=Item("divider",1,3,1,0);divider.Pinned=true;blocked.Add(divider);var square=Item("square",2,2,1,1);queuedSource.Add(square);
            WindowsHandler.current.visibleWindows.Clear();WindowsHandler.current.visibleWindows.AddRange(new[]{sourceWindow,new PixelWindow{Visible=true,childElement=blocked}});
            ItemMouseDragHandler.current=new(){currentItem=square,lastInventory=blocked,currentRemove=1};ItemMouseDragHandler.current.EndDrag();SmartInsertController.Tick();MelonCoroutines.Drain();
            Check(ReferenceEquals(square.parentInventory,queuedSource)&&SmartInsertController.LastOutcome=="no-layout","geometrically impossible union leaves source unchanged");
            Check(MelonLogger.Lines.Any(l=>l.StartsWith("Smart insert:",StringComparison.Ordinal)&&l.Contains("outcome=no-layout")&&l.Contains("attempts=0")&&l.Contains("stop=necessary-local")),"proven immovable divider stops before global attempts");
            MelonLogger.Lines.Clear();SmartInsertController.Queue(SmartInsertController.Capture(blocked,new[]{(square,1)})!);SmartInsertController.Tick();
            var coroutine=MelonCoroutines.Jobs.Single();
            // Without a deterministic slice boundary this tiny capture can
            // finish in one tick, starting the worker before disposal instead.
            SmartInsertCaptureBarrier.Yield=true;
            try{Check(coroutine.MoveNext()&&SmartInsertCaptureBarrier.Yielded,"capture yields before host disposal");}
            finally{SmartInsertCaptureBarrier.Yield=false;((IDisposable)coroutine).Dispose();MelonCoroutines.Jobs.Clear();}
            Check(!SmartInsertController.Busy&&ReferenceEquals(square.parentInventory,queuedSource),"host disposal releases capture without transferring");
            Check(MelonLogger.Lines.Any(l=>l.Contains("SIA_INSERT_CANCEL")&&l.Contains("stage=capture")&&l.Contains("host-coroutine-disposed")),"host disposal retains cancellation reason");
            mod.OnDisable();Console.WriteLine($"INSERT_CANCELLATION_SAFETY PASS cases=18/18 checks={checks}/{checks} nativeSlotConfirmation=True genuineChangesRejected=True queuedReasons=True UnityGameLaunched=False exit=0");return 0;
        }
        catch(Exception e){Console.WriteLine(e);return 1;}
        finally{MelonLogger.BeforeMsg=null;harmony.UnpatchAll(harmony.Id);}
    }
}

[HarmonyPatch(typeof(InsertInventorySnapshot),nameof(InsertInventorySnapshot.Capture))]
internal static class SmartInsertCaptureBarrier
{
    internal static bool Yield,Yielded;
    private static void Postfix(ref IEnumerable<int> __result)
    {
        if(Yield)__result=OneCaptureSlice(__result);
    }
    private static IEnumerable<int> OneCaptureSlice(IEnumerable<int> real)
    {
        using var steps=real.GetEnumerator();
        if(steps.MoveNext())
        {
            Yielded=true;
            yield return 1; // production CaptureFrameBudget's explicit yield sentinel
        }
        while(steps.MoveNext())yield return steps.Current;
    }
}

[HarmonyPatch(typeof(InsertPlanner),"Plan",new[]{typeof(LayoutProblem),typeof(IReadOnlyList<Placement>),typeof(IReadOnlyList<LayoutItem>),typeof(Func<bool>),typeof(int),typeof(Cell?),typeof(InsertPlanner.Pass),typeof(InsertWork.Page),typeof(int)})]
internal static class SmartInsertWorkerBarrier
{
    internal static System.Threading.ManualResetEventSlim? Gate;
    internal static readonly System.Threading.ManualResetEventSlim Entered=new();
    private static void Prefix()
    {
        var gate=Gate;if(gate==null||Environment.CurrentManagedThreadId==GameItem.NativeThread)return;
        Entered.Set();if(!gate.Wait(20000))throw new TimeoutException("Test-only detached worker barrier timed out");
    }
}
