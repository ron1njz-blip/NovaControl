using System.Runtime.InteropServices;
using System.Windows.Interop;
namespace NovaControl.Services;

public sealed class HotkeyService : IDisposable
{
    [DllImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
    [DllImport("user32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool UnregisterHotKey(IntPtr window, int id);
    private readonly IntPtr window;
    private readonly HwndSource source;
    private readonly Dictionary<int, string> registered = new();
    public event Action<string>? Invoked;
    public HotkeyService(IntPtr window) { this.window = window; source = HwndSource.FromHwnd(window) ?? throw new InvalidOperationException("Окно не готово для регистрации горячих клавиш."); source.AddHook(Hook); }
    public bool Register(int id, string action, string combination)
    {
        if (combination == "Отключено") return true;
        if (combination.Length != 10 || !combination.StartsWith("Ctrl+Alt+", StringComparison.Ordinal)) return false;
        var key = combination[^1];
        if (key < 'A' || key > 'Z') return false;
        if (!RegisterHotKey(window, id, 0x0001 | 0x0002 | 0x4000, key)) return false;
        registered[id] = action; return true;
    }
    public void Clear() { foreach (var id in registered.Keys) UnregisterHotKey(window, id); registered.Clear(); }
    private IntPtr Hook(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled) { if (msg == 0x0312 && registered.TryGetValue(wParam.ToInt32(), out var action)) { handled = true; Invoked?.Invoke(action); } return IntPtr.Zero; }
    public void Dispose() { Clear(); source.RemoveHook(Hook); }
}
