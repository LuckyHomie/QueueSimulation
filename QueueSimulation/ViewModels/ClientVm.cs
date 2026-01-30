using CommunityToolkit.Mvvm.ComponentModel;
using QueueSimulation.Models;

namespace QueueSimulation.ViewModels;

public partial class ClientVm : ObservableObject
{
    [ObservableProperty] private string fileSizes = "";
    [ObservableProperty] private double priority;
    [ObservableProperty] private double progress;

    public ClientVm(Client model)
    {
        Model = model;
        RefreshFromModel();
    }

    public Client Model { get; }

    public int Id => Model.Id;

    public void RefreshFromModel()
    {
        FileSizes = Model.FileSizesText;

        Progress = Model.CurrentFileProgress * 100;

        Priority = Model.Priority;
    }
}