using System.Runtime.CompilerServices;
using MelonLoader;
using SmartInventoryArrange;
using UnityEngine;

internal static class AllocationGate
{
    [MethodImpl(MethodImplOptions.InternalCall)] internal static extern long Start();
    [MethodImpl(MethodImplOptions.InternalCall)] internal static extern long Stop();
}

public static class Program
{
    private static int _reads;
    public static object ThrowOnReadRegistry(){_reads++;throw new InvalidOperationException("contract registry failure");}

    public static int Run()
    {
        string mode=Environment.GetEnvironmentVariable("SIA_HOST_POLICY")??"normal";
        var mod=new SmartArrangeMonoMod();
        mod.Init(new());mod.OnEnable();
        try
        {
            var loader=ModLoader.Instance;
            var entry=ModLoader.LoadedMods.Single();
            int checks=0;
            void Need(bool ok,string label){checks++;if(!ok)throw new Exception(label);}
            if(mode=="no-id")entry.Manifest.ID="unrelated-mod";
            if(mode=="null-loader")ModLoader.Instance=null!;
            int original=Time.frameCount;
            Time.frameCount++;
            Need(GameWork.Running&&GameWork.AutomaticAllowed,"unknown or enabled host must permit SIA");
            int ran=0;
            System.Collections.IEnumerator Routine(){ran++;yield break;}
            Need(GameWork.StartCoroutine(Routine()),"the real SIA scheduling entry still queues");
            MelonCoroutines.Drain();
            Need(ran==1&&GameWork.Run(_=>7).GetAwaiter().GetResult()==7,"coroutine and solver callback both run");
            Need(MelonLogger.Lines.All(x=>!x.Contains("SIA_HOST_STOPPED")),"uncertainty never produces stop");
            string? expected=mode switch{
                "missing-field"=>"registry-read-MissingFieldException","exception"=>"registry-read-InvalidOperationException",
                "missing-backing"=>"registry-read-MissingMethodException","no-id"=>"mod-id-not-found","null-loader"=>"loader-not-observable",_=>null};
            var diagnostic=MelonLogger.Lines.Where(x=>x.Contains("SIA_HOST_STATE_UNAVAILABLE")).ToArray();
            Need(expected==null?diagnostic.Length==0:diagnostic.Length==1&&diagnostic[0].Contains(expected),"specific one-time diagnostic: "+string.Join(" | ",diagnostic));

            var inventory=new Il2Cpp.GameGridInventory(8,6);
            inventory.Add(new Il2Cpp.GameItem{identifier="metal",Name="metal",uniqueId=9301,modifiedShape=Il2Cpp.GridShape.Rect(1,1,5,3)});
            SmartArrangeMod.Run(inventory);MelonCoroutines.Drain();
            Need(ArrangeFeedback.CurrentNotice?.Outcome is ArrangeOutcome.Applied or ArrangeOutcome.Unchanged,"manual sorting reaches its normal completion");
            bool enabled=true;
            for(int i=0;i<100;i++){Time.frameCount++;enabled&=GameWork.Running;enabled&=GameWork.Running;}
            Need(enabled,"warm reads permitted");
            AllocationGate.Start();GC.KeepAlive(new byte[8192]);long control=AllocationGate.Stop();
            Need(control>=8192,"Mono profiler can see managed allocations");
            AllocationGate.Start();
            for(int i=0;i<10000;i++)
            {
                Time.frameCount++;
                enabled&=GameWork.Running;
                enabled&=GameWork.Running;
            }
            long bytes=AllocationGate.Stop();
            Need(enabled&&bytes==0,"steady-state managed allocations: "+bytes);
            Need(mode!="exception"||_reads==1,"raising getter quarantined instead of allocating an exception per frame");
            if(mode=="no-id")
            {
                entry.Manifest.ID=MonoDiagnostics.ModId;entry.IsEnabled=false;
                Need(GameWork.Running,"within frame uses cached read");
                Time.frameCount++;Need(GameWork.Running,"not bound; do not allocate a registry scan every frame");
                GameWork.Enabled();
                Need(!GameWork.Running,"next enabled lifecycle binds the matching explicit state");
            }
            if(mode=="normal")
            {
                UnityEngine.Object.Destroy(loader);
                Time.frameCount++;Need(!GameWork.Running,"Unity destroyed instance is definitive");
                ModLoader.Instance=new();
                Time.frameCount++;Need(GameWork.Running,"replacement enabled loader resumes");
                entry.IsEnabled=false;
                Time.frameCount++;Need(!GameWork.Running,"explicit disabled field is definitive");
            }
            GameWork.Enabled();
            if(mode=="no-id"){entry.Manifest.ID="unrelated-mod";entry.IsEnabled=true;}
            if(mode=="normal")entry.IsEnabled=true;
            Time.frameCount++;
            Need(GameWork.Running&&MelonLogger.Lines.Count(x=>x.Contains("SIA_HOST_STATE_UNAVAILABLE"))==diagnostic.Length,"unknown diagnostic is once across enable cycles");
            Console.WriteLine($"HOST_READ_POLICY PASS mode={mode} checks={checks} frames=10000 reads=20000 allocated={bytes} control={control}");
            return 0;
        }
        finally{mod.OnDisable();}
    }
}
