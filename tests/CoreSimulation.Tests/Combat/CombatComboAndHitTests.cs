using CoreSimulation.Combat;
using CoreSimulation.Data;
using CoreSimulation.Data.Models;
using CoreSimulation.Input;
using CoreSimulation.Math;
using CoreSimulation.Simulation;
using Xunit;

namespace CoreSimulation.Tests.Combat;

public class CombatComboAndHitTests
{
    private static string RepoRoot => Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", ".."));

    private static BattleSimulation CreateCloseRangeSim()
    {
        var reg = new StringIdRegistry();
        var arena = JsonDataLoader.LoadArenaFromFile(Path.Combine(RepoRoot, "Assets", "Stages", "cloud_pavilion_01", "arena.json"), reg).Value!;
        var stats = JsonDataLoader.LoadStatsFromFile(Path.Combine(RepoRoot, "Assets", "Characters", "sword_cultivator_01", "stats.json"), reg).Value!;
        var moves = JsonDataLoader.LoadMovesetFromFile(Path.Combine(RepoRoot, "Assets", "Characters", "sword_cultivator_01", "moveset.json"), reg).Value!;
        var sim = new BattleSimulation(arena, stats, moves, reg, CombatMode.Pvp);

        sim.P1.Position = new FixedVec2(FixedInt.FromInt(0), FixedInt.Zero);
        sim.P1.Facing = 1;
        sim.P2.Position = new FixedVec2(FixedInt.FromDouble(1.4), FixedInt.Zero);
        sim.P2.Facing = -1;
        return sim;
    }

    private static InputFrame Idle(int tick) => new(tick, 0, 0, InputButtons.None, InputButtons.None, InputButtons.None);
    private static InputFrame PressAttack(int tick) => new(tick, 0, 0, InputButtons.Attack, InputButtons.Attack, InputButtons.None);

    [Fact]
    public void ActiveHitboxOverFiveFrames_DealsDamageExactlyOnce()
    {
        var sim = CreateCloseRangeSim();
        int initialHp = sim.P2.Hp;

        sim.Step(PressAttack(1), Idle(1));
        int maxComboSeen = 0;
        for (int t = 2; t <= 25; t++)
        {
            sim.Step(Idle(t), Idle(t));
            if (sim.P2.ComboCount > maxComboSeen)
                maxComboSeen = sim.P2.ComboCount;
        }

        // atk_1 PvP damage is 50; hitbox is active frames 5..9 (5 frames).
        Assert.Equal(initialHp - 50, sim.P2.Hp);
        Assert.Equal(1, maxComboSeen);
        Assert.Equal(0, sim.P2.ComboCount); // Resets once hitstun ends on ground.
    }

    [Fact]
    public void GroundedTargetWithLaunchFalse_DoesNotLiftOffGround()
    {
        var sim = CreateCloseRangeSim();

        sim.Step(PressAttack(1), Idle(1));
        for (int t = 2; t <= 12; t++)
            sim.Step(Idle(t), Idle(t));

        Assert.True(sim.P2.IsGrounded);
        Assert.Equal(FixedInt.Zero, sim.P2.Position.Y);
        Assert.Equal(FixedInt.Zero, sim.P2.Velocity.Y);
    }

    [Fact]
    public void ComboChain_Atk1ToAtk2ToAtk3_WorksViaInputBufferAndHitstop()
    {
        var sim = CreateCloseRangeSim();
        int initialHp = sim.P2.Hp;
        var seenMoves = new List<string>();

        void RecordMove()
        {
            if (sim.P1.State == FighterStateId.Move)
            {
                var name = sim.Registry.GetName(sim.P1.CurrentMoveId);
                if (seenMoves.Count == 0 || seenMoves[^1] != name)
                    seenMoves.Add(name);
            }
        }

        // Start atk_1.
        sim.Step(PressAttack(1), Idle(1));
        RecordMove();

        bool pressedFor2 = false;
        bool pressedFor3 = false;

        for (int t = 2; t <= 60; t++)
        {
            var currentMove = sim.P1.State == FighterStateId.Move ? sim.Registry.GetName(sim.P1.CurrentMoveId) : "";
            InputFrame p1 = Idle(t);

            // Buffer atk_2 right after atk_1 connects (during hitstop / right before cancel window 9).
            if (!pressedFor2 && currentMove == "atk_1" && sim.P1.HitstopFrames > 0)
            {
                p1 = PressAttack(t);
                pressedFor2 = true;
            }
            // Buffer atk_3 during atk_2 cancel window.
            else if (!pressedFor3 && currentMove == "atk_2" && sim.P1.StateFrame >= 8)
            {
                p1 = PressAttack(t);
                pressedFor3 = true;
            }

            sim.Step(p1, Idle(t));
            RecordMove();
        }

        Assert.Equal(new[] { "atk_1", "atk_2", "atk_3" }, seenMoves);
        // PvP damage with -10%/hit scaling: 50*1.0 (50) + 65*0.9 (58) + 90*0.8 (72) = 180.
        Assert.Equal(initialHp - 180, sim.P2.Hp);
    }
}
