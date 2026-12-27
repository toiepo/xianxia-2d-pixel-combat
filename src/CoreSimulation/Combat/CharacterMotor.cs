using CoreSimulation.Data.Models;
using CoreSimulation.Input;
using CoreSimulation.Math;

namespace CoreSimulation.Combat;

/// <summary>
/// Pure fixed-point AABB motor following arena.json bounds, one-way platforms (center_x, y),
/// separate gravity_up/gravity_down, Variable Jump Height, Coyote Time, and ground_friction.
/// </summary>
public static class CharacterMotor
{
    public static void Step(
        ref FighterState fighter,
        in InputFrame input,
        in ArenaData arena,
        in BoxDef pushbox,
        in CombatModeStats stats,
        bool allowHorizontalControl)
    {
        var prevY = fighter.Position.Y;

        if (allowHorizontalControl && !fighter.OverrideGravity && fighter.State is not (FighterStateId.Dash or FighterStateId.Move or FighterStateId.Hitstun))
        {
            if (input.MoveX != 0)
            {
                fighter.Facing = input.MoveX;
                fighter.Velocity = new FixedVec2(stats.MoveSpeed * input.MoveX, fighter.Velocity.Y);
            }
            else if (fighter.IsGrounded)
            {
                ApplyGroundFriction(ref fighter, stats.GroundFriction);
            }
            else
            {
                fighter.Velocity = new FixedVec2(FixedInt.Zero, fighter.Velocity.Y);
            }
        }
        else if (fighter.IsGrounded && !fighter.OverrideGravity && fighter.State is FighterStateId.Move or FighterStateId.Hitstun or FighterStateId.Blockstun or FighterStateId.GuardBreak or FighterStateId.Guard or FighterStateId.Clash or FighterStateId.ParryWindow or FighterStateId.ParryWhiff or FighterStateId.ParrySuccess)
        {
            ApplyGroundFriction(ref fighter, stats.GroundFriction);
        }

        // Variable Jump Height: halve upward velocity when Jump is released early.
        if (!fighter.IsGrounded && fighter.Velocity.Y > FixedInt.Zero && input.IsReleased(InputButtons.Jump))
            fighter.Velocity = new FixedVec2(fighter.Velocity.X, fighter.Velocity.Y * FixedInt.Half);

        // Apply separate ascending/descending gravity unless overridden by timeline velocity event.
        // Juggle Decay: +15% gravity per juggle hit while in AirHitstun.
        if (!fighter.OverrideGravity && !fighter.IsGrounded)
        {
            var gravity = fighter.Velocity.Y > FixedInt.Zero ? stats.GravityUp : stats.GravityDown;
            if (fighter.State == FighterStateId.AirHitstun && fighter.JuggleHits > 0)
            {
                var juggleScale = FixedInt.FromRaw(1000 + fighter.JuggleHits * 150);
                gravity *= juggleScale;
            }
            fighter.Velocity = new FixedVec2(fighter.Velocity.X, fighter.Velocity.Y - gravity.PerTick());
        }

        var nextX = fighter.Position.X + fighter.Velocity.X.PerTick();
        var nextY = fighter.Position.Y + fighter.Velocity.Y.PerTick();

        var halfW = pushbox.Width / 2;
        nextX = FixedInt.Clamp(nextX, arena.Bounds.LeftX + halfW, arena.Bounds.RightX - halfW);

        bool landed = false;

        // One-way platforms: land only when crossing downward through top surface y.
        if (fighter.Velocity.Y <= FixedInt.Zero)
        {
            var fLeft = nextX - halfW;
            var fRight = nextX + halfW;
            foreach (ref readonly var plat in arena.Platforms.AsSpan())
            {
                if (!plat.OneWay) continue;
                bool horizontalOverlap = fRight > plat.Left && fLeft < plat.Right;
                if (horizontalOverlap && prevY >= plat.Y && nextY <= plat.Y)
                {
                    nextY = plat.Y;
                    fighter.Velocity = new FixedVec2(fighter.Velocity.X, FixedInt.Zero);
                    landed = true;
                    break;
                }
            }
        }

        // Main floor at bounds.floor_y (0.0).
        if (!landed && nextY <= arena.Bounds.FloorY)
        {
            nextY = arena.Bounds.FloorY;
            fighter.Velocity = new FixedVec2(fighter.Velocity.X, FixedInt.Zero);
            landed = true;
        }

        // Ceiling clamp.
        var maxY = arena.Bounds.CeilingY - pushbox.Height;
        if (nextY > maxY)
        {
            nextY = maxY;
            if (fighter.Velocity.Y > FixedInt.Zero)
                fighter.Velocity = new FixedVec2(fighter.Velocity.X, FixedInt.Zero);
        }

        fighter.Position = new FixedVec2(nextX, nextY);
        fighter.IsGrounded = landed;

        if (landed)
        {
            fighter.CoyoteTimer = stats.CoyoteFrames;
            fighter.JumpsUsed = 0;
            if (fighter.State == FighterStateId.AirHitstun)
            {
                fighter.State = FighterStateId.Knockdown;
                fighter.StateFrame = 0;
                fighter.KnockdownFrames = 18;
                fighter.Velocity = FixedVec2.Zero;
            }
        }
        else if (fighter.CoyoteTimer > 0)
            fighter.CoyoteTimer--;
    }

    public static void EnforceMaxSeparation(
        ref FighterState p1,
        ref FighterState p2,
        ArenaData arena,
        in BoxDef pushbox)
    {
        var dx = p2.Position.X - p1.Position.X;
        var dist = FixedInt.Abs(dx);
        if (dist <= arena.MaxPlayerSeparation)
            return;

        var excess = dist - arena.MaxPlayerSeparation;
        var shift = excess / 2;
        var halfW = pushbox.Width / 2;
        var minX = arena.Bounds.LeftX + halfW;
        var maxX = arena.Bounds.RightX - halfW;

        if (dx >= FixedInt.Zero)
        {
            p1.Position = new FixedVec2(FixedInt.Clamp(p1.Position.X + shift, minX, maxX), p1.Position.Y);
            p2.Position = new FixedVec2(FixedInt.Clamp(p2.Position.X - shift, minX, maxX), p2.Position.Y);
        }
        else
        {
            p1.Position = new FixedVec2(FixedInt.Clamp(p1.Position.X - shift, minX, maxX), p1.Position.Y);
            p2.Position = new FixedVec2(FixedInt.Clamp(p2.Position.X + shift, minX, maxX), p2.Position.Y);
        }
    }

    private static void ApplyGroundFriction(ref FighterState fighter, FixedInt friction)
    {
        var decel = friction.PerTick();
        var vx = fighter.Velocity.X;
        if (FixedInt.Abs(vx) <= decel)
            vx = FixedInt.Zero;
        else if (vx > FixedInt.Zero)
            vx -= decel;
        else
            vx += decel;
        fighter.Velocity = new FixedVec2(vx, fighter.Velocity.Y);
    }
}
