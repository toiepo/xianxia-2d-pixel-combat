using System.Runtime.CompilerServices;
using CoreSimulation.Math;

namespace CoreSimulation.Events;

public enum SimulationEventType : byte
{
    None = 0,
    Hit = 1,
    Block = 2,
    Parry = 3,
    Clash = 4,
    GuardBreak = 5,
    Vfx = 6,
    Sfx = 7,
    SuperFreeze = 8,
    RoundStart = 9,
    Ko = 10,
    RoundEnd = 11,
    MatchEnd = 12,
    BossPhaseChanged = 13
}

/// <summary>
/// Pure value-type event emitted by CoreSimulation for Presentation to consume.
/// Zero strings or heap references; AssetId maps via StringIdRegistry.
/// </summary>
public struct SimulationEvent
{
    public SimulationEventType Type;
    public int Tick;
    public int ActorIndex;
    public int TargetIndex;
    public ushort AssetId;
    public FixedInt X;
    public FixedInt Y;
    public int Value;
    public int DurationFrames;
}

[InlineArray(SimulationEventBuffer.Capacity)]
public struct SimulationEventArray
{
    private SimulationEvent _element0;
}

/// <summary>
/// Zero-allocation fixed-size event buffer cleared at the start of every simulation tick.
/// </summary>
public struct SimulationEventBuffer
{
    public const int Capacity = 64;
    public SimulationEventArray Items;
    public int Count;

    public void Clear() => Count = 0;

    public bool TryAdd(in SimulationEvent ev)
    {
        if (Count >= Capacity)
            return false;

        Items[Count++] = ev;
        return true;
    }
}
