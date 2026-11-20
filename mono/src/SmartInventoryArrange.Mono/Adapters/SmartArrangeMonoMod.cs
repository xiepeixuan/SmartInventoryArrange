using SmartInventoryArrange.Migration.Runtime;
using UnityEngine.SceneManagement;
using UnityEngine;
namespace SmartInventoryArrange;
public sealed class SmartArrangeMonoMod : IMod
{
    private GameObject? _driver;
    public void Init(ModManifest manifest)
    {
        NativeIdentity.Initialize(); MonoLog.Logger=new ModLog(manifest);
        _=global::SmartInventoryArrange.Core.StartupPrewarm.Start();
        StartupCompatibility.Start();
        var config=ModHelper.GetConfig(manifest.ID);
        MonoDiagnostics.Initialize(config);
        bool firstProfile=SettingsRuntime.FirstProfile(config);
        SmartArrangeMod.KeepContainers=config.Define("KeepContainers",true,"Arrangement",()=>GameLanguage.Text("保留原位排列时保留原位","Keep selected items in place in Keep-in-Place Arrange"),()=>GameLanguage.Text("有储物窗口的容器、机器、充能器、电池和能量阵列保持原位。","Containers with storage windows, machines, chargers, batteries and energy arrays stay in place."),false);
        SettingsRuntime.Initialize(config,firstProfile);
        MonoLog.Msg("SmartInventoryArrange 3.17.63-mono.1 initialized; automatic insertion defaults off with one-time opt-in migration; all arrangement notifications default off; all-open batch skips native showcase; SIA_SORT_ERROR unified full error records; detailed exports disabled by default; packing/state/transaction validation retained; runtime acceptance pending.");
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
        _driver.AddComponent<SmartSettingsDriver>();
        if(StartupCompatibility.Use(CompatFeature.Scheduling))GameWork.StartCoroutine(SmartArrangeMod.LogLayeredPrewarmWhenReady());
        ModHook.OnGameLoadedInit += OnGameLoaded;
        SceneManager.activeSceneChanged += OnSceneChanged;
        // Loader owns Harmony PatchAll/unpatch. Never patch twice here.
        if(ItemContextHandler.current != null) NativeSmartMenu.TryOpen(ItemContextHandler.current);
    }
    public void OnDisable()
    {
        NativeIdentity.AssertMainThread();
        if(!SmartArrangeMod.Lifecycle.Enabled)return;
        SmartArrangeMod.Lifecycle.Disable(); SmartArrangeMod.ClearLayeredFinalResults(); SmartArrangeMod.Invalidate();
        GameWork.DisposeCoroutines();
        SettingsRuntime.Disable();
        if(_driver!=null){_driver.SetActive(false);UnityEngine.Object.Destroy(_driver);_driver=null;}
        ModHook.OnGameLoadedInit -= OnGameLoaded;
        SceneManager.activeSceneChanged -= OnSceneChanged;
        try { NativeSmartMenu.Restore(); } catch(Exception ex) { MonoLog.Warning("Native menu restoration failed during disable: "+ex.Message); NativeSmartMenu.Forget(); }
    }
    private static void OnGameLoaded() { SettingsRuntime.SceneChanged();SmartArrangeMod.ClearLayeredFinalResults();SmartArrangeMod.Invalidate();ReleaseNotice.GameLoaded(); }
    private static void OnSceneChanged(Scene oldScene,Scene nextScene) { SettingsRuntime.SceneChanged();SmartArrangeMod.Invalidate(); try { NativeSmartMenu.Restore(); } catch(Exception ex) { MonoLog.Warning("Scene menu reset: "+ex.Message); NativeSmartMenu.Forget(); } }
}
