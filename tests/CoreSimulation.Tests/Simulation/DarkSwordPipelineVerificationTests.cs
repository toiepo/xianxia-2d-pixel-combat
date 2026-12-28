using CoreSimulation.Combat;
using CoreSimulation.Data;
using CoreSimulation.Data.Models;
using CoreSimulation.Input;
using CoreSimulation.Math;
using CoreSimulation.Simulation;
using Xunit;

namespace CoreSimulation.Tests.Simulation;

/// <summary>
/// Sprint 4 Pipeline Verification: proves dark_sword_01 (Character #1.5) runs cleanly
/// purely via JSON configuration with ZERO CoreSimulation code modifications.
/// </summary>
public class DarkSwordPipelineVerificationTests
{
    private static string RepoRoot => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    private static BattleSimulation CreateDarkSwordSim(CombatMode mode = CombatMode.Pvp)
    {
        var reg = new StringIdRegistry();
        var arena = JsonDataLoader.LoadArenaFromFile(Path.Combine(RepoRoot, "Assets", "Stages", "cloud_pavilion_01", "arena.json"), reg).Value!;
        var stats = JsonDataLoader.LoadStatsFromFile(Path.Combine(RepoRoot, "Assets", "Characters", "dark_sword_01", "stats.json"), reg).Value!;
        var moves = JsonDataLoader.LoadMovesetFromFile(Path.Combine(RepoRoot, "Assets", "Characters", "dark_sword_01", "moveset.json"), reg).Value!;
        var projs = JsonDataLoader.LoadProjectilesFromFile(Path.Combine(RepoRoot, "Assets", "Characters", "dark_sword_01", "projectiles.json"), reg).Value!;
        return new BattleSimulation(arena, stats, moves, reg, mode, projs);
    }

    [Fact]
    public void DarkSword01_LoadsCleanly_WithoutCoreSimulationChanges()
    {
        var sim = CreateDarkSwordSim(CombatMode.Pvp);
        Assert.Equal("dark_sword_01", sim.Stats.CharacterName);
        Assert.Equal(900, sim.P1.MaxHp);
        Assert.Equal(7, sim.Moveset.Moves.Length);
        Assert.True(sim.Registry.TryGetId("dark_crescent_01", out _));
        Assert.True(sim.Registry.TryGetId("dark_pillar_01", out _));
    }

    [Fact]
    public void DarkSword01_Skill2_MultiHitMelee_LandsThreeDistinctHitsWithOverride()
    {
        var sim = CreateDarkSwordSim(CombatMode.Pvp);
        sim.P1.Position = new FixedVec2(FixedInt.FromDecimal(-1.0m), FixedInt.Zero);
        sim.P1.Facing = 1;
        sim.P1.Qi = 100;
        sim.P2.Position = new FixedVec2(FixedInt.FromDecimal(0.8m), FixedInt.Zero);
        sim.P2.Facing = -1;

        var skill2 = new InputFrame(1, 0, 0, InputButtons.Skill2, InputButtons.Skill2, InputButtons.None);
        var idle = new InputFrame(0, 0, 0, InputButtons.None, InputButtons.None, InputButtons.None);
        int maxCombo = 0;

        for (int t = 1; t <= 40; t++)
        {
            sim.Step(t == 1 ? skill2 : idle, idle, emitEvents: true);
            if (sim.P2.ComboCount > maxCombo) maxCombo = sim.P2.ComboCount;
        }

        // Exact 3 overridden hits (35*1.08=37, 40*0.9*1.08=38, 55*0.8*1.08=47) -> total 122 dmg!
        Assert.Equal(3, maxCombo);
        Assert.Equal(900 - 122, sim.P2.Hp);
    }

    [Fact]
    public void DarkSword01_Skill1_SpawnsSingleFastProjectile()
    {
        var sim = CreateDarkSwordSim(CombatMode.Pvp);
        sim.P1.Position = new FixedVec2(FixedInt.FromInt(-7), FixedInt.Zero);
        sim.P1.Facing = 1;
        sim.P1.Qi = 100;
        sim.P2.Position = new FixedVec2(FixedInt.FromInt(8), FixedInt.Zero);
        sim.P2.Facing = -1;

        var skill1 = new InputFrame(1, 0, 0, InputButtons.Skill1, InputButtons.Skill1, InputButtons.None);
        var idle = new InputFrame(0, 0, 0, InputButtons.None, InputButtons.None, InputButtons.None);
        int activeAtFrame10 = 0;
        int activeAtFrame17 = 0;

        for (int t = 1; t <= 20; t++)
        {
            sim.Step(t == 1 ? skill1 : idle, idle, emitEvents: true);
            int count = 0;
            for (int i = 0; i < ProjectilePool.Capacity; i++)
                if (sim.Projectiles.Items[i].Active) count++;
            if (t == 10) activeAtFrame10 = count;
            if (t == 17) activeAtFrame17 = count;
        }

        Assert.Equal(1, activeAtFrame10);
        Assert.Equal(1, activeAtFrame17);
    }

