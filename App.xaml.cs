using System.IO;
using System.Threading;
using System.Windows;
using ScreenRecorderLib;
namespace NovaControl;
public partial class App : System.Windows.Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        if (e.Args.Contains("--verify-recording-backend") || e.Args.Contains("--verify-recording-cycle")) {
            try { int result = e.Args.Contains("--verify-recording-cycle") ? VerifyRecordingCycle() : VerifyRecordingBackend(); Shutdown(result); }
            catch (Exception ex) { File.WriteAllText(Path.Combine(Path.GetTempPath(), "nova-recorder-diagnostic.txt"), ex.ToString()); Shutdown(1); }
            return;
        }
        base.OnStartup(e);
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static int VerifyRecordingBackend() { _ = Recorder.GetDisplays(); return 0; }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static int VerifyRecordingCycle()
    {
        var displays = Recorder.GetDisplays(); if (displays.Count == 0) return 2;
        var path = Path.Combine(Path.GetTempPath(), "nova-ci-recording.mp4"); if (File.Exists(path)) File.Delete(path);
        using var signal = new ManualResetEventSlim(); string? error = null;
        var options = new RecorderOptions { SourceOptions = new SourceOptions(), AudioOptions = new AudioOptions { IsAudioEnabled = false } };
        options.SourceOptions.RecordingSources.Add(displays[0]);
        using var rec = Recorder.CreateRecorder(options);
        rec.OnRecordingComplete += (_, _) => signal.Set(); rec.OnRecordingFailed += (_, e) => { error = e.Error; signal.Set(); };
        rec.Record(path); if (!SpinWait.SpinUntil(() => rec.Status == RecorderStatus.Recording || signal.IsSet, TimeSpan.FromSeconds(10)) || signal.IsSet) throw new InvalidOperationException(error ?? "Запись не началась.");
        Thread.Sleep(1500); rec.Pause(); if (!SpinWait.SpinUntil(() => rec.Status == RecorderStatus.Paused || signal.IsSet, TimeSpan.FromSeconds(5)) || signal.IsSet) throw new InvalidOperationException(error ?? "Не удалось поставить запись на паузу.");
        Thread.Sleep(1000); rec.Resume(); if (!SpinWait.SpinUntil(() => rec.Status == RecorderStatus.Recording || signal.IsSet, TimeSpan.FromSeconds(5)) || signal.IsSet) throw new InvalidOperationException(error ?? "Не удалось продолжить запись.");
        Thread.Sleep(1500); rec.Stop();
        if (!signal.Wait(TimeSpan.FromSeconds(40))) throw new TimeoutException("Завершение записи превысило лимит времени.");
        if (error != null) throw new InvalidOperationException(error);
        if (!File.Exists(path) || new FileInfo(path).Length < 1024) throw new InvalidOperationException("Видео отсутствует или слишком мало.");
        return 0;
    }
}
