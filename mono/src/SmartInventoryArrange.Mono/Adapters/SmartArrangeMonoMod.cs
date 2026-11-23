using System.Threading;
using SmartInventoryArrange.Migration.Runtime;
using UnityEngine.SceneManagement;
using UnityEngine;
namespace SmartInventoryArrange;
public sealed class SmartArrangeMonoMod : IMod
{
    private GameObject? _driver;
    private CancellationTokenSource? _prewarm;
    public void Init(ModManifest manifest)
    {
        NativeIdentity.Initialize(); MonoLog.Logger=new ModLog(manifest);
        StartupCompatibility.Start();
        var config=ModHelper.GetConfig(manifest.ID);
        MonoDiagnostics.Initialize(config);
        bool firstProfile=SettingsRuntime.FirstProfile(config);
        SmartArrangeMod.KeepContainers=config.Define("KeepContainers",true,"Arrangement",()=>GameLanguage.Text("保留原位排列时保留原位","Keep selected items in place in Keep-in-Place Arrange"),()=>GameLanguage.Text("有储物窗口的容器、机器、充能器、电池和能量阵列保持原位。","Containers with storage windows, machines, chargers, batteries and energy arrays stay in place."),false);
        SettingsRuntime.Initialize(config,firstProfile);
        MonoLog.Msg("SmartInventoryArrange 3.17.68-test.1 initialized.");
    }
    public void OnEnable()
    {
        NativeIdentity.AssertMainThread();
        if(SmartArrangeMod.Lifecycle.Enabled)return;
        StartupCompatibility.Start();
        SmartArrangeMod.Lifecycle.Enable();
        SettingsRuntime.Enable();
        _driver=new GameObject("SmartInventoryArrange.SettingsDriver");
        UnityEngine.Object.DontDestroyOnLoad(_driver);
        // The loader marks the mod running only after OnEnable returns.
        _driver.AddComponent<SmartSettingsDriver>().OnFirstUpdate=StartPrewarm;
        ModHook.OnGameLoadedInit += OnGameLoaded;
        SceneManager.activeSceneChanged += OnSceneChanged;
        // Loader owns Harmony PatchAll/unpatch. Never patch twice here.
        if(ItemContextHandler.current != null) NativeSmartMenu.TryOpen(ItemContextHandler.current);
    }
    public void OnDisable()
    {
        NativeIdentity.AssertMainThread();
        if(!SmartArrangeMod.Lifecycle.Enabled)return;
        _prewarm?.Cancel();_prewarm?.Dispose();_prewarm=null;
        SmartArrangeMod.Lifecycle.Disable(); SmartArrangeMod.ClearLayeredFinalResults(); SmartArrangeMod.Invalidate();
        GameWork.DisposeCoroutines();
        SettingsRuntime.Disable();
        if(_driver!=null){_driver.SetActive(false);UnityEngine.Object.Destroy(_driver);_driver=null;}
        ModHook.OnGameLoadedInit -= OnGameLoaded;
        SceneManager.activeSceneChanged -= OnSceneChanged;
        try { NativeSmartMenu.Restore(); } catch(Exception ex) { MonoLog.Warning("Native menu restoration failed during disable: "+ex.Message); NativeSmartMenu.Forget(); }
    }
    private void StartPrewarm()
    {
        if(!StartupCompatibility.Available(CompatFeature.Scheduling))return;
        _prewarm=new CancellationTokenSource();
        var lifetime=_prewarm.Token;
        try
        {
            if(ModHelper.RunInBackground(MonoDiagnostics.ModId,hostToken =>
            {
                using var linked=CancellationTokenSource.CreateLinkedTokenSource(lifetime,hostToken);
                if(linked.IsCancellationRequested)return;
                try{if(StartupCompatibility.Available(CompatFeature.MakeRoom))_=InsertStartupPrewarm.Run(linked.Token);}
                catch(OperationCanceledException) when(linked.IsCancellationRequested){return;}
                catch(Exception ex){MonoLog.Warning("Make-room prewarm skipped: "+ex.GetType().Name);}
                if(!linked.IsCancellationRequested)_=global::SmartInventoryArrange.Core.StartupPrewarm.Run(linked.Token);
            },null))return;
        }
        catch(Exception ex){MonoLog.Warning("Startup prewarm skipped: "+ex.Message);}
        _prewarm.Dispose();_prewarm=null;
    }

    private static void OnGameLoaded() { SettingsRuntime.SceneChanged();SmartArrangeMod.ClearLayeredFinalResults();SmartArrangeMod.Invalidate();ReleaseNotice.GameLoaded(); }
    private static void OnSceneChanged(Scene oldScene,Scene nextScene) { SettingsRuntime.SceneChanged();SmartArrangeMod.Invalidate(); try { NativeSmartMenu.Restore(); } catch(Exception ex) { MonoLog.Warning("Scene menu reset: "+ex.Message); NativeSmartMenu.Forget(); } }
}
