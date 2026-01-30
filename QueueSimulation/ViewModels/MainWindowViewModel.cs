using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using QueueSimulation.Constants;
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
        _engine.OnClientCompleted = OnClientCompleted;
    }

    [RelayCommand]
    private void StartSimulation() => _engine.Start();

    [RelayCommand]
    private async Task StopSimulation() => await _engine.StopAsync();

    [RelayCommand]
    private void AddClient()
    {
        Console.WriteLine("AddClient clicked");

        int files = Math.Max(1, NumberOfFiles);
        int min = Math.Max(1, SmallestFileSizeMb);
        
        int smallest = _rng.Next(min, SimulationConstants.MaxFileSizeMb / 10);

        var sizes = new List<int>(files) { smallest };
        
        for (int i = 1; i < files; i++)
            sizes.Add(_rng.Next(smallest + 1, SimulationConstants.MaxFileSizeMb));

        sizes = sizes.OrderBy(_ => _rng.Next()).ToList();

        var client = new Client(_nextClientId++, sizes);
        var vm = new ClientVm(client);
        ClientQueue.Add(vm);

        _engine.Enqueue(client);
        RecomputePrioritiesAndRefresh();
    }
    
    private void OnClientCompleted(Client client)
    {
        var vm = ClientQueue.FirstOrDefault(x => x.Model == client);
        if (vm != null)
            ClientQueue.Remove(vm);

        // to zmienia k => przelicz priorytety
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
        
        var size = client.CurrentFile?.SizeMb ?? client.SmallestFileSizeMb;

        folderVm.CurrentFileText = $"Client {client.Id} - {size} MB";
        folderVm.Progress = client.CurrentFileProgress * 100;
    }

    private void OnClientUpdated(Client client)
    {
        var vm = ClientQueue.FirstOrDefault(x => x.Model == client);
        vm?.RefreshFromModel();
    }

    private void RecomputePrioritiesAndRefresh()
    {
        var now = DateTimeOffset.UtcNow;

        // k = liczba aktywnych klientów (mających jeszcze pliki)
        int k = Math.Max(1, ClientQueue.Count(x => x.Model.Files.Count > 0));

        foreach (var c in ClientQueue)
        {
            if (c.Model.Files.Count == 0)
                continue;

            double t = (now - c.Model.EnqueuedAt).TotalSeconds;
            double s = c.Model.SmallestFileSizeMb;

            double p = (t / k) + (k / Math.Log(1.0 + s));

            c.Model.Priority = p;
            c.Priority = p;

            // progress i files w UI
            c.RefreshFromModel();
        }
    }
}