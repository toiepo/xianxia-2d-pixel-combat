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
    public required int Qi { get; init; }
    public required int MaxQi { get; init; }
    public required FixedInt GuardHp { get; init; }
    public required int MaxGuard { get; init; }
    public required int ComboCount { get; init; }
    public required int JuggleHits { get; init; }
    public required int HitstopFrames { get; init; }
    public required bool IsInvulnerable { get; init; }
    public required FixedRect Pushbox { get; init; }
    public required FixedRect Hurtbox { get; init; }
    public required FixedRect[] ActiveHitboxes { get; init; }
}

public readonly struct ProjectileDebugView
{
    public readonly FixedRect Rect;
    public readonly bool IsTelegraph;
    public readonly int OwnerIndex;
    public readonly sbyte Facing;

    public ProjectileDebugView(FixedRect rect, bool isTelegraph, int ownerIndex, sbyte facing)
    {
        Rect = rect;
        IsTelegraph = isTelegraph;
        OwnerIndex = ownerIndex;
        Facing = facing;
    }
}

/// <summary>
/// Headless 60Hz combat simulation loop (pure C#, zero Godot dependencies, zero-alloc tick path).
/// </summary>
public sealed class BattleSimulation
{
    public const int DefaultRoundTimerFrames = 90 * FixedInt.TickRate; // 90 seconds

    public ArenaData Arena { get; private set; }
    public CharacterStatsData Stats { get; private set; }
    public MovesetData Moveset { get; private set; }
    public ProjectileCatalogData ProjectileCatalog { get; private set; }
    public StringIdRegistry Registry { get; }
    public CombatMode Mode { get; }

    public FighterState P1;
    public FighterState P2;
    public ProjectilePool Projectiles;
    public int Tick { get; private set; }
    public int SuperFreezeFrames { get; private set; }
    public int RoundTimerFrames { get; private set; }

    private int _nextMoveInstanceId = 1;
    private int _nextProjectileInstanceId = 1;

    public BattleSimulation(
        ArenaData arena,
        CharacterStatsData stats,
        MovesetData moveset,
        StringIdRegistry registry,
        CombatMode mode = CombatMode.Pvp,
        ProjectileCatalogData? projectileCatalog = null)
    {
        Arena = arena;
        Stats = stats;
        Moveset = moveset;
        ProjectileCatalog = projectileCatalog ?? ProjectileCatalogData.Empty;
        Registry = registry;
        Mode = mode;
        Reset();
    }

    public void Reset()
    {
        Tick = 0;
        SuperFreezeFrames = 0;
        RoundTimerFrames = DefaultRoundTimerFrames;
        _nextMoveInstanceId = 1;
        _nextProjectileInstanceId = 1;
        Projectiles.Clear();

        var modeStats = Stats.GetStats(Mode);
        P1 = CreateFighter(0, Arena.SpawnP1, modeStats);
        P2 = CreateFighter(1, Arena.SpawnP2, modeStats);
    }

    public void Step(in InputFrame p1Input, in InputFrame p2Input)
    {
        Tick++;

        // Super Freeze halts both fighters, projectiles, cooldowns, and round timer.
        // Inputs are still buffered without advancing BufferTick.
        if (SuperFreezeFrames > 0)
        {
            P1.Buffer.Push(new InputFrame(P1.BufferTick, p1Input.MoveX, p1Input.MoveY, p1Input.Pressed, p1Input.Held, p1Input.Released));
            P2.Buffer.Push(new InputFrame(P2.BufferTick, p2Input.MoveX, p2Input.MoveY, p2Input.Pressed, p2Input.Held, p2Input.Released));
            SuperFreezeFrames--;
            return;
        }

        if (RoundTimerFrames > 0)
            RoundTimerFrames--;

        CombatHFSM.Step(ref P1, p1Input, Arena, Stats, Moveset, ProjectileCatalog, ref Projectiles, ref _nextProjectileInstanceId, Mode, ref _nextMoveInstanceId, out int sf1);
        CombatHFSM.Step(ref P2, p2Input, Arena, Stats, Moveset, ProjectileCatalog, ref Projectiles, ref _nextProjectileInstanceId, Mode, ref _nextMoveInstanceId, out int sf2);

        int maxSf = System.Math.Max(sf1, sf2);
        if (maxSf > 0)
            SuperFreezeFrames = maxSf;

        MeleeCombatResolver.ResolvePushboxes(ref P1, ref P2, Arena, Stats.Pushbox);
        CharacterMotor.EnforceMaxSeparation(ref P1, ref P2, Arena, Stats.Pushbox);

        // Melee Clash MUST run BEFORE Melee Hitbox vs Hurtbox damage resolution.
        var clash = MeleeCombatResolver.ResolveMeleeClash(ref P1, ref P2, Moveset);
        if (clash != ClashResult.BothClashed)
            MeleeCombatResolver.ResolveMeleeHits(ref P1, ref P2, Stats, Moveset, Mode);

        ProjectileSystem.StepAll(ref Projectiles, ref P1, ref P2, Arena, Stats, ProjectileCatalog, Mode);
    }

