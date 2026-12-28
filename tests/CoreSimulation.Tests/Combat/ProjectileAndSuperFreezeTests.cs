using CoreSimulation.Combat;
using CoreSimulation.Data;
using CoreSimulation.Data.Models;
using CoreSimulation.Input;
using CoreSimulation.Math;
using CoreSimulation.Simulation;
using Xunit;

namespace CoreSimulation.Tests.Combat;

public class ProjectileAndSuperFreezeTests
{
    private static string RepoRoot => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    private static BattleSimulation CreateSim()
    {
        var reg = new StringIdRegistry();
        var arena = JsonDataLoader.LoadArenaFromFile(Path.Combine(RepoRoot, "Assets", "Stages", "cloud_pavilion_01", "arena.json"), reg).Value!;
        var stats = JsonDataLoader.LoadStatsFromFile(Path.Combine(RepoRoot, "Assets", "Characters", "sword_cultivator_01", "stats.json"), reg).Value!;
        var moves = JsonDataLoader.LoadMovesetFromFile(Path.Combine(RepoRoot, "Assets", "Characters", "sword_cultivator_01", "moveset.json"), reg).Value!;
        var projs = JsonDataLoader.LoadProjectilesFromFile(Path.Combine(RepoRoot, "Assets", "Characters", "sword_cultivator_01", "projectiles.json"), reg).Value!;
        return new BattleSimulation(arena, stats, moves, reg, CombatMode.Pvp, projs);
    }

    private static InputFrame Idle(int t) => new(t, 0, 0, InputButtons.None, InputButtons.None, InputButtons.None);
    private static InputFrame Press(int t, InputButtons b) => new(t, 0, 0, b, b, InputButtons.None);
    private static InputFrame Hold(int t, InputButtons b) => new(t, 0, 0, InputButtons.None, b, InputButtons.None);

    [Fact]
    public void SwordWave_ParryReflects_SwapsOwnerReversesVelocity_AndHitsCaster()
    {
        var sim = CreateSim();
        sim.P1.Position = new FixedVec2(FixedInt.FromInt(-3), FixedInt.Zero);
        sim.P1.Facing = 1;
        sim.P1.Qi = 100;
        sim.P2.Position = new FixedVec2(FixedInt.FromInt(2), FixedInt.Zero);
        sim.P2.Facing = -1;

        int p1StartHp = sim.P1.Hp;
        int p2StartHp = sim.P2.Hp;

        sim.Step(Press(1, InputButtons.Skill1), Idle(1));

        bool reflected = false;
        bool p1HitByReflected = false;

        for (int t = 2; t <= 120; t++)
        {
            // Trigger P2 parry right before sword_wave_01 arrives.
            var p2Input = Idle(t);
            if (!reflected && sim.Projectiles.Items[0].Active && sim.Projectiles.Items[0].Position.X >= FixedInt.FromDouble(-0.2))
                p2Input = sim.P2.State == FighterStateId.ParryWindow ? Hold(t, InputButtons.Guard) : Press(t, InputButtons.Guard);

            sim.Step(Idle(t), p2Input);

            if (!reflected && sim.Projectiles.Items[0].Active && sim.Projectiles.Items[0].OwnerIndex == 1)
            {
                reflected = true;
                Assert.True(sim.Projectiles.Items[0].Velocity.X < FixedInt.Zero);
                Assert.False(sim.Projectiles.Items[0].HasHitP1);
                Assert.False(sim.Projectiles.Items[0].HasHitP2);
                Assert.Equal(0, sim.Projectiles.Items[0].HitCooldownP1);
                Assert.Equal(0, sim.Projectiles.Items[0].HitCooldownP2);
                Assert.Equal(90, sim.Projectiles.Items[0].LifetimeRemaining);
            }

            if (sim.P1.Hp < p1StartHp)
            {
                p1HitByReflected = true;
                break;
            }
        }

        Assert.True(reflected, $"Projectile should have been reflected by P2 parry. P1Hp={sim.P1.Hp}, P2Hp={sim.P2.Hp}, P2State={sim.P2.State}, projActive={sim.Projectiles.Items[0].Active}, projOwner={sim.Projectiles.Items[0].OwnerIndex}, projX={sim.Projectiles.Items[0].Position.X}");
        Assert.True(p1HitByReflected, "Reflected projectile should hit P1.");
        Assert.Equal(p2StartHp, sim.P2.Hp);
    }

