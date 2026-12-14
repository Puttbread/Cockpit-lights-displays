using System.Windows;
using CockpitLightBridge.App.ViewModels;

namespace CockpitLightBridge.App;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;

    public MainWindow()
    {
        InitializeComponent();
        _viewModel = new MainViewModel(AppSettings.Load());
        DataContext = _viewModel;
        Closed += (_, _) => _viewModel.Dispose();
    }
}
