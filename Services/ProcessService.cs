using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
namespace NovaControl.Services;
public record ProcessRow(string Name, int Pid, double? Cpu, long Memory, DateTime Start);
public sealed class ProcessService
{
    private Dictionary<int, (TimeSpan Time, DateTime Stamp, DateTime Start)> previous = new();
    public List<ProcessRow> Sample()
    {
        var now = DateTime.UtcNow; var next = new Dictionary<int, (TimeSpan, DateTime, DateTime)>(); var rows = new List<ProcessRow>();
        foreach (var p in Process.GetProcesses()) using (p)
        {
            try {
                var id = p.Id; var time = p.TotalProcessorTime; var start = p.StartTime.ToUniversalTime(); double? cpu = null;
                if (previous.TryGetValue(id, out var old) && old.Start == start && now > old.Stamp)
                    cpu = Math.Clamp((time - old.Time).TotalMilliseconds / (now - old.Stamp).TotalMilliseconds / Environment.ProcessorCount * 100, 0, 100);
                next[id] = (time, now, start); rows.Add(new(p.ProcessName, id, cpu, p.WorkingSet64, start));
            } catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or NotSupportedException or UnauthorizedAccessException) { }
        }
        previous = next; return rows;
    }
    [DllImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsProcessCritical(SafeProcessHandle handle, [MarshalAs(UnmanagedType.Bool)] out bool critical);
    public static void Stop(ProcessRow row)
    {
        string[] protectedNames = ["system", "idle", "registry", "smss", "csrss", "wininit", "services", "lsass", "winlogon", "svchost", "dwm", "NOVAControl"];
        if (row.Pid <= 4 || row.Pid == Environment.ProcessId || protectedNames.Contains(row.Name, StringComparer.OrdinalIgnoreCase)) throw new InvalidOperationException("Этот процесс защищён от завершения приложением.");
        using var p = Process.GetProcessById(row.Pid);
        if (p.StartTime.ToUniversalTime() != row.Start || !string.Equals(p.ProcessName, row.Name, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Процесс уже изменился. Обновите список.");
        if (!IsProcessCritical(p.SafeHandle, out bool critical)) throw new System.ComponentModel.Win32Exception(Marshal.GetLastWin32Error(), "Не удалось проверить, является ли процесс критическим. Завершение отменено.");
        if (critical) throw new InvalidOperationException("Критический процесс Windows нельзя завершить.");
        p.Kill();
    }
}
