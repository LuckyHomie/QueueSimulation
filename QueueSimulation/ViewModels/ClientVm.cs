using CommunityToolkit.Mvvm.ComponentModel;
using QueueSimulation.Models;

namespace QueueSimulation.ViewModels;

public partial class ClientVm : ObservableObject
{
    public Client Model { get; }

    public ClientVm(Client model)
    {
        Model = model;
        RefreshFromModel();
    }

    public int Id => Model.Id;

    [ObservableProperty] private string fileSizes = "";
    [ObservableProperty] private double progress;
    [ObservableProperty] private double priority;

    public void RefreshFromModel()
    {
        FileSizes = Model.FileSizesText;

        // progress tylko dla aktualnie przetwarzanego pliku
        Progress = (Model.CurrentFileProgress * 100);

        // Priority jest z Model.Priority (albo ustawiany przez VM)
        Priority = Model.Priority;
    }
}