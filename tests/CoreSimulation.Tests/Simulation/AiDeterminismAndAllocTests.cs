using CoreSimulation.Data;
using CoreSimulation.Data.Models;
using CoreSimulation.Input;
using CoreSimulation.Simulation;
using Xunit;

namespace CoreSimulation.Tests.Simulation;

public class AiDeterminismAndAllocTests
{
    private static string RepoRoot => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    private static BattleSimulation CreateAiSim(BattleMode battleMode, string p1Profile, string p2Profile, uint seed = 0x12345678u)
    {
        var reg = new StringIdRegistry();
        var arena = JsonDataLoader.LoadArenaFromFile(Path.Combine(RepoRoot, "Assets", "Stages", "cloud_pavilion_01", "arena.json"), reg).Value!;
        var stats = JsonDataLoader.LoadStatsFromFile(Path.Combine(RepoRoot, "Assets", "Characters", "sword_cultivator_01", "stats.json"), reg).Value!;
        var moves = JsonDataLoader.LoadMovesetFromFile(Path.Combine(RepoRoot, "Assets", "Characters", "sword_cultivator_01", "moveset.json"), reg).Value!;
        var projs = JsonDataLoader.LoadProjectilesFromFile(Path.Combine(RepoRoot, "Assets", "Characters", "sword_cultivator_01", "projectiles.json"), reg).Value!;
        var ai = AiAndBossJsonLoader.LoadAiProfilesFromFile(Path.Combine(RepoRoot, "Assets", "Data", "ai_profiles.json"), reg).Value!;
        var boss = AiAndBossJsonLoader.LoadBossConfigFromFile(Path.Combine(RepoRoot, "Assets", "Characters", "boss_sword_demon_01", "boss_config.json"), reg).Value!;

        var sim = new BattleSimulation(arena, stats, moves, reg, CombatMode.Pve, projs, seed);
        reg.TryGetId(p1Profile, out ushort p1Id);
        reg.TryGetId(p2Profile, out ushort p2Id);
        sim.ConfigureMatch(battleMode, ai, boss,
            p1AiProfileId: p1Id,
            p2AiProfileId: p2Id,
            enableRoundIntro: true);
        return sim;
    }

    [Fact]
    public void AiVsAi_Headless3000Ticks_DeterminismAndRollbackAt1200_MatchExactly()
    {
        var idle = new InputFrame(0, 0, 0, InputButtons.None, InputButtons.None, InputButtons.None);
        var simA = CreateAiSim(BattleMode.PvPLocal, "hard", "normal");
        var simB = CreateAiSim(BattleMode.PvPLocal, "hard", "normal");

        GameStateSnapshot snap1200 = default;
        for (int t = 1; t <= 3000; t++)
        {
            simA.StepWithAi(in idle, in idle, emitEvents: true);
            if (t == 1200)
                snap1200 = simA.SaveSnapshot();
        }
        ulong hashA = simA.ComputeStateHash();

        GameStateSnapshot bSnap1200 = default;
        for (int t = 1; t <= 1230; t++)
        {
            simB.StepWithAi(in idle, in idle, emitEvents: true);
            if (t == 1200)
                bSnap1200 = simB.SaveSnapshot();
        }
        Assert.Equal(StateHasher.Compute(in snap1200), StateHasher.Compute(in bSnap1200));

        // Rollback to tick 1200 and re-simulate cleanly with emitEvents suppressed until 1230.
        simB.LoadSnapshot(in bSnap1200);
        for (int t = 1201; t <= 3000; t++)
            simB.StepWithAi(in idle, in idle, emitEvents: t > 1230);

        ulong hashB = simB.ComputeStateHash();
        Assert.Equal(hashA, hashB);
    }

    [Fact]
    public void HotLoop_WithAiAndBoss_600Ticks_IsZeroAllocation()
    {
        var idle = new InputFrame(0, 0, 0, InputButtons.None, InputButtons.None, InputButtons.None);
        var sim = CreateAiSim(BattleMode.PvEBoss, "normal", "boss_phase_1");

        // Warm up JIT/caches for 60 ticks (past RoundIntro).
        for (int t = 0; t < 60; t++)
            sim.StepWithAi(in idle, in idle, emitEvents: true);

        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int t = 0; t < 600; t++)
            sim.StepWithAi(in idle, in idle, emitEvents: true);
        long after = GC.GetAllocatedBytesForCurrentThread();

        Assert.Equal(0, after - before);
    }
}
