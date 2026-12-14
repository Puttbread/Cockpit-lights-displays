using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using CockpitLightBridge.Core.Model;
using CockpitLightBridge.Core.Sources;
using CockpitLightBridge.Core.Sources.DcsBios;
using CockpitLightBridge.Core.Sources.Demo;
using CockpitLightBridge.Core.Sources.XPlane;

namespace CockpitLightBridge.App.ViewModels;

public sealed record XPlaneProfileOption(string Name, string Path);

public sealed record SourceOption(SourceKind Kind, string Label);

public sealed class MainViewModel : ObservableObject, IDisposable
{
    private static readonly Brush StoppedBrush = Frozen(Color.FromRgb(0x9A, 0xA0, 0xA6));
    private static readonly Brush WaitingBrush = Frozen(Color.FromRgb(0xF2, 0xA9, 0x00));
    private static readonly Brush ReceivingBrush = Frozen(Color.FromRgb(0x1E, 0xB9, 0x4F));
    private static readonly Brush ErrorBrush = Frozen(Color.FromRgb(0xE0, 0x3A, 0x2F));

    private readonly AppSettings _settings;
    private readonly DispatcherTimer _timer;
    private readonly Stopwatch _rateClock = Stopwatch.StartNew();
    private ISimSource? _source;
    private LightSet? _shownSet;
    private long _lastPacketCount;
    private int _tick;

    private SourceKind _sourceKind;
    private string _statusText = SourceStatus.Stopped.Message;
    private Brush _statusBrush = StoppedBrush;
    private string _aircraftName = "";
    private int _litCount;
    private double _packetsPerSecond;
    private CategoryViewModel? _selectedCategory;
    private string _searchText = "";
    private bool _onlyLit;
    private string _dcsJsonFolder;
    private int _dcsPort;
    private bool _dcsIncludeLightLevels;
    private string _xplaneHost;
    private int _xplanePort;
    private XPlaneProfileOption? _selectedProfile;

    public MainViewModel(AppSettings settings)
    {
        _settings = settings;
        _sourceKind = settings.Source;
        _dcsJsonFolder = settings.Dcs.JsonFolder;
        _dcsPort = settings.Dcs.Port;
        _dcsIncludeLightLevels = settings.Dcs.IncludeLightLevels;
        _xplaneHost = settings.XPlane.Host;
        _xplanePort = settings.XPlane.Port;
        ConnectOnStartup = settings.ConnectOnStartup;

        LampsView = (ListCollectionView)CollectionViewSource.GetDefaultView(Lamps);
        LampsView.GroupDescriptions.Add(new PropertyGroupDescription(nameof(LampViewModel.Category)));
        LampsView.Filter = FilterLamp;
        LampsView.IsLiveFiltering = true;
        LampsView.LiveFilteringProperties.Add(nameof(LampViewModel.IsLit));

        ConnectCommand = new RelayCommand(ToggleConnection);
        BrowseDcsFolderCommand = new RelayCommand(BrowseDcsFolder, () => IsNotConnected);
        AutoDetectDcsFolderCommand = new RelayCommand(() => DcsJsonFolder = DcsBiosControlReference.FindDefaultFolder() ?? "", () => IsNotConnected);
        BrowseProfileCommand = new RelayCommand(BrowseProfile, () => IsNotConnected);
        OpenProfilesFolderCommand = new RelayCommand(OpenProfilesFolder);
        ReloadProfilesCommand = new RelayCommand(LoadProfiles, () => IsNotConnected);

        LoadProfiles();
        _selectedProfile = Profiles.FirstOrDefault(p => PathsEqual(p.Path, settings.XPlane.ProfilePath)) ?? Profiles.FirstOrDefault();

        _timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(33) };
        _timer.Tick += (_, _) => Refresh();
        _timer.Start();

