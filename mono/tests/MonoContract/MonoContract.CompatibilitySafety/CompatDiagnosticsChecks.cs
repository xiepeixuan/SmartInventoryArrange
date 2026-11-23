using System.Reflection;
using HarmonyLib;
using MelonLoader;
using SmartInventoryArrange;
using UnityEngine;

public static class CompatDiagnosticsChecks
{
    private static int _checks;
    private static int _lookupFaults;
    private static void Check(bool value,string what)
    {
        _checks++;
        if(!value)throw new InvalidOperationException(what);
    }

    private static void ThrowOnlyForRequiredApi(Type type,string name)
    {
        if(type!=typeof(InventorySortHelper)||name!="IsAnchored")return;
        _lookupFaults++;
        throw new FileLoadException("Synthetic Harmony binding error");
    }

    public static int Run()
    {
        string mode=Environment.GetEnvironmentVariable("SIA_DIAGNOSTIC_CASE")??"normal";
        var expected=mode switch
        {
            "a"=>(CompatCause.OlderGame,"0.46C","ModHelper.StartCoroutine","MissingMethodException"),
            "b"=>(CompatCause.NewerGame,"0.46E","InventorySortHelper.undoSnapshots","MissingFieldException"),
            "c"=>(CompatCause.SameVersion,"0.46D","InventorySortHelper.IsAnchored","MissingMethodException"),
            "d" or "d-known"=>(CompatCause.HarmonyLibrary,"0.46C","InventorySortHelper.IsAnchored","FileLoadException"),
            "e"=>(CompatCause.Unknown,"0.46D-preview","ModHelper.RunInBackground","MissingMethodException"),
            _=>(CompatCause.Unknown,"0.46D","","")
        };
        Application.version=expected.Item2;string[] locales={"zh-Hans","en","ru"};
        Harmony? fault=null;
        var mod=new SmartArrangeMonoMod();
        if(mode=="d-known")
        {
            ModLoader.HarmonyOwner="verified-provider";
            ModLoader.LoadedMods.Add(new(){Manifest=new(){ID=ModLoader.HarmonyOwner,Name="Verified Harmony Fixture"}});
        }
        try
        {
            if(mode.StartsWith("d",StringComparison.Ordinal))
            {
                var method=typeof(AccessTools).GetMethod("DeclaredMethod",new[]{typeof(Type),typeof(string),typeof(Type[]),typeof(Type[])});
                var prefix=typeof(CompatDiagnosticsChecks).GetMethod(nameof(ThrowOnlyForRequiredApi),BindingFlags.NonPublic|BindingFlags.Static);
                fault=new Harmony("fixture.compat.lookup");
                fault.Patch(method,prefix:new HarmonyMethod(prefix));
                Check(typeof(InventorySortHelper).GetMethod("IsAnchored",BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic)!=null,"real detour did not alter Game MethodDef");
            }
            mod.Init(new());mod.OnEnable();
            var gui=SettingsRuntime.Gui!;
            if(mode=="normal")
            {
                Check(!StartupCompatibility.HasDiagnostics,"no false positives");
                Check(ArrangeFeedback.OverlayText(1000)=="","no compatibility toast");
                Input.Frame(KeyCode.F6);gui.Update();gui.Draw();
                Check(gui.Model.IsOpen&&!GUI.Texts.Contains("Compatibility")&&!UnifiedSettingsGui.ActionEnabled(SettingsAction.CopyDiagnostics),"no panel or button");
                Check(!MelonLogger.Lines.Any(s=>s.Contains("SIA_COMPAT_DISABLED")),"no disable log");
                try{StartupCompatibility.VerifyLookup("fixture.unknown",()=>throw new TypeLoadException("fixture metadata error"),()=>null);}
                catch(CompatProbeFailure ex)
                {Check(ex.SourceOfFailure==CompatProbeSource.Unknown&&ex.InnerException is TypeLoadException,"metadata exception alone does not establish a missing game member");}
                Console.WriteLine($"COMPAT_DIAGNOSTICS PASS normal checks={_checks}");
                return 0;
            }
            if(fault!=null)Check(_lookupFaults==1,"failure reached real AccessTools once");
            var d=StartupCompatibility.Diagnostics.Single();
            Check(d.Feature==CompatFeature.Scheduling&&(d.Cause,d.GameVersion,d.Member,d.ExceptionType)==expected,"correct feature/version/classification/member/exception: "+d);
            Check(d.HarmonyProvider==(mode=="d-known"?"Verified Harmony Fixture":null),"name only when native assembly ownership is known");
            Check(StartupCompatibility.Affected(CompatFeature.Scheduling).ToHashSet().SetEquals(new[]{
                CompatFeature.Undo,CompatFeature.AfterInsert,CompatFeature.MakeRoom,CompatFeature.AltPlacement,CompatFeature.FacilityDrop,CompatFeature.ContentRouting}),"complete transitive affected features");
            string log=MelonLogger.Lines.Single(x=>x.Contains("SIA_COMPAT_DISABLED"));
            Check(log.Contains("category="+expected.Item1)&&log.Contains("gameVersion="+expected.Item2)&&log.Contains("member="+expected.Item3)&&log.Contains("exception="+expected.Item4),"structured log");
            var inventory=new GameGridInventory(4,4);
            var before=new GameItem{identifier="unchanged",Name="unchanged",modifiedShape=GridShape.Rect(1,1,3,3)};inventory.Add(before);
            int saves=SettingsRuntime.Config!.Saves;
            var localized=CompatibilityMessages.Summary(d);
            foreach(var locale in locales)
            {
                gui.Close();LocHelper.Code=locale;GameLanguage.Refresh();
                ArrangeFeedback.ResetTransient();SmartArrangeMod.Run(inventory);
                string expectedText=locale=="zh-Hans"?localized.Zh:locale=="ru"?localized.Ru:localized.En;
                string toast=ArrangeFeedback.OverlayText(1000);
                Check(toast==expectedText&&!toast.Contains("SIA_COMPAT_DISABLED"),"localized exact runtime toast");
                Check(!SmartArrangeMod.Busy&&before.modifiedShape.minX==3&&inventory.childItems.Count==1,"no game mutation");
                if(mode=="e")Check(toast.Contains(expected.Item3)&&toast.Contains(expected.Item4),"unknown reports original type and member");
                if(mode is "b" or "c" or "e")Check(!toast.Contains("Update the game",StringComparison.OrdinalIgnoreCase)&&!toast.Contains("更新游戏"),"do not tell newer/same/unknown to update");
                foreach(int width in new[]{1280,476})
                {
                    gui.Close();Screen.width=width;Screen.height=720;
                    Input.Frame(KeyCode.F6);gui.Update();GUI.Texts.Clear();GUI.Operations.Clear();gui.Draw();
                    Check(gui.Model.IsOpen&&GUI.Texts.Contains(CompatibilityMessages.Heading.Current)&&
                        GUI.Texts.Contains(CompatibilityMessages.Feature(d.Feature).Current)&&GUI.Texts.Contains(CompatibilityMessages.CopyLabel.Current),"real F6 section/button");
                    string rows=string.Concat(GUI.Texts).Replace(" ","");
                    Check(rows.Contains(expectedText.Replace(" ",""))&&rows.Contains(d.Member)&&rows.Contains(d.ExceptionType),"rendered reason/member/exception");
                    Check(rows.Contains(CompatibilityMessages.Feature(CompatFeature.ContentRouting).Current.Replace(" ","")),"dependent features rendered");
                    Rect r=UnifiedSettingsGui.Bounds(SettingsAction.CopyDiagnostics);
                    var point=new Vector2(r.x+r.width/2,r.y+r.height/2);
                    Check(UnifiedSettingsGui.Panel().Contains(point),"copy button inside F6 in standard and narrow viewport");
                    GUIUtility.systemCopyBuffer="original clipboard";
                    Input.mousePosition=new(point.x,Screen.height-point.y);Input.Frame();Input.MouseDown=true;gui.Update();
                    Check(gui.BlocksPointer,"native pointer protected");
                    Input.Frame();Input.MouseUp=true;gui.Update();Input.Frame();
                    var copy=GUIUtility.systemCopyBuffer;
                    Check(copy.Contains("["+d.Feature+" / "+d.Cause+"]")&&copy.Contains(d.GameVersion)&&copy.Contains("0.46D")&&copy.Contains(d.Member)&&copy.Contains(d.ExceptionType)&&copy.Contains(expectedText),"actual copy text");
                    Check(copy.Contains(typeof(CompatDiagnosticsChecks).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()!.InformationalVersion.Split('+')[0])&&SettingsRuntime.Config.Saves==saves,"exact mod build and no settings writes");
                    if(d.Cause==CompatCause.HarmonyLibrary)
                        Check(copy.Contains("Verified Harmony Fixture")== (mode=="d-known"),"copy does not guess an owner");
                }
                Console.WriteLine($"TOAST {mode} {locale} {toast}");
                Console.WriteLine("CLIPBOARD "+locale+" "+GUIUtility.systemCopyBuffer.Replace("\r","").TrimEnd().Replace("\n"," | "));
            }
            if(mode=="c")
            {
                var shared=typeof(InventorySortHelper).GetMethod("Undo")!;
                var own=new Harmony("fixture.shared.nonattribution");
                own.Patch(shared,prefix:new HarmonyMethod(typeof(CompatDiagnosticsChecks).GetMethod(nameof(Harmless),BindingFlags.NonPublic|BindingFlags.Static)));
                StartupCompatibility.Disable(CompatFeature.Menu,"Synthetic existing optional IL mismatch",shared);
                LocationWithOwners();
                own.UnpatchAll(own.Id);
            }
            Console.WriteLine($"COMPAT_DIAGNOSTICS PASS {mode} checks={_checks} threeLocales=True");
            return 0;
        }
        catch(Exception ex){Console.WriteLine(ex);return 1;}
        finally{mod.OnDisable();if(fault!=null)fault.UnpatchAll(fault.Id);}
    }

    private static void Harmless(){}
    private static void LocationWithOwners()
    {
        var menu=StartupCompatibility.Diagnostics.Single(x=>x.Feature==CompatFeature.Menu);
        Check(menu.Cause==CompatCause.Unknown&&menu.HarmonyProvider==null,"patch co-occupancy is not Harmony attribution");
        foreach(string locale in new[]{"zh-Hans","en","ru"})
        {
            LocHelper.Code=locale;GameLanguage.Refresh();
            string owners=CompatibilityMessages.OwnersLine(menu);
            Check(owners.Contains("fixture.shared.nonattribution")&&(owners.Contains("仅供参考")||owners.Contains("for reference only")||owners.Contains("только для справки")),
                "shared patch evidence is explicitly non-attributing");
        }
    }
}
