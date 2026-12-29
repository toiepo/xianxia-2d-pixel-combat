using CoreSimulation.Data.Models;
using CoreSimulation.Events;
using CoreSimulation.Math;

namespace CoreSimulation.Combat;

/// <summary>
/// Manages spawning, telegraph/active lifetime, hit cooldowns, projectile-vs-projectile clash,
/// and parry reflection (swaps owner, reverses vx/facing, resets lifetime &amp; hit tracking).
/// Lifetime convention: AgeFrames &lt; startup_frames is telegraph; LifetimeRemaining counts active ticks
/// AFTER startup completes and expires at &lt;= 0.
/// </summary>
public static class ProjectileSystem
{
    public static bool Spawn(
        ref ProjectilePool pool,
        ref int nextInstanceId,
        in FighterState caster,
        in ArenaData arena,
        ProjectileCatalogData catalog,
        ushort projectileId,
        SpawnAnchor anchor,
        FixedInt offsetX,
        FixedInt offsetY,
        FixedVec2 targetPosition = default,
        FixedInt dirX = default,
        FixedInt dirY = default)
    {
        if (!catalog.TryGet(projectileId, out var def) || def is null)
            return false;

        int slot = pool.AllocateSlot();
        if (slot < 0)
            return false;

        var worldX = anchor == SpawnAnchor.FloorBelowTarget
            ? targetPosition.X + offsetX * caster.Facing
            : caster.Position.X + offsetX * caster.Facing;
        var worldY = anchor is SpawnAnchor.FloorBelowCaster or SpawnAnchor.FloorBelowTarget
            ? arena.Bounds.FloorY + offsetY
            : caster.Position.Y + offsetY;

        if (def.Behavior == ProjectileBehavior.StationaryAoe)
        {
            var halfW = def.Hitbox.Width / 2;
            var minX = arena.Bounds.LeftX + halfW;
            var maxX = arena.Bounds.RightX - halfW;
            worldX = minX <= maxX ? FixedInt.Clamp(worldX, minX, maxX) : (arena.Bounds.LeftX + arena.Bounds.RightX) / 2;
        }

        FixedVec2 velocity = new(def.Speed.X * caster.Facing, def.Speed.Y);
        if (def.Behavior == ProjectileBehavior.Linear && (dirX != FixedInt.Zero || dirY != FixedInt.Zero))
        {
            // Pure integer sqrt for 100% cross-platform deterministic diagonal velocity scaling.
            long sMag = IntSqrt((long)def.Speed.X.Raw * def.Speed.X.Raw + (long)def.Speed.Y.Raw * def.Speed.Y.Raw);
            long dMag = IntSqrt((long)dirX.Raw * dirX.Raw + (long)dirY.Raw * dirY.Raw);
            if (sMag > 0 && dMag > 0)
            {
                int vxRaw = (int)((dirX.Raw * sMag) / dMag) * caster.Facing;
                int vyRaw = (int)((dirY.Raw * sMag) / dMag);
                velocity = new FixedVec2(FixedInt.FromRaw(vxRaw), FixedInt.FromRaw(vyRaw));
            }
        }

        pool.Items[slot] = new ProjectileState
        {
            Active = true,
            InstanceId = nextInstanceId++,
            ProjectileId = projectileId,
            OwnerIndex = caster.PlayerIndex,
            Facing = caster.Facing,
            Position = new FixedVec2(worldX, worldY),
            Velocity = velocity,
            AgeFrames = 0,
            LifetimeRemaining = def.LifetimeFrames,
            PierceRemaining = def.PierceCount,
            HasHitP1 = false,
            HasHitP2 = false,
            HitCooldownP1 = 0,
            HitCooldownP2 = 0
        };
        return true;
    }

