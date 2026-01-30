using System;

namespace QueueSimulation.Models;

public sealed class SimFile
{
    public int SizeMb { get; }
    public double UploadedMb { get; set; }

    public SimFile(int sizeMb)
    {
        SizeMb = Math.Max(1, sizeMb);
    }

    public double Progress => SizeMb == 0 ? 1.0 : Math.Clamp(UploadedMb / SizeMb, 0, 1);
}
