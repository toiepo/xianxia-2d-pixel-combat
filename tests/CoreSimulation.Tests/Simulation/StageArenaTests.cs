using CoreSimulation.Combat;
using CoreSimulation.Data;
using CoreSimulation.Data.Models;
using CoreSimulation.Input;
using CoreSimulation.Math;
using CoreSimulation.Simulation;
using Xunit;

namespace CoreSimulation.Tests.Simulation;

public sealed class StageArenaTests
{
    private static readonly string RepoRoot = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    private static BattleSimulation CreateSim(string stageId, CombatMode mode = CombatMode.Pvp)
    {
        var reg = new StringIdRegistry();
        var arena = JsonDataLoader.LoadArenaFromFile(Path.Combine(RepoRoot, "Assets", "Stages", stageId, "arena.json"), reg);
        var stats = JsonDataLoader.LoadStatsFromFile(Path.Combine(RepoRoot, "Assets", "Characters", "sword_cultivator_01", "stats.json"), reg);
        var moves = JsonDataLoader.LoadMovesetFromFile(Path.Combine(RepoRoot, "Assets", "Characters", "sword_cultivator_01", "moveset.json"), reg);
        var projs = JsonDataLoader.LoadProjectilesFromFile(Path.Combine(RepoRoot, "Assets", "Characters", "sword_cultivator_01", "projectiles.json"), reg);

        Assert.True(arena.Success, arena.Error);
        Assert.True(stats.Success, stats.Error);
        Assert.True(moves.Success, moves.Error);
        Assert.True(projs.Success, projs.Error);

        return new BattleSimulation(arena.Value!, stats.Value!, moves.Value!, reg, mode, projs.Value!);
    }

    [Theory]
    [InlineData("cloud_pavilion_01", 2)]
    [InlineData("bamboo_grove_01", 0)]
    [InlineData("thunder_peak_01", 1)]
    [InlineData("lotus_shrine_01", 2)]
    [InlineData("sword_tomb_01", 2)]
    public void AllFiveStageArenas_LoadWithExpectedPlatformCounts(string stageId, int expectedPlatforms)
    {
        var sim = CreateSim(stageId);
        Assert.Equal(stageId, sim.Registry.GetName(sim.Arena.ArenaId));
        Assert.Equal(expectedPlatforms, sim.Arena.Platforms.Length);
        Assert.False(string.IsNullOrWhiteSpace(sim.Arena.DisplayName));
    }

    [Theory]
    [InlineData("lotus_shrine_01", -5.5, 2.0)]
    [InlineData("thunder_peak_01", 0.0, 2.55)]
    public void SinglePvpJump_LandsCleanlyOnOneWayPlatform(string stageId, double platCenterX, double platY)
    {
        var sim = CreateSim(stageId, CombatMode.Pvp);
        sim.P1.Position = new FixedVec2(FixedInt.FromDouble(platCenterX), FixedInt.Zero);
        sim.P1.IsGrounded = true;

        var idle = new InputFrame(0, 0, 0, InputButtons.None, InputButtons.None, InputButtons.None);
        var jump = new InputFrame(1, 0, 1, InputButtons.Jump, InputButtons.Jump, InputButtons.None);
        sim.Step(in jump, in idle, emitEvents: false);

        bool landedOnPlatform = false;
        for (int t = 2; t <= 65; t++)
        {
            var p1 = new InputFrame(t, 0, 0, InputButtons.None, InputButtons.None, InputButtons.None);
            var p2 = new InputFrame(t, 0, 0, InputButtons.None, InputButtons.None, InputButtons.None);
            sim.Step(in p1, in p2, emitEvents: false);
            if (sim.P1.IsGrounded && sim.P1.Position.Y == FixedInt.FromDouble(platY))
            {
                landedOnPlatform = true;
                break;
            }
        }

        Assert.True(landedOnPlatform, $"Expected single PvP jump to land on {stageId} platform at y={platY}, ended at y={sim.P1.Position.Y.ToFloat()}");
    }

    [Theory]
    [InlineData("bamboo_grove_01")]
    [InlineData("thunder_peak_01")]
    public void StageSimulation_IsDeterministicAcross600Ticks(string stageId)
    {
        var simA = CreateSim(stageId);
        var simB = CreateSim(stageId);

        for (int t = 1; t <= 600; t++)
        {
            sbyte mx = (sbyte)((t / 40) % 2 == 0 ? 1 : -1);
            var btns = (t % 90 == 5) ? InputButtons.Jump : (t % 35 == 10 ? InputButtons.Attack : InputButtons.None);
            var p1 = new InputFrame(t, mx, 0, btns, btns, InputButtons.None);
            var p2 = new InputFrame(t, (sbyte)-mx, 0, InputButtons.None, InputButtons.None, InputButtons.None);
            simA.Step(in p1, in p2, emitEvents: false);
            simB.Step(in p1, in p2, emitEvents: false);
        }

        Assert.Equal(simA.ComputeStateHash(), simB.ComputeStateHash());
    }
}
