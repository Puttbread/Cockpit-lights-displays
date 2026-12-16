using System.Collections.ObjectModel;
using System.Windows.Input;
using CockpitLightBridge.Core.Hardware;
using CockpitLightBridge.Core.Model;

namespace CockpitLightBridge.App.ViewModels;

public sealed record LightOption(string Id, string Label);

public sealed record BoardOption(string Id, string Label, int OutputCount);

public sealed record OutputOption(int Index, string Label);

/// <summary>
/// The Mapping tab: which sim light drives which LED output, for the current simulator + aircraft.
/// Each aircraft has its own file in %AppData%\CockpitLightBridge\mappings.
/// </summary>
public sealed class MappingViewModel : ObservableObject
{
    private readonly MappingStore _store;
    private readonly HardwareSetup _setup;
    private MappingProfile _profile;
    private LightSet? _lights;
    private string _filter = "";
    private MappingRowViewModel? _selectedRow;

    public MappingViewModel(MappingStore store, HardwareSetup setup)
    {
        _store = store;
        _setup = setup;
        _profile = new MappingProfile();
        AddCommand = new RelayCommand(() => AddMapping(null));
        ClearCommand = new RelayCommand(ClearAll, () => Rows.Count > 0);
        OpenFolderCommand = new RelayCommand(OpenFolder);
        RebuildBoards();
    }

    public MappingProfile Profile => _profile;
    public ObservableCollection<MappingRowViewModel> Rows { get; } = new();
    public ObservableCollection<LightOption> LightOptions { get; } = new();
    public ObservableCollection<LightOption> DimOptions { get; } = new();
    public ObservableCollection<BoardOption> BoardOptions { get; } = new();
    public IReadOnlyList<BlinkMode> BlinkOptions { get; } = Enum.GetValues<BlinkMode>();
    public ICommand AddCommand { get; }
    public ICommand ClearCommand { get; }
    public ICommand OpenFolderCommand { get; }

    /// <summary>Raised whenever a mapping is added, removed or changed.</summary>
    public event Action? MappingsChanged;

    public string Title => string.IsNullOrEmpty(_profile.Aircraft) && string.IsNullOrEmpty(_profile.Simulator)
        ? "No aircraft yet: connect to a simulator (or the demo) to start mapping."
        : $"{_profile.Simulator} · {(_profile.Aircraft.Length == 0 ? "(no aircraft name)" : _profile.Aircraft)}  ·  {Rows.Count} mappings  ·  saved to {System.IO.Path.GetFileName(_store.PathFor(_profile.Simulator, _profile.Aircraft))}";

    public bool HasProfile => !(string.IsNullOrEmpty(_profile.Aircraft) && string.IsNullOrEmpty(_profile.Simulator));
    public bool HasBoards => BoardOptions.Count > 0;

    public string Filter
    {
        get => _filter;
        set { if (Set(ref _filter, value)) ApplyFilter(); }
    }

    public MappingRowViewModel? SelectedRow { get => _selectedRow; set => Set(ref _selectedRow, value); }

    /// <summary>Switches to the mapping file for this simulator and aircraft (loads it, or starts a new one).</summary>
    public void Load(string simulator, LightSet? lights)
    {
        var aircraft = lights?.AircraftName ?? "";
        var sameProfile = _profile.Simulator == simulator && _profile.Aircraft == aircraft;
        _lights = lights;
        Rows.Clear(); // before the option lists change, so no ComboBox writes back into a mapping
        if (!sameProfile) _profile = _store.Load(simulator, aircraft);
        RebuildLightOptions();
        RebuildRows();
    }

    /// <summary>Boards were added, removed or renamed on the Outputs tab.</summary>
    public void RebuildBoards()
    {
        var options = new List<BoardOption>();
        foreach (var c in _setup.Controllers)
            foreach (var b in c.Boards)
                options.Add(new BoardOption(b.Id, $"{c.Name} › {b.Name}", b.OutputCount));
        // Keep mappings to a board that was deleted visible, so they can be fixed or removed.
        foreach (var id in _profile.Mappings.Select(m => m.BoardId).Distinct())
            if (!string.IsNullOrEmpty(id) && options.All(o => o.Id != id))
                options.Add(new BoardOption(id, "(deleted board)", 0));
        if (!options.SequenceEqual(BoardOptions))
        {
            BoardOptions.Clear();
            foreach (var o in options) BoardOptions.Add(o);
        }
        OnPropertyChanged(nameof(HasBoards));
        foreach (var r in Rows) r.RefreshOutputs();
    }

    public string BoardLabel(string boardId) => BoardOptions.FirstOrDefault(b => b.Id == boardId)?.Label ?? "(deleted board)";

