using NAudio.CoreAudioApi;
using NAudio.Wave;
namespace NovaControl.Services;

public sealed class MicrophoneMonitor : IDisposable
{
    private MMDeviceEnumerator? enumerator;
    private MMDevice? input, output;
    private WasapiCapture? capture;
    private WasapiOut? playback;
    private bool stopping;
    public string? InputId { get; private set; }
    public string? OutputId { get; private set; }
    public bool Running => capture != null && !stopping;
    public event Action<string>? StoppedUnexpectedly;
    public void Start(string inputId, string outputId)
    {
        if (Running) throw new InvalidOperationException("Проверка уже включена.");
        try {
            enumerator = new MMDeviceEnumerator(); input = enumerator.GetDevice(inputId); output = enumerator.GetDevice(outputId); InputId = inputId; OutputId = outputId;
            capture = new WasapiCapture(input); playback = new WasapiOut(output, AudioClientShareMode.Shared, false, 100);
            var buffer = new BufferedWaveProvider(capture.WaveFormat) { DiscardOnBufferOverflow = true, BufferDuration = TimeSpan.FromSeconds(1) };
            capture.DataAvailable += (_, e) => buffer.AddSamples(e.Buffer, 0, e.BytesRecorded);
            capture.RecordingStopped += (_, e) => { if (!stopping) StoppedUnexpectedly?.Invoke(e.Exception?.Message ?? "Запись с устройства остановлена."); };
            playback.PlaybackStopped += (_, e) => { if (!stopping) StoppedUnexpectedly?.Invoke(e.Exception?.Message ?? "Устройство вывода остановлено."); };
            playback.Init(buffer); playback.Play(); capture.StartRecording();
        } catch { Dispose(); throw; }
    }
    public void Dispose()
    {
        stopping = true;
        try { capture?.StopRecording(); } catch { }
        try { playback?.Stop(); } catch { }
        capture?.Dispose(); capture = null; playback?.Dispose(); playback = null;
        input?.Dispose(); input = null; output?.Dispose(); output = null; enumerator?.Dispose(); enumerator = null;
        InputId = null; OutputId = null; stopping = false;
    }
}
