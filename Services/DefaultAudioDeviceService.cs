using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
namespace NovaControl.Services;
// IPolicyConfig is an undocumented Windows interface; verify every role after requesting a change.
public static class DefaultAudioDeviceService
{
    [ComImport, Guid("870AF99C-171D-4F9E-AF0D-E63DF40C2BC9")] private class PolicyConfigClient { }
    [ComImport, Guid("F8679F50-850A-41CF-9C72-430F290290C8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IPolicyConfig
    {
        [PreserveSig] int GetMixFormat();
        [PreserveSig] int GetDeviceFormat();
        [PreserveSig] int ResetDeviceFormat();
        [PreserveSig] int SetDeviceFormat();
        [PreserveSig] int GetProcessingPeriod();
        [PreserveSig] int SetProcessingPeriod();
        [PreserveSig] int GetShareMode();
        [PreserveSig] int SetShareMode();
        [PreserveSig] int GetPropertyValue();
        [PreserveSig] int SetPropertyValue();
        [PreserveSig] int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string deviceId, int role);
        [PreserveSig] int SetEndpointVisibility();
    }
    public static void SetOutput(string id)
    {
        object? client = null;
        try {
            client = new PolicyConfigClient(); var policy = (IPolicyConfig)client;
            for (var role = 0; role < 3; role++) { int hr = policy.SetDefaultEndpoint(id, role); if (hr < 0) Marshal.ThrowExceptionForHR(hr); }
            using var enumerator = new MMDeviceEnumerator();
            foreach (var role in new[] { Role.Console, Role.Multimedia, Role.Communications }) { using var device = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, role); if (!string.Equals(device.ID, id, StringComparison.OrdinalIgnoreCase)) throw new InvalidOperationException("Windows не подтвердила изменение устройства для всех ролей."); }
        } catch (Exception ex) { throw new InvalidOperationException("Не удалось подтвердить переключение устройства. Некоторые роли могли измениться; проверьте настройки звука Windows. " + ex.Message, ex); }
        finally { if (client != null && Marshal.IsComObject(client)) Marshal.ReleaseComObject(client); }
    }
}
