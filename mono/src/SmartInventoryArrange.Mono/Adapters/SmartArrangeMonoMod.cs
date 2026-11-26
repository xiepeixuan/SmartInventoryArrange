using System.Threading;
using SmartInventoryArrange.Migration.Runtime;
using SmartInventoryArrange.Core;
using UnityEngine.SceneManagement;
using UnityEngine;
namespace SmartInventoryArrange;
public sealed class SmartArrangeMonoMod : IMod
{
    private static SolverPrewarmJob? _startupSolver;
    internal static bool BatchRoutingReady=>_startupSolver?.InsertReady==true;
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
        MonoLog.Msg($"SmartInventoryArrange {SortErrorRecord.BuildVersion} initialized.");
    }
    public void OnEnable()
    {
        NativeIdentity.AssertMainThread();
        if(SmartArrangeMod.Lifecycle.Enabled)return;
        StartupCompatibility.Start();
        SmartArrangeMod.Lifecycle.Enable();GameWork.Enabled();
        SettingsRuntime.Enable();
        _driver=new GameObject("SmartInventoryArrange.SettingsDriver");
        UnityEngine.Object.DontDestroyOnLoad(_driver);
        // The loader marks the mod running only after OnEnable returns.
        _driver.AddComponent<SmartSettingsDriver>().OnFirstUpdate=StartPrewarmWithRecovery;
        ModHook.OnGameLoadedInit += OnGameLoaded;
        SceneManager.activeSceneChanged += OnSceneChanged;
        // Loader owns Harmony PatchAll/unpatch. Never patch twice here.
        if(ItemContextHandler.current != null) NativeSmartMenu.TryOpen(ItemContextHandler.current);
    }
    public void OnDisable()
    {
        NativeIdentity.AssertMainThread();
        if(!SmartArrangeMod.Lifecycle.Enabled)return;
        _startupSolver=null;
        _prewarm?.Cancel();_prewarm?.Dispose();_prewarm=null;
        SmartArrangeMod.Lifecycle.Disable(); SmartArrangeMod.ClearLayeredFinalResults(); SmartArrangeMod.Invalidate();
        GameWork.DisposeCoroutines();
        SettingsRuntime.Disable();
        if(_driver!=null){_driver.SetActive(false);UnityEngine.Object.Destroy(_driver);_driver=null;}
        ModHook.OnGameLoadedInit -= OnGameLoaded;
        SceneManager.activeSceneChanged -= OnSceneChanged;
        try { NativeSmartMenu.Restore(); } catch(Exception ex) { MonoLog.Warning("Native menu restoration failed during disable: "+ex.Message); NativeSmartMenu.Forget(); }
    }
    private void StartPrewarmWithRecovery()
    {
        if(StartPrewarm())return;
        GameWork.Rejected("StartPrewarm:RunInBackground:false");
        if(_driver!=null&&_driver.GetComponent<SmartSettingsDriver>() is {} driver)driver.OnFirstUpdate=StartPrewarmWithRecovery;
    }
    private bool StartPrewarm()
    {
        if(!StartupCompatibility.Available(CompatFeature.Scheduling))return true;
        _prewarm=new CancellationTokenSource();
        try
        {
            // Check patch compatibility on the host thread, then hand off a
            // worker whose entire call graph is detached managed code.
            var job=new SolverPrewarmJob(_prewarm.Token,StartupCompatibility.Available(CompatFeature.MakeRoom));
            if(ModHelper.RunInBackground(MonoDiagnostics.ModId,job.Run,null)){_startupSolver=job;return true;}
        }
        catch(Exception ex){MonoLog.Warning("Startup prewarm skipped: "+ex.Message);_prewarm.Dispose();_prewarm=null;return true;}
        _prewarm.Dispose();_prewarm=null;return false;
    }

    private static void OnGameLoaded() { if(!GameWork.Running)return; SettingsRuntime.SceneChanged();SmartArrangeMod.ClearLayeredFinalResults();SmartArrangeMod.Invalidate();GameWork.DisposeCoroutines();ReleaseNotice.GameLoaded(); }
    private static void OnSceneChanged(Scene oldScene,Scene nextScene) { if(!GameWork.Running)return; SettingsRuntime.SceneChanged();SmartArrangeMod.Invalidate();GameWork.DisposeCoroutines(); try { NativeSmartMenu.Restore(); } catch(Exception ex) { MonoLog.Warning("Scene menu reset: "+ex.Message); NativeSmartMenu.Forget(); } }
}
