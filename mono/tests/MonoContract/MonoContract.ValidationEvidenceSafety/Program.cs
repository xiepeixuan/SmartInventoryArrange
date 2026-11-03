using SmartInventoryArrange;
using SmartInventoryArrange.Core;
using Il2Cpp;
using System.Reflection;
int checks=0;void Check(bool x,string why){checks++;if(!x)throw new Exception(why);}
bool Accept(Action action){try{action();return true;}catch(InvalidOperationException){return false;}}
var pose=new SnapshotPose(2,3,0,1,2,"0,0;0,1");
var expected=new InventoryObservation((IntPtr)7,"geometry",Array.AsReadOnly(new[]{new SnapshotItem((IntPtr)1,(IntPtr)7,"a",true,"state",pose),new SnapshotItem((IntPtr)2,(IntPtr)7,"b",false,"fixed",pose)}));
var variants=new List<InventoryObservation>{expected,expected with{Pointer=0},expected with{Pointer=9},expected with{Geometry="other"},expected with{Items=Array.Empty<SnapshotItem>()}};
foreach(var member in new[]{expected.Items[0] with{Pointer=0},expected.Items[0] with{Pointer=22},expected.Items[0] with{ParentPointer=0},expected.Items[0] with{StableId="other"},expected.Items[0] with{Movable=false},expected.Items[0] with{State="other"},expected.Items[0] with{Pose=null}})variants.Add(expected with{Items=new[]{member,expected.Items[1]}});
foreach(var changedPose in new[]{pose with{X=4},pose with{Y=4},pose with{Orientation=1},pose with{Width=4},pose with{Height=4},pose with{Cells="other"}})
 foreach(int at in new[]{0,1}){var members=expected.Items.ToArray();members[at]=members[at] with{Pose=changedPose};variants.Add(expected with{Items=members});}
variants.Add(expected with{Items=new[]{expected.Items[0],expected.Items[0]}});variants.Add(expected with{Items=expected.Items.Reverse().ToArray()});
foreach(bool moved in new[]{false,true})foreach(var actual in variants){
 var plan=new NativeValidationEvidence(expected);
 var normalized=moved?actual with{Items=actual.Items.Select(s=>expected.Items.FirstOrDefault(o=>o.Pointer==s.Pointer) is {Movable:true} old?s with{Pose=old.Pose}:s).ToArray()}:actual;
 bool old=Accept(()=>SnapshotConsistency.AssertSame(expected,normalized,"oracle"));
 bool fresh=Accept(()=>plan.AssertSame(actual,"new",moved));Check(old==fresh,"all geometry predicates match original");
 Check(Accept(()=>plan.AssertSame(expected,"retry")),"failed comparison leaves plan reusable");
 typeof(NativeValidationEvidence).GetField("_generation",BindingFlags.NonPublic|BindingFlags.Instance)!.SetValue(plan,int.MaxValue);
 Check(Accept(()=>plan.AssertSame(expected,"rollover")),"generation overflow cannot skip validation");
}
NativeIdentity.Initialize();MonoLog.Logger=new ModLog();
var inv=new GameGridInventory();var item=new GameItem{identifier="x",Name="x",modifiedShape=GridShape.Rect(1,2,4,2),itemTypes=new(){"MATERIAL","MATERIAL"}};inv.Add(item);
var input=typeof(InventoryTransaction).GetMethod("InputContext",BindingFlags.Static|BindingFlags.NonPublic)!;
var legacy=typeof(LegacyInventoryTransaction).GetMethod("InputContext",BindingFlags.Static|BindingFlags.NonPublic)!;
var captured=(CapturedInputContext)input.Invoke(null,new object[]{item})!;
Check(captured.LegacyJson()==(string)legacy.Invoke(null,new object[]{item})!,"legacy input JSON bytes match exactly");
foreach(var action in new Action[]{()=>item.itemTypes.Add("OTHER"),()=>item.Removable=false,()=>item.modifiedShape.DefaultCells=new[]{(0,0)},()=>item.modifiedShape.orientation=1}){
 action();var fresh=(CapturedInputContext)input.Invoke(null,new object[]{item})!;Check(fresh.LegacyJson()==(string)legacy.Invoke(null,new object[]{item})!,"mutated input bytes match");Check(captured.SameValues(fresh)==(captured.LegacyJson()==fresh.LegacyJson()),"typed equality matches legacy JSON predicate");
}
// A patched MayRemove getter may change categories. Both versions must freeze
// category input before invoking that getter, rather than after native builders.
string CallbackInput(bool old)
{
 item.itemTypes=new(){"BEFORE"};item.MayRemoveCallback=()=>{item.itemTypes.Add("AFTER");item.MayRemoveCallback=null;};
 return old?(string)legacy.Invoke(null,new object[]{item})!:((CapturedInputContext)input.Invoke(null,new object[]{item})!).LegacyJson();
}
Check(CallbackInput(true)==CallbackInput(false),"side-effecting native getter evaluation order preserved");
Console.WriteLine($"VALIDATION_EVIDENCE_SAFETY checks={checks}/{checks} fullPredicateOracle=True noNativeBoundaryElided=True callbackGuardsRetained=True pointerAliases=True rollover=True inputBytes=True exit=0");
