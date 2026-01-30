using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using QueueSimulation.Constants;
using QueueSimulation.Models;
using QueueSimulation.Services;

namespace QueueSimulation.ViewModels;

public partial class MainWindowViewModel : ObservableObject
{
    private readonly SimulationEngine _engine = new();
    private readonly int?[] _folderClientId = new int?[5];
    private readonly Random _rng = new();
    private int _nextClientId = 1;

    [ObservableProperty] private int numberOfFiles = 1;
    [ObservableProperty] private int smallestFileSizeMb = 1;

    public MainWindowViewModel()
    {
        for (var i = 0; i < 5; i++)
            Folders.Add(new FolderVm(i) { Title = $"Folder {i + 1}" });

        _engine.OnFolderClientChanged = OnFolderClientChanged;
        _engine.OnClientUpdated = OnClientUpdated;
        _engine.OnStateChanged = RecomputePrioritiesAndRefresh;
        _engine.OnClientCompleted = OnClientCompleted;
    }

    public ObservableCollection<ClientVm> ClientQueue { get; } = new();
    public ObservableCollection<FolderVm> Folders { get; } = new();

    [RelayCommand]
    private void StartSimulation()
    {
        if (!_engine.IsRunning)
            _engine.Start();
        else
            _engine.Resume();
    }

    [RelayCommand]
    private void StopSimulation()
    {
        _engine.Pause();
    }

    [RelayCommand]
    private void AddClient()
    {
        Console.WriteLine("AddClient clicked");

        var files = Math.Max(1, NumberOfFiles);
        var min = Math.Max(1, SmallestFileSizeMb);

        var smallest = min;

        var sizes = new List<int>(files) { smallest };

        for (var i = 1; i < files; i++)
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

        RecomputePrioritiesAndRefresh();
    }

    private void OnFolderClientChanged(int folderIndex, Client? client)
    {
        var folderVm = Folders[folderIndex];

        if (client == null)
        {
            _folderClientId[folderIndex] = null;
            folderVm.CurrentFileText = "—";
            folderVm.Progress = 0;
            folderVm.ProgressText = "";
            return;
        }

        _folderClientId[folderIndex] = client.Id;

        var file = client.CurrentFile;
        var size = file?.SizeMb ?? client.SmallestFileSizeMb;
        var pct = (file?.Progress ?? 0.0) * 100.0;

        folderVm.CurrentFileText = $"Client {client.Id} - {size} MB";
        folderVm.Progress = pct;
        folderVm.ProgressText = $"{pct:0}%";
    }

    private void OnClientUpdated(Client client)
    {
        // 1) odśwież wiersz klienta w DataGrid
        var vm = ClientQueue.FirstOrDefault(x => x.Model == client);
        vm?.RefreshFromModel();

        // 2) odśwież foldery, w których ten klient aktualnie pracuje
        for (var i = 0; i < _folderClientId.Length; i++)
            if (_folderClientId[i] == client.Id)
            {
                var folderVm = Folders[i];

                var file = client.CurrentFile;
                var size = file?.SizeMb ?? client.SmallestFileSizeMb;
                var pct = (file?.Progress ?? 0.0) * 100.0;

                folderVm.CurrentFileText = $"Client {client.Id} - {size} MB";
                folderVm.Progress = pct;
                folderVm.ProgressText = $"{pct:0}%";
            }
    }

    private void RecomputePrioritiesAndRefresh()
    {
        var nowSim = _engine.SimulationSeconds;

        var k = Math.Max(1, ClientQueue.Count(x => x.Model.Files.Count > 0));

        foreach (var c in ClientQueue)
        {
            if (c.Model.Files.Count == 0) continue;

            var t = nowSim - c.Model.EnqueuedAtSimSeconds;
            if (t < 0) t = 0;

            double s = c.Model.SmallestFileSizeMb;

            var p = t / k + k / Math.Log(1.0 + s);

            c.Model.Priority = p;
            c.Priority = p;
            c.RefreshFromModel();
        }
    }
}