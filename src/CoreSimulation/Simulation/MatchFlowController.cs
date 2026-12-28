using CoreSimulation.Combat;
using CoreSimulation.Data.Models;
using CoreSimulation.Events;
using CoreSimulation.Math;

namespace CoreSimulation.Simulation;

/// <summary>
/// Manages BO3 round lifecycle, K.O. slow-mo (deterministic step divisor), Time Over ratio comparison,
/// Training auto-regeneration, and 1-time PvE Boss Phase 2 transition.
/// </summary>
public static class MatchFlowController
{
    public const int RoundIntroFrames = 45;
    public const int KoSlowMoFrames = 40;
    public const int KoSlowMoStepDivisor = 4;
    public const int RoundEndFrames = 90;
    public const int RoundsToWin = 2;
    public const int TrainingRegenDelayFrames = 90;
    private static readonly FixedInt BossPhase2PushRange = FixedInt.FromInt(3);
    private static readonly FixedInt BossPhase2PushKbX = FixedInt.FromInt(9);

    public static void InitializeMatch(
        ref MatchState match,
        BattleMode battleMode,
        bool enableRoundIntro)
    {
        match = new MatchState
        {
            BattleMode = battleMode,
            Phase = enableRoundIntro ? MatchPhase.RoundIntro : MatchPhase.Fighting,
            RoundNumber = 1,
            P1RoundsWon = 0,
            P2RoundsWon = 0,
            PhaseTimer = enableRoundIntro ? RoundIntroFrames : 0,
            KoSlowMoCounter = 0,
            LastRoundWinner = -1,
            MatchWinner = -1,
            BossPhase = 1,
            BossPhase2Triggered = false,
            TrainingIdleTicksP1 = 0,
            TrainingIdleTicksP2 = 0,
            EnableRoundIntro = enableRoundIntro
        };
    }

    public static void ResetFighterForRound(ref FighterState fighter, int index, in SpawnPoint spawn, in CombatModeStats ms, int maxHpOverride, int carryQi)
    {
        int maxHp = maxHpOverride > 0 ? maxHpOverride : ms.MaxHp;
        fighter = new FighterState
        {
            PlayerIndex = index,
            Position = spawn.Position,
            Velocity = FixedVec2.Zero,
            Facing = spawn.Facing,
            IsGrounded = true,
            Hp = maxHp,
            MaxHp = maxHp,
            Qi = System.Math.Clamp(carryQi, 0, ms.MaxQi),
            MaxQi = ms.MaxQi,
            GuardHp = FixedInt.FromInt(ms.GuardMax),
            MaxGuard = ms.GuardMax,
            State = FighterStateId.Idle
        };
    }

