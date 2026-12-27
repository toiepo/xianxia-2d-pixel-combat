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
/// Consumes one-shot events from SimulationEventBuffer for VFX/flash/damage numbers/shake,
/// and syncs ProjectileVisualNode pool directly to GameStateSnapshot.Projectiles by InstanceId.
/// </summary>
public partial class FXManager : Node2D
{
    public const float PixelsPerUnit = 16f;

    private NodeObjectPool<VfxEffectNode> _vfxPool = null!;
    private NodeObjectPool<AfterimageNode> _afterimagePool = null!;
    private NodeObjectPool<DamageNumberNode> _damagePool = null!;
    private NodeObjectPool<ProjectileVisualNode> _projectilePool = null!;

    private readonly Dictionary<int, ProjectileVisualNode> _activeProjectileViews = new();
    private readonly List<int> _staleProjectileIds = new();
    private int _afterimageTickCounter;

    public override void _Ready()
    {
        ZIndex = 5;
        TextureFilter = TextureFilterEnum.Nearest;
        _vfxPool = new NodeObjectPool<VfxEffectNode>(this, 24, zIndex: 6);
        _afterimagePool = new NodeObjectPool<AfterimageNode>(this, 16, zIndex: -1);
        _damagePool = new NodeObjectPool<DamageNumberNode>(this, 12, zIndex: 10);
        _projectilePool = new NodeObjectPool<ProjectileVisualNode>(this, 32, zIndex: 4);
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
        for (int i = 0; i < events.Count; i++)
        {
            ref readonly var ev = ref events.Items[i];
            var pos = new Vector2(ev.X.ToFloat() * PixelsPerUnit, -ev.Y.ToFloat() * PixelsPerUnit);
            sbyte actorFacing = ev.ActorIndex == 0 ? (p1View.Sprite.FlipH ? (sbyte)-1 : (sbyte)1)
                : (p2View.Sprite.FlipH ? (sbyte)-1 : (sbyte)1);

            switch (ev.Type)
            {
                case SimulationEventType.Vfx:
                    SpawnNamedVfx(registry.GetName(ev.AssetId), pos, actorFacing);
                    break;

                case SimulationEventType.Hit:
                    _vfxPool.Acquire().Play(VfxKind.HitSpark, pos, actorFacing, 0.22f, new Color(2.2f, 1.5f, 0.6f));
                    _damagePool.Acquire().Play(pos + new Vector2(0f, -14f), ev.Value,
                        ev.TargetIndex == 0 ? new Color(2.0f, 0.6f, 0.5f) : new Color(2.2f, 2.0f, 0.7f));
                    if (ev.TargetIndex == 0) p1View.TriggerHitFlash();
                    else if (ev.TargetIndex == 1) p2View.TriggerHitFlash();
                    camera.AddShake(ev.DurationFrames >= 5 ? 4.5f : 2.5f, 0.14f);
                    break;

                case SimulationEventType.Block:
                    _vfxPool.Acquire().Play(VfxKind.BlockRipple, pos, actorFacing, 0.2f, new Color(0.8f, 1.5f, 2.2f));
                    camera.AddShake(1.8f, 0.08f);
                    break;

                case SimulationEventType.Parry:
                    _vfxPool.Acquire().Play(VfxKind.ParryFlash, pos, actorFacing, 0.28f, new Color(2.5f, 2.2f, 1.0f));
                    camera.AddShake(5.0f, 0.18f);
                    break;

                case SimulationEventType.Clash:
                    _vfxPool.Acquire().Play(VfxKind.ClashSpark, pos, 1, 0.3f, new Color(2.5f, 1.9f, 0.8f));
                    camera.AddShake(6.0f, 0.2f);
                    break;

                case SimulationEventType.GuardBreak:
                    _vfxPool.Acquire().Play(VfxKind.GuardBreakBurst, pos, actorFacing, 0.35f, new Color(2.2f, 0.5f, 0.4f));
                    camera.AddShake(7.0f, 0.25f);
                    break;

                case SimulationEventType.SuperFreeze:
                    _vfxPool.Acquire().Play(VfxKind.QiBurst, pos, actorFacing, 0.4f, new Color(1.6f, 2.0f, 2.6f));
                    camera.AddShake(4.0f, 0.22f);
                    break;
            }
        }
    }

    public void SyncProjectiles(ref ProjectilePool pool, ProjectileCatalogData catalog, float delta)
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
            view.SyncState(p.InstanceId, def.Behavior, isTelegraph, p.Facing, p.Position, def.Hitbox, delta);
        }

        foreach (int staleId in _staleProjectileIds)
        {
            if (_activeProjectileViews.Remove(staleId, out var view))
            {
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
        _afterimageTickCounter++;
        int interval = quality.IsHighQuality ? 2 : 5;
        if (_afterimageTickCounter % interval != 0) return;

        TrySpawnAfterimage(in p1, p1View, registry, new Color(0.4f, 0.8f, 1.4f, 0.55f));
        TrySpawnAfterimage(in p2, p2View, registry, new Color(1.4f, 0.45f, 0.45f, 0.55f));
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        foreach (var v in _vfxPool.All)
            if (v.IsActive && !v.Tick(dt)) _vfxPool.Release(v);
        foreach (var a in _afterimagePool.All)
            if (a.IsActive && !a.Tick(dt)) _afterimagePool.Release(a);
        foreach (var d in _damagePool.All)
            if (d.IsActive && !d.Tick(dt)) _damagePool.Release(d);
    }

    private void SpawnNamedVfx(string vfxName, Vector2 pos, sbyte facing)
    {
        switch (vfxName)
        {
            case "slash_arc_01":
                _vfxPool.Acquire().Play(VfxKind.SlashHorizontal, pos, facing, 0.15f, new Color(0.65f, 1.75f, 2.35f));
                break;
            case "slash_arc_02":
                _vfxPool.Acquire().Play(VfxKind.SlashHorizontal, pos, facing, 0.17f, new Color(0.95f, 2.05f, 2.55f));
                break;
            case "slash_vertical_down_03":
            case "slash_arc_03":
                _vfxPool.Acquire().Play(VfxKind.SlashVerticalDown, pos, facing, 0.28f, new Color(1.95f, 1.85f, 0.85f));
                break;
            case "slash_air_01":
                _vfxPool.Acquire().Play(VfxKind.SlashDiagonalAir, pos, facing, 0.16f, new Color(0.75f, 1.9f, 2.5f));
                break;
            case "qi_burst_01":
                _vfxPool.Acquire().Play(VfxKind.QiBurst, pos, facing, 0.28f, new Color(0.6f, 1.7f, 2.4f));
                break;
            case "dash_streak_01":
                _vfxPool.Acquire().Play(VfxKind.DashStreak, pos, facing, 0.24f, new Color(0.9f, 1.6f, 2.4f));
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
