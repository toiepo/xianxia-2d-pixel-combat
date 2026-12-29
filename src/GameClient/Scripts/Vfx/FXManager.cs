using CoreSimulation.Combat;
using CoreSimulation.Data;
using CoreSimulation.Data.Models;
using CoreSimulation.Events;
using CoreSimulation.Simulation;
using GameClient.Animation;
using GameClient.Rendering;
using Godot;

namespace GameClient.Vfx;

/// <summary>
/// Consumes one-shot events from SimulationEventBuffer for per-character additive pixel-art VFX
/// and syncs ProjectileVisualNode pool by InstanceId with zero per-frame allocations.
/// </summary>
public partial class FXManager : Node2D
{
    public const float PixelsPerUnit = 16f;

    private readonly VfxSpriteLibrary _vfxLib = new();
    private readonly RandomNumberGenerator _rng = new();

    private NodeObjectPool<VfxEffectNode> _vfxPool = null!;
    private NodeObjectPool<AfterimageNode> _afterimagePool = null!;
    private NodeObjectPool<DamageNumberNode> _damagePool = null!;
    private NodeObjectPool<ProjectileVisualNode> _projectilePool = null!;

    private readonly Dictionary<int, ProjectileVisualNode> _activeProjectileViews = new();
    private readonly List<int> _staleProjectileIds = new();
    private int _afterimageTickCounter;
    private bool _highQuality = true;
    private bool _isBossMode;
    private int _bossPhase = 1;
    private string _p1CharId = "sword_cultivator_01";
    private string _p2CharId = "sword_cultivator_01";

    private bool IsMirror => string.Equals(_p1CharId, _p2CharId, StringComparison.OrdinalIgnoreCase);

    public override void _Ready()
    {
        ZIndex = 5;
        TextureFilter = TextureFilterEnum.Nearest;
        _rng.Randomize();
        _vfxPool = new NodeObjectPool<VfxEffectNode>(this, 24, zIndex: 6, onCreate: n => n.InitMaterial(_vfxLib.AdditiveShader));
        _afterimagePool = new NodeObjectPool<AfterimageNode>(this, 16, zIndex: -1);
        _damagePool = new NodeObjectPool<DamageNumberNode>(this, 12, zIndex: 10);
        _projectilePool = new NodeObjectPool<ProjectileVisualNode>(this, 32, zIndex: 4, onCreate: n => n.InitMaterial(_vfxLib.AdditiveShader));
    }

    public void LoadVfxAssets(string assetsRoot)
    {
        _vfxLib.LoadFromAssetsRoot(assetsRoot);
        foreach (var v in _vfxPool.All) v.InitMaterial(_vfxLib.AdditiveShader);
        foreach (var p in _projectilePool.All) p.InitMaterial(_vfxLib.AdditiveShader);
    }

    public void SetQuality(bool high) => _highQuality = high;

    public void SetMatchVisualContext(bool isBossMode, int bossPhase, string p1CharId = "sword_cultivator_01", string p2CharId = "sword_cultivator_01")
    {
        _isBossMode = isBossMode;
        _bossPhase = bossPhase;
        _p1CharId = p1CharId;
        _p2CharId = p2CharId;
    }

    public void ResetAllPools()
    {
        foreach (var v in _vfxPool.All) v.ForceStop();
        foreach (var a in _afterimagePool.All) a.ForceStop();
        foreach (var d in _damagePool.All) d.ForceStop();
        foreach (var p in _projectilePool.All) p.Unbind();
        _vfxPool.ReleaseAll();
        _afterimagePool.ReleaseAll();
        _damagePool.ReleaseAll();
        _projectilePool.ReleaseAll();
        _activeProjectileViews.Clear();
        _staleProjectileIds.Clear();
    }

