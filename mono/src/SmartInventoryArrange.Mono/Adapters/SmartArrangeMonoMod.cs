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
        var config=ModHelper.GetConfig(manifest.ID);
        MonoDiagnostics.Initialize(config);
        SmartArrangeMod.KeepContainers=config.Define("KeepContainers",true,"Arrangement",()=>GameLanguage.Text("保留容器排列模式中固定容器","Keep containers in Preserve Containers mode"),()=>GameLanguage.Text("保留模式下，带内部窗口的容器和能量阵列保持原位。","Containers with an internal window and energy arrays remain fixed in preserve mode."),false);
        SettingsRuntime.Initialize(config);
        MonoLog.Msg("SmartInventoryArrange 3.17.22-mono.1 initialized; all arrangement notifications default off; all-open batch skips native showcase; SIA_SORT_ERROR unified full error records; detailed exports disabled by default; packing/state/transaction validation retained; runtime acceptance pending.");
    }
    public void OnEnable()
    {
        NativeIdentity.AssertMainThread();
        if(SmartArrangeMod.Lifecycle.Enabled)return;
        SmartArrangeMod.Lifecycle.Enable();
        SettingsRuntime.Enable();
        _driver=new GameObject("SmartInventoryArrange.SettingsDriver");
        UnityEngine.Object.DontDestroyOnLoad(_driver);
        _driver.AddComponent<SmartSettingsDriver>();
        ModHook.OnGameLoadedInit += OnGameLoaded;
        SceneManager.activeSceneChanged += OnSceneChanged;
        // Loader owns Harmony PatchAll/unpatch. Never patch twice here.
        if(ItemContextHandler.current != null) NativeSmartMenu.TryOpen(ItemContextHandler.current);
    }
    public void OnDisable()
    {
        NativeIdentity.AssertMainThread();
        if(!SmartArrangeMod.Lifecycle.Enabled)return;
        SmartArrangeMod.Lifecycle.Disable(); SmartArrangeMod.Invalidate();
        SettingsRuntime.Disable();
        if(_driver!=null){_driver.SetActive(false);UnityEngine.Object.Destroy(_driver);_driver=null;}
        ModHook.OnGameLoadedInit -= OnGameLoaded;
        SceneManager.activeSceneChanged -= OnSceneChanged;
        try { NativeSmartMenu.Restore(); } catch(Exception ex) { MonoLog.Warning("Native menu restoration failed during disable: "+ex.Message); NativeSmartMenu.Forget(); }
    }
    private static void OnGameLoaded() { SettingsRuntime.SceneChanged();SmartArrangeMod.Invalidate(); }
    private static void OnSceneChanged(Scene oldScene,Scene nextScene) { SettingsRuntime.SceneChanged();SmartArrangeMod.Invalidate(); try { NativeSmartMenu.Restore(); } catch(Exception ex) { MonoLog.Warning("Scene menu reset: "+ex.Message); NativeSmartMenu.Forget(); } }
}
