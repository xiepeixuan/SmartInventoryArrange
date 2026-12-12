using System.Reflection;
using System.Text;

namespace SmartInventoryArrange;

internal readonly record struct CompatText(string Zh,string En,string Ru)
{
    internal string Current=>GameLanguage.Russian?Ru:GameLanguage.Chinese?Zh:En;
}

internal static class CompatibilityMessages
{
    private static readonly CompatText Unknown=new("未知","unknown","неизвестно");
    internal static readonly CompatText Heading=new("兼容性","Compatibility","Совместимость");
    internal static readonly CompatText CopyLabel=new("复制诊断信息","Copy diagnostics","Скопировать диагностику");
    internal static readonly CompatText Copied=new("已复制诊断信息。","Diagnostics copied.","Диагностика скопирована.");

    internal static CompatText Feature(CompatFeature feature)=>feature switch
    {
        CompatFeature.Scheduling=>new("智能排列核心","Smart Arrange core","Ядро умной сортировки"),
        CompatFeature.Undo=>new("模组撤销","Mod undo","Отмена действий мода"),
        CompatFeature.MakeRoom=>new("自动腾位","Make room","Освобождение места"),
        CompatFeature.AfterInsert=>new("放入后自动整理","Arrange after placing","Сортировка после помещения"),
        CompatFeature.AltPlacement=>new("Alt 强制放置","Alt force placement","Принудительное размещение с Alt"),
        CompatFeature.Menu=>new("模组右键菜单","Mod right-click menu","Контекстное меню мода"),
        CompatFeature.DisabledMenu=>new("原版整理菜单关闭时的模组入口","Mod entry when the vanilla sort menu is off","Пункт мода при отключённом обычном меню сортировки"),
        CompatFeature.SettingsInput=>new("设置窗口的输入保护","Settings input guards","Защита ввода в настройках"),
        CompatFeature.DragLifetime=>new("拖放跟踪","Drag tracking","Отслеживание перетаскивания"),
        CompatFeature.FacilityDrop=>new("储物设施自动腾位","Make room in storage fixtures","Освобождение места в стационарных хранилищах"),
        CompatFeature.ContentRouting=>new("放入仓库时按内容选页","Choose a tab by contents","Выбор вкладки по содержимому"),
        _=>Unknown
    };

    internal static CompatText Summary(CompatDiagnostic d)
    {
        string v=d.GameVersion;
        const string tested=StartupCompatibility.TestedGameVersion;
        string m=d.Member.Length==0?d.Feature.ToString():d.Member;
        string e=d.ExceptionType;
        return d.Cause switch
        {
            CompatCause.OlderGame=>new(
                $"游戏版本 {v} 缺少所需接口。请在 Steam 更新到 {tested} 或较新版本，并验证游戏文件完整性。",
                $"Game version {v} lacks a required API. Update to {tested} or newer in Steam and verify the game files.",
                $"В версии игры {v} нет нужного интерфейса. Обновите игру в Steam до {tested} или новее и проверьте целостность файлов."),
            CompatCause.NewerGame=>new(
                $"游戏已更新到 {v}，接口「{m}」已变化。请等待模组更新，或在工坊反馈。",
                $"Game version {v} changed the API “{m}”. Wait for a mod update or report it in the Workshop.",
                $"В версии игры {v} изменился интерфейс «{m}». Дождитесь обновления мода или сообщите об этом в Мастерской."),
            CompatCause.SameVersion=>new(
                $"游戏 {v} 的接口「{m}」与预期不符，文件可能损坏或被修改。请在 Steam 验证游戏文件完整性。",
                $"Game {v} has an unexpected API “{m}”; its files may be damaged or modified. Verify the game files in Steam.",
                $"Интерфейс «{m}» в игре {v} не совпадает с ожидаемым: файлы могли быть изменены или повреждены. Проверьте целостность файлов в Steam."),
            CompatCause.HarmonyLibrary=>d.HarmonyProvider is {} provider?new(
                $"Harmony 库可能有版本冲突，当前库来自模组「{provider}」。请检查它是否有更新，或在工坊反馈。",
                $"A Harmony version conflict is possible; “{provider}” supplies the loaded library. Check for its update or report it in the Workshop.",
                $"Возможен конфликт версий Harmony: загруженную библиотеку поставляет мод «{provider}». Проверьте обновления мода или сообщите в Мастерской."):new(
                "Harmony 查找接口失败，可能是库版本冲突。请检查是否有模组自带 0Harmony.dll，或在工坊反馈。",
                "Harmony could not resolve an API; a library version conflict is possible. Check for mods bundling 0Harmony.dll or report it in the Workshop.",
                "Harmony не удалось найти интерфейс: возможен конфликт версий библиотеки. Проверьте, нет ли модов со своим 0Harmony.dll, или сообщите в Мастерской."),
            _ when e.Length>0=>new(
                $"检查「{m}」时出错（{e}）。请在工坊反馈这条信息。",
                $"The check for “{m}” failed ({e}). Share this message in the Workshop.",
                $"Проверка «{m}» завершилась ошибкой ({e}). Сообщите об этом в Мастерской."),
            _=>new(
                $"{Feature(d.Feature).Zh}已停用（{m}）。请在工坊反馈兼容性诊断信息。",
                $"{Feature(d.Feature).En} is disabled ({m}). Share the compatibility diagnostics in the Workshop.",
                $"{Feature(d.Feature).Ru}: функция отключена ({m}). Передайте данные диагностики в Мастерской.")
        };
    }

