using CoreSimulation.Combat;
using CoreSimulation.Data;
using CoreSimulation.Data.Models;
using CoreSimulation.Input;
using CoreSimulation.Math;
using CoreSimulation.Simulation;
using Xunit;

namespace CoreSimulation.Tests.Combat;

public class DefenseClashAndJuggleTests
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
    public void MeleeClash_EqualPriority_PushesBothBackWith6fHitstop_AndAllowsDashCancel()
    {
        var sim = CreateSim();
        sim.P1.Position = new FixedVec2(FixedInt.FromDouble(-0.8), FixedInt.Zero);
        sim.P1.Facing = 1;
        sim.P2.Position = new FixedVec2(FixedInt.FromDouble(0.8), FixedInt.Zero);
        sim.P2.Facing = -1;

        sim.Step(Press(1, InputButtons.Attack), Press(1, InputButtons.Attack));
        bool sawClash = false;
        for (int t = 2; t <= 10; t++)
        {
            sim.Step(Idle(t), Idle(t));
            if (sim.P1.State == FighterStateId.Clash && sim.P2.State == FighterStateId.Clash)
            {
                sawClash = true;
                Assert.Equal(6, sim.P1.HitstopFrames);
                Assert.Equal(6, sim.P2.HitstopFrames);
                Assert.Equal(1000, sim.P1.Hp);
                Assert.Equal(1000, sim.P2.Hp);
                break;
            }
        }

        Assert.True(sawClash);

        // Wait out 6f clash hitstop, then cancel P1 clash into Dash.
        int tick = 20;
        for (int i = 0; i < 6; i++) sim.Step(Idle(tick + i), Idle(tick + i));
        sim.Step(Press(tick + 6, InputButtons.Dash), Idle(tick + 6));
        Assert.Equal(FighterStateId.Dash, sim.P1.State);
    }

    [Fact]
    public void MeleeClash_HigherPriorityWins()
    {
        var sim = CreateSim();
        sim.P1.Position = new FixedVec2(FixedInt.FromDouble(-0.8), FixedInt.Zero);
        sim.P1.Facing = 1;
        sim.P1.Qi = 100;
        sim.P2.Position = new FixedVec2(FixedInt.FromDouble(0.8), FixedInt.Zero);
        sim.P2.Facing = -1;

        // skill_2 (priority 2, hitbox active frames 5..14) vs atk_1 (priority 1, hitbox active frames 5..9).
        sim.Step(Press(1, InputButtons.Skill2), Press(1, InputButtons.Attack));
        for (int t = 2; t <= 10; t++)
            sim.Step(Idle(t), Idle(t));

        Assert.Equal(1000, sim.P1.Hp);
        Assert.True(sim.P2.Hp < 1000);
    }

    [Fact]
    public void Guard_TransitionsSmoothlyFromParry_WhiffsOnEarlyRelease_AndBreaksThenRestoresFull()
    {
        var sim = CreateSim();
        sim.P1.Position = new FixedVec2(FixedInt.FromInt(0), FixedInt.Zero);
        sim.P1.Facing = 1;
        sim.P2.Position = new FixedVec2(FixedInt.FromDouble(1.4), FixedInt.Zero);
        sim.P2.Facing = -1;

        // Early release during ParryWindow triggers ParryWhiff penalty.
        sim.Step(Idle(1), Press(1, InputButtons.Guard));
        Assert.Equal(FighterStateId.ParryWindow, sim.P2.State);
        sim.Step(Idle(2), new InputFrame(2, 0, 0, InputButtons.None, InputButtons.None, InputButtons.Guard));
        Assert.Equal(FighterStateId.ParryWhiff, sim.P2.State);

        // Wait out whiff recovery, then hold Guard past ParryWindow -> smooth transition into Guard.
        sim.Reset();
        sim.P1.Position = new FixedVec2(FixedInt.FromInt(0), FixedInt.Zero);
        sim.P1.Facing = 1;
        sim.P2.Position = new FixedVec2(FixedInt.FromDouble(1.4), FixedInt.Zero);
        sim.P2.Facing = -1;
        sim.Step(Idle(1), Press(1, InputButtons.Guard));
        for (int t = 2; t <= 8; t++) sim.Step(Idle(t), Hold(t, InputButtons.Guard));
        Assert.Equal(FighterStateId.Guard, sim.P2.State);

        // Drain GuardHp to test GuardBreak + full restore on recovery.
        sim.P2.GuardHp = FixedInt.FromInt(5);
        sim.Step(Press(9, InputButtons.Attack), Hold(9, InputButtons.Guard));
        for (int t = 10; t <= 20; t++) sim.Step(Idle(t), Hold(t, InputButtons.Guard));
        Assert.Equal(FighterStateId.GuardBreak, sim.P2.State);
        Assert.Equal(FixedInt.Zero, sim.P2.GuardHp);

        for (int t = 21; t <= 80; t++) sim.Step(Idle(t), Idle(t));
        Assert.Equal(FixedInt.FromInt(sim.P2.MaxGuard), sim.P2.GuardHp);
    }

    [Fact]
    public void DamageScaling_FloorsAt30Percent()
    {
        Assert.Equal(FixedInt.FromRaw(1000), DamageAndReactionHelper.GetDamageScalingFactor(0));
        Assert.Equal(FixedInt.FromRaw(900), DamageAndReactionHelper.GetDamageScalingFactor(1));
        Assert.Equal(FixedInt.FromRaw(500), DamageAndReactionHelper.GetDamageScalingFactor(5));
        Assert.Equal(FixedInt.FromRaw(300), DamageAndReactionHelper.GetDamageScalingFactor(7));
        Assert.Equal(FixedInt.FromRaw(300), DamageAndReactionHelper.GetDamageScalingFactor(20));
    }

    [Fact]
    public void JuggleDecay_IncreasesGravity_TransitionsToKnockdownGetup_AndResetsCombo()
    {
        var sim = CreateSim();
        var ms = sim.Stats.GetStats(CombatMode.Pvp);
        sim.P2.Position = new FixedVec2(FixedInt.FromInt(0), FixedInt.FromInt(1));
        sim.P2.IsGrounded = false;

        DamageAndReactionHelper.ApplyHit(ref sim.P1, ref sim.P2, ms, ms, 1, 50, 10, 24, 8, 0, 0, 10,
            new FixedVec2(FixedInt.Zero, FixedInt.FromInt(3)), launch: true, isUnblockable: false, isParryable: true,
            ref sim.Events, emitEvents: true, currentTick: 0);
        int firstHitstun = sim.P2.HitstunFrames;
        Assert.Equal(1, sim.P2.JuggleHits);
        Assert.Equal(FighterStateId.AirHitstun, sim.P2.State);

        DamageAndReactionHelper.ApplyHit(ref sim.P1, ref sim.P2, ms, ms, 1, 50, 10, 24, 8, 0, 0, 10,
            new FixedVec2(FixedInt.Zero, FixedInt.FromInt(3)), launch: true, isUnblockable: false, isParryable: true,
            ref sim.Events, emitEvents: true, currentTick: 0);
        Assert.Equal(2, sim.P2.JuggleHits);
        Assert.True(sim.P2.HitstunFrames < firstHitstun);

        bool sawKnockdown = false;
        bool sawGetupInvuln = false;
        for (int t = 1; t <= 120; t++)
        {
            sim.Step(Idle(t), Idle(t));
            if (sim.P2.State == FighterStateId.Knockdown) sawKnockdown = true;
            if (sim.P2.State == FighterStateId.Getup)
            {
                sawGetupInvuln = sim.P2.IsInvulnerable;
                Assert.Equal(0, sim.P2.JuggleHits);
                Assert.Equal(0, sim.P2.ComboCount);
                break;
            }
        }

        Assert.True(sawKnockdown);
        Assert.True(sawGetupInvuln);
    }

    [Fact]
    public void CornerPushback_PushesAttackerBack_WhenDefenderBackedAgainstWall()
    {
        var sim = CreateSim();
        var maxX = sim.Arena.Bounds.RightX - sim.Stats.Pushbox.Width / 2;
        sim.P2.Position = new FixedVec2(maxX, FixedInt.Zero);
        sim.P2.Facing = -1;
        sim.P1.Position = new FixedVec2(maxX - FixedInt.FromDouble(1.0), FixedInt.Zero);
        sim.P1.Facing = 1;

        var p1StartX = sim.P1.Position.X;
        sim.Step(Press(1, InputButtons.Attack), Idle(1));
        for (int t = 2; t <= 20; t++)
            sim.Step(Idle(t), Idle(t));

        Assert.True(sim.P1.Position.X < p1StartX, $"Expected attacker to be pushed back from corner. start={p1StartX}, now={sim.P1.Position.X}");
    }

    [Fact]
    public void PushboxCornerSeparation_ResolvesOverlapInOneTick_WhenIgnorePushboxEnds()
    {
        var sim = CreateSim();
        var maxX = sim.Arena.Bounds.RightX - sim.Stats.Pushbox.Width / 2;
        sim.P1.Position = new FixedVec2(maxX, FixedInt.Zero);
        sim.P2.Position = new FixedVec2(maxX, FixedInt.Zero);
        sim.P1.IgnorePushbox = false;
        sim.P2.IgnorePushbox = false;

        MeleeCombatResolver.ResolvePushboxes(ref sim.P1, ref sim.P2, sim.Arena, sim.Stats.Pushbox);

        var box1 = FixedRect.FromBoxDef(sim.P1.Position, sim.P1.Facing, sim.Stats.Pushbox);
        var box2 = FixedRect.FromBoxDef(sim.P2.Position, sim.P2.Facing, sim.Stats.Pushbox);
        Assert.False(box1.Overlaps(box2), $"Corner pushboxes still overlap! P1={sim.P1.Position.X}, P2={sim.P2.Position.X}");
    }
}
