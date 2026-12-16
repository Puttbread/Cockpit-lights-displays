using System.Collections.ObjectModel;
using System.Windows.Input;
using System.Windows.Media;
using CockpitLightBridge.Core.Hardware;
using CockpitLightBridge.Core.Model;

namespace CockpitLightBridge.App.ViewModels;

/// <summary>The Outputs tab: controllers, their daughter boards, and every LED.</summary>
public sealed class HardwareViewModel : ObservableObject
{
    private readonly OutputManager _manager;
    private readonly Action _save;
    private ControllerViewModel? _selectedController;
    private string _testText = "";

    public HardwareViewModel(OutputManager manager, Action save)
    {
        _manager = manager;
        _save = save;
        foreach (var c in manager.Setup.Controllers) Controllers.Add(new ControllerViewModel(c, this));
        SelectedController = Controllers.FirstOrDefault();
        RefreshPorts();

        AddControllerCommand = new RelayCommand(AddController);
        RemoveControllerCommand = new RelayCommand(RemoveController, () => SelectedController is not null);
        RefreshPortsCommand = new RelayCommand(RefreshPorts);
        WalkTestCommand = new RelayCommand(() => SetTest(TestPattern.Walk));
        AllOnTestCommand = new RelayCommand(() => SetTest(TestPattern.AllOn));
        StopTestCommand = new RelayCommand(() => SetTest(TestPattern.None));
    }

    public OutputManager Manager => _manager;
    public HardwareSetup Setup => _manager.Setup;
    public ObservableCollection<ControllerViewModel> Controllers { get; } = new();
    public ObservableCollection<string> AvailablePorts { get; } = new();
    public IReadOnlyList<int> ClockOptions { get; } = new[] { 250, 500, 1000, 2000, 4000 };
    public IReadOnlyList<int> PortNumbers { get; } = new[] { 1, 2, 3, 4 };
    public IReadOnlyList<int> ChipCounts { get; } = Enumerable.Range(1, 16).ToArray();
    /// <summary>LED colour choices for the output grid ("" = not set, shown as amber).</summary>
    public IReadOnlyList<string> ColorOptions { get; } = new[] { "" }.Concat(Enum.GetNames<LightColor>()).ToArray();

    /// <summary>Gives each output cell the names of the lights mapped to it (set by the main view model).</summary>
    public Func<string, int, string>? MappedLightsLookup { get; set; }

    public ICommand AddControllerCommand { get; }
    public ICommand RemoveControllerCommand { get; }
    public ICommand RefreshPortsCommand { get; }
    public ICommand WalkTestCommand { get; }
    public ICommand AllOnTestCommand { get; }
    public ICommand StopTestCommand { get; }

    public ControllerViewModel? SelectedController
    {
        get => _selectedController;
        set
        {
            if (Set(ref _selectedController, value)) OnPropertyChanged(nameof(HasSelectedController));
        }
    }

    public bool HasSelectedController => SelectedController is not null;

    public int MasterBrightness
    {
        get => Setup.MasterBrightnessPercent;
        set
        {
            if (Setup.MasterBrightnessPercent == value) return;
            Setup.MasterBrightnessPercent = Math.Clamp(value, 0, 100);
            OnPropertyChanged();
            Changed(reconnect: false);
        }
    }

    public bool IsTesting => _manager.Engine.Test != TestPattern.None;

    public string TestText { get => _testText; private set => Set(ref _testText, value); }

    public void SetTest(TestPattern pattern, OutputAddress? single = null)
    {
        _manager.Engine.Test = pattern;
        _manager.Engine.TestOutput = single;
        OnPropertyChanged(nameof(IsTesting));
        foreach (var c in Controllers)
            foreach (var b in c.Boards)
                foreach (var o in b.Outputs) o.RefreshTestSelection();
    }

    /// <summary>A setting changed: save it and pass it to the running connections.</summary>
    public void Changed(bool reconnect = true)
    {
        _save();
        if (reconnect) _manager.ApplySetup(Setup);
    }

