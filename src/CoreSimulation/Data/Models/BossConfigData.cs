using CoreSimulation.Math;

namespace CoreSimulation.Data.Models;

/// <summary>
/// Pure data color tint for Boss palette swap (no Godot dependency).
/// </summary>
public readonly struct PaletteTintData
{
    public readonly byte R;
    public readonly byte G;
    public readonly byte B;
    public readonly int StrengthPermille;
    public readonly byte RimR;
    public readonly byte RimG;
    public readonly byte RimB;

    public PaletteTintData(byte r, byte g, byte b, int strengthPermille, byte rimR, byte rimG, byte rimB)
    {
        R = r;
        G = g;
        B = b;
        StrengthPermille = strengthPermille;
        RimR = rimR;
        RimG = rimG;
        RimB = rimB;
    }
}

/// <summary>
/// Data-driven 2-phase PvE Boss configuration inheriting moveset/visuals from BaseCharacterId.
/// </summary>
public sealed class BossConfigData
{
    public required ushort BossId { get; init; }
    public required string BossName { get; init; }
    public required string DisplayName { get; init; }
    public required string BaseCharacterId { get; init; }
    public required int MaxHp { get; init; }
    public required FixedInt QiGainMultiplier { get; init; }
    public required int Phase2HpThresholdPercent { get; init; }
    public required FixedInt Phase2DamageMultiplier { get; init; }
    public required FixedInt Phase2CooldownScale { get; init; }
    public required int Phase2FreezeFrames { get; init; }
    public required ushort Phase1AiProfileId { get; init; }
    public required ushort Phase2AiProfileId { get; init; }
    public required PaletteTintData Phase1Palette { get; init; }
    public required PaletteTintData Phase2Palette { get; init; }
}