        if (ConnectOnStartup) Connect();
    }

    // ---- Collections -----------------------------------------------------------------

    public ObservableCollection<LampViewModel> Lamps { get; } = new();
    public ListCollectionView LampsView { get; }
    public ObservableCollection<CategoryViewModel> Categories { get; } = new();
    public ObservableCollection<XPlaneProfileOption> Profiles { get; } = new();
    public IReadOnlyList<SourceOption> SourceOptions { get; } = new[]
    {
        new SourceOption(SourceKind.Dcs, "DCS World (DCS-BIOS)"),
        new SourceOption(SourceKind.XPlane, "X-Plane 12"),
        new SourceOption(SourceKind.Demo, "Demo (no simulator)"),
    };

    // ---- Commands --------------------------------------------------------------------

    public ICommand ConnectCommand { get; }
    public ICommand BrowseDcsFolderCommand { get; }
    public ICommand AutoDetectDcsFolderCommand { get; }
    public ICommand BrowseProfileCommand { get; }
    public ICommand OpenProfilesFolderCommand { get; }
    public ICommand ReloadProfilesCommand { get; }

    // ---- Source settings -------------------------------------------------------------

    public SourceKind SourceKind
    {
        get => _sourceKind;
        set
        {
            if (!Set(ref _sourceKind, value)) return;
            OnPropertyChanged(nameof(IsDcs));
            OnPropertyChanged(nameof(IsXPlane));
            OnPropertyChanged(nameof(IsDemo));
        }
    }

    public bool IsDcs => SourceKind == SourceKind.Dcs;
    public bool IsXPlane => SourceKind == SourceKind.XPlane;
    public bool IsDemo => SourceKind == SourceKind.Demo;

    public string DcsJsonFolder { get => _dcsJsonFolder; set => Set(ref _dcsJsonFolder, value); }
    public string DcsJsonFolderHint => "Leave empty to auto-detect (Saved Games\\DCS\\Scripts\\DCS-BIOS\\doc\\json)";
    public int DcsPort { get => _dcsPort; set => Set(ref _dcsPort, value); }
    public bool DcsIncludeLightLevels { get => _dcsIncludeLightLevels; set => Set(ref _dcsIncludeLightLevels, value); }
    public string XPlaneHost { get => _xplaneHost; set => Set(ref _xplaneHost, value); }
    public int XPlanePort { get => _xplanePort; set => Set(ref _xplanePort, value); }
    public XPlaneProfileOption? SelectedProfile { get => _selectedProfile; set => Set(ref _selectedProfile, value); }
    public bool ConnectOnStartup { get; set; }

    // ---- Connection state ------------------------------------------------------------

    public bool IsConnected => _source is not null;
    public bool IsNotConnected => !IsConnected;
    public string ConnectButtonText => IsConnected ? "Disconnect" : "Connect";

    public string StatusText { get => _statusText; private set => Set(ref _statusText, value); }
    public Brush StatusBrush { get => _statusBrush; private set => Set(ref _statusBrush, value); }
    public string AircraftName { get => _aircraftName; private set => Set(ref _aircraftName, value); }
    public int LitCount { get => _litCount; private set { if (Set(ref _litCount, value)) OnPropertyChanged(nameof(SummaryText)); } }
    public double PacketsPerSecond { get => _packetsPerSecond; private set { if (Set(ref _packetsPerSecond, value)) OnPropertyChanged(nameof(SummaryText)); } }

    public string SummaryText =>
        $"{(string.IsNullOrEmpty(AircraftName) ? "No aircraft" : AircraftName)}  ·  {Lamps.Count} lights  ·  {LitCount} lit  ·  {PacketsPerSecond:0} updates/s";

    public bool HasLamps => Lamps.Count > 0;

    // ---- Filters ---------------------------------------------------------------------

    public CategoryViewModel? SelectedCategory
    {
        get => _selectedCategory;
        set { if (Set(ref _selectedCategory, value)) LampsView.Refresh(); }
    }

    public string SearchText
    {
        get => _searchText;
        set { if (Set(ref _searchText, value)) LampsView.Refresh(); }
    }

    public bool OnlyLit
    {
        get => _onlyLit;
        set { if (Set(ref _onlyLit, value)) LampsView.Refresh(); }
    }

    private bool FilterLamp(object item)
    {
        var lamp = (LampViewModel)item;
        if (SelectedCategory?.Name is { } category && lamp.Category != category) return false;
        if (OnlyLit && !lamp.IsLit) return false;
        if (!string.IsNullOrWhiteSpace(SearchText) &&
            !lamp.Name.Contains(SearchText, StringComparison.OrdinalIgnoreCase) &&
            !lamp.Id.Contains(SearchText, StringComparison.OrdinalIgnoreCase)) return false;
        return true;
    }

    // ---- Connect / disconnect --------------------------------------------------------

    private void ToggleConnection()
    {
        if (IsConnected) Disconnect();
        else Connect();
    }

    private void Connect()
    {
        SaveSettings();
        _source = SourceKind switch
        {
            SourceKind.Dcs => new DcsBiosSource(_settings.Dcs),
            SourceKind.XPlane => new XPlaneSource(_settings.XPlane),
            _ => new DemoSource(),
        };
        _source.Start();
        _lastPacketCount = 0;
        _rateClock.Restart();
        OnConnectionChanged();
    }

    private void Disconnect()
    {
        _source?.Dispose();
        _source = null;
        ShowLightSet(null);
        StatusText = SourceStatus.Stopped.Message;
        StatusBrush = StoppedBrush;
        PacketsPerSecond = 0;
        OnConnectionChanged();
    }

    private void OnConnectionChanged()
    {
        OnPropertyChanged(nameof(IsConnected));
        OnPropertyChanged(nameof(IsNotConnected));
        OnPropertyChanged(nameof(ConnectButtonText));
        CommandManager.InvalidateRequerySuggested();
    }

    // ---- Live refresh (30 times a second) --------------------------------------------

    private void Refresh()
    {
        var source = _source;
        if (source is null) return;

        var set = source.Lights;
        if (!ReferenceEquals(set, _shownSet)) ShowLightSet(set);

        var lit = 0;
        foreach (var lamp in Lamps)
        {
            lamp.Update(set.GetRawValue(lamp.Index), set.GetLevel(lamp.Index));
            if (lamp.IsLit) lit++;
        }
        LitCount = lit;

        var status = source.Status;
        StatusText = status.Message;
        StatusBrush = status.State switch
        {
            SourceState.Receiving => ReceivingBrush,
            SourceState.Waiting => WaitingBrush,
            SourceState.Error => ErrorBrush,
            _ => StoppedBrush,
        };

        if (++_tick % 8 == 0) UpdateCategoryCounts();

        if (_rateClock.Elapsed.TotalSeconds >= 1)
        {
            var packets = source.PacketsReceived;
            PacketsPerSecond = (packets - _lastPacketCount) / _rateClock.Elapsed.TotalSeconds;
            _lastPacketCount = packets;
            _rateClock.Restart();
        }
    }

    private void ShowLightSet(LightSet? set)
    {
        _shownSet = set;
        var selected = SelectedCategory?.Name;

        using (LampsView.DeferRefresh())
        {
            Lamps.Clear();
            if (set is not null)
            {
                for (var i = 0; i < set.Count; i++) Lamps.Add(new LampViewModel(i, set.Lights[i]));
            }
        }

        Categories.Clear();
        Categories.Add(new CategoryViewModel(null, Lamps.Count));
        foreach (var group in Lamps.GroupBy(l => l.Category).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
        {
            Categories.Add(new CategoryViewModel(group.Key, group.Count()));
        }
        SelectedCategory = Categories.FirstOrDefault(c => c.Name == selected) ?? Categories[0];

        AircraftName = set?.AircraftName ?? "";
        OnPropertyChanged(nameof(SummaryText));
        OnPropertyChanged(nameof(HasLamps));
    }

    private void UpdateCategoryCounts()
    {
        var lit = Lamps.Where(l => l.IsLit).GroupBy(l => l.Category).ToDictionary(g => g.Key, g => g.Count());
        foreach (var c in Categories)
        {
            c.LitCount = c.Name is null ? LitCount : lit.GetValueOrDefault(c.Name);
        }
    }

    // ---- Files and folders -----------------------------------------------------------

    public static string UserProfilesFolder => Path.Combine(AppSettings.DataFolder, "profiles", "xplane");
    private static string BundledProfilesFolder => Path.Combine(AppContext.BaseDirectory, "profiles", "xplane");

    private void LoadProfiles()
    {
        var keep = SelectedProfile?.Path;
        Directory.CreateDirectory(UserProfilesFolder);
        Profiles.Clear();
        foreach (var (name, path) in XPlaneProfile.Discover(BundledProfilesFolder)) Profiles.Add(new(name, path));
        foreach (var (name, path) in XPlaneProfile.Discover(UserProfilesFolder)) Profiles.Add(new($"{name} (my profiles)", path));
        if (!string.IsNullOrWhiteSpace(keep) && !Profiles.Any(p => PathsEqual(p.Path, keep)) && File.Exists(keep))
        {
            Profiles.Add(new(Path.GetFileNameWithoutExtension(keep), keep));
        }
        SelectedProfile = Profiles.FirstOrDefault(p => PathsEqual(p.Path, keep)) ?? Profiles.FirstOrDefault();
    }

    private void BrowseDcsFolder()
    {
        var dialog = new Microsoft.Win32.OpenFolderDialog
        {
            Title = "Select the DCS-BIOS JSON folder (Saved Games\\DCS\\Scripts\\DCS-BIOS\\doc\\json)",
            InitialDirectory = Directory.Exists(DcsJsonFolder) ? DcsJsonFolder : DcsBiosControlReference.FindDefaultFolder() ?? "",
        };
        if (dialog.ShowDialog() == true) DcsJsonFolder = dialog.FolderName;
    }

    private void BrowseProfile()
    {
        var dialog = new Microsoft.Win32.OpenFileDialog
        {
            Title = "Select an X-Plane light profile",
            Filter = "Light profiles (*.json)|*.json",
            InitialDirectory = UserProfilesFolder,
        };
        if (dialog.ShowDialog() != true) return;
        try
        {
            var profile = XPlaneProfile.Load(dialog.FileName);
            var option = Profiles.FirstOrDefault(p => PathsEqual(p.Path, dialog.FileName)) ?? new XPlaneProfileOption(profile.Name, dialog.FileName);
            if (!Profiles.Contains(option)) Profiles.Add(option);
            SelectedProfile = option;
        }
        catch (Exception ex)
        {
            System.Windows.MessageBox.Show($"Could not read that profile:\n\n{ex.Message}", "Cockpit Light Bridge");
        }
    }

    private static void OpenProfilesFolder()
    {
        Directory.CreateDirectory(UserProfilesFolder);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{UserProfilesFolder}\"") { UseShellExecute = true });
    }

    // ---- Settings --------------------------------------------------------------------

    public void SaveSettings()
    {
        _settings.Source = SourceKind;
        _settings.ConnectOnStartup = ConnectOnStartup;
        _settings.Dcs = _settings.Dcs with { JsonFolder = DcsJsonFolder.Trim(), Port = DcsPort, IncludeLightLevels = DcsIncludeLightLevels };
        _settings.XPlane = _settings.XPlane with { Host = XPlaneHost.Trim(), Port = XPlanePort, ProfilePath = SelectedProfile?.Path ?? "" };
        _settings.Save();
    }

    public void Dispose()
    {
        _timer.Stop();
        SaveSettings();
        _source?.Dispose();
    }

    private static bool PathsEqual(string? a, string? b) =>
        !string.IsNullOrWhiteSpace(a) && !string.IsNullOrWhiteSpace(b) && string.Equals(Path.GetFullPath(a), Path.GetFullPath(b), StringComparison.OrdinalIgnoreCase);

    private static Brush Frozen(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }
}
