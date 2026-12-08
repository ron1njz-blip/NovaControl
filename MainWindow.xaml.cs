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
    private string hotkeyStatus = "Регистрация ещё не выполнена.";
    private static readonly string[] pages = ["Главная", "Звук", "Микрофон", "Процессы", "Мониторы", "Скриншоты", "Запись экрана", "Горячие клавиши", "Система", "Настройки"];
    public MainWindow()
    {
        InitializeComponent(); ApplyTheme(); BuildNavigation(); Navigate("Главная");
        timer.Tick += async (_, _) => { if (page == "Процессы") await RefreshProcesses(); }; timer.Start();
        SourceInitialized += (_, _) => { try { hotkeys = new HotkeyService(new WindowInteropHelper(this).Handle); hotkeys.Invoked += HotkeyInvoked; RegisterHotkeys(); } catch (Exception ex) { hotkeyStatus = "Не удалось зарегистрировать горячие клавиши: " + ex.Message; } };
        Closed += (_, _) => { timer.Stop(); hotkeys?.Dispose(); };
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
        page = target; BuildNavigation(); ContentPanel.Children.Clear();
        PageTitle(target);
        switch (target) {
            case "Главная": Home(); break; case "Звук": Audio(0); break; case "Микрофон": Audio(1); break;
            case "Процессы": ProcessesPage(); break; case "Мониторы": Displays(); break; case "Скриншоты": Screenshots(); break;
            case "Запись экрана": Note("Запись экрана пока не реализована. Захват, кодирование MP4, пауза и запись звука недоступны; файлы не создаются."); break;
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
        Note($"Логических процессоров: {Environment.ProcessorCount}  ·  Windows: {Environment.OSVersion.Version}\nЗапись экрана: недоступна в этой версии");
        try { using var output = new AudioService(); using var input = new AudioService(1); Note($"Звук по умолчанию: {(output.Muted ? "выключен" : $"{output.Level * 100:0}%")}  ·  Микрофон: {(input.Muted ? "выключен" : "включён")}"); } catch { Note("Состояние звука или микрофона недоступно. Проверьте устройства в настройках Windows."); }
        Action("Управление звуком →", () => Navigate("Звук")); Action("Открыть процессы →", () => Navigate("Процессы")); Action("Сделать скриншот →", () => Navigate("Скриншоты"));
    }
    private void Audio(int flow)
    {
        Note(flow == 0 ? "Громкость устройства вывода Windows по умолчанию." : "Уровень устройства ввода Windows по умолчанию. Проверка микрофона и индикатор входа пока недоступны.");
        try {
            using var a = new AudioService(flow);
            var label = new TextBlock { Text = $"Уровень: {a.Level * 100:0}%", Margin = new Thickness(0, 10, 0, 6) }; ContentPanel.Children.Add(label);
            var slider = new Slider { Minimum = 0, Maximum = 100, Value = a.Level * 100, Width = 320, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 10) };
            slider.ValueChanged += (_, _) => { label.Text = $"Уровень: {slider.Value:0}%"; try { using var audio = new AudioService(flow); audio.Level = (float)(slider.Value / 100); } catch (Exception ex) { Error(ex); } }; ContentPanel.Children.Add(slider);
            var mute = new CheckBox { Content = "Отключить звук", IsChecked = a.Muted, Foreground = Brushes.White, Margin = new Thickness(0, 8, 0, 14) };
            mute.Click += (_, _) => { try { using var audio = new AudioService(flow); audio.Muted = mute.IsChecked == true; } catch (Exception ex) { Error(ex); Navigate(page); } }; ContentPanel.Children.Add(mute);
        } catch (Exception ex) { Note("Устройство недоступно: " + ex.Message); }
        Note(flow == 0 ? "Список аудиосессий, название и переключение устройства в приложении пока недоступны." : "Выбор устройства и прослушивание микрофона в приложении пока недоступны.");
        Action("Настройки звука Windows ↗", () => OpenSettings("ms-settings:sound")); Action("Обновить", () => Navigate(page));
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
    private void Displays() { Note("Подключённые мониторы. Аппаратное управление яркостью пока не реализовано; программное затемнение не используется."); foreach (var s in System.Windows.Forms.Screen.AllScreens) Note($"{s.DeviceName}  ·  {s.Bounds.Width} × {s.Bounds.Height}" + (s.Primary ? "  ·  основной" : "")); Action("Настройки дисплея Windows ↗", () => OpenSettings("ms-settings:display")); }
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
