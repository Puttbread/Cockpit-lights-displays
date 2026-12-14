using System.IO;
using System.Text.Json;
using CockpitLightBridge.Core.Sources.DcsBios;
using CockpitLightBridge.Core.Sources.XPlane;

namespace CockpitLightBridge.App;

public enum SourceKind
{
    Demo,
    Dcs,
    XPlane,
}

/// <summary>User settings, saved as JSON in %AppData%\CockpitLightBridge\settings.json.</summary>
public sealed class AppSettings
{
    public static string DataFolder { get; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "CockpitLightBridge");

    private static string FilePath => Path.Combine(DataFolder, "settings.json");
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public SourceKind Source { get; set; } = SourceKind.Demo;
    public bool ConnectOnStartup { get; set; }
    public DcsBiosSettings Dcs { get; set; } = new();
    public XPlaneSettings XPlane { get; set; } = new();

    public static AppSettings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath), JsonOptions) ?? new AppSettings();
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException)
        {
            // Unreadable settings: start with defaults rather than refusing to open.
        }
        return new AppSettings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(DataFolder);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, JsonOptions));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }
}
