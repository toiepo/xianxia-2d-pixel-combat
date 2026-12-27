using CoreSimulation.Combat;
using CoreSimulation.Data;
using CoreSimulation.Data.Models;
using CoreSimulation.Events;
using CoreSimulation.Input;
using CoreSimulation.Math;
using CoreSimulation.Simulation;
using Xunit;

namespace CoreSimulation.Tests.Simulation;

public class DeterminismAndSnapshotTests
{
    private static string RepoRoot => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    private static BattleSimulation CreateFreshSim()
    {
        var reg = new StringIdRegistry();
        var arena = JsonDataLoader.LoadArenaFromFile(Path.Combine(RepoRoot, "Assets", "Stages", "cloud_pavilion_01", "arena.json"), reg).Value!;
        var stats = JsonDataLoader.LoadStatsFromFile(Path.Combine(RepoRoot, "Assets", "Characters", "sword_cultivator_01", "stats.json"), reg).Value!;
        var moves = JsonDataLoader.LoadMovesetFromFile(Path.Combine(RepoRoot, "Assets", "Characters", "sword_cultivator_01", "moveset.json"), reg).Value!;
        var projs = JsonDataLoader.LoadProjectilesFromFile(Path.Combine(RepoRoot, "Assets", "Characters", "sword_cultivator_01", "projectiles.json"), reg).Value!;
        return new BattleSimulation(arena, stats, moves, reg, CombatMode.Pvp, projs);
    }

    private static InputReplay BuildStressReplay3000()
    {
        var replay = new InputReplay(3000);
        InputButtons p1Prev = InputButtons.None;
        InputButtons p2Prev = InputButtons.None;

        for (int t = 1; t <= 3000; t++)
        {
            sbyte p1MoveX = 0;
            sbyte p2MoveX = 0;
            InputButtons p1Held = InputButtons.None;
            InputButtons p2Held = InputButtons.None;

            int phase = (t - 1) % 300;
            if (phase < 40) { p1MoveX = 1; p2MoveX = -1; }                                    // Approach
            else if (phase is >= 40 and < 46) { p1Held = InputButtons.Attack; p2Held = InputButtons.Attack; } // Melee clash
            else if (phase is >= 65 and < 85) { p1MoveX = 1; if (phase is 68 or 78) p1Held = InputButtons.Attack; } // Combo
            else if (phase is >= 95 and < 110) { p1Held = InputButtons.Skill1; if (phase >= 103) p2Held = InputButtons.Guard; } // Wave + Guard/Parry
            else if (phase is >= 130 and < 155) { p2MoveX = -1; if (phase == 135) p1Held = InputButtons.Jump; if (phase == 145) p1Held = InputButtons.Jump | InputButtons.Attack; } // Double jump + air atk
            else if (phase is >= 170 and < 190) { p1Held = InputButtons.Skill2; }              // Dash-through & launch
            else if (phase is >= 210 and < 225) { p2Held = InputButtons.Dash; }                // Dash evade
            else if (phase is >= 240 and < 260) { p1Held = InputButtons.Jump | InputButtons.Ultimate; } // Mid-air ult attempt
            else if (phase is >= 270 and < 290) { p1MoveX = -1; p2MoveX = 1; }                 // Reposition

            var f1 = InputFrame.FromPrevious(t, p1MoveX, 0, p1Held, p1Prev);
            var f2 = InputFrame.FromPrevious(t, p2MoveX, 0, p2Held, p2Prev);
            p1Prev = p1Held;
            p2Prev = p2Held;
            replay.Add(in f1, in f2);
        }

        return replay;
    }

