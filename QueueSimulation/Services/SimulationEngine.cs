using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Avalonia.Threading;
using QueueSimulation.Models;

namespace QueueSimulation.Services;

public sealed class SimulationEngine
{
    private readonly ConcurrentQueue<Client> _queue = new();
    private readonly object _queueLock = new(); // do “snapshotów” i usuwania wybranego klienta
    private readonly SemaphoreSlim[] _folderSemaphores = Enumerable.Range(0, 5).Select(_ => new SemaphoreSlim(1, 1)).ToArray();
    private readonly Client?[] _folderCurrent = new Client?[5];

    private CancellationTokenSource? _cts;
    private Task? _schedulerTask;

    // callbacks do VM (bez bezpośredniej zależności na VM)
    public Action? OnStateChanged; // np. “odśwież UI”
    public Action<int, Client?>? OnFolderClientChanged; // folderIndex -> client
    public Action<Client>? OnClientUpdated;

    public void Enqueue(Client client)
    {
        _queue.Enqueue(client);
        OnStateChanged?.Invoke();
    }

    public void Start()
    {
        if (_cts != null) return;
        _cts = new CancellationTokenSource();
        _schedulerTask = Task.Run(() => SchedulerLoop(_cts.Token));
    }

    public async Task StopAsync()
    {
        if (_cts == null) return;
        _cts.Cancel();
        try { if (_schedulerTask != null) await _schedulerTask; } catch { /* ignored */ }
        _cts.Dispose();
        _cts = null;
    }

    private async Task SchedulerLoop(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            // znajdź wolny folder
            int freeFolder = FindFreeFolderIndex();
            if (freeFolder == -1)
            {
                await Task.Delay(100, ct);
                continue;
            }

            // wybierz najlepszego klienta
            Client? selected = SelectHighestPriorityClient();
            if (selected == null)
            {
                await Task.Delay(150, ct);
                continue;
            }

            // uruchom “upload” do folderu
            _ = Task.Run(() => ProcessClientInFolderAsync(selected, freeFolder, ct), ct);

            await Task.Delay(50, ct);
        }
    }

    private int FindFreeFolderIndex()
    {
        for (int i = 0; i < 5; i++)
        {
            if (_folderCurrent[i] == null && _folderSemaphores[i].CurrentCount == 1)
                return i;
        }
        return -1;
    }

    private Client? SelectHighestPriorityClient()
    {
        lock (_queueLock)
        {
            var list = _queue.ToArray().ToList();
            if (list.Count == 0) return null;

            var best = list.OrderByDescending(c => c.Priority).First();

            // rebuild kolejki bez best
            var remaining = list.Where(c => c != best).ToList();
            while (_queue.TryDequeue(out _)) { } // opróżnij
            foreach (var c in remaining) _queue.Enqueue(c);

            return best;
        }
    }

    private async Task ProcessClientInFolderAsync(Client client, int folderIndex, CancellationToken ct)
    {
        await _folderSemaphores[folderIndex].WaitAsync(ct);
        try
        {
            _folderCurrent[folderIndex] = client;
            RaiseFolderChanged(folderIndex, client);

            // symulacja: prędkość per folder
            double speedMbPerSec = 8 + folderIndex * 1.5; // np. 8, 9.5, 11, 12.5, 14

            foreach (var file in client.Files)
            {
                file.UploadedMb = 0;

                while (file.UploadedMb < file.SizeMb && !ct.IsCancellationRequested)
                {
                    await Task.Delay(80, ct);
                    file.UploadedMb += speedMbPerSec * 0.08; // 80ms = 0.08s
                    if (file.UploadedMb > file.SizeMb) file.UploadedMb = file.SizeMb;

                    RaiseClientUpdated(client);
                }
            }

            // gotowe
            RaiseClientUpdated(client);
        }
        catch (OperationCanceledException) { }
        finally
        {
            _folderCurrent[folderIndex] = null;
            RaiseFolderChanged(folderIndex, null);
            _folderSemaphores[folderIndex].Release();
        }
    }

    private void RaiseFolderChanged(int folderIndex, Client? client)
    {
        // aktualizacje UI muszą wejść na wątek UI
        Dispatcher.UIThread.Post(() => OnFolderClientChanged?.Invoke(folderIndex, client));
        Dispatcher.UIThread.Post(() => OnStateChanged?.Invoke());
    }

    private void RaiseClientUpdated(Client client)
        => Dispatcher.UIThread.Post(() => OnClientUpdated?.Invoke(client));
}