using System.Windows;
namespace NovaControl;
public partial class App : System.Windows.Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        if (e.Args.Contains("--verify-recording-backend")) {
            try { VerifyRecordingBackend(); Shutdown(0); }
            catch { Shutdown(1); }
            return;
        }
        base.OnStartup(e);
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static void VerifyRecordingBackend() { _ = ScreenRecorderLib.Recorder.GetDisplays(); }
}