    [Fact]
    public void HeadlessDeterminism_3000Ticks_ProducesIdenticalHashesAcrossInstances()
    {
        var replay = BuildStressReplay3000();
        var simA = CreateFreshSim();
        var simB = CreateFreshSim();

        int[] checkpoints = { 500, 1000, 1500, 2000, 2500, 3000 };
        int prev = 0;

        foreach (int cp in checkpoints)
        {
            replay.RunRange(simA, prev, cp - prev);
            replay.RunRange(simB, prev, cp - prev);
            prev = cp;

            Assert.Equal(simA.ComputeStateHash(), simB.ComputeStateHash());
        }

        // Confirm real combat happened during the 3000-tick run.
        Assert.Equal(3000, simA.Tick);
        Assert.True(simA.RoundTimerFrames < BattleSimulation.DefaultRoundTimerFrames);
        Assert.True(simA.P1.Hp < simA.P1.MaxHp || simA.P2.Hp < simA.P2.MaxHp);
    }

    [Fact]
    public void SnapshotAndRollback_ReloadAt1200_ProducesExactSameHashAt3000()
    {
        var replay = BuildStressReplay3000();

        // Straight run: 0 -> 3000.
        var simStraight = CreateFreshSim();
        replay.RunAll(simStraight, emitEvents: true);
        ulong hashA = simStraight.ComputeStateHash();

        // Rollback run: 0 -> 1200 (save) -> 1230 (speculative) -> LoadSnapshot(1200) -> 1230 (emitEvents:false) -> 3000.
        var simRollback = CreateFreshSim();
        replay.RunRange(simRollback, 0, 1200, emitEvents: true);
        var snap1200 = simRollback.SaveSnapshot();
        ulong hashAt1200 = simRollback.ComputeStateHash();

        // Mutate state past 1200 with divergent dummy inputs.
        for (int i = 0; i < 30; i++)
        {
            var spam = new InputFrame(1201 + i, 1, 0, InputButtons.Skill2, InputButtons.Skill2, InputButtons.None);
            simRollback.Step(in spam, in spam, emitEvents: true);
        }
        Assert.NotEqual(hashAt1200, simRollback.ComputeStateHash());

        // Restore snapshot at tick 1200 and re-simulate 1200 -> 1230 silently (emitEvents: false).
        simRollback.LoadSnapshot(in snap1200);
        Assert.Equal(hashAt1200, simRollback.ComputeStateHash());
        Assert.Equal(0, simRollback.Events.Count);

        for (int i = 1200; i < 1230; i++)
        {
            var pair = replay.Frames[i];
            var p1 = pair.P1;
            var p2 = pair.P2;
            simRollback.Step(in p1, in p2, emitEvents: false);
            Assert.Equal(0, simRollback.Events.Count);
        }

        // Finish 1230 -> 3000 with events enabled.
        replay.RunRange(simRollback, 1230, 1770, emitEvents: true);
        ulong hashB = simRollback.ComputeStateHash();

        Assert.Equal(hashA, hashB);
    }

