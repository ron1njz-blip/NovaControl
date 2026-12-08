using System.IO;
using System.Diagnostics;
using System.Windows.Threading;
using ScreenRecorderLib;
namespace NovaControl.Services;

public sealed class ScreenRecordingService : IDisposable
{
    private readonly Dispatcher dispatcher;
    private Recorder? recorder;
    private string? pendingPath;
    private bool busy;
    private readonly Stopwatch clock = new();
    public string Status { get; private set; } = "Остановлена";
    public string Source { get; private set; } = "";
    public bool Busy => busy;
    public TimeSpan Elapsed => clock.Elapsed;
    public event Action? Changed;
    public event Action<string, bool>? Finished;
    public ScreenRecordingService(Dispatcher dispatcher) { this.dispatcher = dispatcher; }
    public void Start(RecordingSourceBase source, string sourceName, string audio, string folder)
    {
        if (busy) throw new InvalidOperationException("Запись уже выполняется или сохраняется.");
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, $"NOVA-{DateTime.Now:yyyy-MM-dd_HH-mm-ss-fff}-{Guid.NewGuid().ToString()[..8]}.mp4");
        var options = new RecorderOptions { SourceOptions = new SourceOptions(), AudioOptions = new AudioOptions() };
        options.SourceOptions.RecordingSources.Add(source);
        if (audio is "Системный звук" or "Системный звук и микрофон") options.AudioOptions.AudioSources.Add(LoopbackAudioSource.Default);
        if (audio is "Микрофон" or "Системный звук и микрофон") options.AudioOptions.AudioSources.Add(CaptureAudioSource.Default);
        options.AudioOptions.IsAudioEnabled = audio != "Без звука";
        try {
            recorder = Recorder.CreateRecorder(options);
            recorder.OnStatusChanged += (_, e) => dispatcher.BeginInvoke(new Action(() => { if (!busy) return; Status = e.Status switch { RecorderStatus.Recording => "Запись", RecorderStatus.Paused => "Пауза", RecorderStatus.Finishing => "Сохранение", _ => Status }; if (e.Status == RecorderStatus.Recording) clock.Start(); else clock.Stop(); Changed?.Invoke(); }));
            recorder.OnRecordingComplete += (_, e) => dispatcher.BeginInvoke(new Action(() => Complete(e.FilePath, null)));
            recorder.OnRecordingFailed += (_, e) => dispatcher.BeginInvoke(new Action(() => Complete(path, e.Error)));
            pendingPath = path; Source = sourceName + " · " + audio; busy = true; Status = "Запуск"; clock.Restart(); clock.Stop();
            recorder.Record(path); Changed?.Invoke();
        } catch { busy = false; recorder?.Dispose(); recorder = null; pendingPath = null; try { if (File.Exists(path)) File.Delete(path); } catch { } throw; }
    }
    private void Complete(string path, string? error)
    {
        if (!busy) return; clock.Stop(); busy = false; recorder?.Dispose(); recorder = null;
        var actual = pendingPath ?? path; pendingPath = null;
        if (error == null && (!File.Exists(actual) || new FileInfo(actual).Length == 0)) error = "Файл записи не создан или пуст.";
        if (error != null) { try { if (File.Exists(actual)) File.Delete(actual); } catch { } Status = "Ошибка"; }
        else Status = "Сохранена";
        Changed?.Invoke(); Finished?.Invoke(error == null ? "Запись сохранена: " + actual : "Не удалось записать видео: " + error, error == null);
    }
    public void Pause() { if (!busy || Status != "Запись") throw new InvalidOperationException("Пауза доступна во время записи."); recorder!.Pause(); }
    public void Resume() { if (!busy || Status != "Пауза") throw new InvalidOperationException("Продолжение доступно после паузы."); recorder!.Resume(); }
    public void Stop() { if (!busy || Status == "Сохранение") return; var previous = Status; Status = "Сохранение"; clock.Stop(); Changed?.Invoke(); try { recorder!.Stop(); } catch { Status = previous; if (previous == "Запись") clock.Start(); Changed?.Invoke(); throw; } }
    public void Dispose() { if (busy) throw new InvalidOperationException("Сначала остановите запись и дождитесь сохранения."); recorder?.Dispose(); }
}