    /// <summary>Called 30 times a second: live LED values and connection status.</summary>
    public void Refresh()
    {
        foreach (var c in Controllers) c.Refresh();
        TestText = _manager.Engine.Test switch
        {
            TestPattern.Walk when _manager.Engine.WalkCurrent is { } w && Setup.FindBoard(w.BoardId) is { } f =>
                $"Walk test: {f.Board.Name}, output {w.Output}",
            TestPattern.Walk => "Walk test",
            TestPattern.AllOn => "All outputs on",
            TestPattern.Single when _manager.Engine.TestOutput is { } s && Setup.FindBoard(s.BoardId) is { } f =>
                $"Testing {f.Board.Name}, output {s.Output} only",
            _ => "",
        };
    }

    public void RefreshMappedLights()
    {
        foreach (var c in Controllers)
            foreach (var b in c.Boards)
                foreach (var o in b.Outputs) o.RefreshMapped();
    }

    private void RefreshPorts()
    {
        AvailablePorts.Clear();
        AvailablePorts.Add(HardwareSetup.VirtualPort);
        foreach (var p in SerialBoardTransport.AvailablePorts()) AvailablePorts.Add(p);
        foreach (var c in Controllers.Where(c => !AvailablePorts.Contains(c.PortName))) AvailablePorts.Add(c.PortName);
        foreach (var c in Controllers) c.RefreshPort();
    }

    private void AddController()
    {
        var setup = new ControllerSetup { Name = $"Controller {Setup.Controllers.Count + 1}" };
        setup.Boards.Add(new BoardSetup { Name = "Board 1", Port = 1, Chips = 1 });
        Setup.Controllers.Add(setup);
        var vm = new ControllerViewModel(setup, this);
        Controllers.Add(vm);
        SelectedController = vm;
        Changed();
    }

    private void RemoveController()
    {
        if (SelectedController is not { } c) return;
        Setup.Controllers.Remove(c.Setup);
        Controllers.Remove(c);
        SelectedController = Controllers.FirstOrDefault();
        Changed();
    }
}

public sealed class ControllerViewModel : ObservableObject
{
    private readonly HardwareViewModel _owner;
    private BoardViewModel? _selectedBoard;
    private string _status = "";
    private Brush _statusBrush = StatusBrushes.Stopped;
    private string _boardInfo = "";
    private string _chainText = "";

    public ControllerViewModel(ControllerSetup setup, HardwareViewModel owner)
    {
        Setup = setup;
        _owner = owner;
        foreach (var b in setup.Boards) Boards.Add(new BoardViewModel(b, this));
        SelectedBoard = Boards.FirstOrDefault();

        AddBoardCommand = new RelayCommand(AddBoard, () => Setup.TotalChips < 16);
        RemoveBoardCommand = new RelayCommand(RemoveBoard, () => SelectedBoard is not null);
        MoveUpCommand = new RelayCommand(() => MoveBoard(-1), () => SelectedBoard is not null);
        MoveDownCommand = new RelayCommand(() => MoveBoard(1), () => SelectedBoard is not null);
        ChainCheckCommand = new RelayCommand(() => _owner.Manager.GetConnection(Setup.Id)?.RequestChainCheck());
        LampTestCommand = new RelayCommand(() => _owner.Manager.GetConnection(Setup.Id)?.RequestLampTest(2000));
    }

    public ControllerSetup Setup { get; }
    public HardwareViewModel Owner => _owner;
    public ObservableCollection<BoardViewModel> Boards { get; } = new();

    public ICommand AddBoardCommand { get; }
    public ICommand RemoveBoardCommand { get; }
    public ICommand MoveUpCommand { get; }
    public ICommand MoveDownCommand { get; }
    public ICommand ChainCheckCommand { get; }
    public ICommand LampTestCommand { get; }

    public string Name
    {
        get => Setup.Name;
        set { if (Setup.Name != value) { Setup.Name = value; OnPropertyChanged(); _owner.Changed(reconnect: false); } }
    }

    public string PortName
    {
        get => Setup.PortName;
        set
        {
            var v = (value ?? "").Trim().ToUpperInvariant();
            if (v.Length == 0 || Setup.PortName == v) return;
            Setup.PortName = v;
            OnPropertyChanged();
            _owner.Changed();
        }
    }

