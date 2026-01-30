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
    private readonly object _queueLock = new();
    private readonly SemaphoreSlim[] _folderSemaphores = Enumerable.Range(0, 5).Select(_ => new SemaphoreSlim(1, 1)).ToArray();
    private readonly Client?[] _folderCurrent = new Client?[5];
    private readonly HashSet<int> _waitingIds = new();
    private bool _isRunning;
    private volatile bool _isPaused;
    private readonly ManualResetEventSlim _pauseGate = new(true);
    private readonly object _clockLock = new();
    private TimeSpan _simElapsed = TimeSpan.Zero;
    private DateTimeOffset? _resumeUtc;
    
    public bool IsRunning => _isRunning;
    public bool IsPaused => _isPaused;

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

            client.MarkEnqueuedAt(SimulationSeconds);
            _waitingIds.Add(client.Id);
            _queue.Enqueue(client);
        }

        OnStateChanged?.Invoke();
    }

    public void Start()
    {
        if (_cts != null) return;
        
        lock (_clockLock)
        {
            _simElapsed = TimeSpan.Zero;
            _resumeUtc = DateTimeOffset.UtcNow;
        }

        _isRunning = true;
        _isPaused = false;
        _pauseGate.Set();

        _cts = new CancellationTokenSource();
        _schedulerTask = Task.Run(() => SchedulerLoop(_cts.Token));
    }
    
    public void Pause()
    {
        if (!_isRunning) return;

        lock (_clockLock)
        {
            if (_resumeUtc is not null)
            {
                _simElapsed += DateTimeOffset.UtcNow - _resumeUtc.Value;
                _resumeUtc = null;
            }
        }

        _isPaused = true;
        _pauseGate.Reset();
    }

    public void Resume()
    {
        if (!_isRunning) return;

        lock (_clockLock)
        {
            if (_resumeUtc is null)
                _resumeUtc = DateTimeOffset.UtcNow;
        }

        _isPaused = false;
        _pauseGate.Set();
    }

    public async Task StopAsync()
    {
        if (_cts == null) return;
        _cts.Cancel();
        try { if (_schedulerTask != null) await _schedulerTask; } catch { /* ignored */ }
        _cts.Dispose();
        _cts = null;
        
        _isRunning = false;
        _isPaused = false;
        _pauseGate.Set();
    }

    private async Task SchedulerLoop(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested)
        {
            _pauseGate.Wait(ct);

            int folderIndex = TryReserveFreeFolder();
            if (folderIndex == -1)
            {
                await Task.Delay(10, ct);
                continue;
            }

            Client? selected = SelectHighestPriorityClient();
            if (selected == null)
            {
                // nie ma klienta — zwolnij rezerwację folderu
                _folderSemaphores[folderIndex].Release();
                await Task.Delay(10, ct);
                continue;
            }

            _ = Task.Run(() => ProcessClientInFolderAsync(selected, folderIndex, ct), ct);
        }
    }
    
    private int TryReserveFreeFolder()
    {
        for (int i = 0; i < 5; i++)
        {
            // atomowo rezerwujemy folder — jeśli semafor wolny, to go zabieramy
            if (_folderSemaphores[i].Wait(0))
            {
                return i;
            }
        }
        return -1;
    }
    
    public double SimulationSeconds
    {
        get
        {
            lock (_clockLock)
            {
                if (!_isRunning) return _simElapsed.TotalSeconds;
                if (_isPaused || _resumeUtc is null) return _simElapsed.TotalSeconds;

                var now = DateTimeOffset.UtcNow;
                return (_simElapsed + (now - _resumeUtc.Value)).TotalSeconds;
            }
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

            double speedMbPerSec = 10;

            while (file.UploadedMb < file.SizeMb && !ct.IsCancellationRequested)
            {
                _pauseGate.Wait(ct);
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