using CoreSimulation.Data.Models;
using CoreSimulation.Events;
using CoreSimulation.Math;

namespace CoreSimulation.Combat;

public enum ClashResult : byte
{
    None = 0,
    BothClashed = 1,
    P1Won = 2,
    P2Won = 3
}

/// <summary>
/// Resolves Pushboxes, Melee Clash (checked BEFORE damage), and Melee Hitbox vs Hurtbox collisions.
/// </summary>
public static class MeleeCombatResolver
{
    public const int ClashHitstopFrames = 6;
    public const int ClashDurationFrames = 12;
    private static readonly FixedInt ClashPushbackX = FixedInt.FromInt(5);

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
            var p1Desired = p1.Position.X - push;
            var p2Desired = p2.Position.X + push;
            var p1Clamped = FixedInt.Clamp(p1Desired, minX, maxX);
            var p2Clamped = FixedInt.Clamp(p2Desired, minX, maxX);
            // Transfer any wall-blocked push distance to the other fighter so corner overlaps separate in 1 tick.
            var p1Overflow = p1Clamped - p1Desired; // >= 0 when hit left wall
            var p2Overflow = p2Clamped - p2Desired; // <= 0 when hit right wall
            p1.Position = new FixedVec2(FixedInt.Clamp(p1Clamped + p2Overflow, minX, maxX), p1.Position.Y);
            p2.Position = new FixedVec2(FixedInt.Clamp(p2Clamped + p1Overflow, minX, maxX), p2.Position.Y);
        }
        else
        {
            var p2Desired = p2.Position.X - push;
            var p1Desired = p1.Position.X + push;
            var p2Clamped = FixedInt.Clamp(p2Desired, minX, maxX);
            var p1Clamped = FixedInt.Clamp(p1Desired, minX, maxX);
            var p2Overflow = p2Clamped - p2Desired;
            var p1Overflow = p1Clamped - p1Desired;
            p2.Position = new FixedVec2(FixedInt.Clamp(p2Clamped + p1Overflow, minX, maxX), p2.Position.Y);
            p1.Position = new FixedVec2(FixedInt.Clamp(p1Clamped + p2Overflow, minX, maxX), p1.Position.Y);
        }
    }

    public static ClashResult ResolveMeleeClash(
        ref FighterState p1,
        ref FighterState p2,
        MovesetData moveset,
        ref SimulationEventBuffer events,
        bool emitEvents,
        int currentTick,
        MovesetData? p2Moveset = null)
    {
        var m2Set = p2Moveset ?? moveset;
        if (p1.State != FighterStateId.Move || p2.State != FighterStateId.Move)
            return ClashResult.None;
        if (p1.HitstopFrames > 0 || p2.HitstopFrames > 0)
            return ClashResult.None;
        if (!moveset.TryGetMove(p1.CurrentMoveId, out var m1) || m1 is null) return ClashResult.None;
        if (!m2Set.TryGetMove(p2.CurrentMoveId, out var m2) || m2 is null) return ClashResult.None;

        if (!ActiveHitboxesOverlap(in p1, m1, in p2, m2))
            return ClashResult.None;

        if (m1.ClashPriority == m2.ClashPriority)
        {
            int dir = p1.Position.X <= p2.Position.X ? -1 : 1;
            EnterClash(ref p1, ClashPushbackX * dir);
            EnterClash(ref p2, ClashPushbackX * -dir);
            if (emitEvents)
            {
                events.TryAdd(new SimulationEvent
                {
                    Type = SimulationEventType.Clash,
                    Tick = currentTick,
                    ActorIndex = p1.PlayerIndex,
                    TargetIndex = p2.PlayerIndex,
                    X = (p1.Position.X + p2.Position.X) / 2,
                    Y = (p1.Position.Y + p2.Position.Y) / 2 + FixedInt.One,
                    DurationFrames = ClashHitstopFrames
                });
            }
            return ClashResult.BothClashed;
        }

        if (m1.ClashPriority > m2.ClashPriority)
        {
            // P1 wins clash: cancel P2's move so P1's hitbox lands in ResolveMeleeHits.
            p2.CurrentMoveId = 0;
            p2.State = p2.IsGrounded ? FighterStateId.Idle : FighterStateId.Fall;
            p2.StateFrame = 0;
            return ClashResult.P1Won;
        }

        p1.CurrentMoveId = 0;
        p1.State = p1.IsGrounded ? FighterStateId.Idle : FighterStateId.Fall;
        p1.StateFrame = 0;
        return ClashResult.P2Won;
    }

    public static void ResolveMeleeHits(
        ref FighterState p1,
        ref FighterState p2,
        ArenaData arena,
        CharacterStatsData statsData,
        MovesetData moveset,
        CombatMode mode,
        ref SimulationEventBuffer events,
        bool emitEvents,
        int currentTick,
        FixedInt p2DamageMultiplier = default,
        FixedInt p2QiGainMultiplier = default,
        CharacterStatsData? p2StatsData = null,
        MovesetData? p2Moveset = null)
    {
        var p2S = p2StatsData ?? statsData;
        var p2M = p2Moveset ?? moveset;
        var p1Stats = statsData.GetStats(mode);
        var p2Base = p2S.GetStats(mode);
        var p2Stats = p2DamageMultiplier.Raw > 0
            ? p2Base with { DamageMultiplier = p2Base.DamageMultiplier * p2DamageMultiplier }
            : p2Base;
        TryApplyHit(ref p1, ref p2, arena, statsData.Pushbox, p2S.DefaultHurtbox, p1Stats, p2Stats, moveset, p2M, mode, ref events, emitEvents, currentTick, default);
        TryApplyHit(ref p2, ref p1, arena, p2S.Pushbox, statsData.DefaultHurtbox, p2Stats, p1Stats, p2M, moveset, mode, ref events, emitEvents, currentTick, p2QiGainMultiplier);
    }

    private static bool ActiveHitboxesOverlap(
        in FighterState p1, MoveData m1,
        in FighterState p2, MoveData m2)
    {
        foreach (var e1 in m1.TimelineEvents)
        {
            if (e1.Type != TimelineEventType.Hitbox || p1.StateFrame < e1.StartFrame || p1.StateFrame > e1.EndFrame)
                continue;
            var r1 = FixedRect.FromBoxDef(p1.Position, p1.Facing, e1.Box);

            foreach (var e2 in m2.TimelineEvents)
            {
                if (e2.Type != TimelineEventType.Hitbox || p2.StateFrame < e2.StartFrame || p2.StateFrame > e2.EndFrame)
                    continue;
                var r2 = FixedRect.FromBoxDef(p2.Position, p2.Facing, e2.Box);
                if (r1.Overlaps(r2))
                    return true;
            }
        }
        return false;
    }

    private static void EnterClash(ref FighterState fighter, FixedInt kbX)
    {
        fighter.State = FighterStateId.Clash;
        fighter.StateFrame = 0;
        fighter.ClashFrames = ClashDurationFrames;
        fighter.HitstopFrames = ClashHitstopFrames;
        fighter.CurrentMoveId = 0;
        fighter.ContactFlags = MoveContactFlags.None;
        fighter.Velocity = new FixedVec2(kbX, fighter.IsGrounded ? FixedInt.Zero : fighter.Velocity.Y);
    }

    private static void TryApplyHit(
        ref FighterState attacker,
        ref FighterState defender,
        ArenaData arena,
        in BoxDef pushboxDef,
        in BoxDef hurtboxDef,
        in CombatModeStats attackerStats,
        in CombatModeStats defenderStats,
        MovesetData moveset,
        MovesetData defenderMoveset,
        CombatMode mode,
        ref SimulationEventBuffer events,
        bool emitEvents,
        int currentTick,
        FixedInt attackerQiGainMultiplier = default)
    {
        if (attacker.State != FighterStateId.Move || attacker.HitstopFrames > 0)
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

            int baseDamage = moveStats.Damage;
            int hitstun = moveStats.HitstunFrames;
            int blockstun = moveStats.BlockstunFrames;
            int hitstop = moveStats.HitstopFrames;
            int chip = moveStats.ChipDamage;
            int guardDmg = moveStats.GuardDamage;

            if (ev.Override is not null)
            {
                var ov = mode == CombatMode.Pve ? ev.Override.Pve : ev.Override.Pvp;
                if (ov?.Damage is int d) baseDamage = d;
                if (ov?.HitstunFrames is int hs) hitstun = hs;
                if (ov?.BlockstunFrames is int bs) blockstun = bs;
                if (ov?.HitstopFrames is int hst) hitstop = hst;
                if (ov?.ChipDamage is int cd) chip = cd;
                if (ov?.GuardDamage is int gd) guardDmg = gd;
                if (ev.Override.DamageScale is FixedInt scale)
                    baseDamage = (FixedInt.FromInt(baseDamage) * scale).ToIntTruncated();
            }

            var outcome = DamageAndReactionHelper.ApplyHit(
                ref attacker, ref defender, attackerStats, defenderStats, attacker.Facing,
                baseDamage, moveStats.QiGain, hitstun, blockstun, hitstop, chip, guardDmg,
                ev.Knockback, ev.Launch, move.IsUnblockable, move.IsParryable,
                ref events, emitEvents, currentTick,
                hitSfxId: 0, applyCornerPushback: true, arena: arena, pushbox: pushboxDef,
                qiGainMultiplier: attackerQiGainMultiplier,
                guardPushbackMult: move.GuardPushbackMult,
                guardDamageMult: move.GuardDamageMult,
                defenderMoveset: defenderMoveset);

            if (outcome == HitOutcome.Ignored)
                continue;

            defender.RecordHit(attacker.MoveInstanceId, ev.HitId);
            if (outcome == HitOutcome.Hit)
                attacker.ContactFlags |= MoveContactFlags.Hit;
            else if (outcome == HitOutcome.Blocked)
                attacker.ContactFlags |= MoveContactFlags.Blocked;
        }
    }
}
