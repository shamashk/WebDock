using System.IO;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace WebDock;

internal sealed class Settings
{
    public string Url          { get; set; } = "https://example.com";
    public double ThicknessDip { get; set; } = 380;   // perpendicular size of the dock (DIPs at 96 DPI)
    public int    MonitorIndex { get; set; } = 0;     // index into GetSortedScreens()
    public AppEdge Edge        { get; set; } = AppEdge.Right;

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters    = { new JsonStringEnumConverter() }
    };

    private static string FilePath => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "WebDock", "settings.json");

    public static Settings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath), Json)
                       ?? new Settings();
        }
        catch { /* corrupt file → use defaults */ }
        return new Settings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Json));
        }
        catch { }
    }
}
