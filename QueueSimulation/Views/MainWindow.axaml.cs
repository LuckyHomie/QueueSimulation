using Avalonia.Controls;
using QueueSimulation.ViewModels;

namespace QueueSimulation.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
        DataContext = new MainWindowViewModel();
    }
}