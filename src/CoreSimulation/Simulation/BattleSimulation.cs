using CoreSimulation.AI;
using CoreSimulation.Combat;
using CoreSimulation.Data;
using CoreSimulation.Data.Models;
using CoreSimulation.Events;
using CoreSimulation.Input;
using CoreSimulation.Math;

namespace CoreSimulation.Simulation;

public sealed class FighterDebugView
{
    public required int PlayerIndex { get; init; }
    public required FixedVec2 Position { get; init; }
    public required sbyte Facing { get; init; }
    public required string StateLabel { get; init; }
    public required int StateFrame { get; init; }
    public required string AnimStateName { get; init; }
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
/// Supports GameStateSnapshot Save/Load, explicit FNV-1a StateHash, and EventBuffer suppression for Rollback.
/// </summary>
public sealed class BattleSimulation
{
    public const int DefaultRoundTimerFrames = 90 * FixedInt.TickRate; // 90 seconds
    public const uint DefaultRngSeed = 0x9E3779B9u;

    public ArenaData Arena { get; private set; }
    public CharacterStatsData Stats { get; private set; }
    public MovesetData Moveset { get; private set; }
    public CharacterStatsData P2Stats { get; private set; }
    public MovesetData P2Moveset { get; private set; }
    public ProjectileCatalogData ProjectileCatalog { get; private set; }
    public AiProfileCatalogData AiProfiles { get; private set; } = AiProfileCatalogData.Empty;
    public BossConfigData? BossConfig { get; private set; }
    public StringIdRegistry Registry { get; }
    public CombatMode Mode { get; private set; }

    public MatchState Match;
    public AiControllerState AiP1;
    public AiControllerState AiP2;
    public bool P1AiEnabled { get; set; }
    public bool P2AiEnabled { get; set; }
    public ushort P1AiProfileId { get; set; }
    public ushort P2AiProfileId { get; set; }
    public DummyMode TrainingDummyMode { get; set; } = DummyMode.Stand;
    public bool TrainingAutoRegen { get; set; } = true;
    public bool TrainingAlwaysMaxQi { get; set; } = false;

    public FighterState P1;
    public FighterState P2;
    public ProjectilePool Projectiles;
    public SimulationEventBuffer Events;

    public int Tick { get; private set; }
    public int SuperFreezeFrames { get => _superFreezeFrames; private set => _superFreezeFrames = value; }
    public int RoundTimerFrames { get => _roundTimerFrames; private set => _roundTimerFrames = value; }
    public uint RngState { get; private set; }

    private int _superFreezeFrames;
    private int _roundTimerFrames;
    private int _nextMoveInstanceId = 1;
    private int _nextProjectileInstanceId = 1;
    private readonly uint _initialRngSeed;

    public BattleSimulation(
        ArenaData arena,
        CharacterStatsData stats,
        MovesetData moveset,
        StringIdRegistry registry,
        CombatMode mode = CombatMode.Pvp,
        ProjectileCatalogData? projectileCatalog = null,
        uint rngSeed = DefaultRngSeed,
        CharacterStatsData? p2Stats = null,
        MovesetData? p2Moveset = null)
    {
        Arena = arena;
        Stats = stats;
        Moveset = moveset;
        P2Stats = p2Stats ?? stats;
        P2Moveset = p2Moveset ?? moveset;
        ProjectileCatalog = projectileCatalog ?? ProjectileCatalogData.Empty;
        Registry = registry;
        Mode = mode;
        _initialRngSeed = rngSeed == 0 ? DefaultRngSeed : rngSeed;
        MatchFlowController.InitializeMatch(ref Match, mode == CombatMode.Pve ? BattleMode.PvEBoss : BattleMode.PvPLocal, enableRoundIntro: false);
        Reset();
    }

