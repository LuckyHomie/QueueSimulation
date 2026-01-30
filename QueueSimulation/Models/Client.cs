using System;
using System.Collections.Generic;
using System.Linq;

namespace QueueSimulation.Models;

public sealed class Client
{
    public int Id { get; }
    public DateTimeOffset EnqueuedAt { get; } = DateTimeOffset.UtcNow;
    public List<SimFile> Files { get; } = new();
    public double Priority { get; set; }

    public Client(int id, IEnumerable<int> fileSizesMb)
    {
        Id = id;
        Files.AddRange(fileSizesMb.Select(s => new SimFile(s)));
    }

    public int SmallestFileSizeMb => Files.Count == 0 ? 1 : Files.Min(f => f.SizeMb);

    public double TotalProgress
    {
        get
        {
            if (Files.Count == 0) return 1;
            return Files.Average(f => f.Progress);
        }
    }

    public string FileSizesText => string.Join(", ", Files.Select(f => f.SizeMb));
}
