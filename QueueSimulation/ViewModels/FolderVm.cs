using CommunityToolkit.Mvvm.ComponentModel;

namespace QueueSimulation.ViewModels;

public partial class FolderVm : ObservableObject
{
    [ObservableProperty] private string currentFileText = "—";
    [ObservableProperty] private double progress;
    [ObservableProperty] private string progressText = "";

    [ObservableProperty] private string title = "";

    public FolderVm(int folderIndex)
    {
        FolderIndex = folderIndex;
    }

    public int FolderIndex { get; }
}