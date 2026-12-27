using CoreSimulation.Combat;
using CoreSimulation.Data;
using CoreSimulation.Data.Models;
using CoreSimulation.Events;
using CoreSimulation.Input;
using CoreSimulation.Math;
using CoreSimulation.Simulation;
using Xunit;

namespace CoreSimulation.Tests.Simulation;

public class MatchFlowAndBossTests
{
    private static string RepoRoot => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    private static (BattleSimulation Sim, AiProfileCatalogData Ai, BossConfigData Boss, StringIdRegistry Reg) CreateSim(
        BattleMode battleMode,
        bool enableRoundIntro = false)
    {
        var reg = new StringIdRegistry();
        var arena = JsonDataLoader.LoadArenaFromFile(Path.Combine(RepoRoot, "Assets", "Stages", "cloud_pavilion_01", "arena.json"), reg).Value!;
        var stats = JsonDataLoader.LoadStatsFromFile(Path.Combine(RepoRoot, "Assets", "Characters", "sword_cultivator_01", "stats.json"), reg).Value!;
        var moves = JsonDataLoader.LoadMovesetFromFile(Path.Combine(RepoRoot, "Assets", "Characters", "sword_cultivator_01", "moveset.json"), reg).Value!;
        var projs = JsonDataLoader.LoadProjectilesFromFile(Path.Combine(RepoRoot, "Assets", "Characters", "sword_cultivator_01", "projectiles.json"), reg).Value!;
        var ai = AiAndBossJsonLoader.LoadAiProfilesFromFile(Path.Combine(RepoRoot, "Assets", "Data", "ai_profiles.json"), reg).Value!;
        var boss = AiAndBossJsonLoader.LoadBossConfigFromFile(Path.Combine(RepoRoot, "Assets", "Characters", "boss_sword_demon_01", "boss_config.json"), reg).Value!;

        var sim = new BattleSimulation(arena, stats, moves, reg, battleMode == BattleMode.PvPLocal ? CombatMode.Pvp : CombatMode.Pve, projs);
        sim.ConfigureMatch(battleMode, ai, boss, trainingDummyMode: DummyMode.Stand, enableRoundIntro: enableRoundIntro);
        return (sim, ai, boss, reg);
    }

    [Fact]
    public void Bo3Match_KoRound1_TimeOverRound2_ReachesMatchEnd_AndResetsCleanly()
    {
        var (sim, _, _, _) = CreateSim(BattleMode.PvPLocal, enableRoundIntro: true);
        var idle = new InputFrame(0, 0, 0, InputButtons.None, InputButtons.None, InputButtons.None);
        var seen = new HashSet<SimulationEventType>();
        void Collect()
        {
            for (int i = 0; i < sim.Events.Count; i++) seen.Add(sim.Events.Items[i].Type);
        }

        Assert.Equal(MatchPhase.RoundIntro, sim.Match.Phase);
        for (int t = 0; t < MatchFlowController.RoundIntroFrames; t++)
        {
            sim.Step(in idle, in idle, true);
            Collect();
        }
        Assert.Equal(MatchPhase.Fighting, sim.Match.Phase);
        Assert.Contains(SimulationEventType.RoundStart, seen);

        // Round 1: K.O. on P2 + spawn projectile & cooldown to verify round reset clears them.
        sim.P1.Qi = 80;
        sim.P2.Hp = 0;
        sim.Registry.TryGetId("sword_wave_01", out var waveId);
        ProjectileSystem.Spawn(ref sim.Projectiles, ref sim.P1.MoveInstanceId, in sim.P1, sim.Arena, sim.ProjectileCatalog, waveId, SpawnAnchor.Caster, FixedInt.One, FixedInt.One);
        sim.Registry.TryGetId("skill_1", out var skill1Id);
        sim.P1.Cooldowns.Set(skill1Id, 120);

        sim.Step(in idle, in idle, true); Collect();
        Assert.Equal(MatchPhase.KoSlowMo, sim.Match.Phase);
        Assert.Contains(SimulationEventType.Ko, seen);

        for (int t = 0; t < MatchFlowController.KoSlowMoFrames; t++)
        {
            sim.Step(in idle, in idle, true); Collect();
        }
        Assert.Equal(MatchPhase.RoundEnd, sim.Match.Phase);
        Assert.Equal(1, sim.Match.P1RoundsWon);
        Assert.Equal(FighterStateId.Victory, sim.P1.State);
        Assert.Equal(FighterStateId.Defeat, sim.P2.State);
        Assert.Contains(SimulationEventType.RoundEnd, seen);

        // Wait through RoundEnd -> Round 2 RoundIntro -> Fighting.
        for (int t = 0; t < MatchFlowController.RoundEndFrames + MatchFlowController.RoundIntroFrames; t++)
        {
            sim.Step(in idle, in idle, true); Collect();
        }
        Assert.Equal(2, sim.Match.RoundNumber);
        Assert.Equal(MatchPhase.Fighting, sim.Match.Phase);
        Assert.Equal(40, sim.P1.Qi); // 50% carry-over from 80 Qi
        Assert.Equal(0, sim.P1.Cooldowns.GetRemaining(skill1Id));
        Assert.Equal(BattleSimulation.DefaultRoundTimerFrames, sim.RoundTimerFrames);
        for (int i = 0; i < ProjectilePool.Capacity; i++)
            Assert.False(sim.Projectiles.Items[i].Active);

        // Round 2: Time Over with P1 higher HP% -> P1 wins 2-0 -> MatchEnd.
        var snap = sim.SaveSnapshot();
        snap.RoundTimerFrames = 1;
        snap.P1.Hp = 900;
        snap.P2.Hp = 400;
        sim.LoadSnapshot(in snap);

        sim.Step(in idle, in idle, true); Collect();
        Assert.Equal(MatchPhase.RoundEnd, sim.Match.Phase);
        Assert.Equal(2, sim.Match.P1RoundsWon);

        for (int t = 0; t < MatchFlowController.RoundEndFrames; t++)
        {
            sim.Step(in idle, in idle, true); Collect();
        }
        Assert.Equal(MatchPhase.MatchEnd, sim.Match.Phase);
        Assert.Equal(0, sim.Match.MatchWinner);
        Assert.Contains(SimulationEventType.MatchEnd, seen);
    }

