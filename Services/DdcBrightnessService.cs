using System.Runtime.InteropServices;
using System.Windows.Forms;
namespace NovaControl.Services;
public record DdcDisplay(string Screen, int Index, string Name, uint Minimum, uint Current, uint Maximum, bool Supported);
public static class DdcBrightnessService
{
    [StructLayout(LayoutKind.Sequential)] private struct Point { public int X, Y; }
    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] private struct PhysicalMonitor { public IntPtr Handle; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description; }
    [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(Point point, uint flags);
    [DllImport("dxva2.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetNumberOfPhysicalMonitorsFromHMONITOR(IntPtr monitor, out uint count);
    [DllImport("dxva2.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetPhysicalMonitorsFromHMONITOR(IntPtr monitor, uint count, [Out] PhysicalMonitor[] monitors);
    [DllImport("dxva2.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool DestroyPhysicalMonitors(uint count, [In] PhysicalMonitor[] monitors);
    [DllImport("dxva2.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetMonitorBrightness(IntPtr monitor, out uint min, out uint current, out uint max);
    [DllImport("dxva2.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool SetMonitorBrightness(IntPtr monitor, uint value);
    private static PhysicalMonitor[] Open(string device)
    {
        var screen = Screen.AllScreens.FirstOrDefault(x => x.DeviceName == device) ?? throw new InvalidOperationException("Монитор отключён.");
        var rect = screen.Bounds; var hmonitor = MonitorFromPoint(new Point { X = rect.Left + rect.Width / 2, Y = rect.Top + rect.Height / 2 }, 0);
        if (hmonitor == IntPtr.Zero || !GetNumberOfPhysicalMonitorsFromHMONITOR(hmonitor, out var count) || count == 0) return [];
        var monitors = new PhysicalMonitor[count];
        if (!GetPhysicalMonitorsFromHMONITOR(hmonitor, count, monitors)) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error());
        return monitors;
    }
    public static List<DdcDisplay> GetDisplays()
    {
        var result = new List<DdcDisplay>();
        foreach (var screen in Screen.AllScreens) {
            PhysicalMonitor[] monitors;
            try { monitors = Open(screen.DeviceName); } catch { continue; }
            try { for (var i = 0; i < monitors.Length; i++) { var ok = GetMonitorBrightness(monitors[i].Handle, out var min, out var current, out var max) && max > min; result.Add(new(screen.DeviceName, i, monitors[i].Description, min, current, max, ok)); } }
            finally { if (monitors.Length > 0) DestroyPhysicalMonitors((uint)monitors.Length, monitors); }
        }
        return result;
    }
    public static void Set(DdcDisplay display, int percent)
    {
        var monitors = Open(display.Screen);
        try {
            if (display.Index >= monitors.Length || monitors[display.Index].Description != display.Name) throw new InvalidOperationException("Конфигурация мониторов изменилась. Обновите список.");
            var handle = monitors[display.Index].Handle;
            if (!GetMonitorBrightness(handle, out var min, out _, out var max) || max <= min) throw new InvalidOperationException("Яркость монитора через DDC/CI недоступна.");
            var value = min + (uint)Math.Round((max - min) * Math.Clamp(percent, 0, 100) / 100.0);
            if (!SetMonitorBrightness(handle, value)) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(), "Монитор не принял изменение яркости.");
        } finally { if (monitors.Length > 0) DestroyPhysicalMonitors((uint)monitors.Length, monitors); }
    }
}
