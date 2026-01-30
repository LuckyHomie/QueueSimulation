using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using QueueSimulation.Models;
using QueueSimulation.Services;

namespace QueueSimulation.ViewModels;

public partial class MainWindowViewModel : ObservableObject
{
    private readonly SimulationEngine _engine = new();
    private int _nextClientId = 1;
    private readonly Random _rng = new();

    public ObservableCollection<ClientVm> ClientQueue { get; } = new();
    public ObservableCollection<FolderVm> Folders { get; } = new();

    // UI inputy (jak na screenie)
    [ObservableProperty] private int numberOfFiles = 1;
    [ObservableProperty] private int smallestFileSizeMb = 1;

    public MainWindowViewModel()
    {
        for (int i = 0; i < 5; i++)
            Folders.Add(new FolderVm(i) { Title = $"Folder {i + 1}" });

        _engine.OnFolderClientChanged = OnFolderClientChanged;
        _engine.OnClientUpdated = OnClientUpdated;
        _engine.OnStateChanged = RecomputePrioritiesAndRefresh;
    }

    [RelayCommand]
    private void StartSimulation() => _engine.Start();

    [RelayCommand]
    private async Task StopSimulation() => await _engine.StopAsync();

    [RelayCommand]
    private void AddClient()
    {
        Console.WriteLine("AddClient clicked");

        // Tworzymy klienta z losową liczbą plików (lub z NumberOfFiles),
        // przy czym najmniejszy plik ma co najmniej SmallestFileSizeMb.
        int files = Math.Max(1, NumberOfFiles);
        var sizes = new List<int>(files);

        // gwarantuj “smallest”
        sizes.Add(Math.Max(1, SmallestFileSizeMb));

        for (int i = 1; i < files; i++)
            sizes.Add(_rng.Next(SmallestFileSizeMb, SmallestFileSizeMb + 100_000)); // MB – jak na screenie duże wartości

        sizes = sizes.OrderBy(_ => _rng.Next()).ToList();

        var client = new Client(_nextClientId++, sizes);
        var vm = new ClientVm(client);
        ClientQueue.Add(vm);

        _engine.Enqueue(client);
        RecomputePrioritiesAndRefresh();
    }

    private void OnFolderClientChanged(int folderIndex, Client? client)
    {
        var folderVm = Folders[folderIndex];
        if (client == null)
        {
            folderVm.CurrentFileText = "—";
            folderVm.Progress = 0;
            return;
        }

        folderVm.CurrentFileText = $"Client {client.Id} - {client.SmallestFileSizeMb} MB (min)";
        folderVm.Progress = client.TotalProgress * 100;
    }

    private void OnClientUpdated(Client client)
    {
        var vm = ClientQueue.FirstOrDefault(x => x.Model == client);
        if (vm != null)
            vm.Progress = client.TotalProgress * 100;
    }

    private void RecomputePrioritiesAndRefresh()
    {
        var now = DateTimeOffset.UtcNow;
        int k = Math.Max(1, ClientQueue.Count);

        foreach (var c in ClientQueue)
        {
            double t = (now - c.Model.EnqueuedAt).TotalSeconds;
            double s = c.Model.SmallestFileSizeMb; // najmniejszy plik klienta

            double p = (t / k) + (k / Math.Log(1.0 + s));

            c.Model.Priority = p; // <-- DODAJ
            c.Priority = p;       // UI
        }
    }
}