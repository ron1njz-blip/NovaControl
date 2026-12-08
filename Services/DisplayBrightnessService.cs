using System.Management;
namespace NovaControl.Services;
// WMI exposes brightness for compatible built-in displays. Instance names are shown as-is;
// no unreliable mapping to a particular desktop monitor is attempted.
public record BrightnessDisplay(string Instance, byte Current);
public static class DisplayBrightnessService
{
    public static List<BrightnessDisplay> GetDisplays()
    {
        using var search = new ManagementObjectSearcher(@"root\WMI", "SELECT InstanceName, CurrentBrightness FROM WmiMonitorBrightness WHERE Active = TRUE");
        using var found = search.Get(); var result = new List<BrightnessDisplay>();
        foreach (ManagementObject item in found) using (item) result.Add(new((string)item["InstanceName"], Convert.ToByte(item["CurrentBrightness"])));
        return result;
    }
    public static void Set(string instance, byte level)
    {
        using var search = new ManagementObjectSearcher(@"root\WMI", "SELECT * FROM WmiMonitorBrightnessMethods WHERE Active = TRUE");
        using var found = search.Get();
        foreach (ManagementObject item in found) using (item) {
            if (!string.Equals(item["InstanceName"] as string, instance, StringComparison.OrdinalIgnoreCase)) continue;
            using var args = item.GetMethodParameters("WmiSetBrightness"); args["Timeout"] = (uint)0; args["Brightness"] = level;
            using var result = item.InvokeMethod("WmiSetBrightness", args, null);
            if (result?["ReturnValue"] is uint code && code != 0) throw new InvalidOperationException($"Драйвер вернул ошибку яркости: {code}.");
            return;
        }
        throw new InvalidOperationException("Метод управления яркостью недоступен для этого дисплея.");
    }
}