    [Fact]
    public void DarkSword01_DeterminismAndZeroAlloc_600Ticks()
    {
        var simA = CreateDarkSwordSim(CombatMode.Pvp);
        var simB = CreateDarkSwordSim(CombatMode.Pvp);
        var idle = new InputFrame(0, 0, 0, InputButtons.None, InputButtons.None, InputButtons.None);

        for (int t = 1; t <= 60; t++)
        {
            var p1 = t == 10 ? new InputFrame(t, 0, 0, InputButtons.Skill1, InputButtons.Skill1, InputButtons.None) : idle;
            simA.Step(in p1, in idle, emitEvents: true);
            simB.Step(in p1, in idle, emitEvents: true);
        }

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int t = 61; t <= 660; t++)
        {
            var p1 = (t % 90 == 0) ? new InputFrame(t, 1, 0, InputButtons.Attack, InputButtons.Attack, InputButtons.None) : idle;
            simA.Step(in p1, in idle, emitEvents: true);
            simB.Step(in p1, in idle, emitEvents: true);
        }
        long after = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0, after - before);
        Assert.Equal(simA.ComputeStateHash(), simB.ComputeStateHash());
    }

    [Fact]
    public void DistinctCharacters_P1SwordCultivator_Vs_P2DarkSword_DeterministicAndZeroAlloc()
    {
        BattleSimulation CreateCrossMatch()
        {
            var reg = new StringIdRegistry();
            var arena = JsonDataLoader.LoadArenaFromFile(Path.Combine(RepoRoot, "Assets", "Stages", "cloud_pavilion_01", "arena.json"), reg).Value!;
            var s1 = JsonDataLoader.LoadStatsFromFile(Path.Combine(RepoRoot, "Assets", "Characters", "sword_cultivator_01", "stats.json"), reg).Value!;
            var m1 = JsonDataLoader.LoadMovesetFromFile(Path.Combine(RepoRoot, "Assets", "Characters", "sword_cultivator_01", "moveset.json"), reg).Value!;
            var pr1 = JsonDataLoader.LoadProjectilesFromFile(Path.Combine(RepoRoot, "Assets", "Characters", "sword_cultivator_01", "projectiles.json"), reg).Value!;
            var s2 = JsonDataLoader.LoadStatsFromFile(Path.Combine(RepoRoot, "Assets", "Characters", "dark_sword_01", "stats.json"), reg).Value!;
            var m2 = JsonDataLoader.LoadMovesetFromFile(Path.Combine(RepoRoot, "Assets", "Characters", "dark_sword_01", "moveset.json"), reg).Value!;
            var pr2 = JsonDataLoader.LoadProjectilesFromFile(Path.Combine(RepoRoot, "Assets", "Characters", "dark_sword_01", "projectiles.json"), reg).Value!;
            return new BattleSimulation(arena, s1, m1, reg, CombatMode.Pvp, ProjectileCatalogData.Merge(pr1, pr2), p2Stats: s2, p2Moveset: m2);
        }

        var a = CreateCrossMatch();
        var b = CreateCrossMatch();
        Assert.Equal("sword_cultivator_01", a.Stats.CharacterName);
        Assert.Equal("dark_sword_01", a.P2Stats.CharacterName);

        var idle = new InputFrame(0, 0, 0, InputButtons.None, InputButtons.None, InputButtons.None);
        a.Step(in idle, in idle, emitEvents: true);
        b.Step(in idle, in idle, emitEvents: true);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int t = 2; t <= 300; t++)
        {
            var p1 = t == 10 ? new InputFrame(t, 0, 0, InputButtons.Skill1, InputButtons.Skill1, InputButtons.None) : idle;
            var p2 = t == 15 ? new InputFrame(t, 0, 0, InputButtons.Skill1, InputButtons.Skill1, InputButtons.None) : idle;
            a.Step(in p1, in p2, emitEvents: true);
            b.Step(in p1, in p2, emitEvents: true);
        }
        long after = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0, after - before);
        Assert.Equal(a.ComputeStateHash(), b.ComputeStateHash());
    }
}
