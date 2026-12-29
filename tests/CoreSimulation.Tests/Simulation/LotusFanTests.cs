using CoreSimulation.Combat;
using CoreSimulation.Data;
using CoreSimulation.Data.Models;
using CoreSimulation.Input;
using CoreSimulation.Math;
using CoreSimulation.Simulation;
using Xunit;

namespace CoreSimulation.Tests.Simulation;

/// <summary>
/// Verification suite for Character #3 — Lotus Fan (lotus_fan_01) and data-driven moveset extensions:
/// diagonal air projectiles + floor expiry, full (-Vx, -Vy) Parry reflection, skill_1 guard pushback,
/// skill_2 self-recoil wall clamping, Super Armor (armor_hits), per-character AI overrides, and 0-GC determinism.
/// </summary>
public class LotusFanTests
{
    private static string RepoRoot => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    private static (BattleSimulation Sim, StringIdRegistry Reg) LoadCharSim(string charId, CombatMode mode = CombatMode.Pvp)
    {
        var reg = new StringIdRegistry();
        var arena = JsonDataLoader.LoadArenaFromFile(Path.Combine(RepoRoot, "Assets", "Stages", "cloud_pavilion_01", "arena.json"), reg).Value!;
        var stats = JsonDataLoader.LoadStatsFromFile(Path.Combine(RepoRoot, "Assets", "Characters", charId, "stats.json"), reg).Value!;
        var moves = JsonDataLoader.LoadMovesetFromFile(Path.Combine(RepoRoot, "Assets", "Characters", charId, "moveset.json"), reg).Value!;
        var projs = JsonDataLoader.LoadProjectilesFromFile(Path.Combine(RepoRoot, "Assets", "Characters", charId, "projectiles.json"), reg).Value!;
        return (new BattleSimulation(arena, stats, moves, reg, mode, projs), reg);
    }

    [Fact]
    public void LotusFan_DataLoads_WithZonerStatsAndProjectiles()
    {
        var (swordSim, _) = LoadCharSim("sword_cultivator_01");
        var (lotusSim, reg) = LoadCharSim("lotus_fan_01");

        Assert.Equal("lotus_fan_01", lotusSim.Stats.CharacterName);
        Assert.Equal("Lotus Fan", lotusSim.Stats.DisplayName);
        Assert.True(lotusSim.P1.MaxHp < swordSim.P1.MaxHp);
        Assert.True(lotusSim.Stats.Pvp.MoveSpeed > swordSim.Stats.Pvp.MoveSpeed);
        Assert.True(lotusSim.Stats.Pvp.GravityDown < swordSim.Stats.Pvp.GravityDown);

        Assert.True(reg.TryGetId("lotus_petal_01", out var petalId));
        Assert.True(reg.TryGetId("lotus_fan_proj_01", out var fanId));
        Assert.True(reg.TryGetId("lotus_tempest_pillar", out var ultId));
        Assert.True(lotusSim.ProjectileCatalog.TryGet(petalId, out _));
        Assert.True(lotusSim.ProjectileCatalog.TryGet(fanId, out _));
        Assert.True(lotusSim.ProjectileCatalog.TryGet(ultId, out _));
    }

    [Fact]
    public void AirAtk1_DiagonalPetal_ExpiresCleanlyAtFloor()
    {
        var (sim, reg) = LoadCharSim("lotus_fan_01");
        Assert.True(reg.TryGetId("lotus_petal_01", out var petalId));

        // Start Lotus Fan airborne far from opponent so petal flies freely down into the floor.
        sim.P1.Position = new FixedVec2(FixedInt.FromInt(-4), FixedInt.FromDecimal(3.0m));
        sim.P1.IsGrounded = false;
        sim.P1.Facing = 1;
        sim.P2.Position = new FixedVec2(FixedInt.FromInt(9), FixedInt.Zero);
        sim.P2.Facing = -1;

        bool sawDiagonal = false;
        bool everBelowFloor = false;
        bool expiredBeforeLifetime = false;
        var idle = new InputFrame(0, 0, 0, InputButtons.None, InputButtons.None, InputButtons.None);
        var atk = new InputFrame(1, 0, 0, InputButtons.Attack, InputButtons.Attack, InputButtons.None);

        for (int t = 1; t <= 60; t++)
        {
            sim.Step(t == 1 ? atk : idle, idle, emitEvents: true);
            bool active = false;
            for (int i = 0; i < ProjectilePool.Capacity; i++)
            {
                ref readonly var p = ref sim.Projectiles.Items[i];
                if (!p.Active || p.ProjectileId != petalId) continue;
                active = true;
                if (p.Velocity.X > FixedInt.Zero && p.Velocity.Y < FixedInt.Zero)
                    sawDiagonal = true;
                if (p.Position.Y < sim.Arena.Bounds.FloorY - FixedInt.FromDecimal(0.3m))
                    everBelowFloor = true;
            }
            if (sawDiagonal && !active)
            {
                expiredBeforeLifetime = true;
                break;
            }
        }

        Assert.True(sawDiagonal, "Expected diagonal downward velocity (Vx > 0, Vy < 0) from air_atk_1.");
        Assert.False(everBelowFloor, "Diagonal projectile must not tunnel underground.");
        Assert.True(expiredBeforeLifetime, "Diagonal projectile should expire when reaching the floor.");
    }

