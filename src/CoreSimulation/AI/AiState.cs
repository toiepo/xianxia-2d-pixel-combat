using CoreSimulation.Input;

namespace CoreSimulation.AI;

/// <summary>
/// Pure value-type state for DeterministicAiController (zero heap allocation, included in GameStateSnapshot).
/// </summary>
public struct AiControllerState
{
    public int ReactionTimer;
    public int DecisionTimer;
    public int ActionHoldFrames;
    public sbyte DesiredMoveX;
    public sbyte DesiredMoveY;
    public InputButtons DesiredHeldButtons;
    public InputButtons PreviousButtons;
    public int LastObservedOppMoveInstanceId;
    public int PendingThreatTimer;
    public bool PendingGuard;
    public bool PendingParry;
    public bool PendingJumpEvade;
    public bool HasBeenHitOnce;
}
