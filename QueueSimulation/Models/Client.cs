using System;
using System.Collections.Generic;
using System.Linq;

namespace QueueSimulation.Models;

public sealed class Client
{
    public int Id { get; }
    public DateTimeOffset EnqueuedAt { get; private set; } = DateTimeOffset.UtcNow;
    public SimFile? CurrentFile { get; set; }
    public double Priority { get; set; }
    public void MarkEnqueuedNow() => EnqueuedAt = DateTimeOffset.UtcNow;
    public double EnqueuedAtSimSeconds { get; private set; }
    public void MarkEnqueuedAt(double simSeconds) => EnqueuedAtSimSeconds = simSeconds;

    public List<SimFile> Files { get; } = new();

    public Client(int id, IEnumerable<int> fileSizesMb)
    {
        Id = id;
        Files.AddRange(fileSizesMb.Select(s => new SimFile(s)));
    }

    public int SmallestFileSizeMb => Files.Count == 0 ? 1 : Files.Min(f => f.SizeMb);

    public double CurrentFileProgress => CurrentFile?.Progress ?? 0.0;

    public string FileSizesText => string.Join(", ", Files
        .OrderBy(f => f.SizeMb)
        .Select(f => f.SizeMb));
}