    internal static string MemberLine(CompatDiagnostic d)
    {
        if(d.Member.Length==0&&d.ExceptionType.Length==0)return "";
        string member=d.Member.Length==0?Unknown.Current:d.Member;
        return new CompatText($"检查项：{member}","Check: "+member,"Проверка: "+member).Current+
            (d.ExceptionType.Length==0?"":" · "+d.ExceptionType);
    }

    internal static string AffectedLine(CompatFeature f)
    {
        var names=StartupCompatibility.Affected(f).Select(x=>Feature(x).Current).ToArray();
        return names.Length==0?"":new CompatText("受影响：","Also unavailable: ","Также недоступно: ").Current+string.Join(", ",names);
    }

    internal static string OwnersLine(CompatDiagnostic d)=>d.Owners.Length==0?"":new CompatText(
        $"同一位置还有这些模组的补丁：{d.Owners}（仅供参考）",
        $"Other patch owners at the same target: {d.Owners} (for reference only)",
        $"Другие владельцы патчей в том же месте: {d.Owners} (только для справки)").Current;

    internal static void Show(CompatFeature feature)
    {
        if(StartupCompatibility.Diagnostic(feature) is not {} d)return;
        var message=Summary(d);
        ArrangeFeedback.CompatibilityNotice(message.Zh,message.En,message.Ru);
    }

    internal static string CopyText(IEnumerable<CompatDiagnostic> diagnostics)
    {
        var assembly=typeof(CompatibilityMessages).Assembly;
        string mod=assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0]??
            assembly.GetName().Version?.ToString()??Unknown.Current;
        var list=diagnostics.ToArray();
        string observedVersion=list.Length==0?StartupCompatibility.CurrentGameVersion():list[0].GameVersion;
        string version=observedVersion.Length==0?Unknown.Current:observedVersion;
        var text=new StringBuilder().AppendLine(Heading.Current)
            .AppendLine(new CompatText($"模组版本：{mod} · 游戏版本：{version} · 测试版本：{StartupCompatibility.TestedGameVersion}",
                $"Mod version: {mod} · Game version: {version} · Tested game: {StartupCompatibility.TestedGameVersion}",
                $"Версия мода: {mod} · Версия игры: {version} · Проверенная версия игры: {StartupCompatibility.TestedGameVersion}").Current);
        foreach(var d in list)
        {
            text.AppendLine($"{Feature(d.Feature).Current} [{d.Feature} / {d.Cause}]").AppendLine(Summary(d).Current);
            string line=MemberLine(d);if(line.Length>0)text.AppendLine(line);
            // Untrusted exception messages may contain a player's file paths.
            if(d.ExceptionType.Length==0||d.Cause is CompatCause.SameVersion or CompatCause.OlderGame or CompatCause.NewerGame)text.AppendLine(d.Detail);
            line=AffectedLine(d.Feature);if(line.Length>0)text.AppendLine(line);
            line=OwnersLine(d);if(line.Length>0)text.AppendLine(line);
        }
        foreach(var line in GroupPlacementGuard.Lines())text.AppendLine(line);
        if(GroupPlacementGuard.Detail.Length>0)text.AppendLine(GroupPlacementGuard.Detail);
        foreach(var clue in RuntimeConflictEvidence.Snapshot)
        {
            text.AppendLine(clue.Summary.Current)
                .AppendLine($"evidence={clue.Kind}; operation={clue.Operation}; assembly={clue.AssemblyName}");
            if(clue.ModId.Length!=0)text.AppendLine($"modId={clue.ModId}"+(clue.WorkshopId==0?"":$"; workshopId={clue.WorkshopId}"));
            if(clue.Kind==ConflictEvidenceKind.SkippedOriginal)
            {
                text.AppendLine($"prefixOwner={clue.Owner}; prefixes={clue.Prefixes}");
                text.AppendLine(new CompatText(
                    "已观察到原版被跳过；较早的前缀是候选线索，不证明由某一个模组造成。",
                    "The original was skipped. Earlier prefixes are leads, not proof that a specific mod caused it.",
                    "Исходный вызов пропущен. Более ранние префиксы — лишь подсказки, а не доказательство вины конкретного мода.").Current);
                if(clue.Peers.Length!=0)text.AppendLine(new CompatText(
                    $"同一位置登记的外部补丁（仅供参考）：{clue.Peers}",
                    $"Other owners registered at this target (for reference only): {clue.Peers}",
                    $"Другие владельцы патчей в той же точке (только для справки): {clue.Peers}").Current);
            }
            else text.AppendLine($"exception={clue.ExceptionType}; frame={clue.Frame}");
        }
        return text.ToString();
    }
}
