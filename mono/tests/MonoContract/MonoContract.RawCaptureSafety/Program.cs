using SmartInventoryArrange;
using SmartInventoryArrange.Core;
using SmartInventoryArrange.Serialization;
using Il2Cpp;
using System.Reflection;
int checks=0;
void Check(bool ok,string why){checks++;if(!ok)throw new Exception(why);}
NativeIdentity.Initialize();MonoLog.Logger=new ModLog();
var rng=new Random(190725);
Liquid.Liquids=new(){new(){currentPart="CURRENT_PART_WATER"},new(){currentPart="CURRENT_PART_CHEMICAL_CONTAMINANT"}};
string[] texts={"", "中文😀", "\"\\\n", "\uD800", "\0", "a\u001fb"};
foreach(var culture in new[]{"en-US","zh-CN","tr-TR"}){
 System.Globalization.CultureInfo.CurrentCulture=new(culture);
 for(int k=0;k<140;k++){
  var item=new GameItem{identifier=k%4==0?WineBottleOrder.TargetItemId:k%4==1?"bottled_water":"token",Name=texts[k%texts.Length],uniqueId=k,unitCount=k%7,itemTypes=new(){k%3==0?"FOOD":k%3==1?"ENERGY_CELL":"MATERIAL"}};
  for(int t=0;t<k%24;t++)item.state.dict["TAG"+t]=t%9==0?null!:new(){identifier=texts[t%texts.Length],valueEnabled=t%2==0,valueInt=rng.Next(),valueLong=((long)rng.Next()<<32)|(uint)rng.Next(),valueFloat=BitConverter.Int32BitsToSingle(rng.Next()),valueDouble=BitConverter.Int64BitsToDouble(((long)rng.Next()<<32)|(uint)rng.Next()),valueBool=t%3==0,internalValueString=texts[t%texts.Length]};
  if(k%4==1){item.state.dict["LIQUID_CONTAINER_TAG"]=new();item.state.dict["CURRENT_PART_WATER"]=new(){valueInt=740000};item.state.dict["CHEMICAL_INTENT_TAG"]=new(){valueInt=1};}
  for(int n=0;n<k%5;n++)item.itemFeatures.Add(new(){category=n%2==0?"CATEGORY_FRESHNESS":"CATEGORY_EQUIPMENT_CONDITION",identifier=texts[(n+k)%texts.Length],isDisabled=k%7==0,featureType=n%3,useCondition=n%2==0,isExposable=k%3==0,Discovered=k%2==0,Exposed=k%4==0,realCondition=k%6==0?null:new(){identifier=texts[n%texts.Length],category="real",customValue=k,compareValue=-k,display=texts[k%texts.Length]},fakeCondition=new(){identifier="fake",category="fake",customValue=n,compareValue=k,display="?"}});
  var raw=InstanceOrderNative.CaptureRaw(item);Check(!raw.IsMaterialized,"capture does not serialize JSON or compute hashes");
  var fresh=InstanceOrderNative.CaptureRaw(item);Check(raw.SameValues(fresh)&&!raw.IsMaterialized&&!fresh.IsMaterialized,"complete raw equality avoids derived work");
  var old=LegacyInstanceOrderNative.CaptureState(item);
  var snapshot=Task.Run(()=>raw.Snapshot).GetAwaiter().GetResult();
  Check(snapshot.Prefix==old.Prefix&&snapshot.OrderJson==old.OrderJson&&snapshot.Tags.SequenceEqual(old.Tags),"legacy bytes/order/tags match "+culture+k);
  Check(snapshot.Fingerprint==old.Fingerprint&&snapshot.Integrity==old.Integrity&&snapshot.SessionToken==old.SessionToken,"legacy fingerprint and session match");
  Check(GameJson.Serialize(InstanceOrderNative.Read(item,"id"))==GameJson.Serialize(LegacyInstanceOrderNative.Read(item,"id")),"native semantic ordering unchanged");
  string frozen=snapshot.Fingerprint;item.Name+="changed";item.state.dict.Clear();item.itemFeatures.Clear();Check(raw.Snapshot.Fingerprint==frozen,"detached values survive native mutation");
  Check(!raw.SameValues(InstanceOrderNative.CaptureRaw(item)),"new live mutation rejected");
 }
}
// Feature reordering changes capture order, but NOT the legacy sorted guard.
var reordered=new GameItem{Name="same"};
reordered.itemFeatures.Add(new(){category="CATEGORY_FRESHNESS",identifier="a",isExposable=true,realCondition=new(){identifier="a"}});
reordered.itemFeatures.Add(new(){category="CATEGORY_FRESHNESS",identifier="b",isExposable=true,realCondition=new(){identifier="b"}});
var before=InstanceOrderNative.CaptureRaw(reordered);reordered.itemFeatures.Reverse();var after=InstanceOrderNative.CaptureRaw(reordered);Check(before.SameValues(after),"legacy equivalent source order accepted via exact fallback");
var inv=new GameGridInventory();inv.Add(new(){identifier="one",Name="One",modifiedShape=GridShape.Rect(1,1,4,3)});
var legacyTx=LegacyInventoryTransaction.Capture(inv);var tx=InventoryTransaction.Capture(inv);
var states=(Dictionary<IntPtr,CapturedNativeState>)typeof(InventoryTransaction).GetField("_stateBaseline",BindingFlags.Instance|BindingFlags.NonPublic)!.GetValue(tx)!;
Check(states.Values.All(s=>!s.IsMaterialized),"initial capture and capture-complete do not force derived formatting");
int reads=GameItem.DisplayNameReads;Check(Task.Run(()=>tx.SessionContext).GetAwaiter().GetResult()==legacyTx.SessionContext,"legacy session context bytes match the same native inventory");Task.Run(tx.PrepareManaged).GetAwaiter().GetResult();Check(GameItem.DisplayNameReads==reads,"background preparation makes zero native reads");
var ptr=inv.childItems[0].Pointer;string context=tx.SessionContext;inv.childItems[0].Name="changed";Check(tx.SessionContext==context,"prepared session cannot observe later live objects");
bool rejected=false;try{tx.AssertSnapshotCurrent();}catch(InvalidOperationException ex){rejected=ex.Message.Contains("item=")&&ex.Message.Contains("ordering/feature-integrity");}Check(rejected,"independent guard keeps changed field detail inside the reported exception");
var originalRaw=InstanceOrderNative.CaptureRaw(new GameItem{identifier="cache",Name="cache"});
var localReuse=new NativeStateReuse(new Dictionary<IntPtr,CapturedNativeState>{{(IntPtr)1,originalRaw}});
for(int i=2;i<34;i++){var fresh=InstanceOrderNative.CaptureRaw(new GameItem{identifier="cache",Name="cache"});Check(ReferenceEquals(fresh,localReuse.Reuse((IntPtr)i,fresh)),"unknown token does not alias");}
Check(localReuse.Count==1,"raw cache bounded by initial transaction membership");
var isolated=new NativeStateReuse(new Dictionary<IntPtr,CapturedNativeState>{{(IntPtr)1,InstanceOrderNative.CaptureRaw(new GameItem{identifier="cache",Name="cache"})}});
Check(!ReferenceEquals(originalRaw,isolated.Reuse((IntPtr)1,originalRaw)),"identical token in a later transaction cannot reuse previous transaction object");
Console.WriteLine($"RAW_CAPTURE_SAFETY checks={checks}/{checks} legacyByteEquality=True detached=True workerNativeReads=0 lazyFormatting=True rawComparison=True cultures=3 sourceOrderFallback=True exit=0");