    public void ConsumeEvents(
        in SimulationEventBuffer events,
        StringIdRegistry registry,
        CharacterSpriteView p1View,
        CharacterSpriteView p2View,
        ArenaCameraController camera)
    {
        float hdr = _highQuality ? 1.65f : 1.0f;
        camera.SetLowVfx(!_highQuality);

        for (int i = 0; i < events.Count; i++)
        {
            ref readonly var ev = ref events.Items[i];
            var pos = new Vector2(ev.X.ToFloat() * PixelsPerUnit, -ev.Y.ToFloat() * PixelsPerUnit);
            sbyte actorFacing = ev.ActorIndex == 0 ? (p1View.Sprite.FlipH ? (sbyte)-1 : (sbyte)1)
                : (p2View.Sprite.FlipH ? (sbyte)-1 : (sbyte)1);
            var hitDir = new Vector2(actorFacing, ev.DurationFrames >= 5 ? -0.35f : 0.0f);
            string actorChar = ev.ActorIndex == 0 ? _p1CharId : _p2CharId;
            bool actorIsThunder = string.Equals(actorChar, "thunder_spear_01", StringComparison.OrdinalIgnoreCase);
            VfxSpriteLibrary.GetCharacterPalette(actorChar, ev.ActorIndex, _isBossMode, _bossPhase, IsMirror, out var actorTint, out var actorCore);

            switch (ev.Type)
            {
                case SimulationEventType.Vfx:
                    SpawnNamedVfx(registry.GetName(ev.AssetId), pos, actorFacing, actorChar, actorTint, actorCore);
                    break;

                case SimulationEventType.Hit:
                    var hitSheet = actorIsThunder ? VfxSheetId.ThunderSpark : VfxSheetId.HitSpark;
                    bool preserveHit = actorIsThunder && !(ev.ActorIndex == 1 && IsMirror);
                    SpawnSheetOrFallback(VfxKind.HitSpark, hitSheet, 0, 4, pos, actorFacing,
                        0.20f, preserveHit ? Colors.White : actorTint, actorCore, hdr,
                        scaleMul: 1.0f, rotRad: _rng.RandfRange(-0.45f, 0.45f),
                        fallbackColor: new Color(2.2f, 1.5f, 0.6f), preserveSourceColor: preserveHit);
                    _damagePool.Acquire().Play(pos + new Vector2(0f, -14f), ev.Value,
                        ev.TargetIndex == 0 ? new Color(2.0f, 0.6f, 0.5f) : new Color(2.2f, 2.0f, 0.7f));
                    if (ev.TargetIndex == 0) p1View.TriggerHitFlash();
                    else if (ev.TargetIndex == 1) p2View.TriggerHitFlash();
                    bool heavyHit = ev.DurationFrames >= 5 || ev.Value >= 85;
                    camera.AddDirectionalShake(heavyHit ? 5.0f : 2.0f, heavyHit ? 0.16f : 0.10f, hitDir);
                    break;

                case SimulationEventType.Block:
                    string defChar = ev.TargetIndex == 0 ? _p1CharId : _p2CharId;
                    VfxSpriteLibrary.GetCharacterPalette(defChar, ev.TargetIndex, _isBossMode, _bossPhase, IsMirror, out var defTint, out var defCore);
                    sbyte wardFacing = ev.TargetIndex == 0 ? (p1View.Sprite.FlipH ? (sbyte)-1 : (sbyte)1)
                        : (p2View.Sprite.FlipH ? (sbyte)-1 : (sbyte)1);
                    SpawnSheetOrFallback(VfxKind.BlockRipple, VfxSheetId.GuardSpark, 0, 4, pos, wardFacing,
                        0.20f, defTint, defCore, hdr, scaleMul: 1.0f, rotRad: 0f,
                        fallbackColor: new Color(0.8f, 1.5f, 2.2f));
                    camera.AddDirectionalShake(1.8f, 0.08f, new Vector2(-wardFacing, 0f));
                    break;

                case SimulationEventType.Parry:
                    SpawnSheetOrFallback(VfxKind.ParryFlash, VfxSheetId.ParryFlash, 0, 4, pos, actorFacing,
                        0.26f, VfxSpriteLibrary.ParryClashTint, VfxSpriteLibrary.WhiteCore, hdr * 1.1f,
                        scaleMul: 1.0f, rotRad: 0f, fallbackColor: new Color(2.5f, 2.2f, 1.0f));
                    camera.AddDirectionalShake(5.5f, 0.18f, hitDir);
                    break;

                case SimulationEventType.Clash:
                    SpawnSheetOrFallback(VfxKind.ClashSpark, VfxSheetId.ParryFlash, 0, 4, pos, 1,
                        0.28f, VfxSpriteLibrary.ParryClashTint, VfxSpriteLibrary.WhiteCore, hdr * 1.15f,
                        scaleMul: 1.15f, rotRad: 0.3f, fallbackColor: new Color(2.5f, 1.9f, 0.8f));
                    camera.AddDirectionalShake(6.5f, 0.20f, Vector2.Zero);
                    break;

                case SimulationEventType.GuardBreak:
                    SpawnSheetOrFallback(VfxKind.GuardBreakBurst, VfxSheetId.GuardSpark, 0, 4, pos, actorFacing,
                        0.32f, VfxSpriteLibrary.GuardBreakTint, VfxSpriteLibrary.WhiteCore, hdr * 1.1f,
                        scaleMul: 1.35f, rotRad: 0f, fallbackColor: new Color(2.2f, 0.5f, 0.4f));
                    camera.AddDirectionalShake(7.5f, 0.26f, hitDir);
                    break;

                case SimulationEventType.SuperFreeze:
                    SpawnSheetOrFallback(VfxKind.QiBurst, VfxSheetId.ParryFlash, 0, 4, pos, actorFacing,
                        0.38f, actorTint, actorCore, hdr * 1.15f, scaleMul: 1.25f, rotRad: 0f,
                        fallbackColor: new Color(1.6f, 2.0f, 2.6f));
                    camera.AddDirectionalShake(4.5f, 0.22f, Vector2.Zero);
                    break;
            }
        }
    }

