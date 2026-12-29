using CoreSimulation.Input;
using CoreSimulation.Math;

namespace CoreSimulation.Data.Models;

[Flags]
public enum UsableInFlags : byte
{
    None = 0,
    Ground = 1 << 0,
    Air = 1 << 1
}

public enum TimelineEventType : byte
{
    Hitbox = 0,
    Flag = 1,
    Velocity = 2,
    SpawnProjectile = 3,
    SuperFreeze = 4,
    Vfx = 5,
    Sfx = 6
}

public enum SpawnAnchor : byte
{
    Caster = 0,
    FloorBelowCaster = 1,
    FloorBelowTarget = 2
}

public enum FighterFlagKind : byte
{
    None = 0,
    Iframe = 1,
    IgnorePushbox = 2
}

public sealed class CancelRuleData
{
    public required int WindowStart { get; init; }
    public required ushort[] IntoMoveIds { get; init; }
    public required bool AllowDash { get; init; }
}

public sealed class CancelRulesData
{
    public CancelRuleData? OnHit { get; init; }
    public CancelRuleData? OnBlock { get; init; }
    public CancelRuleData? OnWhiff { get; init; }
}

public readonly struct MoveCombatStats
{
    public int QiCost { get; init; }
    public int CooldownFrames { get; init; }
    public int Damage { get; init; }
    public int QiGain { get; init; }
    public int HitstunFrames { get; init; }
    public int BlockstunFrames { get; init; }
    public int HitstopFrames { get; init; }
    public int ChipDamage { get; init; }
    public int GuardDamage { get; init; }
}

public sealed class HitboxOverrideStats
{
    public int? Damage { get; init; }
    public int? HitstunFrames { get; init; }
    public int? BlockstunFrames { get; init; }
    public int? HitstopFrames { get; init; }
    public int? ChipDamage { get; init; }
    public int? GuardDamage { get; init; }
}

public sealed class HitboxOverrideData
{
    public HitboxOverrideStats? Pve { get; init; }
    public HitboxOverrideStats? Pvp { get; init; }
    public FixedInt? DamageScale { get; init; }
}

public sealed class TimelineEventData
{
    public required TimelineEventType Type { get; init; }
    public int Frame { get; init; }
    public int StartFrame { get; init; }
    public int EndFrame { get; init; }
    public int HitId { get; init; }
    public BoxDef Box { get; init; }
    public FixedVec2 Knockback { get; init; }
    public bool Launch { get; init; }
    public HitboxOverrideData? Override { get; init; }
    public FighterFlagKind Flag { get; init; }
    public FixedInt Vx { get; init; }
    public FixedInt Vy { get; init; }
    public bool OverrideGravity { get; init; }
    public ushort AssetId { get; init; }
    public SpawnAnchor SpawnAnchor { get; init; } = SpawnAnchor.Caster;
    public FixedInt OffsetX { get; init; }
    public FixedInt OffsetY { get; init; }
    public int DurationFrames { get; init; }
    public FixedInt CameraZoom { get; init; }
}

public sealed class MoveData
{
    public required ushort MoveId { get; init; }
    public required string MoveName { get; init; }
    public required ushort AnimStateId { get; init; }
    public required InputButtons TriggerInput { get; init; }
    public bool IsChainOnly { get; init; }
    public required UsableInFlags UsableIn { get; init; }
    public required int TotalFrames { get; init; }
    public int ClashPriority { get; init; }
    public bool IsUnblockable { get; init; }
    public bool IsParryable { get; init; }
    public FixedInt ProjectileDirX { get; init; }
    public FixedInt ProjectileDirY { get; init; }
    public FixedInt SelfRecoilX { get; init; }
    public FixedInt SelfRecoilY { get; init; }
    public FixedInt GuardPushbackMult { get; init; } = FixedInt.One;
    public FixedInt GuardDamageMult { get; init; } = FixedInt.One;
    public int ArmorHits { get; init; }
    public int ArmorStartFrame { get; init; }
    public int ArmorEndFrame { get; init; }
    public required CancelRulesData CancelRules { get; init; }
    public required MoveCombatStats Pve { get; init; }
    public required MoveCombatStats Pvp { get; init; }
    public required TimelineEventData[] TimelineEvents { get; init; }

    public MoveCombatStats GetStats(CombatMode mode) => mode == CombatMode.Pve ? Pve : Pvp;
}

public sealed class MovesetData
{
    public MoveData[] Moves { get; }
    private readonly Dictionary<ushort, MoveData> _byId;

    public MovesetData(MoveData[] moves)
    {
        Moves = moves;
        _byId = new Dictionary<ushort, MoveData>(moves.Length);
        foreach (var move in moves)
            _byId[move.MoveId] = move;
    }

    public bool TryGetMove(ushort moveId, out MoveData? move) => _byId.TryGetValue(moveId, out move);
}