    public string OutputLabel(string boardId, int output)
    {
        var label = _setup.FindBoard(boardId)?.Board.FindOutput(output)?.Label;
        return label is null ? $"output {output}" : $"output {output} \"{label}\"";
    }

    /// <summary>Short text for a light's tile, e.g. "→ Glareshield 3".</summary>
    public string MappedTextFor(string lightId)
    {
        var parts = _profile.Mappings.Where(m => m.LightId == lightId)
            .Select(m => _setup.FindBoard(m.BoardId) is { } f ? $"{f.Board.Name} {m.Output}" : $"? {m.Output}")
            .ToList();
        return parts.Count == 0 ? "" : "→ " + string.Join(", ", parts);
    }

    /// <summary>Names of the lights driving an output (shown in the Outputs tab).</summary>
    public string LightsOn(string boardId, int output)
    {
        var names = _profile.Mappings.Where(m => m.BoardId == boardId && m.Output == output)
            .Select(m => LightName(m.LightId)).ToList();
        return string.Join(", ", names);
    }

    public string LightName(string lightId) =>
        _lights?.Lights.FirstOrDefault(l => l.Id == lightId)?.Name ?? lightId;

    /// <summary>Adds a mapping, using the next unused output.</summary>
    public MappingRowViewModel? AddMapping(string? lightId)
    {
        if (!HasProfile) return null;
        var (board, output) = NextFreeOutput();
        var mapping = new LightMapping
        {
            LightId = lightId ?? LightOptions.FirstOrDefault()?.Id ?? "",
            BoardId = board ?? "",
            Output = output,
        };
        _profile.Mappings.Add(mapping);
        var row = new MappingRowViewModel(mapping, this);
        Rows.Add(row);
        SelectedRow = row;
        Changed();
        return row;
    }

    public void RemoveMappingsFor(string lightId)
    {
        foreach (var r in Rows.Where(r => r.LightId == lightId).ToList()) Remove(r);
    }

    public void Remove(MappingRowViewModel row)
    {
        _profile.Mappings.Remove(row.Mapping);
        Rows.Remove(row);
        Changed();
    }

    public void Changed()
    {
        if (HasProfile) _store.Save(_profile);
        OnPropertyChanged(nameof(Title));
        MappingsChanged?.Invoke();
    }

    public void Refresh(Func<string, double> lightLevel)
    {
        foreach (var r in Rows) r.Refresh(lightLevel(r.LightId));
    }

    private (string? Board, int Output) NextFreeOutput()
    {
        var used = _profile.Mappings.Select(m => (m.BoardId, m.Output)).ToHashSet();
        var start = SelectedRow?.Mapping;
        foreach (var c in _setup.Controllers)
            foreach (var b in c.Boards)
                for (var i = 0; i < b.OutputCount; i++)
                    if (!used.Contains((b.Id, i))) return (b.Id, i);
        return (start?.BoardId ?? BoardOptions.FirstOrDefault()?.Id, 0);
    }

    private void RebuildLightOptions()
    {
        LightOptions.Clear();
        DimOptions.Clear();
        DimOptions.Add(new LightOption("", "(none)"));
        if (_lights is not null)
        {
            foreach (var l in _lights.Lights.OrderBy(l => l.Category, StringComparer.OrdinalIgnoreCase).ThenBy(l => l.Name, StringComparer.OrdinalIgnoreCase))
            {
                LightOptions.Add(new LightOption(l.Id, $"{l.Category} › {l.Name}"));
                if (l.IsDimmable) DimOptions.Add(new LightOption(l.Id, $"{l.Category} › {l.Name}"));
            }
        }
        // Mappings to lights this aircraft doesn't report stay listed so they don't silently vanish.
        foreach (var id in _profile.Mappings.Select(m => m.LightId).Distinct())
        {
            if (!string.IsNullOrEmpty(id) && LightOptions.All(o => o.Id != id)) LightOptions.Add(new LightOption(id, $"{id} (not in this aircraft)"));
        }
        foreach (var id in _profile.Mappings.Select(m => m.DimWithLightId).Distinct())
        {
            if (!string.IsNullOrEmpty(id) && DimOptions.All(o => o.Id != id)) DimOptions.Add(new LightOption(id, $"{id} (not in this aircraft)"));
        }
    }

    private void RebuildRows()
    {
        Rows.Clear();
        RebuildBoards();
        foreach (var m in _profile.Mappings) Rows.Add(new MappingRowViewModel(m, this));
        ApplyFilter();
        OnPropertyChanged(nameof(Title));
        OnPropertyChanged(nameof(HasProfile));
        MappingsChanged?.Invoke();
    }