    [Fact]
    public void AirAtk1_DiagonalPetal_ParryInvertsBothXAndYVelocity()
    {
        var (sim, reg) = LoadCharSim("lotus_fan_01");
        Assert.True(reg.TryGetId("lotus_petal_01", out var petalId));

        sim.P1.Position = new FixedVec2(FixedInt.FromInt(-2), FixedInt.FromDecimal(2.2m));
        sim.P1.IsGrounded = false;
        sim.P1.Facing = 1;
        sim.P2.Position = new FixedVec2(FixedInt.FromDecimal(2.0m), FixedInt.Zero);
        sim.P2.Facing = -1;

        var idle = new InputFrame(0, 0, 0, InputButtons.None, InputButtons.None, InputButtons.None);
        var atk = new InputFrame(1, 0, 0, InputButtons.Attack, InputButtons.Attack, InputButtons.None);
        bool sawInitialDownRight = false;
        bool sawReflectedUpLeft = false;

        for (int t = 1; t <= 45; t++)
        {
            // Trigger fresh parry window as diagonal petal enters P2 hurtbox (around tick 15..22).
            var p2 = (t >= 14 && t <= 20)
                ? new InputFrame(t, 0, 0, t == 14 ? InputButtons.Guard : InputButtons.None, InputButtons.Guard, InputButtons.None)
                : idle;
            sim.Step(t == 1 ? atk : idle, p2, emitEvents: true);
            for (int i = 0; i < ProjectilePool.Capacity; i++)
            {
                ref readonly var p = ref sim.Projectiles.Items[i];
                if (!p.Active || p.ProjectileId != petalId) continue;
                if (p.OwnerIndex == 0 && p.Velocity.X > FixedInt.Zero && p.Velocity.Y < FixedInt.Zero)
                    sawInitialDownRight = true;
                if (p.OwnerIndex == 1 && p.Velocity.X < FixedInt.Zero && p.Velocity.Y > FixedInt.Zero && p.Facing == -1)
                    sawReflectedUpLeft = true;
            }
        }

        Assert.True(sawInitialDownRight, "Petal should start moving down-right.");
        Assert.True(sawReflectedUpLeft, "Parry reflection must invert BOTH Vx and Vy (moving up-left).");
    }

