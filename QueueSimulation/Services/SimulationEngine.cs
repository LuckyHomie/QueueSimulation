using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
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
    private readonly HashSet<int> _waitingIds = new();

    private CancellationTokenSource? _cts;
    private Task? _schedulerTask;

    // callbacks do VM (bez bezpośredniej zależności na VM)
    public Action? OnStateChanged; // np. “odśwież UI”
    public Action<int, Client?>? OnFolderClientChanged; // folderIndex -> client
    public Action<Client>? OnClientUpdated;
    public Action<Client>? OnClientCompleted;

    public void Enqueue(Client client)
    {
        lock (_queueLock)
        {
            if (_waitingIds.Contains(client.Id))
                return;

            client.MarkEnqueuedNow();
            _waitingIds.Add(client.Id);
            _queue.Enqueue(client);
        }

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

            var remaining = list.Where(c => c != best).ToList();
            while (_queue.TryDequeue(out _)) { }
            foreach (var c in remaining) _queue.Enqueue(c);

            _waitingIds.Remove(best.Id);
            return best;
        }
    }

    private async Task ProcessClientInFolderAsync(Client client, int folderIndex, CancellationToken ct)
    {
        await _folderSemaphores[folderIndex].WaitAsync(ct);
        try
        {
            _folderCurrent[folderIndex] = client;

            // wybieramy najmniejszy plik klienta
            var file = client.Files.OrderBy(f => f.SizeMb).FirstOrDefault();
            if (file == null)
            {
                // klient bez plików (awaryjnie)
                Dispatcher.UIThread.Post(() => OnClientCompleted?.Invoke(client));
                return;
            }

            client.CurrentFile = file;
            RaiseFolderChanged(folderIndex, client);
            RaiseClientUpdated(client);

            double speedMbPerSec = 8 + folderIndex * 1.5;

            file.UploadedMb = 0;

            while (file.UploadedMb < file.SizeMb && !ct.IsCancellationRequested)
            {
                await Task.Delay(80, ct);
                file.UploadedMb += speedMbPerSec * 0.08;
                if (file.UploadedMb > file.SizeMb) file.UploadedMb = file.SizeMb;

                RaiseClientUpdated(client);
            }

            if (ct.IsCancellationRequested)
                return;

            // plik ukończony => usuń z listy
            client.Files.Remove(file);
            client.CurrentFile = null;
            RaiseClientUpdated(client);

            if (client.Files.Count == 0)
            {
                // klient skończony => usuń z UI
                Dispatcher.UIThread.Post(() => OnClientCompleted?.Invoke(client));
            }
            else
            {
                // klient wraca do kolejki => priorytety przeliczysz w VM na OnStateChanged
                Enqueue(client);
            }
        }
        catch (OperationCanceledException) { }
        finally
        {
            _folderCurrent[folderIndex] = null;
            RaiseFolderChanged(folderIndex, null);
            _folderSemaphores[folderIndex].Release();

            // jeśli przerwano w trakcie i klient ma jeszcze pliki => wróć do kolejki (wznawianie)
            if (ct.IsCancellationRequested && client.Files.Count > 0)
            {
                client.CurrentFile = null;
                Enqueue(client);
            }
        }
    }


    private void RaiseFolderChanged(int folderIndex, Client? client)
    {
        Dispatcher.UIThread.Post(() => OnFolderClientChanged?.Invoke(folderIndex, client));
    }

    private void RaiseClientUpdated(Client client)
        => Dispatcher.UIThread.Post(() => OnClientUpdated?.Invoke(client));
}