using CoreSimulation.Math;

namespace CoreSimulation.Data.Models;

public readonly struct ArenaBounds
{
    public readonly FixedInt LeftX;
    public readonly FixedInt RightX;
    public readonly FixedInt FloorY;
    public readonly FixedInt CeilingY;

    public ArenaBounds(FixedInt leftX, FixedInt rightX, FixedInt floorY, FixedInt ceilingY)
    {
        LeftX = leftX;
        RightX = rightX;
        FloorY = floorY;
        CeilingY = ceilingY;
    }
}

public readonly struct SpawnPoint
{
    public readonly FixedVec2 Position;
    public readonly sbyte Facing;

    public SpawnPoint(FixedVec2 position, sbyte facing)
    {
        Position = position;
        Facing = facing >= 0 ? (sbyte)1 : (sbyte)-1;
    }
}

/// <summary>
/// Platform defined by center_x and top surface y (matches plan.md v3 Section 0 & 3.1).
/// </summary>
public readonly struct PlatformData
{
    public readonly FixedInt CenterX;
    public readonly FixedInt Y;
    public readonly FixedInt Width;
    public readonly bool OneWay;

    public PlatformData(FixedInt centerX, FixedInt y, FixedInt width, bool oneWay)
    {
        CenterX = centerX;
        Y = y;
        Width = width;
        OneWay = oneWay;
    }

    public FixedInt Left => CenterX - Width / 2;
    public FixedInt Right => CenterX + Width / 2;
}

public sealed class ArenaData
{
    public required ushort ArenaId { get; init; }
    public required string ArenaName { get; init; }
    public required string DisplayName { get; init; }
    public required ArenaBounds Bounds { get; init; }
    public required FixedInt MaxPlayerSeparation { get; init; }
    public required SpawnPoint SpawnP1 { get; init; }
    public required SpawnPoint SpawnP2 { get; init; }
    public required PlatformData[] Platforms { get; init; }
}
