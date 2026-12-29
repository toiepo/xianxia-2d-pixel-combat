using CoreSimulation.Data.Models;
using CoreSimulation.Events;
using CoreSimulation.Input;
using CoreSimulation.Math;

namespace CoreSimulation.Combat;

/// <summary>
/// Full CombatHFSM: Locomotion, Dash, data-driven Moves (with Qi/Cooldown/Projectile/SuperFreeze),
/// and delegates Defense/Reaction to CombatHFSMDefenseAndReaction.
/// </summary>
public static class CombatHFSM
{
    public static void Step(
        ref FighterState fighter,
        in InputFrame input,
        ArenaData arena,
        CharacterStatsData statsData,
        MovesetData moveset,
        ProjectileCatalogData projectilesCatalog,
        ref ProjectilePool projectiles,
        ref int nextProjectileInstanceId,
        CombatMode mode,
        ref int nextMoveInstanceId,
        ref SimulationEventBuffer events,
        bool emitEvents,
        int currentTick,
        out int triggeredSuperFreeze,
        FixedInt cooldownScale = default,
        FixedVec2 opponentPosition = default)
    {
        triggeredSuperFreeze = 0;
        var stats = statsData.GetStats(mode);

        // Advance logical buffer clock only when NOT frozen in hitstop.
        if (fighter.HitstopFrames <= 0)
            fighter.BufferTick++;

        fighter.Buffer.Push(new InputFrame(fighter.BufferTick, input.MoveX, input.MoveY, input.Pressed, input.Held, input.Released));

        if (fighter.HitstopFrames > 0)
        {
            fighter.HitstopFrames--;
            return;
        }

        if (fighter.DashCooldown > 0) fighter.DashCooldown--;
        fighter.Cooldowns.TickAll();

        fighter.IgnorePushbox = false;
        fighter.OverrideGravity = false;

        if (fighter.WakeupInvulnFrames > 0)
        {
            fighter.WakeupInvulnFrames--;
            fighter.IsInvulnerable = true;
        }
        else
        {
            fighter.IsInvulnerable = false;
        }

        // Guard regenerates only when NOT in Guard / Blockstun / GuardBreak.
        if (fighter.State is not (FighterStateId.Guard or FighterStateId.Blockstun or FighterStateId.GuardBreak))
        {
            var maxGuard = FixedInt.FromInt(fighter.MaxGuard);
            if (fighter.GuardHp < maxGuard)
                fighter.GuardHp = FixedInt.Min(maxGuard, fighter.GuardHp + stats.GuardRegenPerSec.PerTick());
        }

        switch (fighter.State)
        {
            case FighterStateId.Victory or FighterStateId.Defeat:
                fighter.StateFrame++;
                fighter.Velocity = new FixedVec2(FixedInt.Zero, fighter.IsGrounded ? FixedInt.Zero : fighter.Velocity.Y);
                CharacterMotor.Step(ref fighter, input, arena, statsData.Pushbox, stats, allowHorizontalControl: false);
                break;

            case FighterStateId.Dash:
                StepDash(ref fighter, input, arena, statsData.Pushbox, stats);
                break;

            case FighterStateId.Move:
                StepMove(ref fighter, input, arena, statsData.Pushbox, stats, moveset, projectilesCatalog,
                    ref projectiles, ref nextProjectileInstanceId, mode, ref nextMoveInstanceId,
                    ref events, emitEvents, currentTick, cooldownScale, opponentPosition, out triggeredSuperFreeze);
                break;

            case FighterStateId.Idle or FighterStateId.Run or FighterStateId.JumpUp or FighterStateId.Fall:
                StepLocomotion(ref fighter, input, arena, statsData.Pushbox, stats, moveset, mode, ref nextMoveInstanceId, cooldownScale);
                break;

            default:
                CombatHFSMDefenseAndReaction.StepDefenseOrReaction(ref fighter, input, arena, statsData, stats, moveset, mode, ref nextMoveInstanceId);
                break;
        }
    }

