global using Localization;
using Microsoft.Win32;
using System.Globalization;
using System.Text.Json;
using ScreenReader.Speech;

namespace Localization;

public static class Ui
{
    public static string Language { get; private set; }="ru";
    internal static string Resolve(string? saved,string? installer,string windows) => saved switch
    {
        "ru" or "en" => saved,
        _ => installer switch { "russian"=>"ru", "english"=>"en", _=>windows=="ru"?"ru":"en" }
    };

    internal static void Initialize()
    {
        string? saved=null, installer=null;
        try
        {
            var file=Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"TellMeFast","settings.json");
            if(File.Exists(file))
            {
                using var settings=JsonDocument.Parse(File.ReadAllText(file));
                saved=settings.RootElement.TryGetProperty("UiLanguage",out var language) ? language.GetString() : "ru";
            }
        }
        catch(Exception) { /* Tray reports errors when loading settings. */ }
        try
        {
            using var key=Registry.CurrentUser.OpenSubKey(@"Software\Tor-del\TellMeFast");
            if(key?.GetValue("InstallPath") is string dir &&
                string.Equals(Path.Combine(dir,"TellMeFast.exe"),Environment.ProcessPath,StringComparison.OrdinalIgnoreCase))
                installer=key.GetValue("InstallLanguage") as string;
        }
        catch(System.Security.SecurityException) { }
        catch(UnauthorizedAccessException) { }
        catch(IOException) { }
        Apply(Resolve(saved,installer,CultureInfo.CurrentUICulture.TwoLetterISOLanguageName));
    }

    internal static void Apply(string language)
    {
        Language=language=="en"?"en":"ru";
        SpeechText.UseEnglish=Language=="en";
        var culture=CultureInfo.GetCultureInfo(Language=="en"?"en-US":"ru-RU");
        CultureInfo.DefaultThreadCurrentUICulture=CultureInfo.CurrentUICulture=culture;
    }

    static string Pick(string ru,string en)=>Language=="en"?en:ru;
    public static string LanguageLabel => Pick("Язык интерфейса","Language");
    public static string SpecialKeysError(object? p0) => string.Format(Pick("Не удалось включить обработку специальных клавиш ({0}).", "Could not enable special keys ({0})."), p0);
    public static string Paused => Pick("Пауза", "Paused");
    public static string Preparing => Pick("Подготовка речи…", "Preparing speech…");
    public static string Playing => Pick("Воспроизведение", "Playing");
    public static string Resume => Pick("Продолжить", "Resume");
    public static string AlreadyRunning => Pick("Tell Me Fast уже запущен. Откройте настройки через значок в трее.", "Tell Me Fast is already running. Open settings from the system tray.");
    public static string Duplicate => Pick("Для каждой команды выберите своё сочетание.", "Choose a different shortcut for each action.");
    public static string RequireDouble(object? p0) => string.Format(Pick("Для {0} включите 2× или выберите другое сочетание.", "Enable 2× for {0} or choose another shortcut."), p0);
    public static string RegisterError => Pick("Не удалось зарегистрировать ", "Could not register ");
    public static string ChooseAnother => Pick(". Выберите другое сочетание.", ". Choose a different shortcut.");
    public static string InvalidSettings => Pick("Проверьте параметры голоса и клавиши чтения.", "Check the voice settings and read shortcut.");
    public static string Read => Pick("Читать буфер", "Read clipboard");
    public static string Stop => Pick("Остановить", "Stop");
    public static string EnableKeys => Pick("Обрабатывать горячие клавиши", "Enable hotkeys");
    public static string HistoryMenu => Pick("История…", "History…");
    public static string SettingsMenu => Pick("Настройки…", "Settings…");
    public static string AboutMenu => Pick("О программе…", "About…");
    public static string Exit => Pick("Выход", "Exit");
    public static string Sample => Pick("Привет! Так звучит мой голос. Tell Me Fast читает текст из буфера обмена.", "Hello! This is how I sound. Tell Me Fast reads text from your clipboard.");
    public static string ReleaseKeys => Pick("Отпустите горячие клавиши и попробуйте снова.", "Release the shortcut keys and try again.");
    public static string WindowChanged => Pick("Активное окно изменилось.", "The active window changed.");
    public static string CannotCopy => Pick("Не удалось скопировать выделение. Скопируйте текст вручную.", "Could not copy the selection. Copy the text manually.");
    public static string EmptyClipboard => Pick("В буфере обмена нет текста.", "The clipboard contains no text.");
    public static string Reading => Pick("Tell Me Fast • Чтение", "Tell Me Fast • Reading");
    public static string EmptyResult => Pick("После применения правил текст пуст.", "The reading rules removed all text.");
    public static string HistoryError => Pick("Не удалось открыть сохранённую историю.", "Could not open saved history.");
    public static string HistorySaveError => Pick("Изменения истории остались только в памяти. Не удалось обновить файл.", "Could not save history. Changes are only available in memory.");
    public static string BadVersion => Pick("Неизвестный формат версии GitHub.", "Unknown GitHub version format.");
    public static string BadAddress => Pick("Неожиданный адрес загрузки обновления.", "Unexpected update download address.");
    public static string BadSize => Pick("Недопустимый размер обновления.", "Invalid update size.");
    public static string MissingHash => Pick("GitHub не предоставил SHA-256 для проверки обновления.", "GitHub did not provide a SHA-256 checksum.");
    public static string MissingAsset => Pick("В выпуске пока нет подходящего файла. Повторите проверку позже.", "No matching download is available yet. Try again later.");
    public static string RateLimit => Pick("GitHub ограничил запросы. Повторите проверку позже.", "GitHub request limit reached. Try again later.");
    public static string BadRedirect => Pick("GitHub вернул недопустимое перенаправление.", "GitHub returned an invalid redirect.");
    public static string TooManyRedirects => Pick("Слишком много перенаправлений при загрузке.", "Too many redirects while downloading.");
    public static string SizeMismatch => Pick("Размер файла превышает указанный GitHub.", "The download exceeds the size reported by GitHub.");
    public static string HashMismatch => Pick("Проверка SHA-256 не пройдена. Обновление отменено.", "SHA-256 verification failed. Update cancelled.");
    public static string VersionLabel(object? p0) => string.Format(Pick("Версия {0}   ·   Windows x64", "Version {0}   ·   Windows x64"), p0);
    public static string UpdateSource => Pick("Проверка через GitHub Releases.", "Updates from GitHub Releases.");
    public static string StartupError => Pick("Нет доступа к настройкам автозапуска Windows.", "Cannot access Windows startup settings.");
    public static string CheckUpdates => Pick("Проверить обновления", "Check for updates");
    public static string UpdateTo(object? p0) => string.Format(Pick("Обновить до {0}", "Update to {0}"), p0);
    public static string Voice => Pick("Голос", "Voice");
    public static string Hotkeys => Pick("Горячие клавиши", "Hotkeys");
    public static string ReadingRules => Pick("Правила чтения", "Reading rules");
    public static string History => Pick("История", "History");
    public static string Interface => Pick("Интерфейс", "Appearance");
    public static string About => Pick("О программе", "About");
    public static string ClearConfirm => Pick("Удалить все сообщения из истории?", "Delete all history entries?");
    public static string LoadingVoices => Pick("Загрузка голосов…", "Loading voices…");
    public static string VoiceCount(object? p0) => string.Format(Pick("Доступно голосов — {0}", "Available voices — {0}"), p0);
    public static string Capture => Pick("Клавиша или мышь…", "Key or mouse button…");
    public static string RightClickHint => Pick("Для ПКМ удерживайте Ctrl, Alt или Shift.", "Hold Ctrl, Alt or Shift for right-click.");
    public static string RequiredKey => Pick("Чтение буфера нельзя отключить.", "Reading the clipboard cannot be disabled.");
    public static string CopyKey => Pick("Ctrl+C используется для копирования текста.", "Ctrl+C is used to copy text.");
    public static string KeyHint => Pick("Попробуйте Page Down, кнопку мыши или сочетание с Ctrl или Alt.", "Try Page Down, a mouse button or a shortcut with Ctrl or Alt.");
    public static string Disabled => Pick("Отключено", "Disabled");
    public static string Tilde => Pick("~ / Ё", "~ / \u0060");
    public static string LeftClick => Pick("ЛКМ", "Left click");
    public static string RightClick => Pick("ПКМ", "Right click");
    public static string Mouse3 => Pick("Мышь 3", "Mouse 3");
    public static string Mouse4 => Pick("Мышь 4", "Mouse 4");
    public static string Mouse5 => Pick("Мышь 5", "Mouse 5");
    public static string MouseError(object? p0) => string.Format(Pick("Не удалось включить кнопки мыши (ошибка Windows {0}).", "Could not enable mouse buttons (Windows error {0})."), p0);
    public static string TextLimit => Pick("Скопируйте фрагмент до 200 000 символов.", "Copy up to 200,000 characters.");
    public static string RuleError(object? p0) => string.Format(Pick("Правило в строке {0} должно иметь вид «текст => замена».", "Use “text => replacement” on line {0}."), p0);
    public static string ResultLimit => Pick("После замен текст превышает 200 000 символов.", "The result exceeds 200,000 characters.");
    public static string DnsError => Pick("DNS не смог определить адрес Edge TTS.", "DNS could not resolve the Edge TTS address.");
    public static string NoAudio => Pick("Edge TTS не вернул звук.", "Edge TTS returned no audio.");
    public static string CheckMenu(object? p0) => string.Format(Pick("Проверить обновления…  (v{0})", "Check for updates…  (v{0})"), p0);
    public static string AutoUpdates => Pick("Автопроверка обновлений", "Check for updates automatically");
    public static string Checking => Pick("Проверка обновлений…", "Checking for updates…");
    public static string Downloading => Pick("Загрузка обновления…", "Downloading update…");
    public static string UpdateMenu(object? p0) => string.Format(Pick("Обновить до {0}…", "Update to {0}…"), p0);
    public static string CheckingGithub => Pick("Проверка GitHub Releases…", "Checking GitHub Releases…");
    public static string Available(object? p0) => string.Format(Pick("Доступна версия {0}.", "Version {0} is available."), p0);
    public static string Current => Pick("Установлена последняя версия.", "You're up to date.");
    public static string CurrentVersion(object? p0) => string.Format(Pick("Установлена последняя версия Tell Me Fast {0}.", "Tell Me Fast {0} is up to date."), p0);
    public static string Notification(object? p0) => string.Format(Pick("Доступна версия {0}. Выберите «Обновить» в меню трея.", "Version {0} is available. Select Update from the tray menu."), p0);
    public static string CheckFailed => Pick("Не удалось проверить GitHub Releases. ", "Could not check GitHub Releases. ");
    public static string Unsaved => Pick("\nНесохранённые изменения в настройках будут потеряны.", "\nUnsaved settings will be lost.");
    public static string ConfirmUpdate(object? p0, object? p1) => string.Format(Pick("Обновить Tell Me Fast с {0} до {1}?\n\n", "Update Tell Me Fast from {0} to {1}?\n\n"), p0, p1);
    public static string UpdateInfo(object? p0) => string.Format(Pick("Приложение загрузит {0:F1} МБ с GitHub, остановит чтение и перезапустится в трее. ", "The app will download {0:F1} MB from GitHub, stop playback and restart in the system tray. "), p0);
    public static string KeepData => Pick("Настройки и история сохранятся.", "Settings and history will be preserved.");
    public static string UpdateTitle => Pick("Обновление Tell Me Fast", "Tell Me Fast update");
    public static string InstallError => Pick("Не удалось установить обновление. ", "Could not install the update. ");
    public static string Cancelling => Pick("Отмена загрузки…", "Cancelling download…");
    public static string Download => Pick("Загрузка обновления", "Downloading update");
    public static string DownloadSize(object? p0) => string.Format(Pick("С GitHub Releases · {0:F1} МБ", "GitHub Releases · {0:F1} MB"), p0);
    public static string Verify => Pick("Проверка обновления", "Verifying update");
    public static string VerifyInfo => Pick("Проверяем SHA-256 и готовим файлы к установке.", "Checking SHA-256 and preparing files for installation.");
    public static string StartError => Pick("Не удалось запустить обновление.", "Could not start the update.");
    public static string PrepareError => Pick("Не удалось подготовить обновление. Проверьте доступ к папке приложения.", "Could not prepare the update. Check access to the application folder.");
    public static string ArchiveError => Pick("В архиве отсутствует корректный TellMeFast.exe.", "The archive does not contain a valid TellMeFast.exe.");
    public static string Partial => Pick("Неполный файл обновления.", "Incomplete update file.");
    public static string Installing => Pick("Установка обновления", "Installing update");
    public static string RestartHint => Pick("После установки Tell Me Fast снова появится в трее.", "Tell Me Fast will return to the system tray after installation.");
    public static string SetupError => Pick("Не удалось запустить Setup.", "Could not start Setup.");
    public static string SetupExit(object? p0) => string.Format(Pick("Setup завершился с кодом {0}. Проверьте установленную версию.", "Setup exited with code {0}. Check the installed version."), p0);
    public static string UpdateError => Pick("Не удалось обновить Tell Me Fast. ", "Could not update Tell Me Fast. ");
    public static string Drag => Pick("Перетащите для перемещения", "Drag to move");
    public static string Position => Pick("Позиция воспроизведения", "Playback position");
    public static string Rewind => Pick("Назад на 10 секунд", "Back 10 seconds");
    public static string Minus => Pick("−10 с", "−10 s");
    public static string Forward => Pick("Вперёд на 10 секунд", "Forward 10 seconds");
    public static string Plus => Pick("+10 с", "+10 s");
    public static string Rules => Pick("Правила", "Rules");
    public static string Startup => Pick("Автозапуск", "Start with Windows");
    public static string StartupHint => Pick("При входе в Windows приложение откроется в трее.", "Start in the system tray when you sign in.");
    public static string Close => Pick("Закрыть без сохранения", "Close without saving");
    public static string EdgeVoice => Pick("Голос Edge TTS", "Edge TTS voice");
    public static string Voices => Pick("Все голоса", "All voices");
    public static string Speed => Pick("Скорость", "Speed");
    public static string Pitch => Pick("Тон", "Pitch");
    public static string Hz => Pick(" Гц", " Hz");
    public static string Volume => Pick("Громкость", "Volume");
    public static string Preview => Pick("Прослушать пример", "Play sample");
    public static string StopButton => Pick("Стоп", "Stop");
    public static string Privacy => Pick("Для озвучивания текст отправляется в Microsoft Edge TTS.", "Text is sent to Microsoft Edge TTS for speech synthesis.");
    public static string DoubleHint => Pick("Двойное нажатие за 400 мс", "Press twice within 400 ms");
    public static string Clipboard => Pick("Читать буфер обмена", "Read clipboard");
    public static string Selection => Pick("Скопировать и прочитать", "Copy and read selection");
    public static string StopReading => Pick("Остановить чтение", "Stop reading");
    public static string ShortcutsHint => Pick("Нажмите на сочетание, затем клавишу или кнопку мыши. Включите 2× для двух нажатий за 400 мс. Для клавиши ~ / Ё этот режим включается автоматически. Esc отменяет ввод, Delete отключает вторую или третью команду.", "Click a shortcut, then press a key or mouse button. Enable 2× to press twice within 400 ms. The tilde key uses 2× automatically. Esc cancels. Delete disables the second or third action.");
    public static string SelectionHint => Pick("Вторая команда отправляет Ctrl+C активному окну и заменяет текст в буфере обмена.", "The second action sends Ctrl+C to the active window and replaces the clipboard contents.");
    public static string Markdown => Pick("Читать Markdown без разметки", "Read Markdown without formatting");
    public static string MarkdownHint => Pick("Озвучивать заголовки, списки и подписи ссылок без служебных символов.", "Read headings, lists and link labels without markup.");
    public static string SkipLinks => Pick("Пропускать ссылки HTTP, HTTPS и www", "Skip HTTP, HTTPS and www links");
    public static string Dictionary => Pick("Словарь произношения", "Pronunciation dictionary");
    public static string DictionaryHint => Pick("По одной замене на строку, например SQL => эс кью эл. Пустая замена удаляет фразу. Регистр учитывается.", "One replacement per line, for example SQL => sequel. An empty replacement removes the phrase. Matches are case-sensitive.");
    public static string Clear => Pick("Очистить", "Clear");
    public static string HistoryHint => Pick("Последние 20 сообщений · на этом компьютере", "Last 20 messages · stored on this computer");
    public static string EmptyHistory => Pick("Здесь появятся прочитанные сообщения.", "Your reading history will appear here.");
    public static string Delete => Pick("Удалить", "Delete");
    public static string Replay => Pick("Слушать с начала", "Play from the beginning");
    public static string CopyOriginal => Pick("Скопировать исходный текст", "Copy original text");
    public static string CopyProcessed => Pick("Скопировать текст для озвучивания (оригинал не сохранён)", "Copy spoken text (original unavailable)");
    public static string OriginalCopied => Pick("Исходный текст скопирован.", "Original text copied.");
    public static string ProcessedCopied => Pick("Скопирован текст для озвучивания. Оригинал не сохранился.", "Spoken text copied. The original is unavailable.");
    public static string CopyError => Pick("Не удалось скопировать текст. Повторите попытку.", "Could not copy the text. Please try again.");
    public static string SaveAudio => Pick("Сохранить как MP3", "Save as MP3");
    public static string SavingAudio(int percent) => Pick($"Сохранение MP3 · {percent}%", $"Saving MP3 · {percent}%");
    public static string CancelExport => Pick("Отменить сохранение", "Cancel export");
    public static string AudioSaved => Pick("MP3 сохранён.", "MP3 saved.");
    public static string AudioError => Pick("Не удалось сохранить MP3. ", "Could not save MP3. ");
    public static string Theme => Pick("Тема оформления", "Theme");
    public static string SystemTheme => Pick("Системная", "System");
    public static string Light => Pick("Светлая", "Light");
    public static string Dark => Pick("Тёмная", "Dark");
    public static string ThemeHint => Pick("Системная тема следует настройкам приложений Windows.", "System follows the Windows app theme.");
    public static string Widget => Pick("Виджет воспроизведения", "Playback widget");
    public static string WidgetHint => Pick("Компактный плеер появляется поверх окон во время озвучивания. Его можно переместить за верхнюю часть.", "A compact player appears over other windows during playback. Drag the top of the player to move it.");
    public static string Description => Pick("Озвучивание выделенного текста и буфера обмена через Microsoft Edge TTS.", "Read selected text and clipboard contents aloud with Microsoft Edge TTS.");
    public static string Updates => Pick("Обновления", "Updates");
    public static string Save => Pick("Сохранить", "Save");
    public static string Progress => Pick("Ход обновления", "Update progress");
    public static string Cancel => Pick("Отменить загрузку", "Cancel download");
}
