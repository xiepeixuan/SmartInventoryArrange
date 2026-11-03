using SmartInventoryArrange;
using SmartInventoryArrange.Core;
using SmartInventoryArrange.Serialization;
using Il2Cpp;
using System.Reflection;
int checks=0;
void Check(bool value,string name){if(!value)throw new Exception(name);checks++;}
var tag=new StateTag("tag",false,"id",true,3,4,unchecked((int)0x80000000),unchecked((long)0x8000000000000000),false,"中文😀");
ItemStateSnapshot Snap(StateTag t)=>new("item|uid|stack|state","{\"order\":\"中文\"}",Array.AsReadOnly(new[]{t}));
var baseline=Snap(tag);_ = baseline.Fingerprint;_ = baseline.SessionToken;
var cache=new SnapshotStateReuse(new Dictionary<IntPtr,ItemStateSnapshot>{{new IntPtr(1),baseline}});
Check(ReferenceEquals(baseline,cache.Reuse(new IntPtr(1),Snap(tag with{}))),"new equal DTO reuses immutable baseline");
var variants=new[]{tag with{Key="other"},tag with{Missing=true},tag with{Identifier=null},tag with{Enabled=false},tag with{Int=4},tag with{Long=5},tag with{FloatBits=0},tag with{DoubleBits=0},tag with{Bool=true},tag with{Text=null}};
foreach(var changed in variants){var fresh=Snap(changed);Check(ReferenceEquals(fresh,cache.Reuse(new IntPtr(1),fresh)),"every raw field change misses");Check(ReferenceEquals(fresh,cache.Reuse(new IntPtr(1),Snap(changed with{}))),"equal changed value reuses only new immutable DTO");Check(fresh.Fingerprint==Snap(changed).Fingerprint,"strict fingerprint preserved");Check(ReferenceEquals(baseline,cache.Reuse(new IntPtr(1),baseline)),"return to original value is read and compared");}
foreach(var fresh in new[]{baseline with{Prefix="changed"},baseline with{OrderJson="{}"},baseline with{Tags=Array.Empty<StateTag>()},baseline with{Tags=new[]{tag,tag with{Key="extra"}}}}){Check(ReferenceEquals(fresh,cache.Reuse(new IntPtr(1),fresh)),"prefix/order/tag membership misses");cache.Reuse(new IntPtr(1),baseline);}
for(int n=2;n<1026;n++){var fresh=Snap(tag);Check(ReferenceEquals(fresh,cache.Reuse(new IntPtr(n),fresh)),"unknown instance never aliases");}
Check(cache.Count==1,"unknown instances do not grow transaction cache");
var otherBaseline=Snap(tag);var other=new SnapshotStateReuse(new Dictionary<IntPtr,ItemStateSnapshot>{{new IntPtr(1),otherBaseline}});Check(ReferenceEquals(otherBaseline,other.Reuse(new IntPtr(1),Snap(tag))),"same token in another transaction has isolated cache");
var input=new[]{tag};var immutable=new ItemStateSnapshot("x","{}",input);string old=immutable.Fingerprint;input[0]=tag with{Text="mutated"};Check(immutable.Fingerprint==old&&immutable.Tags[0]==tag,"caller array cannot mutate captured state");
Check(!ReferenceEquals(baseline,baseline with{OrderJson="new"})&&(baseline with{OrderJson="new"}).Fingerprint!=baseline.Fingerprint,"with clone does not inherit cached fingerprint");

// Actual production adapter code, using the same narrow headless native doubles
// as existing contracts. Full native reads must happen even on cache hits.
NativeIdentity.Initialize();MonoLog.Logger=new ModLog();
var inv=new GameGridInventory(8,5);var item=new GameItem{identifier="token",Name="Token",uniqueId=42,modifiedShape=GridShape.Rect(1,2,5,2),itemTypes=new(){"MATERIAL"}};
item.state.dict["raw"]=new(){identifier="raw",valueInt=7};inv.Add(item);
int before=GameItem.DisplayNameReads;var tx=InventoryTransaction.Capture(inv);int captureReads=GameItem.DisplayNameReads-before;
Check(captureReads==3,"initial state, instance ranking and capture-complete all read natively");
var nativeBaseline=(Dictionary<IntPtr,CapturedNativeState>)typeof(InventoryTransaction).GetField("_stateBaseline",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(tx)!;
var first=nativeBaseline.Values.Single();
for(int n=0;n<4;n++){int oldReads=GameItem.DisplayNameReads;tx.AssertSnapshotCurrent();Check(GameItem.DisplayNameReads==oldReads+1,"guard performs fresh display/features/state read");Check(ReferenceEquals(first,nativeBaseline.Values.Single()),"validation baseline stays unchanged");}
item.Name="changed";bool rejected=false;try{tx.AssertSnapshotCurrent();}catch(InvalidOperationException){rejected=true;}Check(rejected,"display name change rejects despite state tag equality");item.Name="Token";tx.AssertSnapshotCurrent();
item.state.dict["raw"].valueInt++;rejected=false;try{tx.AssertSnapshotCurrent();}catch(InvalidOperationException){rejected=true;}Check(rejected,"same native state reference with changed raw field rejects");item.state.dict["raw"].valueInt--;
int readsBeforeApply=GameItem.DisplayNameReads;
var target=tx.OriginalPlacements.Select(p=>p with{X=0,Y=0}).ToArray();tx.Apply(target);
Check(GameItem.DisplayNameReads==readsBeforeApply+5,"apply entry, both legacy verifies and both strict guards read all native fields including fingerprint suffix");
Check(inv.Validations==1&&inv.SlotChecks==1&&inv.ShapeChecks==1,"native commit validation not removed");
Check(item.modifiedShape.minX==0&&item.modifiedShape.minY==0,"commit completes with preserved checks");
Console.WriteLine($"STATE_REUSE_SAFETY checks={checks}/{checks} fullFieldEquality=True boundedPerTransaction=True freshNativeReads=True nativeChecks=True syntheticOnly=True exit=0");
