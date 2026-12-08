using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using System.Windows.Interop;
using Microsoft.Win32;
using NovaControl.Services;
using NAudio.CoreAudioApi;
using NAudio.CoreAudioApi.Interfaces;
using ScreenRecorderLib;
using WpfButton = System.Windows.Controls.Button;
using WpfTextBox = System.Windows.Controls.TextBox;
using WpfMessageBox = System.Windows.MessageBox;

namespace NovaControl;

public partial class MainWindow : Window
{
    private readonly SettingsService settings = SettingsService.Load();
    private readonly ProcessService processes = new();
    private readonly DispatcherTimer timer = new() { Interval = TimeSpan.FromSeconds(2) };
    private string page = "Главная";
    private bool sampling;
    private BitmapSource? screenshot;
    private bool capturing;
    private Color accent;
    private HotkeyService? hotkeys;
    private readonly MicrophoneMonitor microphone = new();
    private Action? pageCleanup;
    private ScreenRecordingService? recording;
    private string hotkeyStatus = "Регистрация ещё не выполнена.";
    private static readonly string[] pages = ["Главная", "Звук", "Микрофон", "Процессы", "Мониторы", "Скриншоты", "Запись экрана", "Горячие клавиши", "Система", "Настройки"];
    public MainWindow()
    {
        InitializeComponent(); ApplyTheme(); BuildNavigation(); Navigate("Главная");
        timer.Tick += async (_, _) => { if (page == "Процессы") await RefreshProcesses(); }; timer.Start();
        SourceInitialized += (_, _) => { try { hotkeys = new HotkeyService(new WindowInteropHelper(this).Handle); hotkeys.Invoked += HotkeyInvoked; RegisterHotkeys(); } catch (Exception ex) { hotkeyStatus = "Не удалось зарегистрировать горячие клавиши: " + ex.Message; } };
        recording = null;
        Closing += (_, e) => { if (recording?.Busy == true) { e.Cancel = true; if (WpfMessageBox.Show("Запись ещё идёт или сохраняется. Остановить и сохранить её? После сохранения закройте приложение повторно.", "Запись экрана", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes) { try { recording.Stop(); } catch (Exception ex) { Error(ex); } } } };
        microphone.StoppedUnexpectedly += message => Dispatcher.BeginInvoke(new Action(() => { if (!microphone.Running) return; microphone.Dispose(); WpfMessageBox.Show("Проверка микрофона остановлена: " + message, "Микрофон"); if (page == "Микрофон") Navigate(page); }));
        Closed += (_, _) => { pageCleanup?.Invoke(); microphone.Dispose(); timer.Stop(); hotkeys?.Dispose(); };
    }
    private void TitleDrag(object sender, MouseButtonEventArgs e) { if (e.ClickCount == 2) { ToggleMaximize(); return; } if (e.ButtonState == MouseButtonState.Pressed) DragMove(); }
    private void ToggleMaximize() => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void Minimize(object sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void Maximize(object sender, RoutedEventArgs e) => ToggleMaximize();
    private void CloseWindow(object sender, RoutedEventArgs e) => Close();
    private void ApplyTheme() { accent = settings.Theme switch { "Синяя" => Color.FromRgb(75, 143, 230), "Изумрудная" => Color.FromRgb(45, 166, 132), "Розовая" => Color.FromRgb(204, 100, 160), _ => Color.FromRgb(139, 92, 246) }; }
    private void BuildNavigation()
    {
        Navigation.Children.Clear();
        foreach (var p in pages) { var b = new WpfButton { Content = p, HorizontalContentAlignment = HorizontalAlignment.Left, Background = p == page ? new SolidColorBrush(accent) : Brushes.Transparent }; b.Click += (_, _) => Navigate(p); Navigation.Children.Add(b); }
    }
    private void Navigate(string target)
    {
        pageCleanup?.Invoke(); pageCleanup = null;
        page = target; BuildNavigation(); ContentPanel.Children.Clear();
        PageTitle(target);
        switch (target) {
            case "Главная": Home(); break; case "Звук": Audio(0); break; case "Микрофон": Audio(1); break;
            case "Процессы": ProcessesPage(); break; case "Мониторы": Displays(); break; case "Скриншоты": Screenshots(); break;
            case "Запись экрана": try { RecordingPage(); } catch (Exception ex) { Note("Модуль записи недоступен: " + ex.Message); } break;
            case "Горячие клавиши": HotkeysPage(); break;
            case "Система": SystemPage(); break; case "Настройки": SettingsPage(); break;
        }
    }
    private void PageTitle(string text) { ContentPanel.Children.Add(new TextBlock { Text = text, FontSize = 27, FontWeight = FontWeights.SemiBold, Margin = new Thickness(0, 0, 0, 18) }); }
    private void Note(string text) { ContentPanel.Children.Add(new TextBlock { Text = text, Foreground = new SolidColorBrush(Color.FromRgb(194, 185, 205)), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 4, 0, 14), LineHeight = 22 }); }
    private WpfButton Action(string text, Action action) { var b = new WpfButton { Content = text, HorizontalAlignment = HorizontalAlignment.Left, MinWidth = 180 }; b.Click += (_, _) => { try { action(); } catch (Exception ex) { Error(ex); } }; ContentPanel.Children.Add(b); return b; }
    private static void Error(Exception e) => WpfMessageBox.Show(e.Message, "NOVA Control", MessageBoxButton.OK, MessageBoxImage.Warning);
    private static void OpenSettings(string uri) => Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true });
    private void Home()
    {
        Note("Управление компьютером в одном месте. Данные остаются на этом устройстве.");
        Note($"Логических процессоров: {Environment.ProcessorCount}  ·  Windows: {Environment.OSVersion.Version}\nЗапись экрана: {(recording?.Busy == true ? recording.Status : "остановлена")}");
        try { using var output = new AudioService(); using var input = new AudioService(1); Note($"Звук по умолчанию: {(output.Muted ? "выключен" : $"{output.Level * 100:0}%")}  ·  Микрофон: {(input.Muted ? "выключен" : "включён")}"); } catch { Note("Состояние звука или микрофона недоступно. Проверьте устройства в настройках Windows."); }
        Action("Управление звуком →", () => Navigate("Звук")); Action("Открыть процессы →", () => Navigate("Процессы")); Action("Сделать скриншот →", () => Navigate("Скриншоты"));
    }
    private record DeviceChoice(string Id, string Name) { public override string ToString() => Name; }
    private void Audio(int flow)
    {
        Note(flow == 0 ? "Выберите устройство для управления. Устройство по умолчанию изменяется только после отдельного подтверждения." : "Выберите микрофон. Проверка передаёт звук на выбранное устройство вывода, не сохраняя файл.");
        var enumerator = new MMDeviceEnumerator(); var sessions = new List<AudioSessionControl>(); var refreshTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) }; MMDevice? selectedDevice = null;
        pageCleanup = () => { refreshTimer.Stop(); foreach (var session in sessions) session.Dispose(); sessions.Clear(); selectedDevice?.Dispose(); enumerator.Dispose(); };
        try {
            var choices = new List<DeviceChoice>(); var devices = enumerator.EnumerateAudioEndPoints(flow == 0 ? DataFlow.Render : DataFlow.Capture, DeviceState.Active);
            foreach (var device in devices) { using (device) choices.Add(new(device.ID, device.FriendlyName)); }
            if (choices.Count == 0) { Note("Активные устройства не найдены. Проверьте подключение и настройки Windows."); Action("Настройки звука Windows ↗", () => OpenSettings("ms-settings:sound")); return; }
            string? defaultId = null; try { using var def = enumerator.GetDefaultAudioEndpoint(flow == 0 ? DataFlow.Render : DataFlow.Capture, Role.Multimedia); defaultId = def.ID; } catch { }
            var picker = new ComboBox { ItemsSource = choices, SelectedIndex = Math.Max(0, choices.FindIndex(x => x.Id == (flow == 1 && microphone.Running ? microphone.InputId : defaultId))), IsEnabled = flow != 1 || !microphone.Running, Width = 360, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 12) }; ContentPanel.Children.Add(picker);
            var controls = new StackPanel(); ContentPanel.Children.Add(controls);
            var sessionPanel = new StackPanel(); ContentPanel.Children.Add(sessionPanel);
            int tick = 0;
            void LoadSessions() {
                if (flow != 0 || selectedDevice == null || Mouse.LeftButton == MouseButtonState.Pressed) return;
                foreach (var session in sessions) session.Dispose(); sessions.Clear(); sessionPanel.Children.Clear();
                try {
                    selectedDevice.AudioSessionManager.RefreshSessions(); var collection = selectedDevice.AudioSessionManager.Sessions;
                    sessionPanel.Children.Add(new TextBlock { Text = "Аудиосессии приложений", FontSize = 18, Margin = new Thickness(0, 16, 0, 8) });
                    for (int i = 0; i < collection.Count; i++) {
                        var session = collection[i];
                        try {
                            if (session.State != AudioSessionState.AudioSessionStateActive || session.SimpleAudioVolume == null) { session.Dispose(); continue; }
                            sessions.Add(session); string name = session.DisplayName;
                            if (string.IsNullOrWhiteSpace(name)) { try { using var p = Process.GetProcessById((int)session.GetProcessID); name = p.ProcessName; } catch { name = session.IsSystemSoundsSession ? "Системные звуки" : "Аудиосессия"; } }
                            var heading = new TextBlock { Text = name, Margin = new Thickness(0, 8, 0, 3) }; sessionPanel.Children.Add(heading);
                            var slider = new Slider { Minimum = 0, Maximum = 100, Value = session.SimpleAudioVolume.Volume * 100, Width = 300, HorizontalAlignment = HorizontalAlignment.Left };
                            slider.ValueChanged += (_, _) => { try { session.SimpleAudioVolume.Volume = (float)(slider.Value / 100); } catch (Exception ex) { Error(ex); } }; sessionPanel.Children.Add(slider);
                            var mute = new CheckBox { Content = "Без звука", IsChecked = session.SimpleAudioVolume.Mute, Foreground = Brushes.White }; mute.Click += (_, _) => { try { session.SimpleAudioVolume.Mute = mute.IsChecked == true; } catch (Exception ex) { Error(ex); } }; sessionPanel.Children.Add(mute);
                        } catch { if (!sessions.Contains(session)) session.Dispose(); }
                    }
                    if (sessions.Count == 0) sessionPanel.Children.Add(new TextBlock { Text = "Активных аудиосессий нет.", Foreground = Brushes.LightGray });
                } catch (Exception ex) { sessionPanel.Children.Add(new TextBlock { Text = "Не удалось получить аудиосессии: " + ex.Message, TextWrapping = TextWrapping.Wrap }); }
            }
            void LoadDevice() {
                foreach (var session in sessions) session.Dispose(); sessions.Clear(); selectedDevice?.Dispose(); selectedDevice = null; controls.Children.Clear(); sessionPanel.Children.Clear();
                try {
                    if (picker.SelectedItem is not DeviceChoice choice) return;
                    selectedDevice = enumerator.GetDevice(choice.Id); var device = selectedDevice;
                    var label = new TextBlock { Text = $"Уровень: {device.AudioEndpointVolume.MasterVolumeLevelScalar * 100:0}%", Margin = new Thickness(0, 4, 0, 6) }; controls.Children.Add(label);
                    var slider = new Slider { Minimum = 0, Maximum = 100, Value = device.AudioEndpointVolume.MasterVolumeLevelScalar * 100, Width = 320, HorizontalAlignment = HorizontalAlignment.Left }; slider.ValueChanged += (_, _) => { try { device.AudioEndpointVolume.MasterVolumeLevelScalar = (float)(slider.Value / 100); label.Text = $"Уровень: {slider.Value:0}%"; } catch (Exception ex) { Error(ex); } }; controls.Children.Add(slider);
                    var mute = new CheckBox { Content = "Отключить звук устройства", IsChecked = device.AudioEndpointVolume.Mute, Foreground = Brushes.White, Margin = new Thickness(0, 8, 0, 12) }; mute.Click += (_, _) => { try { device.AudioEndpointVolume.Mute = mute.IsChecked == true; } catch (Exception ex) { Error(ex); } }; controls.Children.Add(mute);
                    if (flow == 1) {
                        var meter = new ProgressBar { Minimum = 0, Maximum = 1, Width = 320, Height = 12, HorizontalAlignment = HorizontalAlignment.Left }; controls.Children.Add(new TextBlock { Text = "Входящий уровень", Margin = new Thickness(0, 8, 0, 4) }); controls.Children.Add(meter);
                        var outputs = new List<DeviceChoice>(); foreach (var output in enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active)) { using (output) outputs.Add(new(output.ID, output.FriendlyName)); }
                        string? outputDefault = null; try { using var def = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, Role.Multimedia); outputDefault = def.ID; } catch { }
                        controls.Children.Add(new TextBlock { Text = "Устройство прослушивания", Margin = new Thickness(0, 8, 0, 4) });
                        var outputPicker = new ComboBox { ItemsSource = outputs, SelectedIndex = outputs.Count == 0 ? -1 : Math.Max(0, outputs.FindIndex(x => x.Id == (microphone.Running ? microphone.OutputId : outputDefault))), Width = 320, HorizontalAlignment = HorizontalAlignment.Left, IsEnabled = !microphone.Running }; controls.Children.Add(outputPicker);
                        var test = new WpfButton { Content = microphone.Running ? "Отключить проверку" : "Включить проверку микрофона", HorizontalAlignment = HorizontalAlignment.Left }; controls.Children.Add(test);
                        test.Click += (_, _) => { try { if (microphone.Running) microphone.Dispose(); else { if (WpfMessageBox.Show("Возможны громкое эхо и акустическая обратная связь. Рекомендуется использовать наушники. Включить проверку?", "Проверка микрофона", MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return; if (outputPicker.SelectedItem is not DeviceChoice outputChoice) throw new InvalidOperationException("Выберите устройство вывода."); microphone.Start(choice.Id, outputChoice.Id); } picker.IsEnabled = outputPicker.IsEnabled = !microphone.Running; test.Content = microphone.Running ? "Отключить проверку" : "Включить проверку микрофона"; } catch (Exception ex) { Error(ex); } };
                        refreshTimer.Tick += UpdateMeter;
                        void UpdateMeter(object? sender, EventArgs args) { if (selectedDevice != device) { refreshTimer.Tick -= UpdateMeter; return; } try { meter.Value = device.AudioMeterInformation.MasterPeakValue; } catch { meter.IsEnabled = false; meter.ToolTip = "Индикатор уровня недоступен; обновите устройства."; } }
                    } else LoadSessions();
                } catch (Exception ex) { controls.Children.Add(new TextBlock { Text = "Устройство недоступно: " + ex.Message, TextWrapping = TextWrapping.Wrap }); }
            }
            picker.SelectionChanged += (_, _) => LoadDevice(); LoadDevice();
            refreshTimer.Tick += (_, _) => { if (++tick % 2 == 0) LoadSessions(); }; refreshTimer.Start();
            if (flow == 0) Action("Сделать устройством по умолчанию", () => { if (picker.SelectedItem is not DeviceChoice choice) throw new InvalidOperationException("Выберите устройство вывода."); DefaultAudioDeviceService.SetOutput(choice.Id); WpfMessageBox.Show("Windows подтвердила устройство по умолчанию для всех ролей.", "Звук", MessageBoxButton.OK, MessageBoxImage.Information); });
            Action("Настройки звука Windows ↗", () => OpenSettings("ms-settings:sound")); Action("Обновить устройства", () => Navigate(page));
        } catch (Exception ex) { Note("Ошибка доступа к аудиоустройствам: " + ex.Message); Action("Настройки звука Windows ↗", () => OpenSettings("ms-settings:sound")); }
    }
    private WpfTextBox? search; private DataGrid? grid; private List<ProcessRow> rows = [];
    private void ProcessesPage()
    {
        Note("CPU рассчитан по изменению времени процесса и нормализован по числу логических процессоров. Первый отсчёт недоступен до следующего обновления. Некоторые защищённые процессы могут быть недоступны.");
        search = new WpfTextBox { Width = 300, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 12), ToolTip = "Поиск по имени или PID" }; search.TextChanged += (_, _) => FilterProcesses(); ContentPanel.Children.Add(search);
        grid = new DataGrid { AutoGenerateColumns = false, IsReadOnly = true, Height = 350, CanUserSortColumns = true, SelectionMode = DataGridSelectionMode.Single, Background = new SolidColorBrush(Color.FromRgb(35, 29, 44)), Foreground = Brushes.Black };
        grid.Columns.Add(new DataGridTextColumn { Header = "Процесс", Binding = new System.Windows.Data.Binding("Name"), Width = new DataGridLength(1, DataGridLengthUnitType.Star) });
        grid.Columns.Add(new DataGridTextColumn { Header = "PID", Binding = new System.Windows.Data.Binding("Pid"), Width = 90 });
        grid.Columns.Add(new DataGridTextColumn { Header = "CPU, %", Binding = new System.Windows.Data.Binding("Cpu") { StringFormat = "F1" }, Width = 100 });
        grid.Columns.Add(new DataGridTextColumn { Header = "Память, байт", Binding = new System.Windows.Data.Binding("Memory") { StringFormat = "N0" }, Width = 150 }); ContentPanel.Children.Add(grid);
        Action("Завершить выбранный процесс", () => { if (grid?.SelectedItem is not ProcessRow row) { WpfMessageBox.Show("Выберите процесс."); return; } if (WpfMessageBox.Show($"Завершить {row.Name} (PID {row.Pid})? Несохранённые данные могут быть потеряны.", "Подтверждение", MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes) { ProcessService.Stop(row); _ = RefreshProcesses(); } });
        _ = RefreshProcesses();
    }
    private async Task RefreshProcesses() { if (sampling) return; sampling = true; try { var result = await Task.Run(processes.Sample); if (page == "Процессы") { rows = result; FilterProcesses(); } } catch (Exception ex) { if (page == "Процессы") Error(ex); } finally { sampling = false; } }
    private void FilterProcesses() { if (grid == null) return; var q = search?.Text.Trim() ?? ""; grid.ItemsSource = rows.Where(r => r.Name.Contains(q, StringComparison.CurrentCultureIgnoreCase) || r.Pid.ToString().Contains(q)).ToList(); }
    private void Displays()
    {
        Note("Подключённые мониторы:"); foreach (var screen in System.Windows.Forms.Screen.AllScreens) Note($"{screen.DeviceName}  ·  {screen.Bounds.Width} × {screen.Bounds.Height}" + (screen.Primary ? "  ·  основной" : ""));
        Note("Аппаратная яркость через WMI доступна только для совместимых встроенных дисплеев. Для внешних мониторов проверяется DDC/CI. Определение и управление зависят от драйвера и настройки монитора.");
        var panel = new StackPanel(); ContentPanel.Children.Add(panel); panel.Children.Add(new TextBlock { Text = "Поиск устройств управления яркостью…" });
        _ = LoadBrightness(panel);
        var external = new StackPanel(); ContentPanel.Children.Add(external); external.Children.Add(new TextBlock { Text = "Поиск DDC/CI-мониторов…" }); _ = LoadDdcBrightness(external);
        Action("Настройки дисплея Windows ↗", () => OpenSettings("ms-settings:display"));
    }
    private async Task LoadBrightness(StackPanel panel)
    {
        try {
            var displays = await Task.Run(DisplayBrightnessService.GetDisplays); if (page != "Мониторы") return; panel.Children.Clear();
            if (displays.Count == 0) { panel.Children.Add(new TextBlock { Text = "Совместимые WMI-дисплеи не найдены.", TextWrapping = TextWrapping.Wrap }); return; }
            foreach (var display in displays) {
                panel.Children.Add(new TextBlock { Text = display.Instance, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 8, 0, 4) });
                var slider = new Slider { Minimum = 0, Maximum = 100, Value = display.Current, Width = 300, HorizontalAlignment = HorizontalAlignment.Left }; panel.Children.Add(slider);
                var apply = new WpfButton { Content = "Применить яркость", HorizontalAlignment = HorizontalAlignment.Left }; panel.Children.Add(apply);
                apply.Click += async (_, _) => { apply.IsEnabled = false; try { await Task.Run(() => DisplayBrightnessService.Set(display.Instance, (byte)slider.Value)); } catch (Exception ex) { Error(ex); } finally { apply.IsEnabled = true; } };
            }
        } catch (Exception ex) { if (page == "Мониторы") { panel.Children.Clear(); panel.Children.Add(new TextBlock { Text = "Яркость недоступна: " + ex.Message, TextWrapping = TextWrapping.Wrap }); } }
    }
    private async Task LoadDdcBrightness(StackPanel panel)
    {
        try {
            var displays = await Task.Run(DdcBrightnessService.GetDisplays); if (page != "Мониторы") return; panel.Children.Clear();
            if (displays.Count == 0) { panel.Children.Add(new TextBlock { Text = "DDC/CI-мониторы не обнаружены.", TextWrapping = TextWrapping.Wrap }); return; }
            foreach (var display in displays) {
                panel.Children.Add(new TextBlock { Text = $"{display.Screen} · {display.Name}" + (display.Supported ? "" : " · яркость недоступна"), TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 10, 0, 4) });
                if (!display.Supported) continue;
                var slider = new Slider { Minimum = 0, Maximum = 100, Value = 100.0 * (display.Current - display.Minimum) / (display.Maximum - display.Minimum), Width = 300, HorizontalAlignment = HorizontalAlignment.Left }; panel.Children.Add(slider);
                var apply = new WpfButton { Content = "Применить DDC/CI", HorizontalAlignment = HorizontalAlignment.Left }; panel.Children.Add(apply);
                apply.Click += async (_, _) => { apply.IsEnabled = false; try { int value = (int)slider.Value; await Task.Run(() => DdcBrightnessService.Set(display, value)); } catch (Exception ex) { Error(ex); } finally { apply.IsEnabled = true; } };
            }
        } catch (Exception ex) { if (page == "Мониторы") { panel.Children.Clear(); panel.Children.Add(new TextBlock { Text = "DDC/CI недоступен: " + ex.Message, TextWrapping = TextWrapping.Wrap }); } }
    }
    private void Screenshots()
    {
        Note("Выберите рабочий стол или отдельный монитор. Окно NOVA Control на время захвата сворачивается. В редакторе доступны перо, маркер, отмена и повтор. Захват окна, области и другие инструменты пока недоступны.");
        var screens = System.Windows.Forms.Screen.AllScreens;
        var sources = new List<string> { "Весь рабочий стол" };
        sources.AddRange(screens.Select((screen, index) => $"Монитор {index + 1}: {screen.Bounds.Width} × {screen.Bounds.Height}" + (screen.Primary ? " (основной)" : "")));
        var sourcePicker = new ComboBox { ItemsSource = sources, SelectedIndex = 0, Width = 300, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 8) }; ContentPanel.Children.Add(sourcePicker);
        var capture = new WpfButton { Content = "Сделать скриншот", HorizontalAlignment = HorizontalAlignment.Left }; ContentPanel.Children.Add(capture);
        var image = new System.Windows.Controls.Image { MaxHeight = 350, Stretch = Stretch.Uniform, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 16, 0, 10), Source = screenshot }; ContentPanel.Children.Add(image);
        var edit = Action("Редактировать снимок…", () => { if (screenshot == null) return; var editor = new ScreenshotEditor(screenshot) { Owner = this }; if (editor.ShowDialog() == true && editor.Result != null) { screenshot = editor.Result; image.Source = screenshot; } }); edit.IsEnabled = screenshot != null;
        var copy = Action("Копировать изображение", () => { if (screenshot != null) System.Windows.Clipboard.SetImage(screenshot); }); copy.IsEnabled = screenshot != null;
        var save = Action("Сохранить PNG…", () => { if (screenshot == null) return; var folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "NOVA Control"); Directory.CreateDirectory(folder); var dialog = new SaveFileDialog { Filter = "Изображение PNG|*.png", InitialDirectory = folder, FileName = $"NOVA-{DateTime.Now:yyyy-MM-dd_HH-mm-ss}.png" }; if (dialog.ShowDialog(this) == true) { var encoder = new PngBitmapEncoder(); encoder.Frames.Add(BitmapFrame.Create(screenshot)); using var file = File.Create(dialog.FileName); encoder.Save(file); } }); save.IsEnabled = screenshot != null;
        capture.Click += async (_, _) => { capture.IsEnabled = false; try { var selected = sourcePicker.SelectedIndex; var bounds = selected <= 0 ? System.Windows.Forms.SystemInformation.VirtualScreen : screens[selected - 1].Bounds; await CaptureDesktop(bounds); image.Source = screenshot; edit.IsEnabled = copy.IsEnabled = save.IsEnabled = screenshot != null; } catch (Exception ex) { Error(ex); } finally { capture.IsEnabled = true; } };
    }
    private async Task CaptureDesktop(System.Drawing.Rectangle? selectedBounds = null)
    {
        if (capturing) throw new InvalidOperationException("Снимок уже выполняется.");
        capturing = true;
        var oldState = WindowState;
        try { WindowState = WindowState.Minimized; await Task.Delay(500); var r = selectedBounds ?? System.Windows.Forms.SystemInformation.VirtualScreen; using var bitmap = new System.Drawing.Bitmap(r.Width, r.Height); using (var g = System.Drawing.Graphics.FromImage(bitmap)) g.CopyFromScreen(r.Left, r.Top, 0, 0, r.Size); using var ms = new MemoryStream(); bitmap.Save(ms, System.Drawing.Imaging.ImageFormat.Png); ms.Position = 0; var result = new BitmapImage(); result.BeginInit(); result.CacheOption = BitmapCacheOption.OnLoad; result.StreamSource = ms; result.EndInit(); result.Freeze(); screenshot = result; }
        finally { capturing = false; WindowState = oldState == WindowState.Minimized ? WindowState.Normal : oldState; Activate(); }
    }
    private record RecordingChoice(string Name, string? Display, IntPtr Window) { public override string ToString() => Name; }
    private void RecordingPage()
    {
        Note("Запись MP4/H.264 через Media Foundation. Для окна используется Windows Graphics Capture; наличие кодека и захвата зависит от Windows, драйвера и устройства. Запись начинается только по нажатию кнопки.");
        try {
            if (recording == null) { recording = new ScreenRecordingService(Dispatcher); recording.Finished += (message, ok) => WpfMessageBox.Show(message, "Запись экрана", MessageBoxButton.OK, ok ? MessageBoxImage.Information : MessageBoxImage.Warning); }
            var sources = new List<RecordingChoice>();
            foreach (var screen in System.Windows.Forms.Screen.AllScreens) sources.Add(new($"Монитор {screen.DeviceName} · {screen.Bounds.Width} × {screen.Bounds.Height}", screen.DeviceName, IntPtr.Zero));
            foreach (var window in Recorder.GetWindows()) { if (!string.IsNullOrWhiteSpace(window.Title) && window.Handle != new WindowInteropHelper(this).Handle) sources.Add(new("Окно: " + window.Title, null, window.Handle)); }
            var picker = new ComboBox { ItemsSource = sources, SelectedIndex = sources.Count > 0 ? 0 : -1, Width = 420, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 10) }; ContentPanel.Children.Add(picker);
            var sound = new ComboBox { ItemsSource = new[] { "Без звука", "Системный звук", "Микрофон", "Системный звук и микрофон" }, SelectedIndex = 0, Width = 300, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 10) }; ContentPanel.Children.Add(sound);
            var folder = new TextBlock { Text = "Папка: " + settings.VideoFolder, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 8) }; ContentPanel.Children.Add(folder);
            Action("Изменить папку…", () => { using var dialog = new System.Windows.Forms.FolderBrowserDialog { Description = "Папка для видеозаписей", SelectedPath = settings.VideoFolder }; if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK) { settings.VideoFolder = dialog.SelectedPath; settings.Save(); folder.Text = "Папка: " + settings.VideoFolder; } });
            var status = new TextBlock { Margin = new Thickness(0, 12, 0, 8), FontWeight = FontWeights.Bold, TextWrapping = TextWrapping.Wrap }; ContentPanel.Children.Add(status);
            var start = Action("Начать запись", () => { if (picker.SelectedItem is not RecordingChoice item) throw new InvalidOperationException("Выберите доступный источник."); RecordingSourceBase source = item.Display != null ? new DisplayRecordingSource(item.Display) : new WindowRecordingSource(item.Window); recording.Start(source, item.Name, sound.SelectedItem as string ?? "Без звука", settings.VideoFolder); });
            var pause = Action("Пауза", () => recording.Pause()); var resume = Action("Продолжить", () => recording.Resume()); var stop = Action("Остановить и сохранить", () => recording.Stop());
            void Update() { status.Text = $"{recording.Status} · {recording.Elapsed.ToString(@"hh\:mm\:ss")}\n{recording.Source}"; start.IsEnabled = !recording.Busy && picker.SelectedItem != null; picker.IsEnabled = sound.IsEnabled = !recording.Busy; pause.IsEnabled = recording.Busy && recording.Status == "Запись"; resume.IsEnabled = recording.Busy && recording.Status == "Пауза"; stop.IsEnabled = recording.Busy && recording.Status != "Сохранение"; }
            recording.Changed += Update; var clock = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) }; clock.Tick += (_, _) => Update(); clock.Start(); pageCleanup = () => { clock.Stop(); recording.Changed -= Update; };
            Update();
        } catch (Exception ex) { Note("Запись недоступна: " + ex.Message + ". Проверьте поддержку Media Foundation и компоненты Windows."); }
    }
    private void RegisterHotkeys()
    {
        if (hotkeys == null) return;
        hotkeys.Clear(); var failures = new List<string>(); int id = 1;
        foreach (var action in new[] { "Скриншот", "Отключить звук" }) { var value = settings.Hotkeys.GetValueOrDefault(action, "Отключено"); if (!hotkeys.Register(id++, action, value)) failures.Add($"{action} ({value})"); }
        hotkeyStatus = failures.Count == 0 ? "Назначенные сочетания зарегистрированы." : "Не удалось зарегистрировать: " + string.Join(", ", failures) + ". Сочетание занято или недоступно Windows.";
    }
    private async void HotkeyInvoked(string action)
    {
        try {
            if (action == "Отключить звук") { using var audio = new AudioService(); audio.Muted = !audio.Muted; if (page == "Звук" || page == "Главная") Navigate(page); }
            else if (action == "Скриншот") { await CaptureDesktop(); Navigate("Скриншоты"); }
        } catch (Exception ex) { Error(ex); }
    }
    private void HotkeysPage()
    {
        Note("Сочетания работают глобально через RegisterHotKey. Доступные действия ограничены реализованными функциями. " + hotkeyStatus);
        var choices = new[] { "Отключено", "Ctrl+Alt+S", "Ctrl+Alt+M", "Ctrl+Alt+P", "Ctrl+Alt+K", "Ctrl+Alt+N" };
        foreach (var action in new[] { "Скриншот", "Отключить звук" }) {
            var label = new TextBlock { Text = action, Margin = new Thickness(0, 10, 0, 4) }; ContentPanel.Children.Add(label);
            var combo = new ComboBox { ItemsSource = choices, SelectedItem = settings.Hotkeys.GetValueOrDefault(action, "Отключено"), Width = 200, HorizontalAlignment = HorizontalAlignment.Left };
            combo.SelectionChanged += (_, _) => { if (combo.SelectedItem is not string choice) return; if (choice != "Отключено" && settings.Hotkeys.Any(x => x.Key != action && x.Value == choice)) { WpfMessageBox.Show("Это сочетание уже назначено другому действию."); Navigate("Горячие клавиши"); return; } settings.Hotkeys[action] = choice; try { settings.Save(); RegisterHotkeys(); Navigate("Горячие клавиши"); } catch (Exception ex) { Error(ex); } };
            ContentPanel.Children.Add(combo);
        }
        Action("Восстановить значения по умолчанию", () => { settings.Hotkeys = new() { ["Скриншот"] = "Ctrl+Alt+S", ["Отключить звук"] = "Ctrl+Alt+M" }; settings.Save(); RegisterHotkeys(); Navigate("Горячие клавиши"); });

    }
    private void SystemPage()
    {
        var mem = new MemoryStatus { Length = (uint)Marshal.SizeOf<MemoryStatus>() }; if (GlobalMemoryStatusEx(ref mem)) Note($"Оперативная память: {(mem.TotalPhys - mem.AvailPhys) / 1073741824.0:F1} из {mem.TotalPhys / 1073741824.0:F1} ГиБ используется.");
        foreach (var d in DriveInfo.GetDrives()) { try { if (d.IsReady) Note($"Диск {d.Name}: свободно {d.AvailableFreeSpace / 1073741824.0:F1} из {d.TotalSize / 1073741824.0:F1} ГиБ"); } catch (IOException) { } catch (UnauthorizedAccessException) { } }
        var battery = System.Windows.Forms.SystemInformation.PowerStatus; Note(battery.BatteryChargeStatus.HasFlag(System.Windows.Forms.BatteryChargeStatus.NoSystemBattery) ? "Батарея не обнаружена." : $"Батарея: {battery.BatteryLifePercent * 100:0}% · питание: {battery.PowerLineStatus}");
        Note(System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable() ? "Сетевое подключение: доступно (без проверки интернета)." : "Сетевое подключение: недоступно.");
        Action("Настройки системы ↗", () => OpenSettings("ms-settings:system")); Action("Настройки сети ↗", () => OpenSettings("ms-settings:network")); Action("Блокировать компьютер", () => { if (WpfMessageBox.Show("Заблокировать компьютер?", "Подтверждение", MessageBoxButton.YesNo) == MessageBoxResult.Yes && !LockWorkStation()) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error()); });
    }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Auto)] private struct MemoryStatus { public uint Length, MemoryLoad; public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile, TotalVirtual, AvailVirtual, AvailExtendedVirtual; }
    [DllImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);
    [DllImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool LockWorkStation();
    private void SettingsPage()
    {
        Note("Цвет акцента сохраняется локально и применяется после выбора."); var combo = new ComboBox { Width = 220, HorizontalAlignment = HorizontalAlignment.Left, ItemsSource = new[] { "Фиолетовая", "Синяя", "Изумрудная", "Розовая" }, SelectedItem = settings.Theme }; combo.SelectionChanged += (_, _) => { if (combo.SelectedItem is string theme) { settings.Theme = theme; try { settings.Save(); ApplyTheme(); BuildNavigation(); } catch (Exception ex) { Error(ex); } } }; ContentPanel.Children.Add(combo);
        Note("\nNOVA Control · версия 0.1.0\nBy Chainsaw, Discord: ron1njx\nБез телеметрии и облачных сервисов.");
    }
}