    private void ApplyFilter()
    {
        foreach (var r in Rows)
        {
            r.IsVisible = string.IsNullOrWhiteSpace(Filter) ||
                LightName(r.LightId).Contains(Filter, StringComparison.OrdinalIgnoreCase) ||
                r.LightId.Contains(Filter, StringComparison.OrdinalIgnoreCase) ||
                BoardLabel(r.BoardId).Contains(Filter, StringComparison.OrdinalIgnoreCase);
        }
    }

    private void ClearAll()
    {
        var answer = System.Windows.MessageBox.Show($"Remove all {Rows.Count} mappings for {_profile.Aircraft}?", "Cockpit Light Bridge",
            System.Windows.MessageBoxButton.YesNo, System.Windows.MessageBoxImage.Warning);
        if (answer != System.Windows.MessageBoxResult.Yes) return;
        _profile.Mappings.Clear();
        Rows.Clear();
        Changed();
    }

    private void OpenFolder()
    {
        System.IO.Directory.CreateDirectory(_store.Folder);
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo("explorer.exe", $"\"{_store.Folder}\"") { UseShellExecute = true });
    }
}

/// <summary>One row in the mapping table.</summary>
public sealed class MappingRowViewModel : ObservableObject
{
    private readonly MappingViewModel _owner;
    private bool _isVisible = true;
    private double _level;

    public MappingRowViewModel(LightMapping mapping, MappingViewModel owner)
    {
        Mapping = mapping;
        _owner = owner;
        DeleteCommand = new RelayCommand(() => _owner.Remove(this));
        RefreshOutputs();
    }

    public LightMapping Mapping { get; }
    public MappingViewModel Owner => _owner;
    public ICommand DeleteCommand { get; }
    public ObservableCollection<OutputOption> OutputOptions { get; } = new();

    public string LightId
    {
        get => Mapping.LightId;
        set { if (value is not null && Mapping.LightId != value) { Mapping.LightId = value; OnPropertyChanged(); _owner.Changed(); } }
    }

    public string BoardId
    {
        get => Mapping.BoardId;
        set
        {
            if (value is null || Mapping.BoardId == value) return;
            Mapping.BoardId = value;
            OnPropertyChanged();
            RefreshOutputs();
            if (OutputOptions.Count > 0 && OutputOptions.All(o => o.Index != Mapping.Output)) Output = 0;
            _owner.Changed();
        }
    }

    public int Output
    {
        get => Mapping.Output;
        set { if (Mapping.Output != value && value >= 0) { Mapping.Output = value; OnPropertyChanged(); _owner.Changed(); } }
    }

    public bool Invert { get => Mapping.Invert; set { Mapping.Invert = value; OnPropertyChanged(); _owner.Changed(); } }
    public BlinkMode Blink { get => Mapping.Blink; set { Mapping.Blink = value; OnPropertyChanged(); _owner.Changed(); } }

    public string DimWithLightId
    {
        get => Mapping.DimWithLightId ?? "";
        set
        {
            if (value is null || value == DimWithLightId) return; // null = the option list is being rebuilt
            Mapping.DimWithLightId = value.Length == 0 ? null : value;
            OnPropertyChanged();
            _owner.Changed();
        }
    }

    public int IntensityPercent
    {
        get => Mapping.IntensityPercent;
        set { Mapping.IntensityPercent = Math.Clamp(value, 0, 100); OnPropertyChanged(); _owner.Changed(); }
    }

    public bool IsVisible { get => _isVisible; set => Set(ref _isVisible, value); }

    /// <summary>The light's current level, for the live dot in the row.</summary>
    public double Level { get => _level; private set => Set(ref _level, value); }

    public void Refresh(double level)
    {
        if (Math.Abs(level - _level) > 0.01 || (level == 0) != (_level == 0)) Level = level;
    }

    public void RefreshOutputs()
    {
        var keep = Mapping.Output;
        OutputOptions.Clear();
        var count = _owner.BoardOptions.FirstOrDefault(b => b.Id == Mapping.BoardId)?.OutputCount ?? 0;
        for (var i = 0; i < count; i++) OutputOptions.Add(new OutputOption(i, _owner.OutputLabel(Mapping.BoardId, i)));
        if (count <= keep) OutputOptions.Add(new OutputOption(keep, $"output {keep} (not on this board)"));
        // Clearing the list makes the ComboBox push a null/default back; restore the stored value.
        Mapping.Output = keep;
        OnPropertyChanged(nameof(Output));
        OnPropertyChanged(nameof(BoardId));
    }
}
