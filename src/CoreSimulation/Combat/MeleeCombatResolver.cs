using CoreSimulation.Data.Models;
using CoreSimulation.Math;

namespace CoreSimulation.Combat;

/// <summary>
/// Resolves Pushbox separation and Melee Hitbox vs Hurtbox collisions with (move_instance_id, hit_id)
/// deduplication, hitstop, and knockback.y gating (only when launch == true or target is airborne).
/// </summary>
public static class MeleeCombatResolver
{
    public static void ResolvePushboxes(
        ref FighterState p1,
        ref FighterState p2,
        ArenaData arena,
        in BoxDef pushbox)
    {
        if (p1.IgnorePushbox || p2.IgnorePushbox)
            return;

        var box1 = FixedRect.FromBoxDef(p1.Position, p1.Facing, pushbox);
        var box2 = FixedRect.FromBoxDef(p2.Position, p2.Facing, pushbox);
        if (!box1.Overlaps(box2))
            return;

        var overlapX = box1.OverlapX(box2);
        if (overlapX <= FixedInt.Zero)
            return;

        var push = overlapX / 2;
        var halfW = pushbox.Width / 2;
        var minX = arena.Bounds.LeftX + halfW;
        var maxX = arena.Bounds.RightX - halfW;

        if (p1.Position.X <= p2.Position.X)
        {
            p1.Position = new FixedVec2(FixedInt.Clamp(p1.Position.X - push, minX, maxX), p1.Position.Y);
            p2.Position = new FixedVec2(FixedInt.Clamp(p2.Position.X + push, minX, maxX), p2.Position.Y);
        }
        else
        {
            p1.Position = new FixedVec2(FixedInt.Clamp(p1.Position.X + push, minX, maxX), p1.Position.Y);
            p2.Position = new FixedVec2(FixedInt.Clamp(p2.Position.X - push, minX, maxX), p2.Position.Y);
        }
    }

    public static void ResolveMeleeHits(
        ref FighterState p1,
        ref FighterState p2,
        CharacterStatsData statsData,
        MovesetData moveset,
        CombatMode mode)
    {
        var attackerStats = statsData.GetStats(mode);
        TryApplyHit(ref p1, ref p2, statsData.DefaultHurtbox, attackerStats, moveset, mode);
        TryApplyHit(ref p2, ref p1, statsData.DefaultHurtbox, attackerStats, moveset, mode);
    }

    private static void TryApplyHit(
        ref FighterState attacker,
        ref FighterState defender,
        in BoxDef hurtboxDef,
        in CombatModeStats attackerStats,
        MovesetData moveset,
        CombatMode mode)
    {
        if (attacker.State != FighterStateId.Move || attacker.HitstopFrames > 0)
            return;
        if (defender.IsInvulnerable)
            return;
        if (!moveset.TryGetMove(attacker.CurrentMoveId, out var move) || move is null)
            return;

        var hurtbox = FixedRect.FromBoxDef(defender.Position, defender.Facing, hurtboxDef);
        var moveStats = move.GetStats(mode);

        foreach (var ev in move.TimelineEvents)
        {
            if (ev.Type != TimelineEventType.Hitbox) continue;
            if (attacker.StateFrame < ev.StartFrame || attacker.StateFrame > ev.EndFrame) continue;
            if (defender.HasBeenHitBy(attacker.MoveInstanceId, ev.HitId)) continue;

            var hitbox = FixedRect.FromBoxDef(attacker.Position, attacker.Facing, ev.Box);
            if (!hitbox.Overlaps(hurtbox)) continue;

            defender.RecordHit(attacker.MoveInstanceId, ev.HitId);
            attacker.ContactFlags |= MoveContactFlags.Hit;

            int baseDamage = moveStats.Damage;
            int hitstun = moveStats.HitstunFrames;
            int hitstop = moveStats.HitstopFrames;

            if (ev.Override is not null)
            {
                var modeOverride = mode == CombatMode.Pve ? ev.Override.Pve : ev.Override.Pvp;
                if (modeOverride?.Damage is int ovDmg) baseDamage = ovDmg;
                if (modeOverride?.HitstunFrames is int ovStun) hitstun = ovStun;
                if (modeOverride?.HitstopFrames is int ovStop) hitstop = ovStop;
                if (ev.Override.DamageScale is FixedInt scale)
                    baseDamage = (FixedInt.FromInt(baseDamage) * scale).ToIntTruncated();
            }

            int finalDamage = (FixedInt.FromInt(baseDamage) * attackerStats.DamageMultiplier).ToIntTruncated();
            defender.Hp = System.Math.Max(0, defender.Hp - finalDamage);
            defender.ComboCount++;

            attacker.HitstopFrames = hitstop;
            defender.HitstopFrames = hitstop;

            // Cancel any active move on defender and enter Hitstun.
            defender.State = FighterStateId.Hitstun;
            defender.StateFrame = 0;
            defender.HitstunFrames = hitstun;
            defender.CurrentMoveId = 0;
            defender.ContactFlags = MoveContactFlags.None;
            defender.OverrideGravity = false;

            var kbX = ev.Knockback.X * attacker.Facing;
            // Only apply knockback.y when launch == true or defender is already airborne.
            var kbY = (ev.Launch || !defender.IsGrounded) ? ev.Knockback.Y : FixedInt.Zero;
            if (ev.Launch)
                defender.IsGrounded = false;
            defender.Velocity = new FixedVec2(kbX, kbY);
        }
    }
}
