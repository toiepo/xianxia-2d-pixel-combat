using System.Text.Json.Serialization;

namespace CoreSimulation.Data;

public readonly record struct LoadResult<T>(bool Success, T? Value, string? Error)
{
    public static LoadResult<T> Ok(T value) => new(true, value, null);
    public static LoadResult<T> Fail(string error) => new(false, default, error);
}

internal sealed class ArenaDto
{
    [JsonPropertyName("arena_id")] public string ArenaId { get; set; } = "";
    [JsonPropertyName("display_name")] public string DisplayName { get; set; } = "";
    [JsonPropertyName("bounds")] public ArenaBoundsDto Bounds { get; set; } = new();
    [JsonPropertyName("max_player_separation")] public decimal MaxPlayerSeparation { get; set; } = 26m;
    [JsonPropertyName("spawn_points")] public SpawnPointsDto SpawnPoints { get; set; } = new();
    [JsonPropertyName("platforms")] public List<PlatformDto> Platforms { get; set; } = new();
}

internal sealed class ArenaBoundsDto
{
    [JsonPropertyName("left_x")] public decimal LeftX { get; set; }
    [JsonPropertyName("right_x")] public decimal RightX { get; set; }
    [JsonPropertyName("floor_y")] public decimal FloorY { get; set; }
    [JsonPropertyName("ceiling_y")] public decimal CeilingY { get; set; }
}

internal sealed class SpawnPointsDto
{
    [JsonPropertyName("p1")] public SpawnPointDto P1 { get; set; } = new();
    [JsonPropertyName("p2")] public SpawnPointDto P2 { get; set; } = new();
}

internal sealed class SpawnPointDto
{
    [JsonPropertyName("x")] public decimal X { get; set; }
    [JsonPropertyName("y")] public decimal Y { get; set; }
    [JsonPropertyName("facing")] public int Facing { get; set; } = 1;
}

internal sealed class PlatformDto
{
    [JsonPropertyName("center_x")] public decimal CenterX { get; set; }
    [JsonPropertyName("y")] public decimal Y { get; set; }
    [JsonPropertyName("width")] public decimal Width { get; set; }
    [JsonPropertyName("one_way")] public bool OneWay { get; set; } = true;
}

internal sealed class BoxDto
{
    [JsonPropertyName("offset_x")] public decimal OffsetX { get; set; }
    [JsonPropertyName("offset_y")] public decimal OffsetY { get; set; }
    [JsonPropertyName("width")] public decimal Width { get; set; }
    [JsonPropertyName("height")] public decimal Height { get; set; }
}

internal sealed class Vec2Dto
{
    [JsonPropertyName("x")] public decimal X { get; set; }
    [JsonPropertyName("y")] public decimal Y { get; set; }
}

internal sealed class CharacterStatsDto
{
    [JsonPropertyName("character_id")] public string CharacterId { get; set; } = "";
    [JsonPropertyName("display_name")] public string DisplayName { get; set; } = "";
    [JsonPropertyName("pushbox")] public BoxDto Pushbox { get; set; } = new();
    [JsonPropertyName("default_hurtbox")] public BoxDto DefaultHurtbox { get; set; } = new();
    [JsonPropertyName("pve")] public CombatModeStatsDto Pve { get; set; } = new();
    [JsonPropertyName("pvp")] public CombatModeStatsDto Pvp { get; set; } = new();
}

internal sealed class CombatModeStatsDto
{
    [JsonPropertyName("max_hp")] public int MaxHp { get; set; }
    [JsonPropertyName("max_qi")] public int MaxQi { get; set; }
    [JsonPropertyName("guard_max")] public int GuardMax { get; set; }
    [JsonPropertyName("move_speed")] public decimal MoveSpeed { get; set; }
    [JsonPropertyName("jump_force")] public decimal JumpForce { get; set; }
    [JsonPropertyName("max_jumps")] public int MaxJumps { get; set; } = 1;
    [JsonPropertyName("dash_speed")] public decimal DashSpeed { get; set; }
    [JsonPropertyName("gravity_up")] public decimal GravityUp { get; set; }
    [JsonPropertyName("gravity_down")] public decimal GravityDown { get; set; }
    [JsonPropertyName("ground_friction")] public decimal GroundFriction { get; set; }
    [JsonPropertyName("coyote_frames")] public int CoyoteFrames { get; set; }
    [JsonPropertyName("dash_duration_frames")] public int DashDurationFrames { get; set; }
    [JsonPropertyName("dash_cooldown_frames")] public int DashCooldownFrames { get; set; }
    [JsonPropertyName("dash_iframe_frames")] public int DashIframeFrames { get; set; }
    [JsonPropertyName("parry_window_frames")] public int ParryWindowFrames { get; set; }
    [JsonPropertyName("parry_whiff_recovery_frames")] public int ParryWhiffRecoveryFrames { get; set; }
    [JsonPropertyName("guard_regen_per_sec")] public decimal GuardRegenPerSec { get; set; }
    [JsonPropertyName("guard_break_stun_frames")] public int GuardBreakStunFrames { get; set; }
    [JsonPropertyName("wakeup_invuln_frames")] public int WakeupInvulnFrames { get; set; }
    [JsonPropertyName("damage_multiplier")] public decimal DamageMultiplier { get; set; } = 1m;
}