    [Fact]
    public void UltCastInAir_FreezesAll_HoldsAltitude_AndSpawnsPillarOnFloorWithTelegraph()
    {
        var sim = CreateSim();
        sim.P1.Position = new FixedVec2(FixedInt.FromInt(-2), FixedInt.FromInt(5));
        sim.P1.IsGrounded = false;
        sim.P1.Facing = 1;
        sim.P1.Qi = 100;
        sim.P2.Position = new FixedVec2(FixedInt.FromInt(1), FixedInt.Zero); // Under first pillar (X = -2 + 3 = 1)
        sim.P2.Facing = -1;

        Assert.True(sim.Registry.TryGetId("skill_1", out var skill1Id));
        sim.P1.Cooldowns.Set(skill1Id, 60);

        // Spawn an existing moving projectile before ult_cast to verify SuperFreeze pauses it.
        Assert.True(sim.Registry.TryGetId("sword_wave_01", out var waveId));
        int nextProjId = 900;
        ProjectileSystem.Spawn(ref sim.Projectiles, ref nextProjId, in sim.P1, sim.Arena, sim.ProjectileCatalog,
            waveId, SpawnAnchor.Caster, FixedInt.FromInt(-3), FixedInt.Zero);
        sim.Projectiles.Items[0].OwnerIndex = 1; // Make sure it doesn't interfere awkwardly; just check X freeze.

        int p2StartHp = sim.P2.Hp;
        int timerBeforeFreeze = 0;
        int cooldownBeforeFreeze = 0;
        FixedInt projXBeforeFreeze = FixedInt.Zero;
        bool sawSuperFreeze = false;
        int superFreezeEntryCount = 0;
        bool sawTelegraphNoDamage = false;
        bool sawActiveDamage = false;
        int pillarSlot = -1;
        int pillarInstanceId = -1;
        int pillarTotalActiveTicks = 0;

        Assert.True(sim.Registry.TryGetId("sword_rain_pillar", out var pillarId));
        Assert.True(sim.ProjectileCatalog.TryGet(pillarId, out var pillarDef));
        int startupFrames = pillarDef!.StartupFrames;

        sim.Step(Press(1, InputButtons.Ultimate), Idle(1));

        for (int t = 2; t <= 120; t++)
        {
            bool wasFrozen = sim.SuperFreezeFrames > 0;
            sim.Step(Idle(t), Idle(t));

            if (!wasFrozen && sim.SuperFreezeFrames > 0)
            {
                sawSuperFreeze = true;
                superFreezeEntryCount++;
                timerBeforeFreeze = sim.RoundTimerFrames;
                cooldownBeforeFreeze = sim.P1.Cooldowns.GetRemaining(skill1Id);
                projXBeforeFreeze = sim.Projectiles.Items[0].Position.X;
            }
            else if (wasFrozen)
            {
                // During SuperFreeze, round timer, cooldown, and existing projectile MUST remain frozen.
                Assert.Equal(timerBeforeFreeze, sim.RoundTimerFrames);
                Assert.Equal(cooldownBeforeFreeze, sim.P1.Cooldowns.GetRemaining(skill1Id));
                Assert.Equal(projXBeforeFreeze, sim.Projectiles.Items[0].Position.X);
            }

            // Locate first spawned sword_rain_pillar.
            if (pillarSlot < 0)
            {
                for (int i = 0; i < ProjectilePool.Capacity; i++)
                {
                    if (sim.Projectiles.Items[i].Active && sim.Registry.GetName(sim.Projectiles.Items[i].ProjectileId) == "sword_rain_pillar")
                    {
                        pillarSlot = i;
                        pillarInstanceId = sim.Projectiles.Items[i].InstanceId;
                        Assert.Equal(FixedInt.Zero, sim.Projectiles.Items[i].Position.Y); // SpawnAnchor.FloorBelowCaster
                        Assert.Equal(FixedInt.FromInt(5), sim.P1.Position.Y); // Gravity overridden in mid-air
                        break;
                    }
                }
            }
            else if (sim.Projectiles.Items[pillarSlot].InstanceId == pillarInstanceId)
            {
                int age = sim.Projectiles.Items[pillarSlot].AgeFrames;
                if (sim.Projectiles.Items[pillarSlot].Active && age < startupFrames)
                {
                    sawTelegraphNoDamage = true;
                    Assert.Equal(p2StartHp, sim.P2.Hp);
                }
                else if (age >= startupFrames)
                {
                    pillarTotalActiveTicks++;
                    if (sim.P2.Hp < p2StartHp)
                        sawActiveDamage = true;
                    if (!sim.Projectiles.Items[pillarSlot].Active)
                        pillarInstanceId = -1; // Stop counting after deactivation tick.
                }
            }
        }

        Assert.True(sawSuperFreeze);
        Assert.Equal(1, superFreezeEntryCount); // Constraint #1: triggers exactly once per move_instance_id.
        Assert.True(sawTelegraphNoDamage);
        Assert.True(sawActiveDamage);
        Assert.Equal(30, pillarTotalActiveTicks); // lifetime_frames = 30 active ticks AFTER startup_frames = 10.
    }