    public void SyncProjectiles(
        ref ProjectilePool pool,
        ProjectileCatalogData catalog,
        float delta,
        bool frozen,
        bool allowShatter)
    {
        _staleProjectileIds.Clear();
        foreach (var id in _activeProjectileViews.Keys)
            _staleProjectileIds.Add(id);

        float hdr = _highQuality ? 1.65f : 1.0f;

        for (int i = 0; i < ProjectilePool.Capacity; i++)
        {
            ref readonly var p = ref pool.Items[i];
            if (!p.Active || !catalog.TryGet(p.ProjectileId, out var def) || def is null) continue;

            _staleProjectileIds.Remove(p.InstanceId);
            if (!_activeProjectileViews.TryGetValue(p.InstanceId, out var view))
            {
                view = _projectilePool.Acquire();
                _activeProjectileViews[p.InstanceId] = view;
            }

            bool isTelegraph = p.AgeFrames < def.StartupFrames;
            string ownerChar = p.OwnerIndex == 0 ? _p1CharId : _p2CharId;
            view.SyncState(p.InstanceId, def.ProjectileName, def.Behavior, isTelegraph, p.Facing, p.OwnerIndex,
                p.Position, p.Velocity, def.Hitbox, p.AgeFrames, def.StartupFrames, p.LifetimeRemaining,
                _vfxLib, ownerChar, _isBossMode, _bossPhase, IsMirror, _highQuality, frozen, delta);

            // Spawn secondary ground lightning impact burst on thunder_dragon_pillar detonation (F3 HIGH only).
            if (_highQuality && view.JustBecameActive && def.ProjectileName == "thunder_dragon_pillar")
            {
                var impactPos = new Vector2(p.Position.X.ToFloat() * PixelsPerUnit, 0f);
                SpawnSheetOrFallback(VfxKind.HitSpark, VfxSheetId.ThunderSpark, 0, 4, impactPos, 1,
                    0.26f, Colors.White, VfxSpriteLibrary.ThunderCore, hdr * 1.1f,
                    scaleMul: 1.45f, rotRad: 0f, fallbackColor: VfxSpriteLibrary.ThunderVioletTint,
                    preserveSourceColor: true);
            }
        }

        foreach (int staleId in _staleProjectileIds)
        {
            if (_activeProjectileViews.Remove(staleId, out var view))
            {
                if (allowShatter && view.Behavior == ProjectileBehavior.Linear)
                {
                    string ownerChar = view.LastOwnerIndex == 0 ? _p1CharId : _p2CharId;
                    VfxSpriteLibrary.GetCharacterPalette(ownerChar, view.LastOwnerIndex, _isBossMode, _bossPhase, IsMirror, out var tint, out var core);
                    bool isThunderLance = string.Equals(view.LastProjectileName, "thunder_lance_01", StringComparison.Ordinal);
                    bool preserve = isThunderLance && !view.WasReflected;
                    SpawnSheetOrFallback(VfxKind.QiBurstShatter,
                        isThunderLance ? VfxSheetId.ThunderLance : VfxSheetId.QiBurst, 4, 5,
                        view.LastCenterWorldPos, view.LastFacing, 0.18f, preserve ? Colors.White : tint, core, hdr,
                        scaleMul: 1.0f, rotRad: 0f, fallbackColor: tint, preserveSourceColor: preserve);
                }
                view.Unbind();
                _projectilePool.Release(view);
            }
        }
    }