    [Fact]
    public void Skill1_SpinningFan_PushesBackGuardAndReflectsOnParry()
    {
        var (sim, reg) = LoadCharSim("lotus_fan_01");
        Assert.True(reg.TryGetId("lotus_fan_proj_01", out var fanId));

        sim.P1.Position = new FixedVec2(FixedInt.FromInt(-3), FixedInt.Zero);
        sim.P1.Facing = 1;
        sim.P1.Qi = 100;
        sim.P2.Position = new FixedVec2(FixedInt.FromInt(2), FixedInt.Zero);
        sim.P2.Facing = -1;

        var idle = new InputFrame(0, 0, 0, InputButtons.None, InputButtons.None, InputButtons.None);
        var s1 = new InputFrame(1, 0, 0, InputButtons.Skill1, InputButtons.Skill1, InputButtons.None);
        var p2StartX = sim.P2.Position.X;

        // Guard early so fan hits normal Guard (not Parry window).
        for (int t = 1; t <= 40; t++)
        {
            var p2 = new InputFrame(t, 0, 0, t == 1 ? InputButtons.Guard : InputButtons.None, InputButtons.Guard, InputButtons.None);
            sim.Step(t == 1 ? s1 : idle, p2, emitEvents: true);
        }

        Assert.True(sim.P2.Position.X > p2StartX + FixedInt.FromDecimal(0.2m), "Spinning Lotus Fan must push guarding opponent backward.");
        Assert.True(sim.P2.GuardHp < FixedInt.FromInt(sim.P2.MaxGuard), "Guard HP must decrease on blocked fan.");

        // Now test Parry reflection on a fresh simulation.
        var (pSim, _) = LoadCharSim("lotus_fan_01");
        pSim.P1.Position = new FixedVec2(FixedInt.FromInt(-3), FixedInt.Zero);
        pSim.P1.Facing = 1;
        pSim.P1.Qi = 100;
        pSim.P2.Position = new FixedVec2(FixedInt.FromInt(3), FixedInt.Zero);
        pSim.P2.Facing = -1;
        bool reflected = false;
        for (int t = 1; t <= 50; t++)
        {
            var p2 = (t >= 22 && t <= 27)
                ? new InputFrame(t, 0, 0, t == 22 ? InputButtons.Guard : InputButtons.None, InputButtons.Guard, InputButtons.None)
                : idle;
            pSim.Step(t == 1 ? s1 : idle, p2, emitEvents: true);
            for (int i = 0; i < ProjectilePool.Capacity; i++)
            {
                ref readonly var p = ref pSim.Projectiles.Items[i];
                if (p.Active && p.ProjectileId == fanId && p.OwnerIndex == 1)
                    reflected = true;
            }
        }
        Assert.True(reflected, "Spinning Lotus Fan must reflect on Parry.");
    }

    [Fact]
    public void Skill2_GaleRetreat_RecoilsBackward_AndClampsAtWall()
    {
        var (sim, _) = LoadCharSim("lotus_fan_01");
        sim.P1.Position = new FixedVec2(sim.Arena.Bounds.LeftX + FixedInt.FromDecimal(1.2m), FixedInt.Zero);
        sim.P1.Facing = 1;
        sim.P1.Qi = 100;
        sim.P2.Position = new FixedVec2(sim.Arena.Bounds.LeftX + FixedInt.FromDecimal(3.0m), FixedInt.Zero);
        sim.P2.Facing = -1;

        var startX = sim.P1.Position.X;
        var idle = new InputFrame(0, 0, 0, InputButtons.None, InputButtons.None, InputButtons.None);
        var s2 = new InputFrame(1, 0, 0, InputButtons.Skill2, InputButtons.Skill2, InputButtons.None);

        for (int t = 1; t <= 60; t++)
            sim.Step(t == 1 ? s2 : idle, idle, emitEvents: true);

        Assert.True(sim.P1.Position.X <= startX, "Skill 2 must recoil caster backward.");
        Assert.True(sim.P1.Position.X >= sim.Arena.Bounds.LeftX + sim.Stats.Pushbox.Width / 2 - FixedInt.FromRaw(5),
            "Recoil must clamp cleanly at arena left wall.");
        Assert.Equal(FighterStateId.Idle, sim.P1.State);
    }

