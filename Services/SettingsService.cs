using System.IO;
using System.Text.Json;
namespace NovaControl.Services;
public sealed class SettingsService
{
    public Dictionary<string, string> Hotkeys { get; set; } = new() { ["Скриншот"] = "Ctrl+Alt+S", ["Отключить звук"] = "Ctrl+Alt+M" };
    public string VideoFolder { get; set; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyVideos), "NOVA Control");
    public string Theme { get; set; } = "Фиолетовая";
    private static readonly string PathName = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "NOVAControl", "settings.json");
    public static SettingsService Load() { try { return JsonSerializer.Deserialize<SettingsService>(File.ReadAllText(PathName)) ?? new(); } catch { return new(); } }
    public void Save() { Directory.CreateDirectory(Path.GetDirectoryName(PathName)!); File.WriteAllText(PathName, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true })); }
}