    public void TickAfterimages(
        in FighterState p1, in FighterState p2,
        CharacterSpriteView p1View, CharacterSpriteView p2View,
        StringIdRegistry registry, VfxQualityController quality)
    {
        if (!quality.IsHighQuality) return;
        _afterimageTickCounter++;
        if (_afterimageTickCounter % 2 != 0) return;

        VfxSpriteLibrary.GetCharacterPalette(_p1CharId, 0, _isBossMode, _bossPhase, IsMirror, out var c1, out _);
        VfxSpriteLibrary.GetCharacterPalette(_p2CharId, 1, _isBossMode, _bossPhase, IsMirror, out var c2, out _);
        TrySpawnAfterimage(in p1, p1View, registry, new Color(c1.R * 0.8f, c1.G * 0.8f, c1.B * 0.9f, 0.50f));
        TrySpawnAfterimage(in p2, p2View, registry, new Color(c2.R * 0.8f, c2.G * 0.8f, c2.B * 0.9f, 0.50f));
    }

    public void TickEffects(float delta, bool pausedOrSuperFreeze, bool isHitstop)
    {
        if (pausedOrSuperFreeze) return;

        foreach (var v in _vfxPool.All)
        {
            if (!v.IsActive) continue;
            if (isHitstop && !v.IsInstantImpact) continue;
            if (!v.Tick(delta)) _vfxPool.Release(v);
        }
        foreach (var d in _damagePool.All)
            if (d.IsActive && !d.Tick(delta)) _damagePool.Release(d);

        if (isHitstop) return;
        foreach (var a in _afterimagePool.All)
            if (a.IsActive && !a.Tick(delta)) _afterimagePool.Release(a);
    }

    private void SpawnSheetOrFallback(
        VfxKind kind,
        VfxSheetId sheetId,
        int startFrame,
        int endFrame,
        Vector2 pos,
        sbyte facing,
        float duration,
        Color tint,
        Color core,
        float hdr,
        float scaleMul,
        float rotRad,
        Color fallbackColor,
        bool preserveSourceColor = false)
    {
        var sheet = _vfxLib.GetSheet(sheetId);
        if (sheet?.Texture is not null)
        {
            _vfxPool.Acquire().PlaySprite(kind, sheet, startFrame, endFrame, pos, facing, duration, tint, core, hdr,
                scaleMul, rotRad, preserveSourceColor);
        }
        else
        {
            _vfxPool.Acquire().Play(kind, pos, facing, duration, fallbackColor);
        }
    }

