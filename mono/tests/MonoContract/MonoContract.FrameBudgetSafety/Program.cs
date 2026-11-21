using SmartInventoryArrange;
using SmartInventoryArrange.Core;
using Il2Cpp;
using UnityEngine;
using MelonLoader;
int checks=0;
void Check(bool value,string label){checks++;if(!value)throw new Exception(label);}
NativeIdentity.Initialize();MonoLog.Logger=new ModLog();
var mod=new SmartArrangeMonoMod();mod.Init(new());mod.OnEnable();
CaptureFrameClock.Reset();
Application.isFocused=true;
for(int i=0;i<21;i++)
{
    Input.Frame(); Time.unscaledDeltaTime=.02f;
    CaptureFrameClock.SampleIdle();
    Time.unscaledDeltaTime=.12f; CaptureFrameClock.SampleIdle();
}
double baseline=CaptureFrameClock.Baseline();
Check(Math.Abs(baseline-20)<.001,"baseline is a one-entry-per-frame idle median");
SmartArrangeMod.Busy=true;
for(int i=0;i<21;i++){Input.Frame(); Time.unscaledDeltaTime=.1f; CaptureFrameClock.SampleIdle();}
SmartArrangeMod.Busy=false;
Check(CaptureFrameClock.Baseline()==baseline,"busy frames do not enter idle baseline");
var adaptive=new CaptureFrameBudget(baseline);
void Observe(double delta,double expected,bool scrolling=false)
{
    Check(adaptive.BeginFrame(delta,false,scrolling)&&adaptive.BudgetMs==expected,"test.6 nine-sample budget sequence");
    adaptive.EndFrame();
}
for(int i=0;i<8;i++)Observe(30,4,true);
Check(!adaptive.BeginFrame(30,true,false),"drag neither captures nor contributes a sample");
Observe(double.NaN,4);
Observe(30,2);
for(int i=0;i<8;i++)Observe(30,2);
Observe(30,1);
for(int i=0;i<12;i++)Observe(10,1);
CaptureFrameClock.Reset(); Check(CaptureFrameClock.Baseline()==0,"scene reset clears idle baseline");
var budget=new CaptureFrameBudget();
Check(budget.BeginFrame(8,false,false)&&budget.BudgetMs==3,"fast frame gets 3ms");budget.EndFrame();
Check(budget.BeginFrame(16.667,false,false)&&budget.BudgetMs==2,"60Hz gets 2ms");budget.EndFrame();
Check(budget.BeginFrame(22,false,false)&&budget.BudgetMs==1,"busy frame gets 1ms");budget.EndFrame();
for(int k=0;k<10;k++)Check(!budget.BeginFrame(8,true,false),"drag yields without inventory read");
for(int cycle=0;cycle<2;cycle++){
 for(int k=0;k<3;k++)Check(!budget.BeginFrame(33,false,false),"slow frame deferred");
 Check(budget.BeginFrame(33,false,false)&&budget.BudgetMs==1,"low FPS starvation bounded");budget.EndFrame();
}
for(int k=0;k<3;k++)Check(!budget.BeginFrame(8,false,true),"scroll priority");
Check(budget.BeginFrame(8,false,true)&&budget.BudgetMs==1,"continuous scroll retains bounded progress");budget.EndFrame();
GameGridInventory Make(int n=12){var i=new GameGridInventory(40,20);for(int k=0;k<n;k++)i.Add(new GameItem{identifier="token",uniqueId=k+1,Name="Token",itemTypes=new(){"MATERIAL"},modifiedShape=GridShape.Rect(1,1,k%40,19-k/40)});return i;}
foreach(int count in new[]{0,1,65,189,300}){
 var inv=Make(count);int reads=GameItem.DisplayNameReads;var sync=InventoryTransaction.Capture(inv);int syncReads=GameItem.DisplayNameReads-reads;
 reads=GameItem.DisplayNameReads;InventoryTransaction? tx=null;int steps=0,barriers=0;
 foreach(var step in InventoryTransaction.CaptureSteps(inv,false,x=>tx=x)){steps++;if(step==1)barriers++;Check(inv.Validations==0,"capture never applies");}
 Check(steps==count*3+1&&barriers==1,"one step per native item phase plus atomic guard barrier");
 Check(GameItem.DisplayNameReads-reads==syncReads&&syncReads==3*count,"all old native reads retained");
 Check(GlobalArrangeController.ProblemSignature(sync.Problem)==GlobalArrangeController.ProblemSignature(tx!.Problem),"identical immutable problem");
 Check(Native34Solver.Key(sync.OriginalPlacements)==Native34Solver.Key(tx.OriginalPlacements)&&sync.SessionContext==tx.SessionContext,"identical identity/originals/context");
 int prior=GameItem.DisplayNameReads;Task.Run(tx.PrepareManaged).GetAwaiter().GetResult();Check(prior==GameItem.DisplayNameReads,"worker preparation no native reads");
}
var cases=new (string,Action<GameGridInventory>)[]{
 ("pose",i=>i.childItems[0].modifiedShape.minX=2),
 ("state",i=>i.childItems[0].Name="changed"),
 ("categories",i=>i.childItems[0].itemTypes.Add("FOOD")),
 ("removed",i=>i.childItems.RemoveAt(0)),
 ("added",i=>i.Add(new GameItem{identifier="added",modifiedShape=GridShape.Rect(1,1,30,1)})),
 ("parent",i=>i.childItems[0].parentInventory=new GameGridInventory()),
 ("geometry",i=>i.inventoryShape=GridShape.Rect(39,20)),
 ("eligibility",i=>i.CanSort=false),
 ("shape",i=>i.childItems[0].modifiedShape=GridShape.Rect(2,1,0,19)),
 ("duplicate",i=>i.childItems.Add(i.childItems[0]))};
