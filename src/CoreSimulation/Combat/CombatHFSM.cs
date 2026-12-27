using CoreSimulation.Data.Models;
using CoreSimulation.Input;
using CoreSimulation.Math;

namespace CoreSimulation.Combat;

/// <summary>
/// Basic CombatHFSM: Locomotion (idle/run/jump_up/fall), Action (dash built-in + moveset.json),
/// and Reaction (hitstun). InputBuffer records inputs even during Hitstop.
/// </summary>
public static class CombatHFSM
{
    public static void Step(
        ref FighterState fighter,
        in InputFrame input,
        int currentTick,
        ArenaData arena,
        CharacterStatsData statsData,
        MovesetData moveset,
        CombatMode mode,
        ref int nextMoveInstanceId)
    {
        var stats = statsData.GetStats(mode);

        // Advance logical buffer clock only when NOT frozen in hitstop so inputs pressed
        // during hitstop stay valid for 5 active frames after hitstop ends.
        if (fighter.HitstopFrames <= 0)
            fighter.BufferTick++;

        var bufferedFrame = new InputFrame(
            fighter.BufferTick,
            input.MoveX,
            input.MoveY,
            input.Pressed,
            input.Held,
            input.Released);
        fighter.Buffer.Push(bufferedFrame);

        if (fighter.HitstopFrames > 0)
        {
            fighter.HitstopFrames--;
            return;
        }

        int bufferTick = fighter.BufferTick;

        if (fighter.DashCooldown > 0)
            fighter.DashCooldown--;

        fighter.IgnorePushbox = false;
        fighter.IsInvulnerable = false;
        fighter.OverrideGravity = false;

        switch (fighter.State)
        {
            case FighterStateId.Hitstun:
                StepHitstun(ref fighter, input, arena, statsData.Pushbox, stats);
                break;

            case FighterStateId.Dash:
                StepDash(ref fighter, input, arena, statsData.Pushbox, stats);
                break;

            case FighterStateId.Move:
                StepMove(ref fighter, input, bufferTick, arena, statsData.Pushbox, stats, moveset, ref nextMoveInstanceId);
                break;

            default:
                StepLocomotion(ref fighter, input, bufferTick, arena, statsData.Pushbox, stats, moveset, ref nextMoveInstanceId);
                break;
        }
    }

    private static void StepHitstun(
        ref FighterState fighter,
        in InputFrame input,
        ArenaData arena,
        in BoxDef pushbox,
        in CombatModeStats stats)
    {
        fighter.StateFrame++;
        CharacterMotor.Step(ref fighter, input, arena, pushbox, stats, allowHorizontalControl: false);

        if (fighter.HitstunFrames > 0)
            fighter.HitstunFrames--;

        if (fighter.HitstunFrames <= 0 && fighter.IsGrounded)
        {
            fighter.ComboCount = 0;
            fighter.State = FighterStateId.Idle;
            fighter.StateFrame = 0;
        }
    }

    private static void StepDash(
        ref FighterState fighter,
        in InputFrame input,
        ArenaData arena,
        in BoxDef pushbox,
        in CombatModeStats stats)
    {
        fighter.StateFrame++;
        fighter.IsInvulnerable = fighter.StateFrame <= stats.DashIframeFrames;
        fighter.IgnorePushbox = true;
        fighter.OverrideGravity = true;
        fighter.Velocity = new FixedVec2(stats.DashSpeed * fighter.Facing, FixedInt.Zero);

        CharacterMotor.Step(ref fighter, input, arena, pushbox, stats, allowHorizontalControl: false);

        fighter.DashTimer--;
        if (fighter.DashTimer <= 0)
        {
            fighter.Velocity = new FixedVec2(FixedInt.Zero, FixedInt.Zero);
            fighter.State = fighter.IsGrounded ? FighterStateId.Idle : FighterStateId.Fall;
            fighter.StateFrame = 0;
        }
    }

