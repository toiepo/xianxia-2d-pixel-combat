using CoreSimulation.Combat;
using CoreSimulation.Data;
using CoreSimulation.Data.Models;
using CoreSimulation.Input;
using CoreSimulation.Math;

namespace CoreSimulation.Simulation;

public sealed class FighterDebugView
{
    public required int PlayerIndex { get; init; }
    public required FixedVec2 Position { get; init; }
    public required sbyte Facing { get; init; }
    public required string StateLabel { get; init; }
    public required int Hp { get; init; }
    public required int MaxHp { get; init; }
    public required int ComboCount { get; init; }
    public required int HitstopFrames { get; init; }
    public required FixedRect Pushbox { get; init; }
    public required FixedRect Hurtbox { get; init; }
    public required FixedRect[] ActiveHitboxes { get; init; }
}

/// <summary>
/// Headless 60Hz combat simulation loop (pure C#, zero Godot dependencies).
/// </summary>
public sealed class BattleSimulation
{
    public ArenaData Arena { get; private set; }
    public CharacterStatsData Stats { get; private set; }
    public MovesetData Moveset { get; private set; }
    public StringIdRegistry Registry { get; }
    public CombatMode Mode { get; }

    public FighterState P1;
    public FighterState P2;
    public int Tick { get; private set; }
    private int _nextMoveInstanceId = 1;

    public BattleSimulation(
        ArenaData arena,
        CharacterStatsData stats,
        MovesetData moveset,
        StringIdRegistry registry,
        CombatMode mode = CombatMode.Pvp)
    {
        Arena = arena;
        Stats = stats;
        Moveset = moveset;
        Registry = registry;
        Mode = mode;
        Reset();
    }

    public void Reset()
    {
        Tick = 0;
        _nextMoveInstanceId = 1;
        var modeStats = Stats.GetStats(Mode);
        P1 = CreateFighter(0, Arena.SpawnP1, modeStats.MaxHp);
        P2 = CreateFighter(1, Arena.SpawnP2, modeStats.MaxHp);
    }

    public void Step(in InputFrame p1Input, in InputFrame p2Input)
    {
        Tick++;
        CombatHFSM.Step(ref P1, p1Input, Tick, Arena, Stats, Moveset, Mode, ref _nextMoveInstanceId);
        CombatHFSM.Step(ref P2, p2Input, Tick, Arena, Stats, Moveset, Mode, ref _nextMoveInstanceId);

        MeleeCombatResolver.ResolvePushboxes(ref P1, ref P2, Arena, Stats.Pushbox);
        CharacterMotor.EnforceMaxSeparation(ref P1, ref P2, Arena, Stats.Pushbox);
        MeleeCombatResolver.ResolveMeleeHits(ref P1, ref P2, Stats, Moveset, Mode);
    }

    public void HotReload(ArenaData arena, CharacterStatsData stats, MovesetData moveset)
    {
        Arena = arena;
        Stats = stats;
        Moveset = moveset;
        var maxHp = stats.GetStats(Mode).MaxHp;
        P1.MaxHp = maxHp;
        P2.MaxHp = maxHp;
        if (P1.Hp > maxHp) P1.Hp = maxHp;
        if (P2.Hp > maxHp) P2.Hp = maxHp;
    }

    public FighterDebugView GetFighterDebugView(int index)
    {
        ref readonly var f = ref (index == 0 ? ref P1 : ref P2);
        var stateLabel = f.State == FighterStateId.Move && f.CurrentMoveId != 0
            ? Registry.GetName(f.CurrentMoveId)
            : f.State.ToString().ToLowerInvariant();

        var hitboxes = new List<FixedRect>();
        if (f.State == FighterStateId.Move && Moveset.TryGetMove(f.CurrentMoveId, out var move) && move is not null)
        {
            foreach (var ev in move.TimelineEvents)
            {
                if (ev.Type == TimelineEventType.Hitbox && f.StateFrame >= ev.StartFrame && f.StateFrame <= ev.EndFrame)
                    hitboxes.Add(FixedRect.FromBoxDef(f.Position, f.Facing, ev.Box));
            }
        }

        return new FighterDebugView
        {
            PlayerIndex = index,
            Position = f.Position,
            Facing = f.Facing,
            StateLabel = stateLabel,
            Hp = f.Hp,
            MaxHp = f.MaxHp,
            ComboCount = f.ComboCount,
            HitstopFrames = f.HitstopFrames,
            Pushbox = FixedRect.FromBoxDef(f.Position, f.Facing, Stats.Pushbox),
            Hurtbox = FixedRect.FromBoxDef(f.Position, f.Facing, Stats.DefaultHurtbox),
            ActiveHitboxes = hitboxes.ToArray()
        };
    }

    private static FighterState CreateFighter(int index, in SpawnPoint spawn, int maxHp) => new()
    {
        PlayerIndex = index,
        Position = spawn.Position,
        Velocity = FixedVec2.Zero,
        Facing = spawn.Facing,
        IsGrounded = true,
        Hp = maxHp,
        MaxHp = maxHp,
        State = FighterStateId.Idle
    };
}
