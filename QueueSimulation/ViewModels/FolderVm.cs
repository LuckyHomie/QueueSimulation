using CommunityToolkit.Mvvm.ComponentModel;

namespace QueueSimulation.ViewModels;

public partial class FolderVm : ObservableObject
{
    public int FolderIndex { get; }

    public FolderVm(int folderIndex) => FolderIndex = folderIndex;

    [ObservableProperty] private string title = "";
    [ObservableProperty] private string currentFileText = "—";
    [ObservableProperty] private double progress;
    [ObservableProperty] private string progressText = "";
}
