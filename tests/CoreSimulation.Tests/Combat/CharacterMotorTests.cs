using CoreSimulation.Combat;
using CoreSimulation.Data;
using CoreSimulation.Data.Models;
using CoreSimulation.Input;
using CoreSimulation.Math;
using CoreSimulation.Simulation;
using Xunit;

namespace CoreSimulation.Tests.Combat;

public class CharacterMotorTests
{
    private static string RepoRoot => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    private static (ArenaData arena, CharacterStatsData stats) LoadData()
    {
        var reg = new StringIdRegistry();
        var arena = JsonDataLoader.LoadArenaFromFile(Path.Combine(RepoRoot, "Assets", "Stages", "cloud_pavilion_01", "arena.json"), reg).Value!;
        var stats = JsonDataLoader.LoadStatsFromFile(Path.Combine(RepoRoot, "Assets", "Characters", "sword_cultivator_01", "stats.json"), reg).Value!;
        return (arena, stats);
    }

    [Fact]
    public void JumpOntoOneWayPlatform_PassesThroughUpAndLandsDescending()
    {
        var (arena, statsData) = LoadData();
        var stats = statsData.Pvp;
        var f = new FighterState
        {
            Position = new FixedVec2(FixedInt.FromInt(-5), FixedInt.Zero),
            Velocity = new FixedVec2(FixedInt.Zero, FixedInt.FromDouble(20.0)), // Enough to clear Y=4
            Facing = 1,
            IsGrounded = false,
            State = FighterStateId.JumpUp
        };

        bool passedAbove = false;
        for (int t = 1; t <= 90; t++)
        {
            var input = new InputFrame(t, 0, 0, InputButtons.None, InputButtons.Jump, InputButtons.None);
            CharacterMotor.Step(ref f, input, arena, statsData.Pushbox, stats, allowHorizontalControl: true);
            if (f.Position.Y > FixedInt.FromInt(4)) passedAbove = true;
            if (passedAbove && f.IsGrounded) break;
        }

        Assert.True(passedAbove);
        Assert.True(f.IsGrounded);
        Assert.Equal(FixedInt.FromInt(4), f.Position.Y);
    }

    [Fact]
    public void VariableJumpHeight_ReleasingJumpCutsUpwardVelocity()
    {
        var (arena, statsData) = LoadData();
        var f = new FighterState
        {
            Position = FixedVec2.Zero,
            Velocity = new FixedVec2(FixedInt.Zero, statsData.Pvp.JumpForce),
            IsGrounded = false,
            State = FighterStateId.JumpUp
        };

        var release = new InputFrame(1, 0, 0, InputButtons.None, InputButtons.None, InputButtons.Jump);
        CharacterMotor.Step(ref f, release, arena, statsData.Pushbox, statsData.Pvp, allowHorizontalControl: true);

        Assert.True(f.Velocity.Y < statsData.Pvp.JumpForce * FixedInt.FromDouble(0.6));
    }

    [Fact]
    public void EnforceMaxSeparation_ClampsDistanceToArenaMax()
    {
        var (arena, statsData) = LoadData();
        var p1 = new FighterState { Position = new FixedVec2(FixedInt.FromInt(-17), FixedInt.Zero) };
        var p2 = new FighterState { Position = new FixedVec2(FixedInt.FromInt(17), FixedInt.Zero) };

        CharacterMotor.EnforceMaxSeparation(ref p1, ref p2, arena, statsData.Pushbox);

        Assert.True(FixedInt.Abs(p2.Position.X - p1.Position.X) <= arena.MaxPlayerSeparation);
    }

    [Fact]
    public void DoubleJump_AllowsSecondJumpInAir_BlocksThird_ResetsOnLanding()
    {
        var reg = new StringIdRegistry();
        var arena = JsonDataLoader.LoadArenaFromFile(Path.Combine(RepoRoot, "Assets", "Stages", "cloud_pavilion_01", "arena.json"), reg).Value!;
        var stats = JsonDataLoader.LoadStatsFromFile(Path.Combine(RepoRoot, "Assets", "Characters", "sword_cultivator_01", "stats.json"), reg).Value!;
        var moves = JsonDataLoader.LoadMovesetFromFile(Path.Combine(RepoRoot, "Assets", "Characters", "sword_cultivator_01", "moveset.json"), reg).Value!;
        var sim = new BattleSimulation(arena, stats, moves, reg, CombatMode.Pvp);

        static InputFrame Idle(int tick) => new(tick, 0, 0, InputButtons.None, InputButtons.None, InputButtons.None);
        static InputFrame PressJump(int tick) => new(tick, 0, 0, InputButtons.Jump, InputButtons.Jump, InputButtons.None);

        // 1st jump from ground.
        sim.Step(PressJump(1), Idle(1));
        Assert.Equal(1, sim.P1.JumpsUsed);
        Assert.False(sim.P1.IsGrounded);

        for (int t = 2; t <= 10; t++)
            sim.Step(new InputFrame(t, 0, 0, InputButtons.None, InputButtons.Jump, InputButtons.None), Idle(t));

        var vyBeforeDouble = sim.P1.Velocity.Y;

        // 2nd jump in mid-air refreshes Velocity.Y to JumpForce.
        sim.Step(PressJump(11), Idle(11));
        Assert.Equal(2, sim.P1.JumpsUsed);
        Assert.Equal(stats.Pvp.JumpForce, sim.P1.Velocity.Y);
        Assert.True(sim.P1.Velocity.Y > vyBeforeDouble);

        // 3rd jump in mid-air is blocked.
        sim.Step(Idle(12), Idle(12));
        var vyBeforeThird = sim.P1.Velocity.Y;
        sim.Step(PressJump(13), Idle(13));
        Assert.Equal(2, sim.P1.JumpsUsed);
        Assert.True(sim.P1.Velocity.Y < vyBeforeThird);

        // Wait until landing; JumpsUsed resets to 0.
        for (int t = 14; t <= 150; t++)
        {
            sim.Step(Idle(t), Idle(t));
            if (sim.P1.IsGrounded) break;
        }

        Assert.True(sim.P1.IsGrounded);
        Assert.Equal(0, sim.P1.JumpsUsed);
    }
}
