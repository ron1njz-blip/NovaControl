using System.Runtime.InteropServices;
namespace NovaControl.Services;
// Windows Core Audio, master endpoint only. COM interfaces follow the Windows SDK vtable order.
public sealed class AudioService : IDisposable
{
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")] private class Enumerator { }
    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] private interface IMMDeviceEnumerator { int EnumAudioEndpoints(int flow, int state, out IntPtr devices); int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device); }
    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] private interface IMMDevice { int Activate(ref Guid iid, int context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object instance); int OpenPropertyStore(int access, out IntPtr store); int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id); int GetState(out int state); }
    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)] private interface IAudioEndpointVolume {
        int RegisterControlChangeNotify(IntPtr notify); int UnregisterControlChangeNotify(IntPtr notify); int GetChannelCount(out uint count); int SetMasterVolumeLevel(float level, ref Guid context); int SetMasterVolumeLevelScalar(float level, ref Guid context); int GetMasterVolumeLevel(out float level); int GetMasterVolumeLevelScalar(out float level); int SetChannelVolumeLevel(uint channel, float level, ref Guid context); int SetChannelVolumeLevelScalar(uint channel, float level, ref Guid context); int GetChannelVolumeLevel(uint channel, out float level); int GetChannelVolumeLevelScalar(uint channel, out float level); int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid context); int GetMute(out bool mute);
    }
    private readonly IMMDeviceEnumerator enumerator; private readonly IMMDevice device; private readonly IAudioEndpointVolume volume;
    public AudioService(int flow = 0) {
        enumerator = (IMMDeviceEnumerator)new Enumerator(); Check(enumerator.GetDefaultAudioEndpoint(flow, 1, out device)); var id = typeof(IAudioEndpointVolume).GUID; Check(device.Activate(ref id, 23, IntPtr.Zero, out var v)); volume = (IAudioEndpointVolume)v;
    }
    private static void Check(int hr) { if (hr < 0) Marshal.ThrowExceptionForHR(hr); }
    public float Level { get { Check(volume.GetMasterVolumeLevelScalar(out var v)); return v; } set { var c = Guid.Empty; Check(volume.SetMasterVolumeLevelScalar(value, ref c)); } }
    public bool Muted { get { Check(volume.GetMute(out var v)); return v; } set { var c = Guid.Empty; Check(volume.SetMute(value, ref c)); } }
    public void Dispose() { Marshal.ReleaseComObject(volume); Marshal.ReleaseComObject(device); Marshal.ReleaseComObject(enumerator); }
}
