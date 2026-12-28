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
/// Consumes one-shot events from SimulationEventBuffer for additive pixel-art VFX,
/// hit flashes, damage numbers, and camera shake; syncs ProjectileVisualNode pool directly
/// to GameStateSnapshot.Projectiles by InstanceId with zero per-frame allocations.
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
        _vfxLib.LoadFromDirectory(Path.Combine(assetsRoot, "VFX", "combat"));
        foreach (var v in _vfxPool.All) v.InitMaterial(_vfxLib.AdditiveShader);
        foreach (var p in _projectilePool.All) p.InitMaterial(_vfxLib.AdditiveShader);
    }

    public void SetQuality(bool high) => _highQuality = high;

    public void SetMatchVisualContext(bool isBossMode, int bossPhase)
    {
        _isBossMode = isBossMode;
        _bossPhase = bossPhase;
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

        for (int i = 0; i < events.Count; i++)
        {
            ref readonly var ev = ref events.Items[i];
            var pos = new Vector2(ev.X.ToFloat() * PixelsPerUnit, -ev.Y.ToFloat() * PixelsPerUnit);
            sbyte actorFacing = ev.ActorIndex == 0 ? (p1View.Sprite.FlipH ? (sbyte)-1 : (sbyte)1)
                : (p2View.Sprite.FlipH ? (sbyte)-1 : (sbyte)1);
            VfxSpriteLibrary.GetOwnerPalette(ev.ActorIndex, _isBossMode, _bossPhase, out var actorTint, out var actorCore);

            switch (ev.Type)
            {
                case SimulationEventType.Vfx:
                    SpawnNamedVfx(registry.GetName(ev.AssetId), pos, actorFacing, actorTint);
                    break;

                case SimulationEventType.Hit:
                    SpawnSheetOrFallback(VfxKind.HitSpark, VfxSheetId.HitSpark, 0, 4, pos, actorFacing,
                        0.20f, actorTint, actorCore, hdr, scaleMul: 1.0f, rotRad: _rng.RandfRange(-0.45f, 0.45f),
                        fallbackColor: new Color(2.2f, 1.5f, 0.6f));
                    _damagePool.Acquire().Play(pos + new Vector2(0f, -14f), ev.Value,
                        ev.TargetIndex == 0 ? new Color(2.0f, 0.6f, 0.5f) : new Color(2.2f, 2.0f, 0.7f));
                    if (ev.TargetIndex == 0) p1View.TriggerHitFlash();
                    else if (ev.TargetIndex == 1) p2View.TriggerHitFlash();
                    camera.AddShake(ev.DurationFrames >= 5 ? 4.5f : 2.5f, 0.14f);
                    break;

                case SimulationEventType.Block:
                    VfxSpriteLibrary.GetOwnerPalette(ev.TargetIndex, _isBossMode, _bossPhase, out var defTint, out var defCore);
                    sbyte wardFacing = ev.TargetIndex == 0 ? (p1View.Sprite.FlipH ? (sbyte)-1 : (sbyte)1)
                        : (p2View.Sprite.FlipH ? (sbyte)-1 : (sbyte)1);
                    SpawnSheetOrFallback(VfxKind.BlockRipple, VfxSheetId.GuardSpark, 0, 4, pos, wardFacing,
                        0.20f, defTint, defCore, hdr, scaleMul: 1.0f, rotRad: 0f,
                        fallbackColor: new Color(0.8f, 1.5f, 2.2f));
                    camera.AddShake(1.8f, 0.08f);
                    break;

                case SimulationEventType.Parry:
                    SpawnSheetOrFallback(VfxKind.ParryFlash, VfxSheetId.ParryFlash, 0, 4, pos, actorFacing,
                        0.26f, VfxSpriteLibrary.ParryClashTint, VfxSpriteLibrary.WhiteCore, hdr * 1.1f,
                        scaleMul: 1.0f, rotRad: 0f, fallbackColor: new Color(2.5f, 2.2f, 1.0f));
                    camera.AddShake(5.0f, 0.18f);
                    break;

                case SimulationEventType.Clash:
                    SpawnSheetOrFallback(VfxKind.ClashSpark, VfxSheetId.ParryFlash, 0, 4, pos, 1,
                        0.28f, VfxSpriteLibrary.ParryClashTint, VfxSpriteLibrary.WhiteCore, hdr * 1.15f,
                        scaleMul: 1.15f, rotRad: 0.3f, fallbackColor: new Color(2.5f, 1.9f, 0.8f));
                    camera.AddShake(6.0f, 0.2f);
                    break;

                case SimulationEventType.GuardBreak:
                    SpawnSheetOrFallback(VfxKind.GuardBreakBurst, VfxSheetId.GuardSpark, 0, 4, pos, actorFacing,
                        0.32f, VfxSpriteLibrary.GuardBreakTint, VfxSpriteLibrary.WhiteCore, hdr * 1.1f,
                        scaleMul: 1.35f, rotRad: 0f, fallbackColor: new Color(2.2f, 0.5f, 0.4f));
                    camera.AddShake(7.0f, 0.25f);
                    break;

                case SimulationEventType.SuperFreeze:
                    SpawnSheetOrFallback(VfxKind.QiBurst, VfxSheetId.ParryFlash, 0, 4, pos, actorFacing,
                        0.38f, actorTint, actorCore, hdr * 1.15f, scaleMul: 1.25f, rotRad: 0f,
                        fallbackColor: new Color(1.6f, 2.0f, 2.6f));
                    camera.AddShake(4.0f, 0.22f);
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
            view.SyncState(p.InstanceId, def.Behavior, isTelegraph, p.Facing, p.OwnerIndex, p.Position, def.Hitbox,
                p.AgeFrames, def.StartupFrames, p.LifetimeRemaining, _vfxLib, _isBossMode, _bossPhase, _highQuality, frozen, delta);
        }

        float hdr = _highQuality ? 1.65f : 1.0f;
        foreach (int staleId in _staleProjectileIds)
        {
            if (_activeProjectileViews.Remove(staleId, out var view))
            {
                if (allowShatter && view.Behavior == ProjectileBehavior.Linear)
                {
                    VfxSpriteLibrary.GetOwnerPalette(view.LastOwnerIndex, _isBossMode, _bossPhase, out var tint, out var core);
                    SpawnSheetOrFallback(VfxKind.QiBurstShatter, VfxSheetId.QiBurst, 4, 5,
                        view.LastCenterWorldPos, view.LastFacing, 0.18f, tint, core, hdr,
                        scaleMul: 1.0f, rotRad: 0f, fallbackColor: tint);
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

        TrySpawnAfterimage(in p1, p1View, registry, new Color(0.4f, 0.8f, 1.4f, 0.55f));
        TrySpawnAfterimage(in p2, p2View, registry, new Color(1.4f, 0.45f, 0.45f, 0.55f));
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
        Color fallbackColor)
    {
        var sheet = _vfxLib.GetSheet(sheetId);
        if (sheet?.Texture is not null)
        {
            _vfxPool.Acquire().PlaySprite(kind, sheet, startFrame, endFrame, pos, facing, duration, tint, core, hdr, scaleMul, rotRad);
        }
        else
        {
            _vfxPool.Acquire().Play(kind, pos, facing, duration, fallbackColor);
        }
    }

    private void SpawnNamedVfx(string vfxName, Vector2 pos, sbyte facing, Color actorTint)
    {
        float hdrBoost = _highQuality ? 1.65f : 1.0f;
        switch (vfxName)
        {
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
                    actorTint, VfxSpriteLibrary.WhiteCore, hdrBoost, scaleMul: 0.42f, rotRad: 0f,
                    fallbackColor: new Color(0.6f, 1.7f, 2.4f));
                break;
            case "dash_streak_01":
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
