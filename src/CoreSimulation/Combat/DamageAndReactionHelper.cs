using CoreSimulation.Data.Models;
using CoreSimulation.Math;

namespace CoreSimulation.Combat;

public enum HitOutcome : byte
{
    Ignored = 0,
    Hit = 1,
    Blocked = 2,
    Parried = 3
}

/// <summary>
/// Shared combat resolution for both melee hitboxes and projectiles:
/// Parry, 360-degree Guard/Chip/GuardBreak, Damage Scaling (-10%/hit, floor 30%),
/// and AirHitstun Juggle Decay.
/// </summary>
public static class DamageAndReactionHelper
{
    public const int ParryQiBonus = 15;
    public const int ParrySuccessDurationFrames = 14;
    public const int ParrySuccessCancelFrame = 4;

    public static FixedInt GetDamageScalingFactor(int comboCountBeforeHit)
    {
        // 1.00 - 0.10 * comboCountBeforeHit, floored at 0.30 (raw 300).
        int raw = 1000 - comboCountBeforeHit * 100;
        if (raw < 300) raw = 300;
        return FixedInt.FromRaw(raw);
    }

    public static HitOutcome ApplyHit(
        ref FighterState attacker,
        ref FighterState defender,
        in CombatModeStats attackerStats,
        in CombatModeStats defenderStats,
        sbyte hitFacing,
        int baseDamage,
        int qiGain,
        int hitstunFrames,
        int blockstunFrames,
        int hitstopFrames,
        int chipDamage,
        int guardDamage,
        FixedVec2 knockback,
        bool launch,
        bool isUnblockable,
        bool isParryable)
    {
        if (defender.IsInvulnerable)
            return HitOutcome.Ignored;

        // 1. Parry window check (takes precedence over normal Guard).
        if (defender.State == FighterStateId.ParryWindow && isParryable)
        {
            defender.State = FighterStateId.ParrySuccess;
            defender.StateFrame = 0;
            defender.ParryTimer = ParrySuccessDurationFrames;
            defender.Qi = System.Math.Min(defender.MaxQi, defender.Qi + ParryQiBonus);
            defender.Velocity = FixedVec2.Zero;
            attacker.HitstopFrames = System.Math.Max(attacker.HitstopFrames, 4);
            defender.HitstopFrames = System.Math.Max(defender.HitstopFrames, 4);
            return HitOutcome.Parried;
        }

        // 2. 360-degree Guard check.
        bool isGuarding = defender.State is FighterStateId.Guard or FighterStateId.Blockstun;
        if (isGuarding && !isUnblockable)
        {
            defender.Hp = System.Math.Max(0, defender.Hp - chipDamage);
            defender.GuardHp -= FixedInt.FromInt(guardDamage);
            attacker.HitstopFrames = hitstopFrames;
            defender.HitstopFrames = hitstopFrames;
            defender.Velocity = new FixedVec2(knockback.X * hitFacing, FixedInt.Zero);

            if (defender.GuardHp <= FixedInt.Zero)
            {
                defender.GuardHp = FixedInt.Zero;
                defender.State = FighterStateId.GuardBreak;
                defender.StateFrame = 0;
                defender.GuardBreakFrames = defenderStats.GuardBreakStunFrames;
                defender.CurrentMoveId = 0;
            }
            else
            {
                defender.State = FighterStateId.Blockstun;
                defender.StateFrame = 0;
                defender.BlockstunFrames = blockstunFrames;
            }

            return HitOutcome.Blocked;
        }

        // 3. Clean hit with combo damage scaling (-10% per prior hit, floor 30%).
        var scale = GetDamageScalingFactor(defender.ComboCount);
        var scaledDamage = FixedInt.FromInt(baseDamage) * scale * attackerStats.DamageMultiplier;
        int finalDamage = scaledDamage.ToIntTruncated();

        defender.Hp = System.Math.Max(0, defender.Hp - finalDamage);
        defender.ComboCount++;
        attacker.Qi = System.Math.Min(attacker.MaxQi, attacker.Qi + qiGain);

        attacker.HitstopFrames = hitstopFrames;
        defender.HitstopFrames = hitstopFrames;

        defender.CurrentMoveId = 0;
        defender.ContactFlags = MoveContactFlags.None;
        defender.OverrideGravity = false;
        defender.StateFrame = 0;

        var kbX = knockback.X * hitFacing;
        bool shouldLaunch = launch || !defender.IsGrounded;

        if (shouldLaunch)
        {
            defender.JuggleHits++;
            // Juggle Decay: reduce hitstun on repeated air hits (floor 4 frames).
            int decayedHitstun = System.Math.Max(4, hitstunFrames - (defender.JuggleHits - 1) * 2);
            defender.State = FighterStateId.AirHitstun;
            defender.HitstunFrames = decayedHitstun;
            defender.IsGrounded = false;
            defender.Velocity = new FixedVec2(kbX, knockback.Y);
        }
        else
        {
            defender.State = FighterStateId.Hitstun;
            defender.HitstunFrames = hitstunFrames;
            defender.Velocity = new FixedVec2(kbX, FixedInt.Zero);
        }

        return HitOutcome.Hit;
    }
}