    public void ConfigureMatch(
        BattleMode battleMode,
        AiProfileCatalogData? aiProfiles = null,
        BossConfigData? bossConfig = null,
        ushort p1AiProfileId = 0,
        ushort p2AiProfileId = 0,
        DummyMode trainingDummyMode = DummyMode.Stand,
        bool enableRoundIntro = false)
    {
        Mode = battleMode == BattleMode.PvPLocal ? CombatMode.Pvp : CombatMode.Pve;
        if (aiProfiles is not null) AiProfiles = aiProfiles;
        if (bossConfig is not null) BossConfig = bossConfig;
        P1AiEnabled = p1AiProfileId != 0;
        P1AiProfileId = p1AiProfileId;
        P2AiProfileId = p2AiProfileId;
        P2AiEnabled = battleMode == BattleMode.PvEBoss || battleMode == BattleMode.Training || p2AiProfileId != 0;
        TrainingDummyMode = battleMode == BattleMode.Training ? trainingDummyMode : DummyMode.AiControlled;
        MatchFlowController.InitializeMatch(ref Match, battleMode, enableRoundIntro);
        Reset();
    }

    public void Reset()
    {
        Tick = 0;
        SuperFreezeFrames = 0;
        RoundTimerFrames = DefaultRoundTimerFrames;
        RngState = _initialRngSeed;
        _nextMoveInstanceId = 1;
        _nextProjectileInstanceId = 1;
        Projectiles.Clear();
        Events.Clear();
        AiP1 = default;
        AiP2 = default;
        MatchFlowController.InitializeMatch(ref Match, Match.BattleMode, Match.EnableRoundIntro);

        var modeStats = Stats.GetStats(Mode);
        var p2ModeStats = P2Stats.GetStats(Mode);
        int bossMaxHp = Match.BattleMode == BattleMode.PvEBoss && BossConfig is not null ? BossConfig.MaxHp : 0;
        MatchFlowController.ResetFighterForRound(ref P1, 0, Arena.SpawnP1, in modeStats, 0, 0);
        MatchFlowController.ResetFighterForRound(ref P2, 1, Arena.SpawnP2, in p2ModeStats, bossMaxHp, 0);
    }

    public uint NextRng()
    {
        uint x = RngState;
        x ^= x << 13;
        x ^= x >> 17;
        x ^= x << 5;
        RngState = x == 0 ? DefaultRngSeed : x;
        return RngState;
    }

    public void StepWithAi(in InputFrame humanP1, in InputFrame humanP2, bool emitEvents = true)
    {
        int nextTick = Tick + 1;
        InputFrame p1 = humanP1;
        InputFrame p2 = humanP2;

        if (Match.Phase == MatchPhase.Fighting)
        {
            if (P1AiEnabled && AiProfiles.TryResolveForCharacter(P1AiProfileId, Stats.CharacterName, out var p1Prof))
            {
                uint rng = RngState;
                p1 = DeterministicAiController.GenerateInput(ref AiP1, in P1, in P2, in Projectiles,
                    Arena, Moveset, ProjectileCatalog, p1Prof, DummyMode.AiControlled, ref rng, nextTick);
                RngState = rng;
            }
            if (P2AiEnabled)
            {
                ushort activeProfId = Match.BattleMode == BattleMode.PvEBoss && BossConfig is not null
                    ? (Match.BossPhase >= 2 ? BossConfig.Phase2AiProfileId : BossConfig.Phase1AiProfileId)
                    : P2AiProfileId;
                AiProfiles.TryResolveForCharacter(activeProfId, Match.BattleMode == BattleMode.PvEBoss ? null : P2Stats.CharacterName, out var p2Prof);
                var dm = Match.BattleMode == BattleMode.Training ? TrainingDummyMode : DummyMode.AiControlled;
                uint rng = RngState;
                p2 = DeterministicAiController.GenerateInput(ref AiP2, in P2, in P1, in Projectiles,
                    Arena, P2Moveset, ProjectileCatalog, p2Prof, dm, ref rng, nextTick);
                RngState = rng;
            }
        }
        else
        {
            var idle = new InputFrame(nextTick, 0, 0, InputButtons.None, InputButtons.None, InputButtons.None);
            p1 = idle;
            p2 = idle;
        }

        Step(in p1, in p2, emitEvents);
    }