    [Fact]
    public void TrainingMode_DoesNotEndOnZeroHp_AndAutoRegenerates()
    {
        var (sim, _, _, _) = CreateSim(BattleMode.Training, enableRoundIntro: false);
        var idle = new InputFrame(0, 0, 0, InputButtons.None, InputButtons.None, InputButtons.None);
        sim.P2.Hp = 0;
        sim.P2.Qi = 0;
        sim.P2.GuardHp = FixedInt.FromInt(10);

        sim.Step(in idle, in idle, true);
        Assert.Equal(MatchPhase.Fighting, sim.Match.Phase);
        Assert.Equal(1, sim.P2.Hp);

        for (int t = 0; t < MatchFlowController.TrainingRegenDelayFrames; t++)
            sim.Step(in idle, in idle, true);

        Assert.Equal(sim.P2.MaxHp, sim.P2.Hp);
        Assert.Equal(sim.P2.MaxQi, sim.P2.Qi);
        Assert.Equal(FixedInt.FromInt(sim.P2.MaxGuard), sim.P2.GuardHp);
    }

    [Fact]
    public void BossPvE_TriggersPhase2OnceAtHalfHp_SwitchesProfileAndEmitsEvent()
    {
        var (sim, _, boss, _) = CreateSim(BattleMode.PvEBoss, enableRoundIntro: false);
        var idle = new InputFrame(0, 0, 0, InputButtons.None, InputButtons.None, InputButtons.None);

        Assert.Equal(boss.MaxHp, sim.P2.MaxHp);
        Assert.Equal(1, sim.Match.BossPhase);
        Assert.False(sim.Match.BossPhase2Triggered);

        // Above 50% threshold -> stays Phase 1.
        sim.P2.Hp = boss.MaxHp / 2 + 1;
        sim.Step(in idle, in idle, true);
        Assert.Equal(1, sim.Match.BossPhase);

        // Drop to exact 50% threshold -> triggers Phase 2 once.
        sim.P2.Hp = boss.MaxHp / 2;
        sim.P1.Position = new FixedVec2(sim.P2.Position.X - FixedInt.FromInt(2), FixedInt.Zero);
        sim.Step(in idle, in idle, true);

        Assert.Equal(2, sim.Match.BossPhase);
        Assert.True(sim.Match.BossPhase2Triggered);
        Assert.True(sim.SuperFreezeFrames > 0);
        Assert.True(sim.P1.Velocity.X < FixedInt.Zero); // Safe pushback away from boss

        bool sawPhaseChanged = false;
        for (int i = 0; i < sim.Events.Count; i++)
            if (sim.Events.Items[i].Type == SimulationEventType.BossPhaseChanged && sim.Events.Items[i].Value == 2)
                sawPhaseChanged = true;
        Assert.True(sawPhaseChanged);

        // Let freeze finish and drop HP further -> must NOT emit BossPhaseChanged again.
        for (int t = 0; t < boss.Phase2FreezeFrames + 5; t++)
        {
            sim.P2.Hp = boss.MaxHp / 4;
            sim.Step(in idle, in idle, true);
            for (int i = 0; i < sim.Events.Count; i++)
                Assert.NotEqual(SimulationEventType.BossPhaseChanged, sim.Events.Items[i].Type);
        }
    }
}