    public void RefreshPort() => OnPropertyChanged(nameof(PortName));

    public bool Enabled { get => Setup.Enabled; set { Setup.Enabled = value; OnPropertyChanged(); _owner.Changed(); } }
    public bool EnableActiveHigh { get => Setup.EnableActiveHigh; set { Setup.EnableActiveHigh = value; OnPropertyChanged(); _owner.Changed(); } }
    public bool ReverseOutputOrder { get => Setup.ReverseOutputOrder; set { Setup.ReverseOutputOrder = value; OnPropertyChanged(); _owner.Changed(); } }
    public bool LampTestAtStartup { get => Setup.LampTestAtStartup; set { Setup.LampTestAtStartup = value; OnPropertyChanged(); _owner.Changed(); } }
    public int FailsafeMs { get => Setup.FailsafeMs; set { Setup.FailsafeMs = Math.Clamp(value, 0, 60000); OnPropertyChanged(); _owner.Changed(); } }
    public int ClockKHz { get => Setup.ClockKHz; set { Setup.ClockKHz = value; OnPropertyChanged(); _owner.Changed(); } }

    public BoardViewModel? SelectedBoard
    {
        get => _selectedBoard;
        set => Set(ref _selectedBoard, value);
    }

    public string Status { get => _status; private set => Set(ref _status, value); }
    public Brush StatusBrush { get => _statusBrush; private set => Set(ref _statusBrush, value); }
    public string BoardInfo { get => _boardInfo; private set => Set(ref _boardInfo, value); }
    public string ChainText { get => _chainText; private set => Set(ref _chainText, value); }
    public string? ValidationMessage => Setup.Validate();
    public string Summary => $"{Setup.Boards.Count} boards, {Setup.TotalChips} chips, {Setup.TotalOutputs} outputs";

    public void Refresh()
    {
        var connection = _owner.Manager.GetConnection(Setup.Id);
        if (!Setup.Enabled)
        {
            Status = "Disabled";
            StatusBrush = StatusBrushes.Stopped;
        }
        else if (ValidationMessage is { } problem)
        {
            Status = problem;
            StatusBrush = StatusBrushes.Error;
        }
        else if (connection is null)
        {
            Status = "Not connected";
            StatusBrush = StatusBrushes.Stopped;
        }
        else
        {
            Status = connection.StatusMessage + (connection.LastBoardMessage is { } m ? $"  (board says: {m})" : "");
            StatusBrush = connection.State switch
            {
                ConnectionState.Connected => StatusBrushes.Receiving,
                ConnectionState.Connecting => StatusBrushes.Waiting,
                ConnectionState.Error => StatusBrushes.Error,
                _ => StatusBrushes.Stopped,
            };
            BoardInfo = connection.Info?.Describe() ?? "";
            ChainText = connection.ChainStatus is { } chain ? DescribeChains(chain) : "";
        }

        foreach (var b in Boards) b.Refresh();
    }

    private string DescribeChains(IReadOnlyList<byte> chain)
    {
        var parts = new List<string>();
        var expected = Setup.ChipsPerPort();
        for (var p = 0; p < chain.Count; p++)
        {
            var want = p < expected.Length ? expected[p] : 0;
            parts.Add(chain[p] switch
            {
                Core.Hardware.Protocol.BoardProtocol.ChainNotConnected => $"port {p + 1}: no return wire",
                Core.Hardware.Protocol.BoardProtocol.ChainNoData => $"port {p + 1}: NO DATA (broken chain?)",
                var n when n == want => $"port {p + 1}: {n} chips ✓",
                var n => $"port {p + 1}: found {n} chips, expected {want} ✗",
            });
        }
        return "Chain check: " + string.Join(", ", parts);
    }

    /// <summary>Board list or a board's chips/port changed.</summary>
    public void LayoutChanged()
    {
        OnPropertyChanged(nameof(ValidationMessage));
        OnPropertyChanged(nameof(Summary));
        foreach (var b in Boards) b.RefreshFirstOutput();
        _owner.Changed();
    }