    private static void StepMove(
        ref FighterState fighter,
        in InputFrame input,
        int currentTick,
        ArenaData arena,
        in BoxDef pushbox,
        in CombatModeStats stats,
        MovesetData moveset,
        ref int nextMoveInstanceId)
    {
        if (!moveset.TryGetMove(fighter.CurrentMoveId, out var move) || move is null)
        {
            fighter.State = fighter.IsGrounded ? FighterStateId.Idle : FighterStateId.Fall;
            fighter.CurrentMoveId = 0;
            fighter.StateFrame = 0;
            return;
        }

        fighter.StateFrame++;

        if (TryCancelMove(ref fighter, input, currentTick, stats, moveset, move, ref nextMoveInstanceId))
            return;

        if (fighter.StateFrame >= move.TotalFrames)
        {
            fighter.CurrentMoveId = 0;
            fighter.ContactFlags = MoveContactFlags.None;
            fighter.State = fighter.IsGrounded ? FighterStateId.Idle : FighterStateId.Fall;
            fighter.StateFrame = 0;
            return;
        }

        ApplyTimelineFlagsAndVelocity(ref fighter, move);
        CharacterMotor.Step(ref fighter, input, arena, pushbox, stats, allowHorizontalControl: false);
    }

    private static void StepLocomotion(
        ref FighterState fighter,
        in InputFrame input,
        int currentTick,
        ArenaData arena,
        in BoxDef pushbox,
        in CombatModeStats stats,
        MovesetData moveset,
        ref int nextMoveInstanceId)
    {
        if (input.MoveX != 0)
            fighter.Facing = input.MoveX;

        if (TryStartFromNeutral(ref fighter, input, currentTick, stats, moveset, ref nextMoveInstanceId))
            return;

        CharacterMotor.Step(ref fighter, input, arena, pushbox, stats, allowHorizontalControl: true);

        if (!fighter.IsGrounded)
            fighter.State = fighter.Velocity.Y > FixedInt.Zero ? FighterStateId.JumpUp : FighterStateId.Fall;
        else
            fighter.State = FixedInt.Abs(fighter.Velocity.X) > FixedInt.Zero ? FighterStateId.Run : FighterStateId.Idle;
        fighter.StateFrame++;
    }

    private static bool TryStartFromNeutral(
        ref FighterState fighter,
        in InputFrame input,
        int currentTick,
        in CombatModeStats stats,
        MovesetData moveset,
        ref int nextMoveInstanceId)
    {
        var allowed = InputButtons.Dash | InputButtons.Attack | InputButtons.Skill1 | InputButtons.Skill2 | InputButtons.Ultimate | InputButtons.Jump;
        if (!fighter.Buffer.TryPeekBest(currentTick, allowed, out var best))
            return false;

        if (best == InputButtons.Dash && fighter.DashCooldown <= 0)
        {
            fighter.Buffer.ConsumeButton(InputButtons.Dash);
            StartDash(ref fighter, input, stats);
            return true;
        }

        if (best == InputButtons.Jump)
        {
            if (fighter.IsGrounded || fighter.CoyoteTimer > 0)
            {
                fighter.Buffer.ConsumeButton(InputButtons.Jump);
                fighter.Velocity = new FixedVec2(fighter.Velocity.X, stats.JumpForce);
                fighter.IsGrounded = false;
                fighter.CoyoteTimer = 0;
                fighter.JumpsUsed = 1;
                fighter.State = FighterStateId.JumpUp;
                fighter.StateFrame = 0;
                return true;
            }

            int effectiveUsed = fighter.JumpsUsed == 0 ? 1 : fighter.JumpsUsed;
            if (effectiveUsed < stats.MaxJumps)
            {
                fighter.Buffer.ConsumeButton(InputButtons.Jump);
                fighter.Velocity = new FixedVec2(fighter.Velocity.X, stats.JumpForce);
                fighter.JumpsUsed = effectiveUsed + 1;
                fighter.State = FighterStateId.JumpUp;
                fighter.StateFrame = 0;
                return true;
            }
        }

        var requiredZone = fighter.IsGrounded ? UsableInFlags.Ground : UsableInFlags.Air;
        foreach (var move in moveset.Moves)
        {
            if (move.IsChainOnly || move.TriggerInput != best) continue;
            if ((move.UsableIn & requiredZone) == 0) continue;

            fighter.Buffer.ConsumeButton(best);
            StartMove(ref fighter, move, ref nextMoveInstanceId);
            return true;
        }

        return false;
    }