    private void SpawnNamedVfx(string vfxName, Vector2 pos, sbyte facing, string actorChar, Color actorTint, Color actorCore)
    {
        float hdrBoost = _highQuality ? 1.65f : 1.0f;
        bool isThunder = string.Equals(actorChar, "thunder_spear_01", StringComparison.OrdinalIgnoreCase);
        bool preserve = isThunder && !(actorChar == _p2CharId && IsMirror);

        switch (vfxName)
        {
            case "thunder_thrust_01":
            case "thunder_thrust_02":
                SpawnSheetOrFallback(VfxKind.SlashHorizontal, VfxSheetId.ThunderThrust, 0, 4, pos, facing, 0.16f,
                    preserve ? Colors.White : actorTint, actorCore, hdrBoost, scaleMul: 1.0f, rotRad: 0f,
                    fallbackColor: actorTint, preserveSourceColor: preserve);
                break;
            case "thunder_thrust_up_03":
                // Flip angle & presentation nudge symmetrically by facing to track the real spear tip without touching moveset.json.
                SpawnSheetOrFallback(VfxKind.SlashVerticalDown, VfxSheetId.ThunderThrust, 0, 4,
                    pos + new Vector2(facing * -4.0f, -5.5f), facing, 0.22f,
                    preserve ? Colors.White : actorTint, actorCore, hdrBoost * 1.1f, scaleMul: 1.18f,
                    rotRad: facing >= 0 ? -0.52f : 0.52f, fallbackColor: actorTint, preserveSourceColor: preserve);
                break;
            case "thunder_thrust_air_01":
                SpawnSheetOrFallback(VfxKind.SlashDiagonalAir, VfxSheetId.ThunderThrust, 0, 4,
                    pos + new Vector2(facing * 5.5f, 4.8f), facing, 0.17f,
                    preserve ? Colors.White : actorTint, actorCore, hdrBoost, scaleMul: 0.96f,
                    rotRad: facing >= 0 ? 0.52f : -0.52f, fallbackColor: actorTint, preserveSourceColor: preserve);
                break;
            case "thunder_dash_01":
                SpawnSheetOrFallback(VfxKind.DashStreak, VfxSheetId.ThunderDash, 0, 3, pos, facing, 0.22f,
                    preserve ? Colors.White : actorTint, actorCore, hdrBoost, scaleMul: 1.08f, rotRad: 0f,
                    fallbackColor: actorTint, preserveSourceColor: preserve);
                break;
            case "lotus_slash_01":
            case "lotus_slash_02":
                bool preserveLotus = !(actorChar == _p2CharId && IsMirror);
                SpawnSheetOrFallback(VfxKind.SlashHorizontal, VfxSheetId.LotusSlash, 0, 3, pos, facing, 0.20f,
                    preserveLotus ? Colors.White : actorTint, actorCore, hdrBoost * 0.90f,
                    scaleMul: vfxName == "lotus_slash_02" ? 1.12f : 0.95f, rotRad: 0f,
                    fallbackColor: actorTint, preserveSourceColor: preserveLotus);
                break;
            case "lotus_gust_01":
                bool preserveGust = !(actorChar == _p2CharId && IsMirror);
                SpawnSheetOrFallback(VfxKind.QiBurst, VfxSheetId.LotusGust, 0, 3, pos, facing, 0.26f,
                    preserveGust ? Colors.White : actorTint, actorCore, hdrBoost * 0.92f,
                    scaleMul: 1.08f, rotRad: 0f, fallbackColor: actorTint, preserveSourceColor: preserveGust);
                break;
            case "slash_arc_01":
                _vfxPool.Acquire().Play(VfxKind.SlashHorizontal, pos, facing, 0.15f, actorTint * hdrBoost * 0.85f);
                break;
            case "slash_arc_02":
                _vfxPool.Acquire().Play(VfxKind.SlashHorizontal, pos, facing, 0.17f, actorTint * hdrBoost);
                break;
            case "slash_vertical_down_03":
            case "slash_arc_03":
                _vfxPool.Acquire().Play(VfxKind.SlashVerticalDown, pos, facing, 0.28f, new Color(1.95f, 1.85f, 0.85f));
                break;
            case "slash_air_01":
                _vfxPool.Acquire().Play(VfxKind.SlashDiagonalAir, pos, facing, 0.16f, actorTint * hdrBoost);
                break;
            case "qi_burst_01":
                SpawnSheetOrFallback(VfxKind.QiBurst, VfxSheetId.ParryFlash, 0, 2, pos, facing, 0.12f,
                    actorTint, actorCore, hdrBoost, scaleMul: 0.42f, rotRad: 0f,
                    fallbackColor: new Color(0.6f, 1.7f, 2.4f));
                break;
            case "dash_streak_01":
                if (isThunder)
                    SpawnSheetOrFallback(VfxKind.DashStreak, VfxSheetId.ThunderDash, 0, 3, pos, facing, 0.22f,
                        preserve ? Colors.White : actorTint, actorCore, hdrBoost, scaleMul: 1.0f, rotRad: 0f,
                        fallbackColor: actorTint, preserveSourceColor: preserve);
                else
                    _vfxPool.Acquire().Play(VfxKind.DashStreak, pos, facing, 0.24f, actorTint * (hdrBoost * 0.75f));
                break;
        }
    }

    private void TrySpawnAfterimage(in FighterState f, CharacterSpriteView view, StringIdRegistry reg, Color tint)
    {
        bool shouldTrail = f.State == FighterStateId.Dash ||
            (f.State == FighterStateId.Move && reg.GetName(f.CurrentMoveId) == "skill_2");
        if (!shouldTrail) return;
        _afterimagePool.Acquire().Play(view.Sprite, view.Position, tint);
    }
}
