using CoreSimulation.Combat;
using CoreSimulation.Data;
using CoreSimulation.Data.Models;
using CoreSimulation.Input;
using CoreSimulation.Math;
using CoreSimulation.Simulation;
using Xunit;

namespace CoreSimulation.Tests.Simulation;

/// <summary>
/// Verification suite for Character #2 — Lôi Thương Tu (thunder_spear_01, Phase 1):
/// checks stats identity, ~25% longer spear reach, atk_3 launch, fast thunder_lance_01,
/// target-locked thunder_dragon_pillar with telegraph &amp; falloff, and 0-GC determinism.
/// </summary>
public class ThunderSpearTests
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
    public void ThunderSpear_StatsAndHitboxes_ReflectSpearIdentity()
    {
        var (swordSim, swordReg) = LoadCharSim("sword_cultivator_01");
        var (spearSim, spearReg) = LoadCharSim("thunder_spear_01");

        Assert.Equal("thunder_spear_01", spearSim.Stats.CharacterName);
        Assert.Equal(950, spearSim.P1.MaxHp);
        Assert.True(spearSim.Stats.Pvp.MoveSpeed > swordSim.Stats.Pvp.MoveSpeed);
        Assert.True(spearSim.Stats.Pvp.DashSpeed > swordSim.Stats.Pvp.DashSpeed);

        // Normal attacks have ~25% wider horizontal reach than sword_cultivator_01
        foreach (var moveName in new[] { "atk_1", "atk_2", "atk_3", "air_atk_1" })
        {
            Assert.True(swordReg.TryGetId(moveName, out var sId));
            Assert.True(swordSim.Moveset.TryGetMove(sId, out var sMove));
            Assert.True(spearReg.TryGetId(moveName, out var tId));
            Assert.True(spearSim.Moveset.TryGetMove(tId, out var tMove));
            var sHb = sMove!.TimelineEvents.First(e => e.Type == TimelineEventType.Hitbox);
            var tHb = tMove!.TimelineEvents.First(e => e.Type == TimelineEventType.Hitbox);
            Assert.True(tHb.Box.Width > sHb.Box.Width, $"{moveName} spear width {tHb.Box.Width} should exceed sword {sHb.Box.Width}");
            if (moveName == "atk_3")
                Assert.True(tHb.Launch);
        }
    }

    [Fact]
    public void ThunderLance_IsFasterThanSwordWave_AndReflectsOnParry()
    {
        var (swordSim, swordReg) = LoadCharSim("sword_cultivator_01");
        var (spearSim, spearReg) = LoadCharSim("thunder_spear_01");

        Assert.True(swordReg.TryGetId("sword_wave_01", out var waveId));
        Assert.True(swordSim.ProjectileCatalog.TryGet(waveId, out var waveDef));
        Assert.True(spearReg.TryGetId("thunder_lance_01", out var lanceId));
        Assert.True(spearSim.ProjectileCatalog.TryGet(lanceId, out var lanceDef));
        Assert.True(lanceDef!.Speed.X > waveDef!.Speed.X);
        Assert.True(lanceDef.ParryReflects);

        spearSim.P1.Position = new FixedVec2(FixedInt.FromInt(-4), FixedInt.Zero);
        spearSim.P1.Facing = 1;
        spearSim.P1.Qi = 100;
        spearSim.P2.Position = new FixedVec2(FixedInt.FromInt(4), FixedInt.Zero);
        spearSim.P2.Facing = -1;

        var idle = new InputFrame(0, 0, 0, InputButtons.None, InputButtons.None, InputButtons.None);
        var s1 = new InputFrame(1, 0, 0, InputButtons.Skill1, InputButtons.Skill1, InputButtons.None);
        bool reflected = false;
        int p1StartHp = spearSim.P1.Hp;

        for (int t = 1; t <= 90; t++)
        {
            // Hold guard right as thunder_lance_01 nears P2 to trigger parry reflection.
            var p2 = (t >= 20 && t <= 26)
                ? new InputFrame(t, 0, 0, t == 20 ? InputButtons.Guard : InputButtons.None, InputButtons.Guard, InputButtons.None)
                : idle;
            spearSim.Step(t == 1 ? s1 : idle, p2, emitEvents: true);
            for (int i = 0; i < ProjectilePool.Capacity; i++)
            {
                ref readonly var p = ref spearSim.Projectiles.Items[i];
                if (p.Active && p.ProjectileId == lanceId && p.OwnerIndex == 1)
                    reflected = true;
            }
        }

        Assert.True(reflected);
        Assert.True(spearSim.P1.Hp < p1StartHp);
    }

    [Fact]
    public void ThunderDragonPillar_SpawnsAtOpponent_HasTelegraphAndFalloff()
    {
        var (sim, reg) = LoadCharSim("thunder_spear_01");
        Assert.True(reg.TryGetId("thunder_dragon_pillar", out var pillarId));
        Assert.True(sim.ProjectileCatalog.TryGet(pillarId, out var pillarDef));
        Assert.Equal(18, pillarDef!.StartupFrames);
        Assert.True(pillarDef.EdgeDamageMinRatio < FixedInt.One);

        sim.P1.Position = new FixedVec2(FixedInt.FromInt(-9), FixedInt.Zero);
        sim.P1.Facing = 1;
        sim.P1.Qi = 100;
        sim.P2.Position = new FixedVec2(FixedInt.FromInt(7), FixedInt.Zero);
        sim.P2.Facing = -1;

        int p2StartHp = sim.P2.Hp;
        bool sawTelegraph = false;
        bool sawHit = false;
        var idle = new InputFrame(0, 0, 0, InputButtons.None, InputButtons.None, InputButtons.None);
        var ult = new InputFrame(1, 0, 0, InputButtons.Ultimate, InputButtons.Ultimate, InputButtons.None);

        for (int t = 1; t <= 120; t++)
        {
            sim.Step(t == 1 ? ult : idle, idle, emitEvents: true);
            for (int i = 0; i < ProjectilePool.Capacity; i++)
            {
                ref readonly var p = ref sim.Projectiles.Items[i];
                if (p.Active && p.ProjectileId == pillarId)
                {
                    Assert.Equal(FixedInt.FromInt(7), p.Position.X);
                    Assert.Equal(FixedInt.Zero, p.Position.Y);
                    if (p.AgeFrames < pillarDef.StartupFrames)
                    {
                        sawTelegraph = true;
                        Assert.Equal(p2StartHp, sim.P2.Hp);
                    }
                }
            }
            if (sim.P2.Hp < p2StartHp) sawHit = true;
        }

        Assert.True(sawTelegraph);
        Assert.True(sawHit);
    }

    [Fact]
    public void SwordCultivator_Vs_ThunderSpear_DeterminismAndZeroAlloc_600Ticks()
    {
        BattleSimulation CreateCrossMatch()
        {
            var reg = new StringIdRegistry();
            var arena = JsonDataLoader.LoadArenaFromFile(Path.Combine(RepoRoot, "Assets", "Stages", "cloud_pavilion_01", "arena.json"), reg).Value!;
            var s1 = JsonDataLoader.LoadStatsFromFile(Path.Combine(RepoRoot, "Assets", "Characters", "sword_cultivator_01", "stats.json"), reg).Value!;
            var m1 = JsonDataLoader.LoadMovesetFromFile(Path.Combine(RepoRoot, "Assets", "Characters", "sword_cultivator_01", "moveset.json"), reg).Value!;
            var pr1 = JsonDataLoader.LoadProjectilesFromFile(Path.Combine(RepoRoot, "Assets", "Characters", "sword_cultivator_01", "projectiles.json"), reg).Value!;
            var s2 = JsonDataLoader.LoadStatsFromFile(Path.Combine(RepoRoot, "Assets", "Characters", "thunder_spear_01", "stats.json"), reg).Value!;
            var m2 = JsonDataLoader.LoadMovesetFromFile(Path.Combine(RepoRoot, "Assets", "Characters", "thunder_spear_01", "moveset.json"), reg).Value!;
            var pr2 = JsonDataLoader.LoadProjectilesFromFile(Path.Combine(RepoRoot, "Assets", "Characters", "thunder_spear_01", "projectiles.json"), reg).Value!;
            return new BattleSimulation(arena, s1, m1, reg, CombatMode.Pvp, ProjectileCatalogData.Merge(pr1, pr2), p2Stats: s2, p2Moveset: m2);
        }

        var a = CreateCrossMatch();
        var b = CreateCrossMatch();
        var idle = new InputFrame(0, 0, 0, InputButtons.None, InputButtons.None, InputButtons.None);
        a.Step(in idle, in idle, emitEvents: true);
        b.Step(in idle, in idle, emitEvents: true);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int t = 2; t <= 601; t++)
        {
            var p1 = (t % 120 == 0) ? new InputFrame(t, 1, 0, InputButtons.Attack, InputButtons.Attack, InputButtons.None) : idle;
            var p2 = (t == 15) ? new InputFrame(t, -1, 0, InputButtons.Skill1, InputButtons.Skill1, InputButtons.None) : idle;
            a.Step(in p1, in p2, emitEvents: true);
            b.Step(in p1, in p2, emitEvents: true);
        }
        long after = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0, after - before);
        Assert.Equal(a.ComputeStateHash(), b.ComputeStateHash());
    }
}
