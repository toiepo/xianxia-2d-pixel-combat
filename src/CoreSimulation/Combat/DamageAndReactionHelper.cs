using CoreSimulation.Data.Models;
using CoreSimulation.Events;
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
        bool isParryable,
        ref SimulationEventBuffer events,
        bool emitEvents,
        int currentTick,
        ushort hitSfxId = 0,
        bool applyCornerPushback = false,
        ArenaData? arena = null,
        BoxDef pushbox = default,
        FixedInt qiGainMultiplier = default,
        FixedInt guardPushbackMult = default,
        FixedInt guardDamageMult = default,
        MovesetData? defenderMoveset = null)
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

            if (emitEvents)
            {
                events.TryAdd(new SimulationEvent
                {
                    Type = SimulationEventType.Parry,
                    Tick = currentTick,
                    ActorIndex = defender.PlayerIndex,
                    TargetIndex = attacker.PlayerIndex,
                    X = defender.Position.X,
                    Y = defender.Position.Y + FixedInt.One,
                    DurationFrames = 4
                });
            }
            return HitOutcome.Parried;
        }

        // 2. 360-degree Guard check.
        bool isGuarding = defender.State is FighterStateId.Guard or FighterStateId.Blockstun;
        if (isGuarding && !isUnblockable)
        {
            var gPushMult = guardPushbackMult.Raw > 0 ? guardPushbackMult : FixedInt.One;
            var gDmgMult = guardDamageMult.Raw > 0 ? guardDamageMult : FixedInt.One;
            var effGuardDmg = FixedInt.FromInt(guardDamage) * gDmgMult;
            var effKbX = knockback.X * gPushMult;

            defender.Hp = System.Math.Max(0, defender.Hp - chipDamage);
            defender.GuardHp -= effGuardDmg;
            attacker.HitstopFrames = hitstopFrames;
            defender.HitstopFrames = hitstopFrames;
            defender.Velocity = new FixedVec2(effKbX * hitFacing, FixedInt.Zero);
            TryApplyCornerPushback(ref attacker, in defender, hitFacing, effKbX, applyCornerPushback, arena, in pushbox);

            bool broke = defender.GuardHp <= FixedInt.Zero;
            if (broke)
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

            if (emitEvents)
            {
                events.TryAdd(new SimulationEvent
                {
                    Type = SimulationEventType.Block,
                    Tick = currentTick,
                    ActorIndex = attacker.PlayerIndex,
                    TargetIndex = defender.PlayerIndex,
                    X = defender.Position.X,
                    Y = defender.Position.Y + FixedInt.One,
                    Value = chipDamage,
                    DurationFrames = hitstopFrames
                });
                if (broke)
                {
                    events.TryAdd(new SimulationEvent
                    {
                        Type = SimulationEventType.GuardBreak,
                        Tick = currentTick,
                        ActorIndex = attacker.PlayerIndex,
                        TargetIndex = defender.PlayerIndex,
                        X = defender.Position.X,
                        Y = defender.Position.Y + FixedInt.One,
                        DurationFrames = defenderStats.GuardBreakStunFrames
                    });
                }
            }

            return HitOutcome.Blocked;
        }

        // 3. Clean hit with combo damage scaling (-10% per prior hit, floor 30%).
        var scale = GetDamageScalingFactor(defender.ComboCount);
        var scaledDamage = FixedInt.FromInt(baseDamage) * scale * attackerStats.DamageMultiplier;
        int finalDamage = scaledDamage.ToIntTruncated();

        int scaledQi = qiGainMultiplier.Raw > 0
            ? (FixedInt.FromInt(qiGain) * qiGainMultiplier).ToIntTruncated()
            : qiGain;
        defender.Hp = System.Math.Max(0, defender.Hp - finalDamage);
        defender.ComboCount++;
        attacker.Qi = System.Math.Min(attacker.MaxQi, attacker.Qi + scaledQi);

        attacker.HitstopFrames = hitstopFrames;
        defender.HitstopFrames = hitstopFrames;

        // Super Armor: absorb hit reaction within [ArmorStartFrame, ArmorEndFrame] while ArmorHitsRemaining > 0.
        bool absorbedByArmor = false;
        if (defender.State == FighterStateId.Move && defender.ArmorHitsRemaining > 0 && defenderMoveset is not null &&
            defenderMoveset.TryGetMove(defender.CurrentMoveId, out var dMove) && dMove is not null &&
            defender.StateFrame >= dMove.ArmorStartFrame && defender.StateFrame <= dMove.ArmorEndFrame)
        {
            defender.ArmorHitsRemaining--;
            absorbedByArmor = true;
        }

        if (!absorbedByArmor)
        {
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
                TryApplyCornerPushback(ref attacker, in defender, hitFacing, knockback.X, applyCornerPushback, arena, in pushbox);
            }
        }

        if (emitEvents)
        {
            events.TryAdd(new SimulationEvent
            {
                Type = SimulationEventType.Hit,
                Tick = currentTick,
                ActorIndex = attacker.PlayerIndex,
                TargetIndex = defender.PlayerIndex,
                AssetId = hitSfxId,
                X = defender.Position.X,
                Y = defender.Position.Y + FixedInt.One,
                Value = finalDamage,
                DurationFrames = hitstopFrames
            });
        }

        return HitOutcome.Hit;
    }

    private static void TryApplyCornerPushback(
        ref FighterState attacker,
        in FighterState defender,
        sbyte hitFacing,
        FixedInt knockbackX,
        bool enabled,
        ArenaData? arena,
        in BoxDef pushbox)
    {
        if (!enabled || arena is null || knockbackX <= FixedInt.Zero)
            return;

        var halfW = pushbox.Width / 2;
        var eps = FixedInt.FromRaw(50); // 0.05 logical units tolerance
        bool atWall = hitFacing > 0
            ? defender.Position.X >= arena.Bounds.RightX - halfW - eps
            : defender.Position.X <= arena.Bounds.LeftX + halfW + eps;

        if (atWall)
            attacker.Velocity = new FixedVec2(-(knockbackX * hitFacing), attacker.Velocity.Y);
    }
}