    [Fact]
    public void UltCastAtRightCorner_ClampsPillarsInsideArenaBounds_AndHitsCornerDefender()
    {
        var sim = CreateSim();
        var rightWall = sim.Arena.Bounds.RightX;
        var halfPush = sim.Stats.Pushbox.Width / 2;
        sim.P1.Position = new FixedVec2(rightWall - halfPush - FixedInt.FromInt(2), FixedInt.Zero);
        sim.P1.Facing = 1;
        sim.P1.Qi = 100;
        sim.P2.Position = new FixedVec2(rightWall - halfPush, FixedInt.Zero);
        sim.P2.Facing = -1;

        Assert.True(sim.Registry.TryGetId("sword_rain_pillar", out var pillarId));
        Assert.True(sim.ProjectileCatalog.TryGet(pillarId, out var pillarDef));
        var maxAllowedX = rightWall - pillarDef!.Hitbox.Width / 2;
        var minAllowedX = sim.Arena.Bounds.LeftX + pillarDef.Hitbox.Width / 2;

        int p2StartHp = sim.P2.Hp;
        int pillarsSeen = 0;

        sim.Step(Press(1, InputButtons.Ultimate), Idle(1));
        for (int t = 2; t <= 120; t++)
        {
            sim.Step(Idle(t), Idle(t));
            for (int i = 0; i < ProjectilePool.Capacity; i++)
            {
                ref readonly var p = ref sim.Projectiles.Items[i];
                if (p.Active && p.ProjectileId == pillarId)
                {
                    pillarsSeen++;
                    Assert.True(p.Position.X >= minAllowedX && p.Position.X <= maxAllowedX,
                        $"Pillar X={p.Position.X} escaped bounds [{minAllowedX}, {maxAllowedX}]");
                }
            }
        }

        Assert.True(pillarsSeen > 0);
        Assert.True(sim.P2.Hp < p2StartHp, "Corner pillars should hit defender standing flush against wall.");
    }