    public static bool TryStepPhaseGate(
        ref MatchState match,
        ref FighterState p1,
        ref FighterState p2,
        ref ProjectilePool projectiles,
        ref int roundTimerFrames,
        ref int superFreezeFrames,
        ArenaData arena,
        CharacterStatsData stats,
        CombatMode mode,
        BossConfigData? bossConfig,
        ref SimulationEventBuffer events,
        bool emitEvents,
        int currentTick,
        out bool roundResetTriggered,
        CharacterStatsData? p2Stats = null)
    {
        roundResetTriggered = false;
        switch (match.Phase)
        {
            case MatchPhase.RoundIntro:
                if (match.PhaseTimer > 0) match.PhaseTimer--;
                if (match.PhaseTimer <= 0)
                {
                    match.Phase = MatchPhase.Fighting;
                    if (emitEvents)
                    {
                        events.TryAdd(new SimulationEvent
                        {
                            Type = SimulationEventType.RoundStart,
                            Tick = currentTick,
                            ActorIndex = -1,
                            TargetIndex = -1,
                            Value = match.RoundNumber
                        });
                    }
                }
                return false;

            case MatchPhase.Fighting:
                return true;

            case MatchPhase.KoSlowMo:
                match.KoSlowMoCounter++;
                match.PhaseTimer--;
                if (match.PhaseTimer <= 0)
                {
                    EnterRoundEnd(ref match, ref p1, ref p2, DetermineWinnerByHp(in p1, in p2), ref events, emitEvents, currentTick);
                    return false;
                }
                return (match.KoSlowMoCounter % KoSlowMoStepDivisor) == 0;

            case MatchPhase.RoundEnd:
                if (match.PhaseTimer > 0) match.PhaseTimer--;
                if (match.PhaseTimer <= 0)
                {
                    if (match.P1RoundsWon >= RoundsToWin || match.P2RoundsWon >= RoundsToWin)
                    {
                        match.MatchWinner = match.P1RoundsWon >= RoundsToWin ? 0 : 1;
                        match.Phase = MatchPhase.MatchEnd;
                        if (emitEvents)
                        {
                            events.TryAdd(new SimulationEvent
                            {
                                Type = SimulationEventType.MatchEnd,
                                Tick = currentTick,
                                ActorIndex = match.MatchWinner,
                                TargetIndex = -1,
                                Value = match.RoundNumber
                            });
                        }
                    }
                    else
                    {
                        match.RoundNumber++;
                        int p1Qi = p1.Qi / 2;
                        int p2Qi = p2.Qi / 2;
                        var ms = stats.GetStats(mode);
                        var ms2 = (p2Stats ?? stats).GetStats(mode);
                        int bossMaxHp = match.BattleMode == BattleMode.PvEBoss && bossConfig is not null ? bossConfig.MaxHp : 0;
                        ResetFighterForRound(ref p1, 0, arena.SpawnP1, in ms, 0, p1Qi);
                        ResetFighterForRound(ref p2, 1, arena.SpawnP2, in ms2, bossMaxHp, p2Qi);
                        projectiles.Clear();
                        roundTimerFrames = BattleSimulation.DefaultRoundTimerFrames;
                        superFreezeFrames = 0;
                        match.Phase = match.EnableRoundIntro ? MatchPhase.RoundIntro : MatchPhase.Fighting;
                        match.PhaseTimer = match.EnableRoundIntro ? RoundIntroFrames : 0;
                        roundResetTriggered = true;
                        if (!match.EnableRoundIntro && emitEvents)
                        {
                            events.TryAdd(new SimulationEvent
                            {
                                Type = SimulationEventType.RoundStart,
                                Tick = currentTick,
                                ActorIndex = -1,
                                TargetIndex = -1,
                                Value = match.RoundNumber
                            });
                        }
                    }
                }
                return false;

            case MatchPhase.MatchEnd:
                return false;
        }
        return false;
    }

    public static void CheckBossPhaseTransition(
        ref MatchState match,
        ref FighterState p1,
        ref FighterState p2,
        ref int superFreezeFrames,
        ArenaData arena,
        in BoxDef pushbox,
        BossConfigData? bossConfig,
        ref SimulationEventBuffer events,
        bool emitEvents,
        int currentTick)
    {
        if (match.BattleMode != BattleMode.PvEBoss || match.BossPhase2Triggered || bossConfig is null)
            return;
        if (p2.Hp <= 0 || p2.MaxHp <= 0)
            return;

        if ((long)p2.Hp * 100 > (long)p2.MaxHp * bossConfig.Phase2HpThresholdPercent)
            return;

        match.BossPhase = 2;
        match.BossPhase2Triggered = true;
        superFreezeFrames = System.Math.Max(superFreezeFrames, bossConfig.Phase2FreezeFrames);

        // Safe pushback so Phase 2 burst gives player breathing room without leaving arena bounds.
        var distX = FixedInt.Abs(p1.Position.X - p2.Position.X);
        if (distX <= BossPhase2PushRange)
        {
            int dir = p1.Position.X <= p2.Position.X ? -1 : 1;
            p1.Velocity = new FixedVec2(BossPhase2PushKbX * dir, p1.IsGrounded ? FixedInt.Zero : p1.Velocity.Y);
            var halfW = pushbox.Width / 2;
            p1.Position = new FixedVec2(FixedInt.Clamp(p1.Position.X, arena.Bounds.LeftX + halfW, arena.Bounds.RightX - halfW), p1.Position.Y);
        }

        if (emitEvents)
        {
            events.TryAdd(new SimulationEvent
            {
                Type = SimulationEventType.BossPhaseChanged,
                Tick = currentTick,
                ActorIndex = 1,
                TargetIndex = -1,
                X = p2.Position.X,
                Y = p2.Position.Y + FixedInt.One,
                Value = 2,
                DurationFrames = bossConfig.Phase2FreezeFrames
            });
        }
    }