    public void Step(in InputFrame p1Input, in InputFrame p2Input, bool emitEvents = true)
    {
        Events.Clear();
        Tick++;

        // Super Freeze halts both fighters, projectiles, cooldowns, and round timer.
        if (SuperFreezeFrames > 0)
        {
            P1.Buffer.Push(new InputFrame(P1.BufferTick, p1Input.MoveX, p1Input.MoveY, p1Input.Pressed, p1Input.Held, p1Input.Released));
            P2.Buffer.Push(new InputFrame(P2.BufferTick, p2Input.MoveX, p2Input.MoveY, p2Input.Pressed, p2Input.Held, p2Input.Released));
            SuperFreezeFrames--;
            return;
        }

        bool shouldStepCombat = MatchFlowController.TryStepPhaseGate(
            ref Match, ref P1, ref P2, ref Projectiles, ref _roundTimerFrames, ref _superFreezeFrames,
            Arena, Stats, Mode, BossConfig, ref Events, emitEvents, Tick, out bool roundResetTriggered, P2Stats);
        if (roundResetTriggered)
        {
            AiP1 = default;
            AiP2 = default;
            return;
        }
        if (!shouldStepCombat)
        {
            if (Match.Phase is MatchPhase.RoundEnd or MatchPhase.MatchEnd)
            {
                CombatHFSM.StepPoseOnly(ref P1, Arena, Stats, Mode);
                CombatHFSM.StepPoseOnly(ref P2, Arena, P2Stats, Mode);
            }
            return;
        }

        if (Match.Phase == MatchPhase.Fighting && Match.BattleMode != BattleMode.Training && RoundTimerFrames > 0)
            RoundTimerFrames--;

        bool isBossActive = Match.BattleMode == BattleMode.PvEBoss && BossConfig is not null;
        FixedInt p2DmgMult = isBossActive && Match.BossPhase >= 2 ? BossConfig!.Phase2DamageMultiplier : FixedInt.One;
        FixedInt p2QiMult = isBossActive ? BossConfig!.QiGainMultiplier : FixedInt.One;
        FixedInt p2CdScale = isBossActive && Match.BossPhase >= 2 ? BossConfig!.Phase2CooldownScale : FixedInt.One;

        var p1PrevPos = P1.Position;
        var p2PrevPos = P2.Position;
        CombatHFSM.Step(ref P1, p1Input, Arena, Stats, Moveset, ProjectileCatalog, ref Projectiles,
            ref _nextProjectileInstanceId, Mode, ref _nextMoveInstanceId, ref Events, emitEvents, Tick, out int sf1, opponentPosition: p2PrevPos);
        CombatHFSM.Step(ref P2, p2Input, Arena, P2Stats, P2Moveset, ProjectileCatalog, ref Projectiles,
            ref _nextProjectileInstanceId, Mode, ref _nextMoveInstanceId, ref Events, emitEvents, Tick, out int sf2, p2CdScale, opponentPosition: p1PrevPos);

        int maxSf = System.Math.Max(sf1, sf2);
        if (maxSf > 0)
            SuperFreezeFrames = maxSf;

        MeleeCombatResolver.ResolvePushboxes(ref P1, ref P2, Arena, Stats.Pushbox);
        CharacterMotor.EnforceMaxSeparation(ref P1, ref P2, Arena, Stats.Pushbox);

        // Melee Clash MUST run BEFORE Melee Hitbox vs Hurtbox damage resolution.
        var clash = MeleeCombatResolver.ResolveMeleeClash(ref P1, ref P2, Moveset, ref Events, emitEvents, Tick, P2Moveset);
        if (clash != ClashResult.BothClashed)
            MeleeCombatResolver.ResolveMeleeHits(ref P1, ref P2, Arena, Stats, Moveset, Mode, ref Events, emitEvents, Tick, p2DmgMult, p2QiMult, P2Stats, P2Moveset);

        ProjectileSystem.StepAll(ref Projectiles, ref P1, ref P2, Arena, Stats, ProjectileCatalog, Mode, ref Events, emitEvents, Tick, p2DmgMult);

        MatchFlowController.CheckBossPhaseTransition(ref Match, ref P1, ref P2, ref _superFreezeFrames, Arena, Stats.Pushbox, BossConfig, ref Events, emitEvents, Tick);
        MatchFlowController.CheckCombatEndOrTraining(ref Match, ref P1, ref P2, RoundTimerFrames, ref Events, emitEvents, Tick, TrainingAutoRegen, TrainingAlwaysMaxQi);
    }