    public static void StepAll(
        ref ProjectilePool pool,
        ref FighterState p1,
        ref FighterState p2,
        ArenaData arena,
        CharacterStatsData statsData,
        ProjectileCatalogData catalog,
        CombatMode mode,
        ref SimulationEventBuffer events,
        bool emitEvents,
        int currentTick,
        FixedInt p2DamageMultiplier = default)
    {
        var baseStats = statsData.GetStats(mode);
        var p2AttackerStats = p2DamageMultiplier.Raw > 0
            ? baseStats with { DamageMultiplier = baseStats.DamageMultiplier * p2DamageMultiplier }
            : baseStats;

        // 1. Advance age, hit cooldowns, motion, and active lifetime.
        for (int i = 0; i < ProjectilePool.Capacity; i++)
        {
            ref var proj = ref pool.Items[i];
            if (!proj.Active) continue;

            if (!catalog.TryGet(proj.ProjectileId, out var def) || def is null)
            {
                proj.Active = false;
                continue;
            }

            proj.AgeFrames++;
            if (proj.HitCooldownP1 > 0 && p1.HitstopFrames <= 0) proj.HitCooldownP1--;
            if (proj.HitCooldownP2 > 0 && p2.HitstopFrames <= 0) proj.HitCooldownP2--;

            if (def.Behavior == ProjectileBehavior.Linear)
            {
                if (def.Gravity != FixedInt.Zero)
                    proj.Velocity = new FixedVec2(proj.Velocity.X, proj.Velocity.Y - def.Gravity.PerTick());
                proj.Position = new FixedVec2(
                    proj.Position.X + proj.Velocity.X.PerTick(),
                    proj.Position.Y + proj.Velocity.Y.PerTick());

                if (def.DestroyOnWall && (proj.Position.X < arena.Bounds.LeftX || proj.Position.X > arena.Bounds.RightX))
                {
                    proj.Active = false;
                    continue;
                }
                if (proj.Velocity.Y < FixedInt.Zero && proj.Position.Y <= arena.Bounds.FloorY)
                {
                    proj.Active = false;
                    continue;
                }
            }

            if (proj.AgeFrames < def.StartupFrames)
                continue;
            if (proj.LifetimeRemaining <= 0)
            {
                proj.Active = false;
                continue;
            }
        }

        // 2. Projectile-vs-projectile clash (only active phase, opposing owners).
        ResolveProjectileClashes(ref pool, catalog);

        // 3. Projectile-vs-fighter hits and parry reflection.
        for (int i = 0; i < ProjectilePool.Capacity; i++)
        {
            ref var proj = ref pool.Items[i];
            if (!proj.Active) continue;
            if (!catalog.TryGet(proj.ProjectileId, out var def) || def is null) continue;
            if (proj.AgeFrames < def.StartupFrames) continue;

            ref var owner = ref (proj.OwnerIndex == 0 ? ref p1 : ref p2);
            ref var target = ref (proj.OwnerIndex == 0 ? ref p2 : ref p1);

            bool targetIsP1 = target.PlayerIndex == 0;
            bool alreadyHit = targetIsP1 ? proj.HasHitP1 : proj.HasHitP2;
            int cooldown = targetIsP1 ? proj.HitCooldownP1 : proj.HitCooldownP2;
            bool reflected = false;

            if (!alreadyHit && cooldown <= 0)
            {
                var projBox = FixedRect.FromBoxDef(proj.Position, proj.Facing, def.Hitbox);
                var hurtBox = FixedRect.FromBoxDef(target.Position, target.Facing, statsData.DefaultHurtbox);
                if (projBox.Overlaps(hurtBox))
                {
                    var pStats = def.GetStats(mode);
                    var atkStats = proj.OwnerIndex == 1 ? p2AttackerStats : baseStats;
                    int effectiveDamage = ComputeFalloffDamage(pStats.Damage, def, in proj, in target);
                    var outcome = DamageAndReactionHelper.ApplyHit(
                        ref owner,
                        ref target,
                        atkStats,
                        baseStats,
                        proj.Facing,
                        effectiveDamage,
                        qiGain: 0,
                        pStats.HitstunFrames,
                        pStats.BlockstunFrames,
                        pStats.HitstopFrames,
                        pStats.ChipDamage,
                        pStats.GuardDamage,
                        def.Knockback,
                        launch: def.Knockback.Y > FixedInt.Zero && def.Behavior == ProjectileBehavior.StationaryAoe,
                        def.IsUnblockable,
                        def.IsParryable,
                        ref events,
                        emitEvents,
                        currentTick,
                        def.SfxId);

                    if (outcome == HitOutcome.Parried && def.ParryReflects)
                    {
                        proj.OwnerIndex = target.PlayerIndex;
                        proj.Facing = (sbyte)-proj.Facing;
                        proj.Velocity = new FixedVec2(-proj.Velocity.X, -proj.Velocity.Y);
                        proj.LifetimeRemaining = def.LifetimeFrames;
                        proj.HasHitP1 = false;
                        proj.HasHitP2 = false;
                        proj.HitCooldownP1 = 0;
                        proj.HitCooldownP2 = 0;
                        reflected = true;
                    }
                    else if (outcome != HitOutcome.Ignored)
                    {
                        if (def.HitIntervalFrames == 0)
                        {
                            if (targetIsP1) proj.HasHitP1 = true;
                            else proj.HasHitP2 = true;
                        }
                        else
                        {
                            if (targetIsP1) proj.HitCooldownP1 = def.HitIntervalFrames;
                            else proj.HitCooldownP2 = def.HitIntervalFrames;
                        }

                        if (proj.PierceRemaining <= 0)
                        {
                            proj.Active = false;
                            continue;
                        }
                        proj.PierceRemaining--;
                    }
                }
            }

            if (!reflected && proj.Active)
            {
                proj.LifetimeRemaining--;
                if (proj.LifetimeRemaining <= 0)
                    proj.Active = false;
            }
        }
    }

