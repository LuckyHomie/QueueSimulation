using CommunityToolkit.Mvvm.ComponentModel;
using QueueSimulation.Models;

namespace QueueSimulation.ViewModels;

public partial class ClientVm : ObservableObject
{
    public Client Model { get; }

    public ClientVm(Client model)
    {
        Model = model;
        Progress = model.TotalProgress * 100;
        Priority = 0;
    }

    public int Id => Model.Id;

    public string FileSizes => Model.FileSizesText;

    [ObservableProperty] private double progress;
    [ObservableProperty] private double priority;
}