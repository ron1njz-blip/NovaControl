using System.Windows;
namespace NovaControl;
public partial class App : System.Windows.Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        if (e.Args.Contains("--verify-recording-backend")) {
            try { VerifyRecordingBackend(); Shutdown(0); }
            catch (System.Exception ex) { System.IO.File.WriteAllText(System.IO.Path.Combine(System.IO.Path.GetTempPath(), "nova-recorder-diagnostic.txt"), ex.ToString()); Shutdown(1); }
            return;
        }
        base.OnStartup(e);
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static void VerifyRecordingBackend() { _ = ScreenRecorderLib.Recorder.GetDisplays(); }
}