    [Fact]
    public void SuperArmor_AbsorbsHitWithoutHitstunInsideActiveWindow()
    {
        var reg = new StringIdRegistry();
        var arena = JsonDataLoader.LoadArenaFromFile(Path.Combine(RepoRoot, "Assets", "Stages", "cloud_pavilion_01", "arena.json"), reg).Value!;
        var stats = JsonDataLoader.LoadStatsFromFile(Path.Combine(RepoRoot, "Assets", "Characters", "lotus_fan_01", "stats.json"), reg).Value!;
        var projCat = ProjectileCatalogData.Empty;
        ushort armorMoveId = reg.Register("armor_test");
        var armorMove = new MoveData
        {
            MoveId = armorMoveId,
            MoveName = "armor_test",
            AnimStateId = armorMoveId,
            TriggerInput = InputButtons.Attack,
            UsableIn = UsableInFlags.Ground,
            TotalFrames = 20,
            ArmorHits = 1,
            ArmorStartFrame = 1,
            ArmorEndFrame = 15,
            CancelRules = new CancelRulesData(),
            Pve = new MoveCombatStats { Damage = 10 },
            Pvp = new MoveCombatStats { Damage = 10 },
            TimelineEvents = []
        };
        var moveset = new MovesetData([armorMove]);

        var attacker = new FighterState { PlayerIndex = 0, Hp = 900, MaxHp = 900, MaxQi = 100, IsGrounded = true };
        var defender = new FighterState
        {
            PlayerIndex = 1, Hp = 900, MaxHp = 900, MaxQi = 100, IsGrounded = true,
            State = FighterStateId.Move, CurrentMoveId = armorMoveId, StateFrame = 5, ArmorHitsRemaining = 1
        };
        var events = default(CoreSimulation.Events.SimulationEventBuffer);
        var modeStats = stats.GetStats(CombatMode.Pvp);

        var outcome = DamageAndReactionHelper.ApplyHit(
            ref attacker, ref defender, in modeStats, in modeStats, 1,
            baseDamage: 50, qiGain: 10, hitstunFrames: 12, blockstunFrames: 6, hitstopFrames: 4,
            chipDamage: 0, guardDamage: 10, knockback: new FixedVec2(FixedInt.FromInt(4), FixedInt.Zero),
            launch: false, isUnblockable: false, isParryable: true, ref events, emitEvents: true, currentTick: 1,
            defenderMoveset: moveset);

        Assert.Equal(HitOutcome.Hit, outcome);
        Assert.Equal(850, defender.Hp);
        Assert.Equal(0, defender.ArmorHitsRemaining);
        Assert.Equal(FighterStateId.Move, defender.State);
        Assert.Equal(armorMoveId, defender.CurrentMoveId);
    }

    [Fact]
    public void AiProfiles_ResolveLotusZonerAndSpearMidrangeOverrides()
    {
        var reg = new StringIdRegistry();
        var aiRes = AiAndBossJsonLoader.LoadAiProfilesFromFile(Path.Combine(RepoRoot, "Assets", "Data", "ai_profiles.json"), reg);
        Assert.True(aiRes.Success && aiRes.Value is not null);
        Assert.True(reg.TryGetId("normal", out var normalId));

        Assert.True(aiRes.Value!.TryResolveForCharacter(normalId, "lotus_fan_01", out var lotusProf));
        Assert.Equal(AiStyle.LotusZoner, lotusProf!.Style);
        Assert.True(aiRes.Value.TryResolveForCharacter(normalId, "thunder_spear_01", out var spearProf));
        Assert.Equal(AiStyle.SpearMidrange, spearProf!.Style);
        Assert.True(aiRes.Value.TryResolveForCharacter(normalId, "sword_cultivator_01", out var defaultProf));
        Assert.Equal(AiStyle.Default, defaultProf!.Style);
    }

    [Fact]
    public void LotusFan_DeterminismAndZeroAllocation_In60HzLoop()
    {
        var (simA, _) = LoadCharSim("lotus_fan_01");
        var (simB, _) = LoadCharSim("lotus_fan_01");
        var reg = new StringIdRegistry();
        var aiCatalog = AiAndBossJsonLoader.LoadAiProfilesFromFile(
            Path.Combine(RepoRoot, "Assets", "Data", "ai_profiles.json"), reg).Value!;
        reg.TryGetId("normal", out var normalId);

        simA.ConfigureMatch(BattleMode.PvPLocal, aiCatalog, null, p1AiProfileId: 0, p2AiProfileId: normalId);
        simB.ConfigureMatch(BattleMode.PvPLocal, aiCatalog, null, p1AiProfileId: 0, p2AiProfileId: normalId);

        var idle = new InputFrame(0, 0, 0, InputButtons.None, InputButtons.None, InputButtons.None);
        // Warmup
        for (int t = 1; t <= 120; t++)
        {
            var inp = (t % 30 == 1)
                ? new InputFrame(t, 1, 0, InputButtons.Skill1, InputButtons.Skill1, InputButtons.None)
                : idle;
            simA.StepWithAi(inp, idle, emitEvents: true);
            simB.StepWithAi(inp, idle, emitEvents: true);
        }

        Assert.Equal(simA.ComputeStateHash(), simB.ComputeStateHash());

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int t = 121; t <= 240; t++)
            simA.StepWithAi(idle, idle, emitEvents: true);
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0L, allocated);
    }
}
