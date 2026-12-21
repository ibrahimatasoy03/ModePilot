using System.Windows;
using MonitorAutoChanger.App.ViewModels;

namespace MonitorAutoChanger.App;

public partial class MainWindow : Window
{
    public MainWindow(MainViewModel viewModel)
    {
        InitializeComponent();
        DataContext = viewModel;
    }
}