    private void AddBoard()
    {
        var port = Setup.Boards.Count == 0 ? 1 : Setup.Boards.Last().Port;
        var board = new BoardSetup { Name = $"Board {Setup.Boards.Count + 1}", Port = port, Chips = 1 };
        Setup.Boards.Add(board);
        var vm = new BoardViewModel(board, this);
        Boards.Add(vm);
        SelectedBoard = vm;
        LayoutChanged();
    }

    private void RemoveBoard()
    {
        if (SelectedBoard is not { } b) return;
        Setup.Boards.Remove(b.Setup);
        Boards.Remove(b);
        SelectedBoard = Boards.FirstOrDefault();
        LayoutChanged();
    }

    private void MoveBoard(int delta)
    {
        if (SelectedBoard is not { } b) return;
        var i = Boards.IndexOf(b);
        var j = i + delta;
        if (j < 0 || j >= Boards.Count) return;
        Boards.Move(i, j);
        Setup.Boards.RemoveAt(i);
        Setup.Boards.Insert(j, b.Setup);
        SelectedBoard = b;
        LayoutChanged();
    }
}

public sealed class BoardViewModel : ObservableObject
{
    private readonly ControllerViewModel _controller;
    private OutputCellViewModel? _selectedOutput;

    public BoardViewModel(BoardSetup setup, ControllerViewModel controller)
    {
        Setup = setup;
        _controller = controller;
        RebuildOutputs();
    }

    public BoardSetup Setup { get; }
    public ControllerViewModel Controller => _controller;
    public HardwareViewModel Hardware => _controller.Owner;
    public ObservableCollection<OutputCellViewModel> Outputs { get; } = new();

    public string Name
    {
        get => Setup.Name;
        set { if (Setup.Name != value) { Setup.Name = value; OnPropertyChanged(); Hardware.Changed(reconnect: false); } }
    }

    public int Port
    {
        get => Setup.Port;
        set { if (Setup.Port != value) { Setup.Port = value; OnPropertyChanged(); _controller.LayoutChanged(); } }
    }

    public int Chips
    {
        get => Setup.Chips;
        set
        {
            if (Setup.Chips == value) return;
            Setup.Chips = Math.Clamp(value, 1, 16);
            Setup.Outputs.RemoveAll(o => o.Index >= Setup.OutputCount);
            OnPropertyChanged();
            RebuildOutputs();
            _controller.LayoutChanged();
        }
    }

    public string? Notes
    {
        get => Setup.Notes;
        set { Setup.Notes = value; OnPropertyChanged(); Hardware.Changed(reconnect: false); }
    }

    /// <summary>The controller's numbering of this board's outputs, e.g. "outputs 32–47".</summary>
    public string OutputRange
    {
        get
        {
            var first = _controller.Setup.FirstOutputOf(Setup);
            return $"{first}–{first + Setup.OutputCount - 1}";
        }
    }

    public OutputCellViewModel? SelectedOutput
    {
        get => _selectedOutput;
        set { if (Set(ref _selectedOutput, value)) OnPropertyChanged(nameof(HasSelectedOutput)); }
    }

    public bool HasSelectedOutput => SelectedOutput is not null;

    public void RefreshFirstOutput() => OnPropertyChanged(nameof(OutputRange));

    public void Refresh()
    {
        foreach (var o in Outputs) o.Refresh();
    }

    private void RebuildOutputs()
    {
        Outputs.Clear();
        for (var i = 0; i < Setup.OutputCount; i++) Outputs.Add(new OutputCellViewModel(this, i));
        SelectedOutput = null;
    }
}

/// <summary>One LED in the board grid: live brightness, label, trim, colour.</summary>
public sealed class OutputCellViewModel : ObservableObject
{
    private readonly BoardViewModel _board;
    private double _level;
    private byte _value;
    private string _mapped = "";

    public OutputCellViewModel(BoardViewModel board, int index)
    {
        _board = board;
        Index = index;
        TestThisCommand = new RelayCommand(ToggleTest);
        RefreshMapped();
    }

    public int Index { get; }
    public string IndexText => _board.Setup.Chips > 1 ? $"{Index}  (chip {Index / 16 + 1}·{Index % 16})" : Index.ToString();
    public ICommand TestThisCommand { get; }
    private OutputSetup? Stored => _board.Setup.FindOutput(Index);

