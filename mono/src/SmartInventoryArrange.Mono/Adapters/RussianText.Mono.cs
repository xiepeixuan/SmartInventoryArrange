using System.Text.RegularExpressions;
namespace SmartInventoryArrange;
// Display-only translations. Keys, saved hotkey tokens and diagnostic markers stay unchanged.
internal static class RussianText
{
    private static readonly Dictionary<string,string> Texts=new(StringComparer.Ordinal)
    {
        ["Smart Inventory Arrange Settings"]="Настройки умной сортировки",
        ["Hotkey"]="Горячие клавиши",
        ["Right-click Menu"]="Контекстное меню",
        ["Other"]="Прочее",
        ["Enable arrange hotkey"]="Включить горячую клавишу сортировки",
        ["Arrange hotkey"]="Клавиша сортировки",
        ["Undo arrange hotkey"]="Клавиша отмены",
        ["Last arrangement undone."]="Последняя сортировка отменена.",
        ["Undo did not complete; see the log."]="Отмена не завершена; см. журнал.",
        ["Mode"]="Режим",
        ["Scope"]="Область",
        ["Smart Arrange"]="Умная сортировка",
        ["Keep Container Layout"]="Сохранять контейнеры",
        ["Preserve Containers"]="Сохранять контейнеры",
        ["Container under cursor"]="Под курсором",
        ["All open containers"]="Все открытые контейнеры",
        ["Show “Keep Container Layout”"]="Показывать «Сохранять контейнеры»",
        ["Put mod options at top of menu"]="Пункты мода в начале меню",
        ["Settings window hotkey"]="Клавиша настроек",
        ["Show arrange notifications"]="Показывать уведомления о сортировке",
        ["Experimental"]="Эксперимент",
        ["use vanilla default item orientation"]="исходная ориентация предметов",
        ["Change"]="Смена",
        ["Clear"]="Убрать",
        ["Reset"]="Сброс",
        ["Reset All"]="Сбросить всё",
        ["Close"]="Закрыть",
        ["Changes are saved automatically"]="Изменения сохраняются автоматически",
        ["Press key"]="Клавиша…",
        ["Press key… Esc cancels"]="Клавиша… Esc — отмена",
        ["Unbound"]="Не задана",
        ["Save failed; session settings remain active."]="Ошибка сохранения; настройки действуют до конца сеанса.",
        ["Save or menu refresh failed; see mod log."]="Ошибка сохранения или обновления меню; см. журнал мода.",
        ["Invalid or duplicate shortcut. Choose another key combination."]="Недопустимая или занятая клавиша. Выберите другое сочетание.",
        ["Settings shortcut"]="Клавиша настроек",
        ["Arrangement shortcut"]="Клавиша сортировки",
        ["Arrange mode"]="Режим сортировки",
        ["Experimental: native default orientation"]="Эксперимент: исходная ориентация предметов",
        ["Movable items only; preserves layout if no matching candidate is found."]="Только для перемещаемых предметов. Если подходящая раскладка не найдена, сохраняется исходная.",
        ["Show arrangement notifications"]="Показывать уведомления о сортировке",
        ["Default off. Controls all arrangement notifications; errors remain logged."]="По умолчанию выключено. Управляет всеми уведомлениями о сортировке; ошибки по-прежнему записываются в журнал.",
        ["Arrangement shortcut scope"]="Область действия клавиши сортировки",
        ["All open / under mouse; default keeps batch behavior."]="Все открытые контейнеры / под курсором. По умолчанию сохраняется пакетная сортировка.",
        ["Place mod actions at the top"]="Пункты мода в начале меню",
        ["Off preserves the original menu order."]="Если выключено, сохраняется исходный порядок меню.",
        ["Enable arrangement shortcut"]="Включить горячую клавишу сортировки",
        ["Arranges currently open eligible grid inventories."]="Сортирует открытые сеточные контейнеры, в которых разрешена сортировка.",
        ["Show Preserve Containers action"]="Показывать «Сохранять контейнеры»",
        ["Off adds only Smart Arrange to the context menu."]="Если выключено, мод добавляет в контекстное меню только умную сортировку.",
        ["Keep containers in Preserve Containers mode"]="Фиксировать контейнеры в режиме сохранения",
        ["Containers with an internal window and energy arrays remain fixed in preserve mode."]="В режиме сохранения контейнеры с внутренним окном и энергетические массивы остаются на своих местах.",
        ["Detailed arrangement exports"]="Подробный экспорт диагностики",
        ["Troubleshooting only. Eight bounded input/log slots; default off; does not control screen notifications."]="Только для диагностики: восемь наборов входных данных и журналов с ограничением размера. По умолчанию выключено; не управляет уведомлениями на экране.",
        ["Measure arrangement phases"]="Записывать время этапов сортировки",
        ["One compact timing line per arrangement; default off; does not control screen notifications."]="Одна строка со временем этапов на каждую сортировку. По умолчанию выключено; не управляет уведомлениями на экране.",
        ["An arrangement is already running."]="Сортировка уже выполняется.",
        ["No sortable container under the mouse; nothing arranged."]="Под курсором нет подходящего контейнера. Сортировка не выполнена.",
        ["No open sortable grid inventories."]="Нет открытых сеточных контейнеров, доступных для сортировки.",
        ["Arranging…"]="Сортировка…",
        ["Arrangement applied"]="Сортировка завершена",
        ["Layout unchanged; more search is available"]="Раскладка не изменилась; поиск можно продолжить",
        ["Layout unchanged; current search finished"]="Раскладка не изменилась; текущий поиск завершён",
        ["No fresh complete layout; original retained"]="Новая полная раскладка не найдена; исходная сохранена",
        ["No movable items; layout unchanged"]="Нет перемещаемых предметов; раскладка не изменилась",
        ["Inventory/state changed; operation cancelled"]="Содержимое или состояние изменилось; операция отменена",
        ["Target closed or operation invalidated; cancelled"]="Контейнер закрыт или операция утратила актуальность; отменено",
        ["This inventory cannot be sorted"]="Сортировка этого контейнера недоступна",
        ["Arrangement failed; search game log for SIA_SORT_ERROR"]="Ошибка сортировки. Найдите SIA_SORT_ERROR в журнале игры",
    };
    internal static string Translate(string english)
    {
        if(Texts.TryGetValue(english,out var translated))return translated;
        var batch=Regex.Match(english,@"^Container ([0-9]+/[0-9]+): (.*)$");
        if(batch.Success)return "Контейнер "+batch.Groups[1].Value+": "+Translate(batch.Groups[2].Value);
        var queued=Regex.Match(english,@"^Queued ([0-9]+) containers\.$");
        if(queued.Success)return "Контейнеров в очереди: "+queued.Groups[1].Value+".";
        var skipped=Regex.Match(english,@"^Container ([0-9]+/[0-9]+) closed or invalid; skipped\.$");
        if(skipped.Success)return "Контейнер "+skipped.Groups[1].Value+" закрыт или недоступен; пропущен.";
        return english;
    }
}