    private static bool TryCancelMove(
        ref FighterState fighter,
        in InputFrame input,
        int currentTick,
        in CombatModeStats stats,
        MovesetData moveset,
        MoveData currentMove,
        ref int nextMoveInstanceId)
    {
        var cancel = fighter.ContactFlags.HasFlag(MoveContactFlags.Hit) ? currentMove.CancelRules.OnHit
            : fighter.ContactFlags.HasFlag(MoveContactFlags.Blocked) ? currentMove.CancelRules.OnBlock
            : currentMove.CancelRules.OnWhiff;

        if (cancel is null || fighter.StateFrame < cancel.WindowStart)
            return false;

        InputButtons allowed = cancel.AllowDash && fighter.DashCooldown <= 0 ? InputButtons.Dash : InputButtons.None;
        foreach (var moveId in cancel.IntoMoveIds)
        {
            if (moveset.TryGetMove(moveId, out var target) && target is not null)
                allowed |= target.TriggerInput;
        }

        if (!fighter.Buffer.TryPeekBest(currentTick, allowed, out var best))
            return false;

        if (best == InputButtons.Dash && cancel.AllowDash && fighter.DashCooldown <= 0)
        {
            fighter.Buffer.ConsumeButton(InputButtons.Dash);
            StartDash(ref fighter, input, stats);
            return true;
        }

        var requiredZone = fighter.IsGrounded ? UsableInFlags.Ground : UsableInFlags.Air;
        foreach (var moveId in cancel.IntoMoveIds)
        {
            if (!moveset.TryGetMove(moveId, out var target) || target is null) continue;
            if (target.TriggerInput != best || (target.UsableIn & requiredZone) == 0) continue;

            fighter.Buffer.ConsumeButton(best);
            StartMove(ref fighter, target, ref nextMoveInstanceId);
            return true;
        }

        return false;
    }

    private static void StartDash(ref FighterState fighter, in InputFrame input, in CombatModeStats stats)
    {
        if (input.MoveX != 0) fighter.Facing = input.MoveX;
        fighter.State = FighterStateId.Dash;
        fighter.StateFrame = 0;
        fighter.DashTimer = stats.DashDurationFrames;
        fighter.DashCooldown = stats.DashCooldownFrames;
        fighter.CurrentMoveId = 0;
        fighter.ContactFlags = MoveContactFlags.None;
    }

    private static void StartMove(ref FighterState fighter, MoveData move, ref int nextMoveInstanceId)
    {
        fighter.State = FighterStateId.Move;
        fighter.StateFrame = 0;
        fighter.CurrentMoveId = move.MoveId;
        fighter.MoveInstanceId = nextMoveInstanceId++;
        fighter.ContactFlags = MoveContactFlags.None;
        fighter.Velocity = new FixedVec2(FixedInt.Zero, fighter.IsGrounded ? FixedInt.Zero : fighter.Velocity.Y);
    }

    private static void ApplyTimelineFlagsAndVelocity(ref FighterState fighter, MoveData move)
    {
        foreach (var ev in move.TimelineEvents)
        {
            if (fighter.StateFrame < ev.StartFrame || fighter.StateFrame > ev.EndFrame) continue;
            if (ev.Type == TimelineEventType.Flag)
            {
                if (ev.Flag == FighterFlagKind.Iframe) fighter.IsInvulnerable = true;
                else if (ev.Flag == FighterFlagKind.IgnorePushbox) fighter.IgnorePushbox = true;
            }
            else if (ev.Type == TimelineEventType.Velocity)
            {
                fighter.OverrideGravity = ev.OverrideGravity;
                fighter.Velocity = new FixedVec2(ev.Vx * fighter.Facing, ev.Vy);
            }
        }
    }
}
