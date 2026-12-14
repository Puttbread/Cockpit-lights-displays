using System.Windows.Media;
using CockpitLightBridge.Core.Model;

namespace CockpitLightBridge.App.ViewModels;

/// <summary>One lamp tile in the live view.</summary>
public sealed class LampViewModel : ObservableObject
{
    private static readonly Brush LitTextBrush = Freeze(new SolidColorBrush(Color.FromRgb(0x12, 0x12, 0x12)));

    private double _level;
    private double _rawValue;
    private bool _isLit;

    public LampViewModel(int index, LightDefinition light)
    {
        Index = index;
        Light = light;
        var color = ToMediaColor(light.Color);
        GlowColor = color;
        FillBrush = Freeze(new SolidColorBrush(color));
        UnlitTextBrush = Freeze(new SolidColorBrush(Color.FromArgb(0x70, color.R, color.G, color.B)));
    }

    public int Index { get; }
    public LightDefinition Light { get; }
    public string Name => Light.Name;
    public string Category => Light.Category;
    public string Id => Light.Id;
    public bool IsDimmable => Light.IsDimmable;
    public Color GlowColor { get; }
    public Brush FillBrush { get; }
    public Brush UnlitTextBrush { get; }

    /// <summary>Brightness 0..1.</summary>
    public double Level
    {
        get => _level;
        private set
        {
            if (Set(ref _level, value)) OnPropertyChanged(nameof(LevelText));
        }
    }

    public bool IsLit
    {
        get => _isLit;
        private set
        {
            if (Set(ref _isLit, value)) OnPropertyChanged(nameof(TextBrush));
        }
    }

    public Brush TextBrush => IsLit ? LitTextBrush : UnlitTextBrush;

    /// <summary>Percentage shown on dimmable lights.</summary>
    public string LevelText => IsDimmable ? $"{Level * 100:0}%" : "";

    public double RawValue
    {
        get => _rawValue;
        private set
        {
            if (Set(ref _rawValue, value)) OnPropertyChanged(nameof(ToolTip));
        }
    }

    public string ToolTip =>
        $"{Light.Name}\n" +
        $"ID: {Light.Id}\n" +
        (string.IsNullOrWhiteSpace(Light.Description) || Light.Description == Light.Name ? "" : $"{Light.Description}\n") +
        $"Source: {Light.SourceRef}\n" +
        $"Raw value: {RawValue:0.###} (full on = {(Light.OnThreshold is { } t ? $"≥ {t:0.###}" : Light.MaxValue.ToString("0.###"))})";

    public void Update(double raw, double level)
    {
        RawValue = raw;
        // Skip tiny changes to keep redraws down.
        if (Math.Abs(level - _level) > 0.004 || (level == 0) != (_level == 0)) Level = level;
        IsLit = level > 0.02;
    }

    private static Color ToMediaColor(LightColor color) => color switch
    {
        LightColor.Red => Color.FromRgb(0xFF, 0x3B, 0x30),
        LightColor.Green => Color.FromRgb(0x3D, 0xF5, 0x6B),
        LightColor.Yellow => Color.FromRgb(0xFF, 0xE6, 0x3B),
        LightColor.White => Color.FromRgb(0xF2, 0xF2, 0xEA),
        LightColor.Blue => Color.FromRgb(0x4D, 0xA6, 0xFF),
        _ => Color.FromRgb(0xFF, 0xA5, 0x1F), // amber
    };

    private static T Freeze<T>(T freezable) where T : System.Windows.Freezable
    {
        freezable.Freeze();
        return freezable;
    }
}

/// <summary>An entry in the category list on the left.</summary>
public sealed class CategoryViewModel : ObservableObject
{
    private int _litCount;

    public CategoryViewModel(string? name, int count)
    {
        Name = name;
        Count = count;
    }

    /// <summary>Null means "all categories".</summary>
    public string? Name { get; }
    public string DisplayName => Name ?? "All lights";
    public int Count { get; }

    public int LitCount
    {
        get => _litCount;
        set
        {
            if (Set(ref _litCount, value)) OnPropertyChanged(nameof(CountText));
        }
    }

    public string CountText => $"{LitCount}/{Count}";
}
