using CoreSimulation.Data.Models;
using CoreSimulation.Input;
using CoreSimulation.Math;

namespace CoreSimulation.Combat;

/// <summary>
/// Defense and Reaction state handlers separated from CombatHFSM to keep modules focused and concise.
/// </summary>
internal static class CombatHFSMDefenseAndReaction
{
    public const int GetupDurationFrames = 12;

    public static void StepDefenseOrReaction(
        ref FighterState fighter,
        in InputFrame input,
        ArenaData arena,
        CharacterStatsData statsData,
        in CombatModeStats stats,
        MovesetData moveset,
        CombatMode mode,
        ref int nextMoveInstanceId)
    {
        fighter.StateFrame++;
        switch (fighter.State)
        {
            case FighterStateId.ParryWindow:
                CharacterMotor.Step(ref fighter, input, arena, statsData.Pushbox, stats, allowHorizontalControl: false);
                fighter.ParryTimer--;
                if (!input.IsHeld(InputButtons.Guard))
                {
                    fighter.State = FighterStateId.ParryWhiff;
                    fighter.StateFrame = 0;
                    fighter.ParryTimer = stats.ParryWhiffRecoveryFrames;
                }
                else if (fighter.ParryTimer <= 0)
                {
                    // Holding Guard past ParryWindow transitions smoothly into regular Guard.
                    fighter.State = FighterStateId.Guard;
                    fighter.StateFrame = 0;
                }
                break;

            case FighterStateId.ParryWhiff:
                CharacterMotor.Step(ref fighter, input, arena, statsData.Pushbox, stats, allowHorizontalControl: false);
                if (--fighter.ParryTimer <= 0)
                    ReturnToNeutral(ref fighter);
                break;

            case FighterStateId.ParrySuccess:
                fighter.ParryTimer--;
                if (fighter.StateFrame >= DamageAndReactionHelper.ParrySuccessCancelFrame &&
                    CombatHFSM.TryStartFromNeutral(ref fighter, input, stats, moveset, mode, ref nextMoveInstanceId))
                    return;
                CharacterMotor.Step(ref fighter, input, arena, statsData.Pushbox, stats, allowHorizontalControl: false);
                if (fighter.ParryTimer <= 0)
                    ReturnToNeutral(ref fighter);
                break;

            case FighterStateId.Guard:
                CharacterMotor.Step(ref fighter, input, arena, statsData.Pushbox, stats, allowHorizontalControl: false);
                if (!input.IsHeld(InputButtons.Guard))
                    ReturnToNeutral(ref fighter);
                break;

            case FighterStateId.Blockstun:
                CharacterMotor.Step(ref fighter, input, arena, statsData.Pushbox, stats, allowHorizontalControl: false);
                if (--fighter.BlockstunFrames <= 0)
                {
                    fighter.State = input.IsHeld(InputButtons.Guard)
                        ? FighterStateId.Guard
                        : (fighter.IsGrounded ? FighterStateId.Idle : FighterStateId.Fall);
                    fighter.StateFrame = 0;
                }
                break;

            case FighterStateId.GuardBreak:
                CharacterMotor.Step(ref fighter, input, arena, statsData.Pushbox, stats, allowHorizontalControl: false);
                if (--fighter.GuardBreakFrames <= 0)
                {
                    fighter.GuardHp = FixedInt.FromInt(fighter.MaxGuard);
                    ReturnToNeutral(ref fighter);
                }
                break;

            case FighterStateId.Clash:
                if (TryCancelClash(ref fighter, input, stats))
                    return;
                CharacterMotor.Step(ref fighter, input, arena, statsData.Pushbox, stats, allowHorizontalControl: false);
                if (--fighter.ClashFrames <= 0)
                    ReturnToNeutral(ref fighter);
                break;

            case FighterStateId.Hitstun:
                CharacterMotor.Step(ref fighter, input, arena, statsData.Pushbox, stats, allowHorizontalControl: false);
                if (fighter.HitstunFrames > 0) fighter.HitstunFrames--;
                if (fighter.HitstunFrames <= 0 && fighter.IsGrounded)
                {
                    ResetCombo(ref fighter);
                    ReturnToNeutral(ref fighter);
                }
                break;

            case FighterStateId.AirHitstun:
                CharacterMotor.Step(ref fighter, input, arena, statsData.Pushbox, stats, allowHorizontalControl: false);
                if (fighter.HitstunFrames > 0) fighter.HitstunFrames--;
                // Motor transitions AirHitstun -> Knockdown automatically on landing.
                if (fighter.State == FighterStateId.AirHitstun && fighter.HitstunFrames <= 0)
                {
                    ResetCombo(ref fighter);
                    fighter.State = FighterStateId.Fall;
                    fighter.StateFrame = 0;
                }
                break;

            case FighterStateId.Knockdown:
                fighter.Velocity = FixedVec2.Zero;
                if (--fighter.KnockdownFrames <= 0)
                {
                    ResetCombo(ref fighter);
                    fighter.State = FighterStateId.Getup;
                    fighter.StateFrame = 0;
                    fighter.GetupFrames = GetupDurationFrames;
                    fighter.WakeupInvulnFrames = stats.WakeupInvulnFrames;
                    fighter.IsInvulnerable = stats.WakeupInvulnFrames > 0;
                }
                break;

            case FighterStateId.Getup:
                fighter.Velocity = FixedVec2.Zero;
                if (--fighter.GetupFrames <= 0)
                    ReturnToNeutral(ref fighter);
                break;
        }
    }

    private static bool TryCancelClash(ref FighterState fighter, in InputFrame input, in CombatModeStats stats)
    {
        var allowed = InputButtons.Guard | (fighter.DashCooldown <= 0 ? InputButtons.Dash : InputButtons.None);
        if (!fighter.Buffer.TryPeekBest(fighter.BufferTick, allowed, out var best))
            return false;

        if (best == InputButtons.Guard)
        {
            fighter.Buffer.ConsumeButton(InputButtons.Guard);
            fighter.State = FighterStateId.ParryWindow;
            fighter.StateFrame = 0;
            fighter.ParryTimer = stats.ParryWindowFrames;
            return true;
        }

        if (best == InputButtons.Dash && fighter.DashCooldown <= 0)
        {
            fighter.Buffer.ConsumeButton(InputButtons.Dash);
            CombatHFSM.StartDash(ref fighter, input, stats);
            return true;
        }

        return false;
    }

    private static void ResetCombo(ref FighterState fighter)
    {
        fighter.ComboCount = 0;
        fighter.JuggleHits = 0;
    }

    private static void ReturnToNeutral(ref FighterState fighter)
    {
        fighter.State = fighter.IsGrounded ? FighterStateId.Idle : FighterStateId.Fall;
        fighter.StateFrame = 0;
    }
}
