using System.Reflection;
using System.Text.Json;
using SmartInventoryArrange;
using UnityEngine;

internal static class NoticeDrawCapture
{
    // Capture real Draw calls; only the Unity GUI, time and ModData APIs are doubled.
    internal static void Run(string output,string fontMetrics,string? exactChart)
    {
        Directory.CreateDirectory(output);
        var widths=JsonSerializer.Deserialize<Dictionary<string,Dictionary<string,Dictionary<string,float>>>>(File.ReadAllText(fontMetrics))!;
        // The fallback F6 table is approximate. The second drawing pass uses
        // whole-string advances measured at the actual size for the notice font.
        var exact=exactChart==null?null:JsonSerializer.Deserialize<Dictionary<string,Dictionary<string,Dictionary<int,float>>>>(File.ReadAllText(exactChart));
        using var stream=Assembly.GetExecutingAssembly().GetManifestResourceStream("SettingsFontLineMetrics")!;
        using var metrics=JsonDocument.Parse(stream);
        var heights=metrics.RootElement.GetProperty("heights");
        SettingsRuntime.SetNotifications(false);
        SettingsRuntime.SetReleaseNotices(true);
        int captures=0;
        foreach(var language in new[]{"zh-Hans","en","ru"})
        foreach(var (w,h) in new[]{(1280,720),(1920,1080),(2560,1440),(3840,2160)})
        {
            ReleaseNotice.Initialize();
            ModHelper.Data.Remove(MonoDiagnostics.ModId+"/"+ReleaseNotice.MarkerFile);
            ReleaseNotice.GameLoaded();
            SettingsRuntime.Gui!.Close();ArrangeFeedback.ResetTransient();
            SettingsIntro.Preempt();OrientationIntro.Preempt();
            Screen.width=w;Screen.height=h;Application.isFocused=true;
            LocHelper.Code=language;GameLanguage.Reset();GameLanguage.Refresh();
            GUIStyle.MeasureStyledText=(text,size,bold)=>
            {
                if(!bold&&exact!=null&&exact[language].TryGetValue(text,out var sizes)&&sizes.TryGetValue(size,out float v))return v;
                var advances=widths[language][bold?"bold":"regular"];
                return text.Sum(c=>advances.TryGetValue(c.ToString(),out float v)?v*size:c>='\u2e80'?size:size*.55f);
            };
            GUIStyle.MeasureStyledHeight=(_,size,bold)=>heights.GetProperty(language).GetProperty(bold?"bold":"regular").GetProperty(size.ToString()).GetSingle();
            Input.Frame();Event.current=new(){type=EventType.Repaint};
            ReleaseNotice.ManualArrangementFinished(ArrangeOutcome.Applied);
            var text=ReleaseNotice.TryGetText(SmartInsertFeedback.Now);
            GUI.Texts.Clear();GUI.Operations.Clear();
            SmartInsertStatusGui.Draw();
            var panel=SmartInsertStatusGui.LastBounds;
            if(panel.width!=570||panel.y!=24||panel.height>h-20||GUI.Texts.Count!=4||
                string.Join("\n",GUI.Texts.Take(3))!=text||GUI.Texts[3]!="×")
                throw new InvalidOperationException("Release note capture is incomplete: "+language+" "+w);
            var draw=JsonSerializer.Serialize(new{language,w,h,panel,text,ops=GUI.Operations,duration=ReleaseNotice.DisplaySeconds(text,language=="zh-Hans")});
            File.WriteAllText(Path.Combine(output,$"notice-{language}-{w}x{h}.json"),draw);
            captures++;
        }
        GUIStyle.MeasureStyledText=null;GUIStyle.MeasureStyledHeight=null;
        Console.WriteLine($"RELEASE_NOTICE_DRAW PASS captures={captures} locales=3 viewports=4 UnityGameLaunched=False");
    }
}