    [Fact]
    public void EventBuffer_EmitsExpectedTypes_AndSuppressesWhenEmitFalse()
    {
        var sim = CreateFreshSim();
        sim.P1.Position = new FixedVec2(FixedInt.FromDouble(-0.8), FixedInt.Zero);
        sim.P1.Facing = 1;
        sim.P1.Qi = 100;
        sim.P2.Position = new FixedVec2(FixedInt.FromDouble(0.8), FixedInt.Zero);
        sim.P2.Facing = -1;

        var seenTypes = new HashSet<SimulationEventType>();
        void CollectEvents()
        {
            for (int i = 0; i < sim.Events.Count; i++)
                seenTypes.Add(sim.Events.Items[i].Type);
        }

        // Clash (both attack simultaneously) + Vfx + Sfx.
        var atk = new InputFrame(1, 0, 0, InputButtons.Attack, InputButtons.Attack, InputButtons.None);
        var idle = new InputFrame(0, 0, 0, InputButtons.None, InputButtons.None, InputButtons.None);
        sim.Step(in atk, in atk, emitEvents: true);
        CollectEvents();
        for (int t = 2; t <= 12; t++) { sim.Step(in idle, in idle, emitEvents: true); CollectEvents(); }
        Assert.Contains(SimulationEventType.Clash, seenTypes);
        Assert.Contains(SimulationEventType.Sfx, seenTypes);
        Assert.Contains(SimulationEventType.Vfx, seenTypes);

        // Ultimate triggers SuperFreeze event.
        sim.Reset();
        sim.P1.Qi = 100;
        var ult = new InputFrame(1, 0, 0, InputButtons.Ultimate, InputButtons.Ultimate, InputButtons.None);
        for (int t = 1; t <= 5; t++) { sim.Step(t == 1 ? ult : idle, idle, emitEvents: true); CollectEvents(); }
        Assert.Contains(SimulationEventType.SuperFreeze, seenTypes);

        // Hit, Parry, Block, GuardBreak via DamageAndReactionHelper.
        sim.Reset();
        var ms = sim.Stats.GetStats(CombatMode.Pvp);
        sim.Events.Clear();
        sim.P2.State = FighterStateId.ParryWindow;
        DamageAndReactionHelper.ApplyHit(ref sim.P1, ref sim.P2, ms, ms, 1, 50, 10, 12, 7, 4, 0, 10, FixedVec2.Zero, false, false, true, ref sim.Events, true, 1);
        CollectEvents();
        sim.P2.State = FighterStateId.Guard;
        sim.P2.GuardHp = FixedInt.FromInt(5);
        DamageAndReactionHelper.ApplyHit(ref sim.P1, ref sim.P2, ms, ms, 1, 50, 10, 12, 7, 4, 5, 10, FixedVec2.Zero, false, false, true, ref sim.Events, true, 2);
        CollectEvents();
        sim.P2.State = FighterStateId.Idle;
        DamageAndReactionHelper.ApplyHit(ref sim.P1, ref sim.P2, ms, ms, 1, 50, 10, 12, 7, 4, 0, 10, FixedVec2.Zero, false, false, true, ref sim.Events, true, 3);
        CollectEvents();

        Assert.Contains(SimulationEventType.Parry, seenTypes);
        Assert.Contains(SimulationEventType.Block, seenTypes);
        Assert.Contains(SimulationEventType.GuardBreak, seenTypes);
        Assert.Contains(SimulationEventType.Hit, seenTypes);

        // Suppression check.
        sim.Reset();
        sim.Step(in atk, in atk, emitEvents: false);
        for (int t = 2; t <= 12; t++)
        {
            sim.Step(in idle, in idle, emitEvents: false);
            Assert.Equal(0, sim.Events.Count);
        }
    }

    [Fact]
    public void HotLoop_StepSnapshotHash_IsZeroAllocation()
    {
        var sim = CreateFreshSim();
        var replay = BuildStressReplay3000();

        // Warm up JIT/types across all 300-tick combat phases (don't rewind inside loop).
        replay.RunRange(sim, 0, 300, emitEvents: true);
        var snap = sim.SaveSnapshot();
        sim.LoadSnapshot(in snap);
        _ = sim.ComputeStateHash();

        long bStep = 0, bSave = 0, bLoad = 0, bHash = 0;
        for (int i = 300; i < 600; i++)
        {
            var pair = replay.Frames[i];
            var p1 = pair.P1;
            var p2 = pair.P2;

            long t0 = GC.GetAllocatedBytesForCurrentThread();
            sim.Step(in p1, in p2, emitEvents: true);
            long t1 = GC.GetAllocatedBytesForCurrentThread();
            var s = sim.SaveSnapshot();
            long t2 = GC.GetAllocatedBytesForCurrentThread();
            sim.LoadSnapshot(in s);
            long t3 = GC.GetAllocatedBytesForCurrentThread();
            _ = sim.ComputeStateHash();
            long t4 = GC.GetAllocatedBytesForCurrentThread();

            bStep += t1 - t0;
            bSave += t2 - t1;
            bLoad += t3 - t2;
            bHash += t4 - t3;
        }

        Assert.True(bStep == 0 && bSave == 0 && bLoad == 0 && bHash == 0,
            $"Expected zero allocation. Step={bStep}, Save={bSave}, Load={bLoad}, Hash={bHash}");
    }
}