internal sealed class MovesetDto
{
    [JsonPropertyName("moves")] public List<MoveDto> Moves { get; set; } = new();
}

internal sealed class MoveDto
{
    [JsonPropertyName("move_id")] public string MoveId { get; set; } = "";
    [JsonPropertyName("anim_state")] public string AnimState { get; set; } = "";
    [JsonPropertyName("trigger_input")] public string TriggerInput { get; set; } = "";
    [JsonPropertyName("is_chain_only")] public bool IsChainOnly { get; set; } = false;
    [JsonPropertyName("usable_in")] public List<string> UsableIn { get; set; } = new();
    [JsonPropertyName("total_frames")] public int TotalFrames { get; set; }
    [JsonPropertyName("clash_priority")] public int ClashPriority { get; set; }
    [JsonPropertyName("is_unblockable")] public bool IsUnblockable { get; set; }
    [JsonPropertyName("is_parryable")] public bool IsParryable { get; set; }
    [JsonPropertyName("projectile_dir_x")] public decimal ProjectileDirX { get; set; }
    [JsonPropertyName("projectile_dir_y")] public decimal ProjectileDirY { get; set; }
    [JsonPropertyName("self_recoil_x")] public decimal SelfRecoilX { get; set; }
    [JsonPropertyName("self_recoil_y")] public decimal SelfRecoilY { get; set; }
    [JsonPropertyName("guard_pushback_mult")] public decimal GuardPushbackMult { get; set; } = 1m;
    [JsonPropertyName("guard_damage_mult")] public decimal GuardDamageMult { get; set; } = 1m;
    [JsonPropertyName("armor_hits")] public int ArmorHits { get; set; }
    [JsonPropertyName("armor_start_frame")] public int ArmorStartFrame { get; set; }
    [JsonPropertyName("armor_end_frame")] public int ArmorEndFrame { get; set; }
    [JsonPropertyName("cancel_rules")] public CancelRulesDto CancelRules { get; set; } = new();
    [JsonPropertyName("pve")] public MoveCombatStatsDto Pve { get; set; } = new();
    [JsonPropertyName("pvp")] public MoveCombatStatsDto Pvp { get; set; } = new();
    [JsonPropertyName("timeline_events")] public List<TimelineEventDto> TimelineEvents { get; set; } = new();
}

internal sealed class CancelRulesDto
{
    [JsonPropertyName("on_hit")] public CancelRuleDto? OnHit { get; set; }
    [JsonPropertyName("on_block")] public CancelRuleDto? OnBlock { get; set; }
    [JsonPropertyName("on_whiff")] public CancelRuleDto? OnWhiff { get; set; }
}

internal sealed class CancelRuleDto
{
    [JsonPropertyName("window_start")] public int WindowStart { get; set; }
    [JsonPropertyName("into")] public List<string> Into { get; set; } = new();
}

internal sealed class MoveCombatStatsDto
{
    [JsonPropertyName("qi_cost")] public int QiCost { get; set; }
    [JsonPropertyName("cooldown_frames")] public int CooldownFrames { get; set; }
    [JsonPropertyName("damage")] public int Damage { get; set; }
    [JsonPropertyName("qi_gain")] public int QiGain { get; set; }
    [JsonPropertyName("hitstun_frames")] public int HitstunFrames { get; set; }
    [JsonPropertyName("blockstun_frames")] public int BlockstunFrames { get; set; }
    [JsonPropertyName("hitstop_frames")] public int HitstopFrames { get; set; }
    [JsonPropertyName("chip_damage")] public int ChipDamage { get; set; }
    [JsonPropertyName("guard_damage")] public int GuardDamage { get; set; }
}

internal sealed class HitboxOverrideStatsDto
{
    [JsonPropertyName("damage")] public int? Damage { get; set; }
    [JsonPropertyName("hitstun_frames")] public int? HitstunFrames { get; set; }
    [JsonPropertyName("blockstun_frames")] public int? BlockstunFrames { get; set; }
    [JsonPropertyName("hitstop_frames")] public int? HitstopFrames { get; set; }
    [JsonPropertyName("chip_damage")] public int? ChipDamage { get; set; }
    [JsonPropertyName("guard_damage")] public int? GuardDamage { get; set; }
}