    private static void ResolveProjectileClashes(ref ProjectilePool pool, ProjectileCatalogData catalog)
    {
        for (int i = 0; i < ProjectilePool.Capacity; i++)
        {
            ref var a = ref pool.Items[i];
            if (!a.Active || !catalog.TryGet(a.ProjectileId, out var defA) || defA is null) continue;
            if (a.AgeFrames < defA.StartupFrames) continue;
            var boxA = FixedRect.FromBoxDef(a.Position, a.Facing, defA.Hitbox);

            for (int j = i + 1; j < ProjectilePool.Capacity; j++)
            {
                ref var b = ref pool.Items[j];
                if (!b.Active || a.OwnerIndex == b.OwnerIndex) continue;
                if (!catalog.TryGet(b.ProjectileId, out var defB) || defB is null) continue;
                if (b.AgeFrames < defB.StartupFrames) continue;
                var boxB = FixedRect.FromBoxDef(b.Position, b.Facing, defB.Hitbox);
                if (!boxA.Overlaps(boxB)) continue;

                if (defA.ClashPriority == defB.ClashPriority)
                {
                    a.Active = false;
                    b.Active = false;
                    break;
                }
                if (defA.ClashPriority > defB.ClashPriority)
                    b.Active = false;
                else
                {
                    a.Active = false;
                    break;
                }
            }
        }
    }

    private static int ComputeFalloffDamage(int baseDamage, ProjectileDef def, in ProjectileState proj, in FighterState target)
    {
        if (baseDamage <= 0 || def.EdgeDamageMinRatio >= FixedInt.One || def.Hitbox.Width.Raw <= 0)
            return baseDamage;

        var centerX = proj.Position.X + def.Hitbox.OffsetX * proj.Facing;
        var distX = FixedInt.Abs(target.Position.X - centerX);
        var halfW = def.Hitbox.Width / 2;
        if (halfW.Raw <= 0 || distX.Raw <= 0)
            return baseDamage;

        var t = FixedInt.Clamp(distX / halfW, FixedInt.Zero, FixedInt.One);
        var ratio = FixedInt.One - (FixedInt.One - def.EdgeDamageMinRatio) * t;
        long scaled = ((long)baseDamage * ratio.Raw) / FixedInt.Scale;
        return System.Math.Max(1, (int)scaled);
    }

    private static long IntSqrt(long n)
    {
        if (n <= 0) return 0;
        long x = n;
        long y = (x + 1) >> 1;
        while (y < x)
        {
            x = y;
            y = (x + n / x) >> 1;
        }
        return x;
    }
}