    public string? Label
    {
        get => Stored?.Label;
        set { _board.Setup.GetOrAddOutput(Index).Label = string.IsNullOrWhiteSpace(value) ? null : value; OnPropertyChanged(); OnPropertyChanged(nameof(DisplayLabel)); _board.Hardware.Changed(reconnect: false); }
    }

    public string DisplayLabel => Label ?? (Mapped.Length > 0 ? Mapped : "");

    public int TrimPercent
    {
        get => Stored?.TrimPercent ?? 100;
        set { _board.Setup.GetOrAddOutput(Index).TrimPercent = Math.Clamp(value, 1, 100); OnPropertyChanged(); OnPropertyChanged(nameof(TrimText)); _board.Hardware.Changed(reconnect: false); }
    }

    public string TrimText => TrimPercent == 100 ? "" : $"{TrimPercent}%";

    /// <summary>The LED's colour name, or "" when not set. Only used for the on-screen preview.</summary>
    public string ColorKey
    {
        get => Stored?.Color?.ToString() ?? "";
        set
        {
            if (value is null || value == ColorKey) return;
            _board.Setup.GetOrAddOutput(Index).Color = Enum.TryParse<LightColor>(value, out var c) ? c : null;
            OnPropertyChanged();
            OnPropertyChanged(nameof(LedBrush));
            _board.Hardware.Changed(reconnect: false);
        }
    }

    public Brush LedBrush => LampColors.Brush(Stored?.Color ?? LightColor.Amber);

    /// <summary>What the board is being told right now, 0..1 (shown as LED opacity).</summary>
    public double Level { get => _level; private set => Set(ref _level, value); }
    public byte Value { get => _value; private set { if (Set(ref _value, value)) OnPropertyChanged(nameof(ValueText)); } }
    public string ValueText => Value == 0 ? "off" : $"{Value * 100 / 255}%";

    /// <summary>Lights mapped to this output in the current aircraft.</summary>
    public string Mapped { get => _mapped; private set { if (Set(ref _mapped, value)) OnPropertyChanged(nameof(DisplayLabel)); } }

    public bool IsTestSelected =>
        _board.Hardware.Manager.Engine.Test == TestPattern.Single &&
        _board.Hardware.Manager.Engine.TestOutput == new OutputAddress(_board.Setup.Id, Index);

    public void Refresh()
    {
        Value = _board.Hardware.Manager.GetValue(_board.Setup.Id, Index);
        // Show perceived brightness: undo the gamma curve the board output uses.
        var gamma = _board.Hardware.Setup.Gamma <= 0 ? 1 : _board.Hardware.Setup.Gamma;
        var level = Value == 0 ? 0 : Math.Max(0.15, Math.Pow(Value / 255.0, 1 / gamma));
        if (Math.Abs(level - _level) > 0.01 || (level == 0) != (_level == 0)) Level = level;
    }

    public void RefreshMapped() => Mapped = _board.Hardware.MappedLightsLookup?.Invoke(_board.Setup.Id, Index) ?? "";

    public string TestButtonText => IsTestSelected ? "Stop test" : "Light only this output";

    public void RefreshTestSelection()
    {
        OnPropertyChanged(nameof(IsTestSelected));
        OnPropertyChanged(nameof(TestButtonText));
    }

    private void ToggleTest()
    {
        if (IsTestSelected) _board.Hardware.SetTest(TestPattern.None);
        else _board.Hardware.SetTest(TestPattern.Single, new OutputAddress(_board.Setup.Id, Index));
    }
}

public static class StatusBrushes
{
    public static readonly Brush Stopped = Frozen(Color.FromRgb(0x9A, 0xA0, 0xA6));
    public static readonly Brush Waiting = Frozen(Color.FromRgb(0xF2, 0xA9, 0x00));
    public static readonly Brush Receiving = Frozen(Color.FromRgb(0x1E, 0xB9, 0x4F));
    public static readonly Brush Error = Frozen(Color.FromRgb(0xE0, 0x3A, 0x2F));

    private static Brush Frozen(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }
}
