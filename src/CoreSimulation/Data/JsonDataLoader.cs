using System.Text.Json;
using CoreSimulation.Data.Models;
using CoreSimulation.Input;
using CoreSimulation.Math;

namespace CoreSimulation.Data;

/// <summary>
/// Loads arena.json, stats.json, and moveset.json into immutable FixedInt / ushort runtime models.
/// All methods catch IO/JSON/validation errors and return LoadResult so hot-reload never crashes.
/// </summary>
public static class JsonDataLoader
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    public static LoadResult<ArenaData> LoadArenaFromFile(string path, StringIdRegistry registry)
        => LoadFromFile(path, json => LoadArenaFromJson(json, registry));

    public static LoadResult<ArenaData> LoadArenaFromJson(string json, StringIdRegistry registry)
    {
        try
        {
            var dto = JsonSerializer.Deserialize<ArenaDto>(json, Options)
                ?? throw new InvalidDataException("arena.json deserialized to null.");
            if (string.IsNullOrWhiteSpace(dto.ArenaId))
                throw new InvalidDataException("arena.json missing arena_id.");

            var platforms = dto.Platforms
                .Select(p => new PlatformData(
                    FixedInt.FromDecimal(p.CenterX),
                    FixedInt.FromDecimal(p.Y),
                    FixedInt.FromDecimal(p.Width),
                    p.OneWay))
                .ToArray();

            return LoadResult<ArenaData>.Ok(new ArenaData
            {
                ArenaId = registry.Register(dto.ArenaId),
                ArenaName = dto.ArenaId,
                DisplayName = dto.DisplayName,
                Bounds = new ArenaBounds(
                    FixedInt.FromDecimal(dto.Bounds.LeftX),
                    FixedInt.FromDecimal(dto.Bounds.RightX),
                    FixedInt.FromDecimal(dto.Bounds.FloorY),
                    FixedInt.FromDecimal(dto.Bounds.CeilingY)),
                MaxPlayerSeparation = FixedInt.FromDecimal(dto.MaxPlayerSeparation),
                SpawnP1 = new SpawnPoint(new FixedVec2(FixedInt.FromDecimal(dto.SpawnPoints.P1.X), FixedInt.FromDecimal(dto.SpawnPoints.P1.Y)), (sbyte)dto.SpawnPoints.P1.Facing),
                SpawnP2 = new SpawnPoint(new FixedVec2(FixedInt.FromDecimal(dto.SpawnPoints.P2.X), FixedInt.FromDecimal(dto.SpawnPoints.P2.Y)), (sbyte)dto.SpawnPoints.P2.Facing),
                Platforms = platforms
            });
        }
        catch (Exception ex) { return LoadResult<ArenaData>.Fail($"arena.json error: {ex.Message}"); }
    }

    public static LoadResult<CharacterStatsData> LoadStatsFromFile(string path, StringIdRegistry registry)
        => LoadFromFile(path, json => LoadStatsFromJson(json, registry));

    public static LoadResult<CharacterStatsData> LoadStatsFromJson(string json, StringIdRegistry registry)
    {
        try
        {
            var dto = JsonSerializer.Deserialize<CharacterStatsDto>(json, Options)
                ?? throw new InvalidDataException("stats.json deserialized to null.");
            if (string.IsNullOrWhiteSpace(dto.CharacterId))
                throw new InvalidDataException("stats.json missing character_id.");

            return LoadResult<CharacterStatsData>.Ok(new CharacterStatsData
            {
                CharacterId = registry.Register(dto.CharacterId),
                CharacterName = dto.CharacterId,
                DisplayName = dto.DisplayName,
                Pushbox = MapBox(dto.Pushbox),
                DefaultHurtbox = MapBox(dto.DefaultHurtbox),
                Pve = MapModeStats(dto.Pve),
                Pvp = MapModeStats(dto.Pvp)
            });
        }
        catch (Exception ex) { return LoadResult<CharacterStatsData>.Fail($"stats.json error: {ex.Message}"); }
    }

    public static LoadResult<MovesetData> LoadMovesetFromFile(string path, StringIdRegistry registry)
        => LoadFromFile(path, json => LoadMovesetFromJson(json, registry));

    public static LoadResult<MovesetData> LoadMovesetFromJson(string json, StringIdRegistry registry)
    {
        try
        {
            var dto = JsonSerializer.Deserialize<MovesetDto>(json, Options)
                ?? throw new InvalidDataException("moveset.json deserialized to null.");

            var moves = new MoveData[dto.Moves.Count];
            for (int i = 0; i < dto.Moves.Count; i++)
                moves[i] = MapMove(dto.Moves[i], registry);

            return LoadResult<MovesetData>.Ok(new MovesetData(moves));
        }
        catch (Exception ex) { return LoadResult<MovesetData>.Fail($"moveset.json error: {ex.Message}"); }
    }

    public static LoadResult<ProjectileCatalogData> LoadProjectilesFromFile(string path, StringIdRegistry registry)
        => LoadFromFile(path, json => LoadProjectilesFromJson(json, registry));

    public static LoadResult<ProjectileCatalogData> LoadProjectilesFromJson(string json, StringIdRegistry registry)
    {
        try
        {
            var dto = JsonSerializer.Deserialize<ProjectilesDto>(json, Options)
                ?? throw new InvalidDataException("projectiles.json deserialized to null.");

            var list = new ProjectileDef[dto.Projectiles.Count];
            for (int i = 0; i < dto.Projectiles.Count; i++)
                list[i] = MapProjectile(dto.Projectiles[i], registry);

            return LoadResult<ProjectileCatalogData>.Ok(new ProjectileCatalogData(list));
        }
        catch (Exception ex) { return LoadResult<ProjectileCatalogData>.Fail($"projectiles.json error: {ex.Message}"); }
    }

    private static ProjectileDef MapProjectile(ProjectileDto d, StringIdRegistry reg)
    {
        if (string.IsNullOrWhiteSpace(d.ProjectileId))
            throw new InvalidDataException("Projectile missing projectile_id.");

        var behavior = d.Behavior.ToLowerInvariant() switch
        {
            "linear" => ProjectileBehavior.Linear,
            "stationary_aoe" => ProjectileBehavior.StationaryAoe,
            _ => throw new InvalidDataException($"Unknown projectile behavior: {d.Behavior}")
        };

        return new ProjectileDef
        {
            ProjectileId = reg.Register(d.ProjectileId),
            ProjectileName = d.ProjectileId,
            Behavior = behavior,
            Hitbox = MapBox(d.Hitbox),
            Speed = new FixedVec2(FixedInt.FromDecimal(d.Speed.X), FixedInt.FromDecimal(d.Speed.Y)),
            Gravity = FixedInt.FromDecimal(d.Gravity),
            StartupFrames = d.StartupFrames,
            LifetimeFrames = d.LifetimeFrames,
            HitIntervalFrames = d.HitIntervalFrames,
            PierceCount = d.PierceCount,
            DestroyOnWall = d.DestroyOnWall,
            ClashPriority = d.ClashPriority,
            IsUnblockable = d.IsUnblockable,
            IsParryable = d.IsParryable,
            ParryReflects = d.ParryReflects,
            Pve = MapProjectileStats(d.Pve),
            Pvp = MapProjectileStats(d.Pvp),
            Knockback = new FixedVec2(FixedInt.FromDecimal(d.Knockback.X), FixedInt.FromDecimal(d.Knockback.Y)),
            TelegraphVfxId = reg.Register(d.TelegraphVfxId),
            VfxId = reg.Register(d.VfxId),
            SfxId = reg.Register(d.SfxId),
            EdgeDamageMinRatio = d.EdgeDamageMinRatio.HasValue
                ? FixedInt.Clamp(FixedInt.FromDecimal(d.EdgeDamageMinRatio.Value), FixedInt.FromRaw(100), FixedInt.One)
                : FixedInt.One
        };
    }

    private static ProjectileCombatStats MapProjectileStats(ProjectileCombatStatsDto d) => new()
    {
        Damage = d.Damage,
        HitstunFrames = d.HitstunFrames,
        BlockstunFrames = d.BlockstunFrames,
        HitstopFrames = d.HitstopFrames,
        ChipDamage = d.ChipDamage,
        GuardDamage = d.GuardDamage
    };

    private static LoadResult<T> LoadFromFile<T>(string path, Func<string, LoadResult<T>> parser)
    {
        try
        {
            if (!File.Exists(path))
                return LoadResult<T>.Fail($"File not found: {path}");
            return parser(File.ReadAllText(path));
        }
        catch (Exception ex) { return LoadResult<T>.Fail($"IO error ({path}): {ex.Message}"); }
    }

    private static BoxDef MapBox(BoxDto? b) => b is null
        ? default
        : new BoxDef(FixedInt.FromDecimal(b.OffsetX), FixedInt.FromDecimal(b.OffsetY),
            FixedInt.FromDecimal(b.Width), FixedInt.FromDecimal(b.Height));

    private static CombatModeStats MapModeStats(CombatModeStatsDto d) => new()
    {
        MaxHp = d.MaxHp, MaxQi = d.MaxQi, GuardMax = d.GuardMax,
        MoveSpeed = FixedInt.FromDecimal(d.MoveSpeed),
        JumpForce = FixedInt.FromDecimal(d.JumpForce),
        MaxJumps = System.Math.Max(1, d.MaxJumps),
        DashSpeed = FixedInt.FromDecimal(d.DashSpeed),
        GravityUp = FixedInt.FromDecimal(d.GravityUp),
        GravityDown = FixedInt.FromDecimal(d.GravityDown),
        GroundFriction = FixedInt.FromDecimal(d.GroundFriction),
        CoyoteFrames = d.CoyoteFrames,
        DashDurationFrames = d.DashDurationFrames,
        DashCooldownFrames = d.DashCooldownFrames,
        DashIframeFrames = d.DashIframeFrames,
        ParryWindowFrames = d.ParryWindowFrames,
        ParryWhiffRecoveryFrames = d.ParryWhiffRecoveryFrames,
        GuardRegenPerSec = FixedInt.FromDecimal(d.GuardRegenPerSec),
        GuardBreakStunFrames = d.GuardBreakStunFrames,
        WakeupInvulnFrames = d.WakeupInvulnFrames,
        DamageMultiplier = FixedInt.FromDecimal(d.DamageMultiplier)
    };

    private static MoveData MapMove(MoveDto m, StringIdRegistry reg)
    {
        if (string.IsNullOrWhiteSpace(m.MoveId))
            throw new InvalidDataException("Move missing move_id.");
        return new MoveData
        {
            MoveId = reg.Register(m.MoveId),
            MoveName = m.MoveId,
            AnimStateId = reg.Register(m.AnimState),
            TriggerInput = ParseButton(m.TriggerInput),
            IsChainOnly = m.IsChainOnly,
            UsableIn = ParseUsableIn(m.UsableIn),
            TotalFrames = m.TotalFrames,
            ClashPriority = m.ClashPriority,
            IsUnblockable = m.IsUnblockable,
            IsParryable = m.IsParryable,
            ProjectileDirX = FixedInt.FromDecimal(m.ProjectileDirX),
            ProjectileDirY = FixedInt.FromDecimal(m.ProjectileDirY),
            SelfRecoilX = FixedInt.FromDecimal(m.SelfRecoilX),
            SelfRecoilY = FixedInt.FromDecimal(m.SelfRecoilY),
            GuardPushbackMult = m.GuardPushbackMult > 0m ? FixedInt.FromDecimal(m.GuardPushbackMult) : FixedInt.One,
            GuardDamageMult = m.GuardDamageMult > 0m ? FixedInt.FromDecimal(m.GuardDamageMult) : FixedInt.One,
            ArmorHits = System.Math.Max(0, m.ArmorHits),
            ArmorStartFrame = System.Math.Max(0, m.ArmorStartFrame),
            ArmorEndFrame = System.Math.Max(0, m.ArmorEndFrame),
            CancelRules = new CancelRulesData
            {
                OnHit = MapCancelRule(m.CancelRules.OnHit, reg),
                OnBlock = MapCancelRule(m.CancelRules.OnBlock, reg),
                OnWhiff = MapCancelRule(m.CancelRules.OnWhiff, reg)
            },
            Pve = MapMoveStats(m.Pve),
            Pvp = MapMoveStats(m.Pvp),
            TimelineEvents = m.TimelineEvents.Select(e => MapEvent(e, reg)).ToArray()
        };
    }

    private static CancelRuleData? MapCancelRule(CancelRuleDto? dto, StringIdRegistry reg)
    {
        if (dto is null) return null;
        bool allowDash = false;
        var ids = new List<ushort>(dto.Into.Count);
        foreach (var target in dto.Into)
        {
            if (string.Equals(target, "dash", StringComparison.OrdinalIgnoreCase))
                allowDash = true;
            else
                ids.Add(reg.Register(target));
        }
        return new CancelRuleData { WindowStart = dto.WindowStart, IntoMoveIds = ids.ToArray(), AllowDash = allowDash };
    }

    private static MoveCombatStats MapMoveStats(MoveCombatStatsDto d) => new()
    {
        QiCost = d.QiCost, CooldownFrames = d.CooldownFrames, Damage = d.Damage, QiGain = d.QiGain,
        HitstunFrames = d.HitstunFrames, BlockstunFrames = d.BlockstunFrames,
        HitstopFrames = d.HitstopFrames, ChipDamage = d.ChipDamage, GuardDamage = d.GuardDamage
    };

    private static TimelineEventData MapEvent(TimelineEventDto e, StringIdRegistry reg)
    {
        var type = e.Type.ToLowerInvariant() switch
        {
            "hitbox" => TimelineEventType.Hitbox,
            "flag" => TimelineEventType.Flag,
            "velocity" => TimelineEventType.Velocity,
            "spawn_projectile" => TimelineEventType.SpawnProjectile,
            "super_freeze" => TimelineEventType.SuperFreeze,
            "vfx" => TimelineEventType.Vfx,
            "sfx" => TimelineEventType.Sfx,
            _ => throw new InvalidDataException($"Unknown timeline event type: {e.Type}")
        };
        var anchor = e.SpawnAnchor?.ToLowerInvariant() switch
        {
            "floor_below_target" => SpawnAnchor.FloorBelowTarget,
            "floor_below_caster" => SpawnAnchor.FloorBelowCaster,
            _ => SpawnAnchor.Caster
        };
        var assetName = e.ProjectileId ?? e.VfxId ?? e.SfxId ?? e.CutsceneId;
        return new TimelineEventData
        {
            Type = type, Frame = e.Frame, StartFrame = e.StartFrame, EndFrame = e.EndFrame,
            HitId = e.HitId, Box = MapBox(e.Box),
            Knockback = e.Knockback is null ? FixedVec2.Zero : new FixedVec2(FixedInt.FromDecimal(e.Knockback.X), FixedInt.FromDecimal(e.Knockback.Y)),
            Launch = e.Launch, Override = MapOverride(e.Override),
            Flag = e.Flag?.ToLowerInvariant() switch { "iframe" => FighterFlagKind.Iframe, "ignore_pushbox" => FighterFlagKind.IgnorePushbox, _ => FighterFlagKind.None },
            Vx = FixedInt.FromDecimal(e.Vx), Vy = FixedInt.FromDecimal(e.Vy), OverrideGravity = e.OverrideGravity,
            AssetId = reg.Register(assetName), SpawnAnchor = anchor,
            OffsetX = FixedInt.FromDecimal(e.OffsetX), OffsetY = FixedInt.FromDecimal(e.OffsetY),
            DurationFrames = e.DurationFrames, CameraZoom = FixedInt.FromDecimal(e.CameraZoom)
        };
    }

    private static HitboxOverrideData? MapOverride(HitboxOverrideDto? dto) => dto is null ? null : new HitboxOverrideData
    {
        Pve = dto.Pve is null ? null : new HitboxOverrideStats { Damage = dto.Pve.Damage, HitstunFrames = dto.Pve.HitstunFrames, BlockstunFrames = dto.Pve.BlockstunFrames, HitstopFrames = dto.Pve.HitstopFrames, ChipDamage = dto.Pve.ChipDamage, GuardDamage = dto.Pve.GuardDamage },
        Pvp = dto.Pvp is null ? null : new HitboxOverrideStats { Damage = dto.Pvp.Damage, HitstunFrames = dto.Pvp.HitstunFrames, BlockstunFrames = dto.Pvp.BlockstunFrames, HitstopFrames = dto.Pvp.HitstopFrames, ChipDamage = dto.Pvp.ChipDamage, GuardDamage = dto.Pvp.GuardDamage },
        DamageScale = dto.DamageScale.HasValue ? FixedInt.FromDecimal(dto.DamageScale.Value) : null
    };

    private static InputButtons ParseButton(string name) => name.ToLowerInvariant() switch
    {
        "jump" => InputButtons.Jump, "attack" => InputButtons.Attack,
        "skill1" => InputButtons.Skill1, "skill2" => InputButtons.Skill2,
        "dash" => InputButtons.Dash, "guard" => InputButtons.Guard,
        "ultimate" => InputButtons.Ultimate, _ => InputButtons.None
    };

    private static UsableInFlags ParseUsableIn(List<string> items)
    {
        UsableInFlags flags = UsableInFlags.None;
        foreach (var item in items)
        {
            if (string.Equals(item, "ground", StringComparison.OrdinalIgnoreCase)) flags |= UsableInFlags.Ground;
            else if (string.Equals(item, "air", StringComparison.OrdinalIgnoreCase)) flags |= UsableInFlags.Air;
        }
        return flags;
    }
}
