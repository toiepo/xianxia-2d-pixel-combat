using CoreSimulation.Math;

namespace CoreSimulation.Data.Models;

public enum CombatMode : byte
{
    Pve = 0,
    Pvp = 1
}

/// <summary>Center-origin box offset relative to character origin (feet at Y=0).</summary>
public readonly struct BoxDef
{
    public readonly FixedInt OffsetX;
    public readonly FixedInt OffsetY;
    public readonly FixedInt Width;
    public readonly FixedInt Height;

    public BoxDef(FixedInt offsetX, FixedInt offsetY, FixedInt width, FixedInt height)
    {
        OffsetX = offsetX;
        OffsetY = offsetY;
        Width = width;
        Height = height;
    }
}

public readonly struct CombatModeStats
{
    public int MaxHp { get; init; }
    public int MaxQi { get; init; }
    public int GuardMax { get; init; }
    public FixedInt MoveSpeed { get; init; }
    public FixedInt JumpForce { get; init; }
    public int MaxJumps { get; init; }
    public FixedInt DashSpeed { get; init; }
    public FixedInt GravityUp { get; init; }
    public FixedInt GravityDown { get; init; }
    public FixedInt GroundFriction { get; init; }
    public int CoyoteFrames { get; init; }
    public int DashDurationFrames { get; init; }
    public int DashCooldownFrames { get; init; }
    public int DashIframeFrames { get; init; }
    public int ParryWindowFrames { get; init; }
    public int ParryWhiffRecoveryFrames { get; init; }
    public FixedInt GuardRegenPerSec { get; init; }
    public int GuardBreakStunFrames { get; init; }
    public int WakeupInvulnFrames { get; init; }
    public FixedInt DamageMultiplier { get; init; }
}

public sealed class CharacterStatsData
{
    public required ushort CharacterId { get; init; }
    public required string CharacterName { get; init; }
    public required string DisplayName { get; init; }
    public required BoxDef Pushbox { get; init; }
    public required BoxDef DefaultHurtbox { get; init; }
    public required CombatModeStats Pve { get; init; }
    public required CombatModeStats Pvp { get; init; }

    public CombatModeStats GetStats(CombatMode mode) => mode == CombatMode.Pve ? Pve : Pvp;
}