    /// <summary>Cleanly repositions fighters for Training Room resets without breaking determinism.</summary>
    public void ResetTrainingPositions(TrainingResetPreset preset)
    {
        var ms = Stats.GetStats(Mode);
        var halfW = Stats.Pushbox.Width / 2;
        var margin = FixedInt.FromDecimal(0.3m);
        var spacing = FixedInt.FromDecimal(2.6m);

        var p1Spawn = Arena.SpawnP1;
        var p2Spawn = Arena.SpawnP2;
        if (preset == TrainingResetPreset.LeftCorner)
        {
            var p2X = Arena.Bounds.LeftX + halfW + margin;
            p2Spawn = new SpawnPoint(new FixedVec2(p2X, Arena.Bounds.FloorY), 1);
            p1Spawn = new SpawnPoint(new FixedVec2(p2X + spacing, Arena.Bounds.FloorY), -1);
        }
        else if (preset == TrainingResetPreset.RightCorner)
        {
            var p2X = Arena.Bounds.RightX - halfW - margin;
            p2Spawn = new SpawnPoint(new FixedVec2(p2X, Arena.Bounds.FloorY), -1);
            p1Spawn = new SpawnPoint(new FixedVec2(p2X - spacing, Arena.Bounds.FloorY), 1);
        }

        MatchFlowController.ResetFighterForRound(ref P1, 0, in p1Spawn, in ms, 0, TrainingAlwaysMaxQi ? ms.MaxQi : P1.Qi);
        MatchFlowController.ResetFighterForRound(ref P2, 1, in p2Spawn, in ms, 0, P2.Qi);
        Projectiles.Clear();
        Events.Clear();
        AiP1 = default;
        AiP2 = default;
        _superFreezeFrames = 0;
        Match.TrainingIdleTicksP1 = 0;
        Match.TrainingIdleTicksP2 = 0;
    }

    /// <summary>Returns P1 frame advantage over P2 (positive = P1 acts first, negative = P2 acts first).</summary>
    public int GetFrameAdvantage()
        => GetRemainingRecovery(in P2) - GetRemainingRecovery(in P1);

    private int GetRemainingRecovery(in FighterState f)
    {
        return f.State switch
        {
            FighterStateId.Hitstun or FighterStateId.AirHitstun => System.Math.Max(0, f.HitstunFrames) + System.Math.Max(0, f.HitstopFrames),
            FighterStateId.Blockstun => System.Math.Max(0, f.BlockstunFrames) + System.Math.Max(0, f.HitstopFrames),
            FighterStateId.GuardBreak => System.Math.Max(0, f.GuardBreakFrames) + System.Math.Max(0, f.HitstopFrames),
            FighterStateId.ParryWhiff => System.Math.Max(0, f.ParryTimer),
            FighterStateId.Move when (f.PlayerIndex == 1 ? P2Moveset : Moveset).TryGetMove(f.CurrentMoveId, out var m) && m is not null
                => System.Math.Max(0, m.TotalFrames - f.StateFrame) + System.Math.Max(0, f.HitstopFrames),
            _ => 0
        };
    }

    public GameStateSnapshot SaveSnapshot() => new()
    {
        SimulationTick = Tick,
        RoundTimerFrames = RoundTimerFrames,
        SuperFreezeFrames = SuperFreezeFrames,
        RngState = RngState,
        MoveInstanceCounter = _nextMoveInstanceId,
        ProjectileInstanceCounter = _nextProjectileInstanceId,
        Match = Match,
        AiP1 = AiP1,
        AiP2 = AiP2,
        P1 = P1,
        P2 = P2,
        Projectiles = Projectiles
    };

    public void LoadSnapshot(in GameStateSnapshot snapshot)
    {
        Tick = snapshot.SimulationTick;
        RoundTimerFrames = snapshot.RoundTimerFrames;
        SuperFreezeFrames = snapshot.SuperFreezeFrames;
        RngState = snapshot.RngState;
        _nextMoveInstanceId = snapshot.MoveInstanceCounter;
        _nextProjectileInstanceId = snapshot.ProjectileInstanceCounter;
        Match = snapshot.Match;
        AiP1 = snapshot.AiP1;
        AiP2 = snapshot.AiP2;
        P1 = snapshot.P1;
        P2 = snapshot.P2;
        Projectiles = snapshot.Projectiles;
        Events.Clear();
    }