    public static void StepPoseOnly(ref FighterState fighter, ArenaData arena, CharacterStatsData statsData, CombatMode mode)
    {
        fighter.StateFrame++;
        fighter.Velocity = new FixedVec2(FixedInt.Zero, fighter.IsGrounded ? FixedInt.Zero : fighter.Velocity.Y);
        var idle = new InputFrame(fighter.BufferTick, 0, 0, InputButtons.None, InputButtons.None, InputButtons.None);
        CharacterMotor.Step(ref fighter, in idle, arena, statsData.Pushbox, statsData.GetStats(mode), allowHorizontalControl: false);
    }

    private static void StepDash(ref FighterState fighter, in InputFrame input, ArenaData arena, in BoxDef pushbox, in CombatModeStats stats)
    {
        fighter.StateFrame++;
        if (fighter.StateFrame <= stats.DashIframeFrames)
            fighter.IsInvulnerable = true;
        fighter.IgnorePushbox = true;
        fighter.OverrideGravity = true;
        fighter.Velocity = new FixedVec2(stats.DashSpeed * fighter.Facing, FixedInt.Zero);
        CharacterMotor.Step(ref fighter, input, arena, pushbox, stats, allowHorizontalControl: false);

        if (--fighter.DashTimer <= 0)
        {
            fighter.Velocity = FixedVec2.Zero;
            fighter.State = fighter.IsGrounded ? FighterStateId.Idle : FighterStateId.Fall;
            fighter.StateFrame = 0;
        }
    }

    private static void StepMove(
        ref FighterState fighter,
        in InputFrame input,
        ArenaData arena,
        in BoxDef pushbox,
        in CombatModeStats stats,
        MovesetData moveset,
        ProjectileCatalogData projectilesCatalog,
        ref ProjectilePool projectiles,
        ref int nextProjectileInstanceId,
        CombatMode mode,
        ref int nextMoveInstanceId,
        ref SimulationEventBuffer events,
        bool emitEvents,
        int currentTick,
        FixedInt cooldownScale,
        FixedVec2 opponentPosition,
        out int triggeredSuperFreeze)
    {
        triggeredSuperFreeze = 0;
        if (!moveset.TryGetMove(fighter.CurrentMoveId, out var move) || move is null)
        {
            fighter.State = fighter.IsGrounded ? FighterStateId.Idle : FighterStateId.Fall;
            fighter.CurrentMoveId = 0;
            fighter.StateFrame = 0;
            return;
        }

        fighter.StateFrame++;

        if (TryCancelMove(ref fighter, input, stats, moveset, move, mode, ref nextMoveInstanceId, cooldownScale))
            return;

        if (fighter.StateFrame >= move.TotalFrames)
        {
            fighter.CurrentMoveId = 0;
            fighter.ContactFlags = MoveContactFlags.None;
            fighter.State = fighter.IsGrounded ? FighterStateId.Idle : FighterStateId.Fall;
            fighter.StateFrame = 0;
            return;
        }

        ApplyTimelineEvents(ref fighter, move, arena, projectilesCatalog, ref projectiles, ref nextProjectileInstanceId,
            ref events, emitEvents, currentTick, opponentPosition, out triggeredSuperFreeze);
        CharacterMotor.Step(ref fighter, input, arena, pushbox, stats, allowHorizontalControl: false);
    }

    private static void StepLocomotion(
        ref FighterState fighter,
        in InputFrame input,
        ArenaData arena,
        in BoxDef pushbox,
        in CombatModeStats stats,
        MovesetData moveset,
        CombatMode mode,
        ref int nextMoveInstanceId,
        FixedInt cooldownScale = default)
    {
        if (input.MoveX != 0) fighter.Facing = input.MoveX;
        if (TryStartFromNeutral(ref fighter, input, stats, moveset, mode, ref nextMoveInstanceId, cooldownScale))
            return;

        CharacterMotor.Step(ref fighter, input, arena, pushbox, stats, allowHorizontalControl: true);
        fighter.State = !fighter.IsGrounded
            ? (fighter.Velocity.Y > FixedInt.Zero ? FighterStateId.JumpUp : FighterStateId.Fall)
            : (FixedInt.Abs(fighter.Velocity.X) > FixedInt.Zero ? FighterStateId.Run : FighterStateId.Idle);
        fighter.StateFrame++;
    }