foreach(var (name,mutate) in cases){var inv=Make();bool completed=false;using var steps=InventoryTransaction.CaptureSteps(inv,false,_=>completed=true).GetEnumerator();Check(steps.MoveNext(),"first capture step "+name);mutate(inv);bool rejected=false;try{while(steps.MoveNext()){};}catch(InvalidOperationException){rejected=true;}Check(rejected&&!completed&&inv.Validations==0,"reject cross-frame "+name);}
{
 var inv=Make();using var steps=InventoryTransaction.CaptureSteps(inv,false,_=>{}).GetEnumerator();steps.MoveNext();
 bool rejected=Task.Run(()=>{try{steps.MoveNext();return false;}catch(InvalidOperationException){return true;}}).GetAwaiter().GetResult();Check(rejected,"resuming native capture on worker rejected");
}
{
 var inv=Make();SmartArrangeMod.Run(inv);var routine=MelonCoroutines.Jobs.Single();routine.MoveNext();SmartArrangeMod.Lifecycle.Invalidate();MelonCoroutines.Drain();Check(!SmartArrangeMod.Busy&&inv.Validations==0&&ArrangeFeedback.CurrentNotice!.Outcome==ArrangeOutcome.Cancelled,"lifecycle cancellation during capture");
}
{
 var inv=Make();bool eligible=true;SmartArrangeMod.Run(inv,stillEligible:()=>eligible);var routine=MelonCoroutines.Jobs.Single();routine.MoveNext();eligible=false;MelonCoroutines.Drain();Check(!SmartArrangeMod.Busy&&inv.Validations==0&&ArrangeFeedback.CurrentNotice!.Outcome==ArrangeOutcome.Cancelled,"closed/rebound target rejected each capture frame");
}
{
 var inv=Make();SmartArrangeMod.Run(inv);var routine=MelonCoroutines.Jobs.Single();routine.MoveNext();((IDisposable)routine).Dispose();MelonCoroutines.Jobs.Clear();Check(!SmartArrangeMod.Busy&&inv.Validations==0,"disposing capture releases Busy without mutation");
}
// Preserve the existing temperature-only rebase even across capture frames.
{
 var inv=Make();foreach(var item in inv.childItems)item.state.dict["CONTAINER_TEMP_TAG"]=new(){identifier="CONTAINER_TEMP_TAG",valueDouble=25};
 InventoryTransaction? tx=null;using var steps=InventoryTransaction.CaptureSteps(inv,false,t=>tx=t).GetEnumerator();steps.MoveNext();
 inv.childItems[0].state.dict["CONTAINER_TEMP_TAG"].valueDouble=26;while(steps.MoveNext()){}
 Check(tx!=null&&inv.Validations==0&&inv.SlotChecks==inv.childItems.Count,"cross-frame thermal rebase retains native slot confirmation");
 tx!.AssertSnapshotCurrent();
}
// Stopping the host coroutine must not allow another request to race a worker.
{
 var inv=Make();SmartArrangeMod.Run(inv);var routine=MelonCoroutines.Jobs.Single();routine.MoveNext();
 var pending=new TaskCompletionSource<bool>();var field=typeof(SmartArrangeMod).GetField("_worker",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Static)!;
 field.SetValue(null,pending.Task);((IDisposable)routine).Dispose();MelonCoroutines.Jobs.Clear();
 Check(SmartArrangeMod.Busy&&inv.Validations==0,"disposed owner holds Busy until worker settles");
 SmartArrangeMod.Run(Make());Check(MelonCoroutines.Jobs.Count==0,"new request rejected during orphan worker");
 pending.SetResult(true);Check(!SmartArrangeMod.Busy,"completed orphan reclaimed without blocking");
}
mod.OnDisable();Console.WriteLine($"FRAME_BUDGET_SAFETY checks={checks}/{checks} nativeCallsRetained=True crossFrameMutationRejected=True workerNativeReads=0 budgetSoft=True noSpeculation=True exit=0");
