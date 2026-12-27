namespace CoreSimulation.Simulation;

public enum BattleMode : byte
{
    PvPLocal = 0,
    PvEBoss = 1,
    Training = 2
}

public enum MatchPhase : byte
{
    RoundIntro = 0,
    Fighting = 1,
    KoSlowMo = 2,
    RoundEnd = 3,
    MatchEnd = 4
}

public enum DummyMode : byte
{
    Stand = 0,
    GuardAll = 1,
    GuardAfterFirstHit = 2,
    CounterAttack = 3,
    AiControlled = 4
}

public enum TrainingResetPreset : byte
{
    Center = 0,
    LeftCorner = 1,
    RightCorner = 2
}

/// <summary>
/// Pure value-type match flow state included in GameStateSnapshot and FNV-1a StateHasher.
/// </summary>
public struct MatchState
{
    public BattleMode BattleMode;
    public MatchPhase Phase;
    public int RoundNumber;
    public int P1RoundsWon;
    public int P2RoundsWon;
    public int PhaseTimer;
    public int KoSlowMoCounter;
    public int LastRoundWinner;
    public int MatchWinner;
    public int BossPhase;
    public bool BossPhase2Triggered;
    public int TrainingIdleTicksP1;
    public int TrainingIdleTicksP2;
    public bool EnableRoundIntro;
}