    public void HotReload(ArenaData arena, CharacterStatsData stats, MovesetData moveset, ProjectileCatalogData? projectileCatalog = null)
    {
        Arena = arena;
        Stats = stats;
        Moveset = moveset;
        if (projectileCatalog is not null)
            ProjectileCatalog = projectileCatalog;

        var ms = stats.GetStats(Mode);
        ApplyReloadLimits(ref P1, ms);
        ApplyReloadLimits(ref P2, ms);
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
                if (ev.Type == TimelineEventType.Hitbox && f.StateFrame >= ev.StartFrame && f.StateFrame <= ev.EndFrame)
                    hitboxes.Add(FixedRect.FromBoxDef(f.Position, f.Facing, ev.Box));
        }

        return new FighterDebugView
        {
            PlayerIndex = index, Position = f.Position, Facing = f.Facing, StateLabel = stateLabel,
            Hp = f.Hp, MaxHp = f.MaxHp, Qi = f.Qi, MaxQi = f.MaxQi,
            GuardHp = f.GuardHp, MaxGuard = f.MaxGuard, ComboCount = f.ComboCount, JuggleHits = f.JuggleHits,
            HitstopFrames = f.HitstopFrames, IsInvulnerable = f.IsInvulnerable,
            Pushbox = FixedRect.FromBoxDef(f.Position, f.Facing, Stats.Pushbox),
            Hurtbox = FixedRect.FromBoxDef(f.Position, f.Facing, Stats.DefaultHurtbox),
            ActiveHitboxes = hitboxes.ToArray()
        };
    }

    public ProjectileDebugView[] GetActiveProjectilesDebugView()
    {
        var list = new List<ProjectileDebugView>();
        for (int i = 0; i < ProjectilePool.Capacity; i++)
        {
            ref readonly var p = ref Projectiles.Items[i];
            if (!p.Active || !ProjectileCatalog.TryGet(p.ProjectileId, out var def) || def is null) continue;
            bool isTelegraph = p.AgeFrames < def.StartupFrames;
            var rect = FixedRect.FromBoxDef(p.Position, p.Facing, def.Hitbox);
            list.Add(new ProjectileDebugView(rect, isTelegraph, p.OwnerIndex, p.Facing));
        }
        return list.ToArray();
    }

    private static void ApplyReloadLimits(ref FighterState f, in CombatModeStats ms)
    {
        f.MaxHp = ms.MaxHp;
        f.MaxQi = ms.MaxQi;
        f.MaxGuard = ms.GuardMax;
        if (f.Hp > ms.MaxHp) f.Hp = ms.MaxHp;
        if (f.Qi > ms.MaxQi) f.Qi = ms.MaxQi;
        var maxG = FixedInt.FromInt(ms.GuardMax);
        if (f.GuardHp > maxG) f.GuardHp = maxG;
    }

    private static FighterState CreateFighter(int index, in SpawnPoint spawn, in CombatModeStats ms) => new()
    {
        PlayerIndex = index, Position = spawn.Position, Velocity = FixedVec2.Zero, Facing = spawn.Facing,
        IsGrounded = true, Hp = ms.MaxHp, MaxHp = ms.MaxHp, Qi = 0, MaxQi = ms.MaxQi,
        GuardHp = FixedInt.FromInt(ms.GuardMax), MaxGuard = ms.GuardMax, State = FighterStateId.Idle
    };
}
