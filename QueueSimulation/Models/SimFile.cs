using System;
using QueueSimulation.Constants;

namespace QueueSimulation.Models;

public sealed class SimFile
{
    public int SizeMb { get; }
    public double UploadedMb { get; set; }

    public SimFile(int sizeMb)
    {
        SizeMb = Math.Clamp(sizeMb, 1, SimulationConstants.MaxFileSizeMb);
    }

    public double Progress => SizeMb == 0 ? 1.0 : Math.Clamp(UploadedMb / SizeMb, 0, 1);
}
