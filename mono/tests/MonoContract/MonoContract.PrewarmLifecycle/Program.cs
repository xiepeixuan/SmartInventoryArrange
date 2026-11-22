using System.Globalization;
using System.Reflection;
using Il2Cpp;
using MelonLoader;
using SmartInventoryArrange;
using UnityEngine;
using System.Threading;
public static class PrewarmLifecycleChecks
{
public static int Run(){
try{

int checks=0;
void Need(bool ok,string label){checks++;if(!ok)throw new Exception(label);}
var host=new SmartArrangeMonoMod();
var driverField=typeof(SmartArrangeMonoMod).GetField("_driver",BindingFlags.Instance|BindingFlags.NonPublic)!;
var tokenField=typeof(SmartArrangeMonoMod).GetField("_prewarm",BindingFlags.Instance|BindingFlags.NonPublic)!;
var tick=typeof(SmartSettingsDriver).GetMethod("Update",BindingFlags.Instance|BindingFlags.NonPublic)!;
SmartSettingsDriver Driver()=>((GameObject)driverField.GetValue(host)!).GetComponent<SmartSettingsDriver>()!;
void Frame(float dt=.016f){Time.frameCount++;Time.unscaledDeltaTime=dt;tick.Invoke(Driver(),null);}
var callbacks=new List<Action<CancellationToken>>();
ModHelper.InterceptBackground=w=>{callbacks.Add(w);return true;};
host.Init(new ModManifest());Need(callbacks.Count==0,"Init schedules no worker");
host.OnEnable();Need(callbacks.Count==0,"OnEnable schedules no worker");
Frame();Need(callbacks.Count==1&&tokenField.GetValue(host)!=null,"first enabled Update uses host worker");
Frame();Need(callbacks.Count==1,"second Update must not requeue warmup");
var stale=(CancellationTokenSource)tokenField.GetValue(host)!;
var prior=stale.Token;
host.OnDisable();Need(prior.IsCancellationRequested&&tokenField.GetValue(host)==null,"OnDisable cancels and clears job");
Task.Run(()=>callbacks[0](default)).GetAwaiter().GetResult();
host.OnEnable();Frame();Frame();Need(callbacks.Count==2,"re-enable starts exactly one fresh job");
using(var stopped=new CancellationTokenSource()){stopped.Cancel();Task.Run(()=>callbacks[1](stopped.Token)).GetAwaiter().GetResult();}
host.OnDisable();
host.OnEnable();Frame();Need(callbacks.Count==3,"third enabled lifetime queues just once");
int windows=GameItem.WindowReads,reads=ModHelper.DataReads,writes=ModHelper.DataWrites;
int factories=0;DirectoryMaster.Factory=_=>{factories++;throw new Exception("prewarm must not instantiate native items");};
var ready=Task.Run(()=>callbacks[2](default));
Need(ready.Wait(14000),"allowed host-owned prewarm completes");
Need(ready.IsCompletedSuccessfully,"normal host callback finished");
Need(!MelonLogger.Lines.Any(x=>x.Contains("prewarm skipped:",StringComparison.OrdinalIgnoreCase)),"make-room managed prewarm completes without a caught error");
Need(GameItem.WindowReads==windows&&factories==0,"prewarm does not touch native inventory or native factories");
Need(ModHelper.DataReads==reads&&ModHelper.DataWrites==writes,"prewarm does not access mod files");
host.OnDisable();
int refused=0;
ModHelper.InterceptBackground=w=>{refused++;return false;};
host.OnEnable();Frame();Frame();
Need(refused==1&&tokenField.GetValue(host)==null,"host rejection disposes token and does not retry");
host.OnDisable();
Console.WriteLine($"PREWARM_LIFECYCLE PASS checks={checks} noInit=True firstEnabledTick=True hostOnly=True cancelled=True reenable=True");
return 0;
}catch(Exception e){Console.WriteLine(e);return 1;}
}
}
