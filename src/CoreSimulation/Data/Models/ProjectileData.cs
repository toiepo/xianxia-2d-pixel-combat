using CoreSimulation.Math;

namespace CoreSimulation.Data.Models;

public enum ProjectileBehavior : byte
{
    Linear = 0,
    StationaryAoe = 1
}

public readonly struct ProjectileCombatStats
{
    public int Damage { get; init; }
    public int HitstunFrames { get; init; }
    public int BlockstunFrames { get; init; }
    public int HitstopFrames { get; init; }
    public int ChipDamage { get; init; }
    public int GuardDamage { get; init; }
}

/// <summary>
/// Data-driven definition for projectiles and stationary AoE pillars loaded from projectiles.json.
/// </summary>
public sealed class ProjectileDef
{
    public required ushort ProjectileId { get; init; }
    public required string ProjectileName { get; init; }
    public required ProjectileBehavior Behavior { get; init; }
    public required BoxDef Hitbox { get; init; }
    public required FixedVec2 Speed { get; init; }
    public required FixedInt Gravity { get; init; }
    public required int StartupFrames { get; init; }
    /// <summary>Active duration in ticks AFTER startup_frames finishes.</summary>
    public required int LifetimeFrames { get; init; }
    public required int HitIntervalFrames { get; init; }
    public required int PierceCount { get; init; }
    public required bool DestroyOnWall { get; init; }
    public required int ClashPriority { get; init; }
    public required bool IsUnblockable { get; init; }
    public required bool IsParryable { get; init; }
    public required bool ParryReflects { get; init; }
    public required ProjectileCombatStats Pve { get; init; }
    public required ProjectileCombatStats Pvp { get; init; }
    public required FixedVec2 Knockback { get; init; }
    public ushort TelegraphVfxId { get; init; }
    public ushort VfxId { get; init; }
    public ushort SfxId { get; init; }
    /// <summary>Minimum damage ratio at the outer horizontal edge (1.0 = uniform, 0.4 = 100% center -> 40% edge).</summary>
    public FixedInt EdgeDamageMinRatio { get; init; } = FixedInt.One;

    public ProjectileCombatStats GetStats(CombatMode mode) => mode == CombatMode.Pve ? Pve : Pvp;
}

public sealed class ProjectileCatalogData
{
    public static readonly ProjectileCatalogData Empty = new(Array.Empty<ProjectileDef>());

    public ProjectileDef[] Projectiles { get; }
    private readonly Dictionary<ushort, ProjectileDef> _byId;

    public ProjectileCatalogData(ProjectileDef[] projectiles)
    {
        Projectiles = projectiles;
        _byId = new Dictionary<ushort, ProjectileDef>(projectiles.Length);
        foreach (var p in projectiles)
            _byId[p.ProjectileId] = p;
    }

    public bool TryGet(ushort projectileId, out ProjectileDef? def)
        => _byId.TryGetValue(projectileId, out def);

    public static ProjectileCatalogData Merge(ProjectileCatalogData primary, ProjectileCatalogData secondary)
    {
        var map = new Dictionary<ushort, ProjectileDef>(primary.Projectiles.Length + secondary.Projectiles.Length);
        foreach (var p in primary.Projectiles) map[p.ProjectileId] = p;
        foreach (var p in secondary.Projectiles) map.TryAdd(p.ProjectileId, p);
        var arr = new ProjectileDef[map.Count];
        map.Values.CopyTo(arr, 0);
        return new ProjectileCatalogData(arr);
    }
}