    public ulong ComputeStateHash()
    {
        var snapshot = SaveSnapshot();
        return StateHasher.Compute(in snapshot);
    }

    public void HotReload(
        ArenaData arena,
        CharacterStatsData stats,
        MovesetData moveset,
        ProjectileCatalogData? projectileCatalog = null,
        AiProfileCatalogData? aiProfiles = null,
        BossConfigData? bossConfig = null,
        CharacterStatsData? p2Stats = null,
        MovesetData? p2Moveset = null)
    {
        Arena = arena;
        Stats = stats;
        Moveset = moveset;
        P2Stats = p2Stats ?? stats;
        P2Moveset = p2Moveset ?? moveset;
        if (projectileCatalog is not null)
            ProjectileCatalog = projectileCatalog;
        if (aiProfiles is not null)
            AiProfiles = aiProfiles;
        if (bossConfig is not null)
            BossConfig = bossConfig;

        var ms = Stats.GetStats(Mode);
        var ms2 = P2Stats.GetStats(Mode);
        ApplyReloadLimits(ref P1, ms, 0);
        int bossMaxHp = Match.BattleMode == BattleMode.PvEBoss && BossConfig is not null ? BossConfig.MaxHp : 0;
        ApplyReloadLimits(ref P2, ms2, bossMaxHp);
    }

    public FighterDebugView GetFighterDebugView(int index)
    {
        ref readonly var f = ref (index == 0 ? ref P1 : ref P2);
        var fStats = index == 1 ? P2Stats : Stats;
        var fMoves = index == 1 ? P2Moveset : Moveset;
        var stateLabel = f.State == FighterStateId.Move && f.CurrentMoveId != 0
            ? Registry.GetName(f.CurrentMoveId)
            : f.State.ToString().ToLowerInvariant();
        var animStateName = f.State == FighterStateId.Move && fMoves.TryGetMove(f.CurrentMoveId, out var animMove) && animMove is not null
            ? Registry.GetName(animMove.AnimStateId)
            : stateLabel;

        var hitboxes = new List<FixedRect>();
        if (f.State == FighterStateId.Move && fMoves.TryGetMove(f.CurrentMoveId, out var move) && move is not null)
        {
            foreach (var ev in move.TimelineEvents)
                if (ev.Type == TimelineEventType.Hitbox && f.StateFrame >= ev.StartFrame && f.StateFrame <= ev.EndFrame)
                    hitboxes.Add(FixedRect.FromBoxDef(f.Position, f.Facing, ev.Box));
        }

        return new FighterDebugView
        {
            PlayerIndex = index, Position = f.Position, Facing = f.Facing, StateLabel = stateLabel,
            StateFrame = f.StateFrame, AnimStateName = animStateName,
            Hp = f.Hp, MaxHp = f.MaxHp, Qi = f.Qi, MaxQi = f.MaxQi,
            GuardHp = f.GuardHp, MaxGuard = f.MaxGuard, ComboCount = f.ComboCount, JuggleHits = f.JuggleHits,
            HitstopFrames = f.HitstopFrames, IsInvulnerable = f.IsInvulnerable,
            Pushbox = FixedRect.FromBoxDef(f.Position, f.Facing, fStats.Pushbox),
            Hurtbox = FixedRect.FromBoxDef(f.Position, f.Facing, fStats.DefaultHurtbox),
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

    private static void ApplyReloadLimits(ref FighterState f, in CombatModeStats ms, int maxHpOverride)
    {
        int maxHp = maxHpOverride > 0 ? maxHpOverride : ms.MaxHp;
        f.MaxHp = maxHp;
        f.MaxQi = ms.MaxQi;
        f.MaxGuard = ms.GuardMax;
        if (f.Hp > maxHp) f.Hp = maxHp;
        if (f.Qi > ms.MaxQi) f.Qi = ms.MaxQi;
        var maxG = FixedInt.FromInt(ms.GuardMax);
        if (f.GuardHp > maxG) f.GuardHp = maxG;
    }
}