    internal static bool TryStartFromNeutral(
        ref FighterState fighter,
        in InputFrame input,
        in CombatModeStats stats,
        MovesetData moveset,
        CombatMode mode,
        ref int nextMoveInstanceId,
        FixedInt cooldownScale = default)
    {
        const InputButtons allowed = InputButtons.Ultimate | InputButtons.Guard | InputButtons.Dash |
                                     InputButtons.Skill2 | InputButtons.Skill1 | InputButtons.Attack | InputButtons.Jump;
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
            if (move.IsChainOnly || move.TriggerInput != best || (move.UsableIn & requiredZone) == 0) continue;
            if (!CanAffordMove(in fighter, move, mode)) continue;

            fighter.Buffer.ConsumeButton(best);
            StartMove(ref fighter, move, mode, ref nextMoveInstanceId, cooldownScale);
            return true;
        }

        return false;
    }

    private static bool TryCancelMove(
        ref FighterState fighter,
        in InputFrame input,
        in CombatModeStats stats,
        MovesetData moveset,
        MoveData currentMove,
        CombatMode mode,
        ref int nextMoveInstanceId,
        FixedInt cooldownScale)
    {
        var cancel = (fighter.ContactFlags & MoveContactFlags.Hit) != 0 ? currentMove.CancelRules.OnHit
            : (fighter.ContactFlags & MoveContactFlags.Blocked) != 0 ? currentMove.CancelRules.OnBlock
            : currentMove.CancelRules.OnWhiff;
        if (cancel is null || fighter.StateFrame < cancel.WindowStart)
            return false;

        InputButtons allowed = cancel.AllowDash && fighter.DashCooldown <= 0 ? InputButtons.Dash : InputButtons.None;
        foreach (var moveId in cancel.IntoMoveIds)
            if (moveset.TryGetMove(moveId, out var t) && t is not null && CanAffordMove(in fighter, t, mode))
                allowed |= t.TriggerInput;

        if (!fighter.Buffer.TryPeekBest(fighter.BufferTick, allowed, out var best))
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
            if (!moveset.TryGetMove(moveId, out var t) || t is null) continue;
            if (t.TriggerInput != best || (t.UsableIn & requiredZone) == 0 || !CanAffordMove(in fighter, t, mode)) continue;

            fighter.Buffer.ConsumeButton(best);
            StartMove(ref fighter, t, mode, ref nextMoveInstanceId, cooldownScale);
            return true;
        }

        return false;
    }

    private static bool CanAffordMove(in FighterState fighter, MoveData move, CombatMode mode)
    {
        var mStats = move.GetStats(mode);
        return fighter.Qi >= mStats.QiCost && fighter.Cooldowns.GetRemaining(move.MoveId) <= 0;
    }

    internal static void StartDash(ref FighterState fighter, in InputFrame input, in CombatModeStats stats)
    {
        if (input.MoveX != 0) fighter.Facing = input.MoveX;
        fighter.State = FighterStateId.Dash;
        fighter.StateFrame = 0;
        fighter.DashTimer = stats.DashDurationFrames;
        fighter.DashCooldown = stats.DashCooldownFrames;
        fighter.CurrentMoveId = 0;
        fighter.ContactFlags = MoveContactFlags.None;
    }

    private static void StartMove(ref FighterState fighter, MoveData move, CombatMode mode, ref int nextMoveInstanceId, FixedInt cooldownScale = default)
    {
        var mStats = move.GetStats(mode);
        fighter.Qi = System.Math.Max(0, fighter.Qi - mStats.QiCost);
        if (mStats.CooldownFrames > 0)
        {
            int cd = cooldownScale.Raw > 0
                ? System.Math.Max(1, (FixedInt.FromInt(mStats.CooldownFrames) * cooldownScale).ToIntTruncated())
                : mStats.CooldownFrames;
            fighter.Cooldowns.Set(move.MoveId, cd);
        }

        fighter.State = FighterStateId.Move;
        fighter.StateFrame = 0;
        fighter.CurrentMoveId = move.MoveId;
        fighter.MoveInstanceId = nextMoveInstanceId++;
        fighter.SuperFreezeTriggered = false;
        fighter.ArmorHitsRemaining = move.ArmorHits;
        fighter.RecoilApplied = false;
        fighter.ContactFlags = MoveContactFlags.None;
        fighter.Velocity = new FixedVec2(FixedInt.Zero, fighter.IsGrounded ? FixedInt.Zero : fighter.Velocity.Y);
    }

    private static void ApplyTimelineEvents(
        ref FighterState fighter,
        MoveData move,
        ArenaData arena,
        ProjectileCatalogData projectilesCatalog,
        ref ProjectilePool projectiles,
        ref int nextProjectileInstanceId,
        ref SimulationEventBuffer events,
        bool emitEvents,
        int currentTick,
        FixedVec2 opponentPosition,
        out int triggeredSuperFreeze)
    {
        triggeredSuperFreeze = 0;
        bool hasRecoil = move.SelfRecoilX != FixedInt.Zero || move.SelfRecoilY != FixedInt.Zero;
        foreach (var ev in move.TimelineEvents)
        {
            if (hasRecoil && !fighter.RecoilApplied &&
                ((ev.Type == TimelineEventType.Hitbox && fighter.StateFrame == ev.StartFrame) ||
                 (ev.Type == TimelineEventType.SpawnProjectile && fighter.StateFrame == ev.Frame)))
            {
                fighter.RecoilApplied = true;
                fighter.Velocity = new FixedVec2(
                    move.SelfRecoilX * -fighter.Facing,
                    fighter.Velocity.Y + move.SelfRecoilY);
                if (move.SelfRecoilY > FixedInt.Zero)
                    fighter.IsGrounded = false;
            }

            switch (ev.Type)
            {
                case TimelineEventType.Flag when fighter.StateFrame >= ev.StartFrame && fighter.StateFrame <= ev.EndFrame:
                    if (ev.Flag == FighterFlagKind.Iframe) fighter.IsInvulnerable = true;
                    else if (ev.Flag == FighterFlagKind.IgnorePushbox) fighter.IgnorePushbox = true;
                    break;

                case TimelineEventType.Velocity when fighter.StateFrame >= ev.StartFrame && fighter.StateFrame <= ev.EndFrame:
                    fighter.OverrideGravity = ev.OverrideGravity;
                    fighter.Velocity = new FixedVec2(ev.Vx * fighter.Facing, ev.Vy);
                    break;

                case TimelineEventType.SpawnProjectile when fighter.StateFrame == ev.Frame:
                    ProjectileSystem.Spawn(ref projectiles, ref nextProjectileInstanceId, in fighter, in arena,
                        projectilesCatalog, ev.AssetId, ev.SpawnAnchor, ev.OffsetX, ev.OffsetY, opponentPosition,
                        move.ProjectileDirX, move.ProjectileDirY);
                    break;

                case TimelineEventType.Vfx when fighter.StateFrame == ev.Frame && emitEvents:
                    events.TryAdd(new SimulationEvent
                    {
                        Type = SimulationEventType.Vfx,
                        Tick = currentTick,
                        ActorIndex = fighter.PlayerIndex,
                        TargetIndex = -1,
                        AssetId = ev.AssetId,
                        X = fighter.Position.X + ev.OffsetX * fighter.Facing,
                        Y = fighter.Position.Y + ev.OffsetY
                    });
                    break;

                case TimelineEventType.Sfx when fighter.StateFrame == ev.Frame && emitEvents:
                    events.TryAdd(new SimulationEvent
                    {
                        Type = SimulationEventType.Sfx,
                        Tick = currentTick,
                        ActorIndex = fighter.PlayerIndex,
                        TargetIndex = -1,
                        AssetId = ev.AssetId,
                        X = fighter.Position.X,
                        Y = fighter.Position.Y
                    });
                    break;

                case TimelineEventType.SuperFreeze when fighter.StateFrame == ev.Frame && !fighter.SuperFreezeTriggered:
                    fighter.SuperFreezeTriggered = true;
                    triggeredSuperFreeze = ev.DurationFrames;
                    if (emitEvents)
                    {
                        events.TryAdd(new SimulationEvent
                        {
                            Type = SimulationEventType.SuperFreeze,
                            Tick = currentTick,
                            ActorIndex = fighter.PlayerIndex,
                            TargetIndex = -1,
                            AssetId = ev.AssetId,
                            X = fighter.Position.X,
                            Y = fighter.Position.Y,
                            Value = ev.CameraZoom.Raw,
                            DurationFrames = ev.DurationFrames
                        });
                    }
                    break;
            }
        }
    }
}