internal sealed class HitboxOverrideDto
{
    [JsonPropertyName("pve")] public HitboxOverrideStatsDto? Pve { get; set; }
    [JsonPropertyName("pvp")] public HitboxOverrideStatsDto? Pvp { get; set; }
    [JsonPropertyName("damage_scale")] public decimal? DamageScale { get; set; }
}

internal sealed class TimelineEventDto
{
    [JsonPropertyName("type")] public string Type { get; set; } = "";
    [JsonPropertyName("frame")] public int Frame { get; set; }
    [JsonPropertyName("start_frame")] public int StartFrame { get; set; }
    [JsonPropertyName("end_frame")] public int EndFrame { get; set; }
    [JsonPropertyName("hit_id")] public int HitId { get; set; }
    [JsonPropertyName("box")] public BoxDto? Box { get; set; }
    [JsonPropertyName("knockback")] public Vec2Dto? Knockback { get; set; }
    [JsonPropertyName("launch")] public bool Launch { get; set; }
    [JsonPropertyName("override")] public HitboxOverrideDto? Override { get; set; }
    [JsonPropertyName("flag")] public string? Flag { get; set; }
    [JsonPropertyName("vx")] public decimal Vx { get; set; }
    [JsonPropertyName("vy")] public decimal Vy { get; set; }
    [JsonPropertyName("override_gravity")] public bool OverrideGravity { get; set; }
    [JsonPropertyName("projectile_id")] public string? ProjectileId { get; set; }
    [JsonPropertyName("spawn_anchor")] public string? SpawnAnchor { get; set; }
    [JsonPropertyName("vfx_id")] public string? VfxId { get; set; }
    [JsonPropertyName("sfx_id")] public string? SfxId { get; set; }
    [JsonPropertyName("cutscene_id")] public string? CutsceneId { get; set; }
    [JsonPropertyName("offset_x")] public decimal OffsetX { get; set; }
    [JsonPropertyName("offset_y")] public decimal OffsetY { get; set; }
    [JsonPropertyName("duration_frames")] public int DurationFrames { get; set; }
    [JsonPropertyName("camera_zoom")] public decimal CameraZoom { get; set; }
}

internal sealed class ProjectilesDto
{
    [JsonPropertyName("projectiles")] public List<ProjectileDto> Projectiles { get; set; } = new();
}

internal sealed class ProjectileCombatStatsDto
{
    [JsonPropertyName("damage")] public int Damage { get; set; }
    [JsonPropertyName("hitstun_frames")] public int HitstunFrames { get; set; }
    [JsonPropertyName("blockstun_frames")] public int BlockstunFrames { get; set; }
    [JsonPropertyName("hitstop_frames")] public int HitstopFrames { get; set; }
    [JsonPropertyName("chip_damage")] public int ChipDamage { get; set; }
    [JsonPropertyName("guard_damage")] public int GuardDamage { get; set; }
}

internal sealed class ProjectileDto
{
    [JsonPropertyName("projectile_id")] public string ProjectileId { get; set; } = "";
    [JsonPropertyName("behavior")] public string Behavior { get; set; } = "linear";
    [JsonPropertyName("hitbox")] public BoxDto Hitbox { get; set; } = new();
    [JsonPropertyName("speed")] public Vec2Dto Speed { get; set; } = new();
    [JsonPropertyName("gravity")] public decimal Gravity { get; set; }
    [JsonPropertyName("startup_frames")] public int StartupFrames { get; set; }
    [JsonPropertyName("lifetime_frames")] public int LifetimeFrames { get; set; }
    [JsonPropertyName("hit_interval_frames")] public int HitIntervalFrames { get; set; }
    [JsonPropertyName("pierce_count")] public int PierceCount { get; set; }
    [JsonPropertyName("destroy_on_wall")] public bool DestroyOnWall { get; set; }
    [JsonPropertyName("clash_priority")] public int ClashPriority { get; set; }
    [JsonPropertyName("is_unblockable")] public bool IsUnblockable { get; set; }
    [JsonPropertyName("is_parryable")] public bool IsParryable { get; set; }
    [JsonPropertyName("parry_reflects")] public bool ParryReflects { get; set; }
    [JsonPropertyName("pve")] public ProjectileCombatStatsDto Pve { get; set; } = new();
    [JsonPropertyName("pvp")] public ProjectileCombatStatsDto Pvp { get; set; } = new();
    [JsonPropertyName("knockback")] public Vec2Dto Knockback { get; set; } = new();
    [JsonPropertyName("telegraph_vfx_id")] public string? TelegraphVfxId { get; set; }
    [JsonPropertyName("vfx_id")] public string? VfxId { get; set; }
    [JsonPropertyName("sfx_id")] public string? SfxId { get; set; }
    [JsonPropertyName("edge_damage_min_ratio")] public decimal? EdgeDamageMinRatio { get; set; }
}
