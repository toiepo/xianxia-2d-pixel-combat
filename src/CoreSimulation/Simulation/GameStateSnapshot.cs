using CoreSimulation.AI;
using CoreSimulation.Combat;

namespace CoreSimulation.Simulation;

/// <summary>
/// Zero-allocation fixed-size snapshot capturing all mutable simulation state
/// for Input Replay, Headless Determinism Testing, and future Rollback Netcode.
/// </summary>
public struct GameStateSnapshot
{
    public int SimulationTick;
    public int RoundTimerFrames;
    public int SuperFreezeFrames;
    public uint RngState;
    public int MoveInstanceCounter;
    public int ProjectileInstanceCounter;
    public MatchState Match;
    public AiControllerState AiP1;
    public AiControllerState AiP2;
    public FighterState P1;
    public FighterState P2;
    public ProjectilePool Projectiles;
}