    [Fact]
    public void UltCast_SpawnsAtOpponentPosition_AndOpponentCanDashOutToDodge()
    {
        var sim = CreateSim();
        sim.P1.Position = new FixedVec2(FixedInt.FromInt(-10), FixedInt.Zero);
        sim.P1.Facing = 1;
        sim.P1.Qi = 100;
        sim.P2.Position = new FixedVec2(FixedInt.FromInt(8), FixedInt.Zero);
        sim.P2.Facing = -1;

        Assert.True(sim.Registry.TryGetId("sword_rain_pillar", out var pillarId));
        int p2StartHp = sim.P2.Hp;
        bool sawPillarAtTarget = false;
        bool p2Dodged = false;

        sim.Step(Press(1, InputButtons.Ultimate), Idle(1));
        for (int t = 2; t <= 120; t++)
        {
            InputFrame p2Input = Idle(t);
            if (!p2Dodged)
            {
                for (int i = 0; i < ProjectilePool.Capacity; i++)
                {
                    ref readonly var p = ref sim.Projectiles.Items[i];
                    if (p.Active && p.ProjectileId == pillarId)
                    {
                        Assert.Equal(FixedInt.FromInt(8), p.Position.X);
                        Assert.Equal(FixedInt.Zero, p.Position.Y);
                        sawPillarAtTarget = true;
                        // Dash away cleanly during the 18-frame telegraph window.
                        p2Input = new InputFrame(t, -1, 0, InputButtons.Dash, InputButtons.Dash, InputButtons.None);
                        p2Dodged = true;
                        break;
                    }
                }
            }
            sim.Step(Idle(t), p2Input);
        }

        Assert.True(sawPillarAtTarget);
        Assert.Equal(p2StartHp, sim.P2.Hp);
    }

    [Fact]
    public void SwordPillar_DamageDecaysFromCenterToEdge()
    {
        var simCenter = CreateSim();
        var simEdge = CreateSim();
        Assert.True(simCenter.Registry.TryGetId("sword_rain_pillar", out var pillarId));

        int nextId = 1;
        simCenter.P1.Position = new FixedVec2(FixedInt.FromInt(-10), FixedInt.Zero);
        simCenter.P2.Position = new FixedVec2(FixedInt.Zero, FixedInt.Zero);
        ProjectileSystem.Spawn(ref simCenter.Projectiles, ref nextId, in simCenter.P1, simCenter.Arena,
            simCenter.ProjectileCatalog, pillarId, SpawnAnchor.FloorBelowTarget, FixedInt.Zero, FixedInt.Zero,
            simCenter.P2.Position);

        nextId = 1;
        simEdge.P1.Position = new FixedVec2(FixedInt.FromInt(-10), FixedInt.Zero);
        simEdge.P2.Position = new FixedVec2(FixedInt.FromDecimal(1.4m), FixedInt.Zero);
        // Pillar spawns centered at X=0 while target stands near outer horizontal edge (distX = 1.4 <= halfW = 1.5).
        ProjectileSystem.Spawn(ref simEdge.Projectiles, ref nextId, in simEdge.P1, simEdge.Arena,
            simEdge.ProjectileCatalog, pillarId, SpawnAnchor.FloorBelowTarget, FixedInt.Zero, FixedInt.Zero,
            new FixedVec2(FixedInt.Zero, FixedInt.Zero));

        int startHp = simCenter.P2.Hp;
        int centerDmg = 0;
        int edgeDmg = 0;
        for (int t = 1; t <= 40; t++)
        {
            simCenter.Step(Idle(t), Idle(t));
            simEdge.Step(Idle(t), Idle(t));
            if (centerDmg == 0 && simCenter.P2.Hp < startHp) centerDmg = startHp - simCenter.P2.Hp;
            if (edgeDmg == 0 && simEdge.P2.Hp < startHp) edgeDmg = startHp - simEdge.P2.Hp;
            if (centerDmg > 0 && edgeDmg > 0) break;
        }

        Assert.True(centerDmg > 0);
        Assert.True(edgeDmg > 0);
        Assert.True(centerDmg > edgeDmg, $"Expected center dmg ({centerDmg}) > edge dmg ({edgeDmg}).");
    }
}