    public static void CheckCombatEndOrTraining(
        ref MatchState match,
        ref FighterState p1,
        ref FighterState p2,
        int roundTimerFrames,
        ref SimulationEventBuffer events,
        bool emitEvents,
        int currentTick,
        bool trainingAutoRegen = true,
        bool trainingAlwaysMaxQi = false)
    {
        if (match.BattleMode == BattleMode.Training)
        {
            if (trainingAlwaysMaxQi)
                p1.Qi = p1.MaxQi;
            UpdateTrainingAutoRegen(ref p1, ref match.TrainingIdleTicksP1, trainingAutoRegen);
            UpdateTrainingAutoRegen(ref p2, ref match.TrainingIdleTicksP2, trainingAutoRegen);
            return;
        }

        if (match.Phase != MatchPhase.Fighting)
            return;

        if (p1.Hp <= 0 || p2.Hp <= 0)
        {
            int winner = DetermineWinnerByHp(in p1, in p2);
            match.Phase = MatchPhase.KoSlowMo;
            match.PhaseTimer = KoSlowMoFrames;
            match.KoSlowMoCounter = 0;
            if (emitEvents)
            {
                events.TryAdd(new SimulationEvent
                {
                    Type = SimulationEventType.Ko,
                    Tick = currentTick,
                    ActorIndex = winner,
                    TargetIndex = winner == 0 ? 1 : (winner == 1 ? 0 : -1),
                    X = winner == 0 ? p2.Position.X : p1.Position.X,
                    Y = winner == 0 ? p2.Position.Y + FixedInt.One : p1.Position.Y + FixedInt.One
                });
            }
            return;
        }

        if (roundTimerFrames <= 0)
            EnterRoundEnd(ref match, ref p1, ref p2, DetermineWinnerByHpRatio(in p1, in p2), ref events, emitEvents, currentTick);
    }

    private static void EnterRoundEnd(
        ref MatchState match,
        ref FighterState p1,
        ref FighterState p2,
        int winner,
        ref SimulationEventBuffer events,
        bool emitEvents,
        int currentTick)
    {
        match.LastRoundWinner = winner;
        if (winner == 0) match.P1RoundsWon++;
        else if (winner == 1) match.P2RoundsWon++;

        if (winner == 0)
        {
            SetPose(ref p1, FighterStateId.Victory);
            SetPose(ref p2, FighterStateId.Defeat);
        }
        else if (winner == 1)
        {
            SetPose(ref p2, FighterStateId.Victory);
            SetPose(ref p1, FighterStateId.Defeat);
        }
        else
        {
            SetPose(ref p1, FighterStateId.Defeat);
            SetPose(ref p2, FighterStateId.Defeat);
        }

        match.Phase = MatchPhase.RoundEnd;
        match.PhaseTimer = RoundEndFrames;
        if (emitEvents)
        {
            events.TryAdd(new SimulationEvent
            {
                Type = SimulationEventType.RoundEnd,
                Tick = currentTick,
                ActorIndex = winner,
                TargetIndex = -1,
                Value = match.RoundNumber
            });
        }
    }

    private static void SetPose(ref FighterState f, FighterStateId pose)
    {
        f.State = pose;
        f.StateFrame = 0;
        f.CurrentMoveId = 0;
        f.HitstopFrames = 0;
        f.Velocity = new FixedVec2(FixedInt.Zero, f.IsGrounded ? FixedInt.Zero : f.Velocity.Y);
    }

    private static void UpdateTrainingAutoRegen(ref FighterState f, ref int idleTicks, bool autoRegen)
    {
        if (f.Hp <= 0) f.Hp = 1;
        if (!autoRegen)
        {
            idleTicks = 0;
            return;
        }
        bool inDistress = f.State is FighterStateId.Hitstun or FighterStateId.AirHitstun
            or FighterStateId.Knockdown or FighterStateId.Blockstun or FighterStateId.GuardBreak;
        if (inDistress)
        {
            idleTicks = 0;
            return;
        }
        idleTicks++;
        if (idleTicks >= TrainingRegenDelayFrames)
        {
            f.Hp = f.MaxHp;
            f.Qi = f.MaxQi;
            f.GuardHp = FixedInt.FromInt(f.MaxGuard);
        }
    }

    private static int DetermineWinnerByHp(in FighterState p1, in FighterState p2)
    {
        bool p1Dead = p1.Hp <= 0;
        bool p2Dead = p2.Hp <= 0;
        if (p1Dead && p2Dead) return -1;
        if (p2Dead) return 0;
        if (p1Dead) return 1;
        return DetermineWinnerByHpRatio(in p1, in p2);
    }

    private static int DetermineWinnerByHpRatio(in FighterState p1, in FighterState p2)
    {
        long p1Score = (long)p1.Hp * System.Math.Max(1, p2.MaxHp);
        long p2Score = (long)p2.Hp * System.Math.Max(1, p1.MaxHp);
        if (p1Score > p2Score) return 0;
        if (p2Score > p1Score) return 1;
        return -1;
    }
}
