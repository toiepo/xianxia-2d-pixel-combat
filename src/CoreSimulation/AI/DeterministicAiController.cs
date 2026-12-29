using CoreSimulation.Combat;
using CoreSimulation.Data.Models;
using CoreSimulation.Input;
using CoreSimulation.Math;
using CoreSimulation.Simulation;

namespace CoreSimulation.AI;

/// <summary>
/// Deterministic, zero-allocation AI controller driven strictly by BattleSimulation's PRNG and FixedInt math.
/// Simulates human reaction delay before responding to opponent attacks/projectiles (no 0-frame reading).
/// </summary>
public static class DeterministicAiController
{
    private static readonly FixedInt MeleeRange = FixedInt.FromDecimal(2.6m);
    private static readonly FixedInt CloseDangerRange = FixedInt.FromDecimal(3.4m);
    private static readonly FixedInt ProjectileParryRange = FixedInt.FromDecimal(2.5m);
    private static readonly FixedInt ProjectileGuardRange = FixedInt.FromDecimal(5.0m);
    private static readonly FixedInt HeightDiffThreshold = FixedInt.FromDecimal(1.4m);
    private static readonly FixedInt PillarEvadeMargin = FixedInt.FromDecimal(1.0m);

    public static InputFrame GenerateInput(
        ref AiControllerState ai,
        in FighterState self,
        in FighterState opp,
        in ProjectilePool projectiles,
        ArenaData arena,
        MovesetData moveset,
        ProjectileCatalogData projCatalog,
        AiProfileDef? profile,
        DummyMode dummyMode,
        ref uint rngState,
        int currentTick)
    {
        sbyte moveX = 0;
        sbyte moveY = 0;
        InputButtons desired = InputButtons.None;

        switch (dummyMode)
        {
            case DummyMode.Stand:
                break;

            case DummyMode.GuardAll:
                desired = InputButtons.Guard;
                break;

            case DummyMode.GuardAfterFirstHit:
                if (self.State is FighterStateId.Hitstun or FighterStateId.AirHitstun or FighterStateId.Knockdown)
                    ai.HasBeenHitOnce = true;
                else if (self.ComboCount == 0 && self.State == FighterStateId.Idle && ai.HasBeenHitOnce && opp.State != FighterStateId.Move)
                    ai.HasBeenHitOnce = false;
                if (ai.HasBeenHitOnce) desired = InputButtons.Guard;
                break;

            case DummyMode.CounterAttack:
                if (self.State is FighterStateId.Blockstun or FighterStateId.GuardBreak)
                    desired = InputButtons.Attack;
                else if (opp.State == FighterStateId.Move && FixedInt.Abs(opp.Position.X - self.Position.X) <= MeleeRange)
                    desired = InputButtons.Attack;
                break;

            case DummyMode.AiControlled when profile is not null:
                EvaluateAi(ref ai, in self, in opp, in projectiles, arena, projCatalog, profile, ref rngState,
                    out moveX, out moveY, out desired);
                break;
        }

        var pressed = desired & ~ai.PreviousButtons;
        var released = ai.PreviousButtons & ~desired;
        ai.PreviousButtons = desired;
        return new InputFrame(currentTick, moveX, moveY, pressed, desired, released);
    }

    private static void EvaluateAi(
        ref AiControllerState ai,
        in FighterState self,
        in FighterState opp,
        in ProjectilePool projectiles,
        ArenaData arena,
        ProjectileCatalogData projCatalog,
        AiProfileDef profile,
        ref uint rngState,
        out sbyte moveX,
        out sbyte moveY,
        out InputButtons desired)
    {
        moveX = 0;
        moveY = 0;
        desired = InputButtons.None;

        var dx = opp.Position.X - self.Position.X;
        var absX = FixedInt.Abs(dx);
        sbyte toward = dx >= FixedInt.Zero ? (sbyte)1 : (sbyte)-1;
        sbyte away = (sbyte)-toward;

        // 1. Hit-confirm combo chain when already inside a Move that landed a hit.
        if (self.State == FighterStateId.Move)
        {
            if ((self.ContactFlags & MoveContactFlags.Hit) != 0 && self.StateFrame >= 8 && Roll(ref rngState, profile.ComboConfirmRatePermille))
            {
                if (self.Qi >= self.MaxQi && Roll(ref rngState, profile.SkillUsageRatePermille))
                    desired = InputButtons.Ultimate;
                else
                    desired = InputButtons.Attack;
            }
            return;
        }

        // 2. Evade stationary AoE pillar spawned below/near self.
        if (DetectPillarDanger(in self, in projectiles, projCatalog, out sbyte evadeDir))
        {
            moveX = evadeDir;
            desired = self.DashCooldown <= 0 ? InputButtons.Dash : InputButtons.Jump;
            return;
        }

        // 3. Delayed reaction check for incoming attacks or linear projectiles.
        bool threatActive = DetectIncomingThreat(in self, in opp, in projectiles, projCatalog, absX, out bool isProjectile);
        if (threatActive)
        {
            if (opp.MoveInstanceId != ai.LastObservedOppMoveInstanceId && !isProjectile)
            {
                ai.LastObservedOppMoveInstanceId = opp.MoveInstanceId;
                ai.ReactionTimer = profile.ReactionDelayFrames;
                ai.PendingGuard = false;
                ai.PendingParry = false;
            }
            else if (isProjectile && ai.PendingThreatTimer <= 0)
            {
                ai.PendingThreatTimer = profile.ReactionDelayFrames;
                ai.PendingGuard = false;
                ai.PendingParry = false;
            }
        }
        else
        {
            ai.PendingGuard = false;
            ai.PendingParry = false;
            ai.PendingThreatTimer = 0;
        }

        if (ai.ReactionTimer > 0)
        {
            ai.ReactionTimer--;
            if (ai.ReactionTimer == 0 && threatActive)
            {
                ai.PendingParry = Roll(ref rngState, profile.ParryRatePermille);
                ai.PendingGuard = !ai.PendingParry && Roll(ref rngState, profile.GuardRatePermille);
            }
        }
        if (ai.PendingThreatTimer > 0)
        {
            ai.PendingThreatTimer--;
            if (ai.PendingThreatTimer == 0 && threatActive && isProjectile)
            {
                ai.PendingParry = Roll(ref rngState, profile.ParryRatePermille);
                ai.PendingGuard = !ai.PendingParry && Roll(ref rngState, profile.GuardRatePermille);
            }
        }

        if (ai.PendingParry || ai.PendingGuard)
        {
            desired = InputButtons.Guard;
            return;
        }

        // 4. Maintain ongoing short decision window.
        if (ai.DecisionTimer > 0)
        {
            ai.DecisionTimer--;
            moveX = ai.DesiredMoveX;
            moveY = ai.DesiredMoveY;
            if (ai.ActionHoldFrames > 0)
            {
                ai.ActionHoldFrames--;
                desired = ai.DesiredHeldButtons;
            }
            return;
        }

        // 5. Make next tactical decision using deterministic PRNG.
        ai.DecisionTimer = System.Math.Max(4, profile.ReactionDelayFrames / 2 + (int)(NextRng(ref rngState) % 6));
        ai.ActionHoldFrames = 0;
        ai.DesiredHeldButtons = InputButtons.None;

        var dy = opp.Position.Y - self.Position.Y;

        // Anti-air if opponent is above within close X range.
        if (dy > HeightDiffThreshold && absX <= CloseDangerRange && Roll(ref rngState, profile.AntiAirRatePermille))
        {
            ai.DesiredMoveX = toward;
            ai.DesiredMoveY = 0;
            ai.DesiredHeldButtons = self.IsGrounded ? InputButtons.Jump : InputButtons.Attack;
            ai.ActionHoldFrames = 2;
        }
        // Platform chase / drop down when opponent stands on another vertical level.
        else if (dy > HeightDiffThreshold && self.IsGrounded && Roll(ref rngState, profile.AggressionPermille))
        {
            ai.DesiredMoveX = toward;
            ai.DesiredMoveY = 0;
            ai.DesiredHeldButtons = InputButtons.Jump;
            ai.ActionHoldFrames = 2;
        }
        else if (dy < -HeightDiffThreshold && self.IsGrounded && self.Position.Y > arena.Bounds.FloorY + FixedInt.FromDecimal(0.2m))
        {
            ai.DesiredMoveX = toward;
            ai.DesiredMoveY = -1;
            ai.DesiredHeldButtons = InputButtons.Jump;
            ai.ActionHoldFrames = 2;
        }
        // Ultimate at full Qi when within mid/close range.
        else if (self.Qi >= self.MaxQi && absX <= FixedInt.FromInt(6) && Roll(ref rngState, profile.SkillUsageRatePermille))
        {
            ai.DesiredMoveX = toward;
            ai.DesiredMoveY = 0;
            ai.DesiredHeldButtons = InputButtons.Ultimate;
            ai.ActionHoldFrames = 2;
        }
        // Close-range melee offense (Lotus Fan favors Gale Retreat skill_2 pushback).
        else if (absX <= MeleeRange)
        {
            if (profile.Style == AiStyle.LotusZoner && self.Qi >= 25 && Roll(ref rngState, profile.SkillUsageRatePermille))
            {
                ai.DesiredMoveX = toward;
                ai.DesiredMoveY = 0;
                ai.DesiredHeldButtons = InputButtons.Skill2;
                ai.ActionHoldFrames = 2;
            }
            else if (Roll(ref rngState, profile.AggressionPermille))
            {
                ai.DesiredMoveX = toward;
                ai.DesiredMoveY = 0;
                ai.DesiredHeldButtons = InputButtons.Attack;
                ai.ActionHoldFrames = 2;
            }
            else
            {
                ai.DesiredMoveX = away;
                ai.DesiredMoveY = 0;
            }
        }
        // Lotus Fan Zoner / Aerial Control behavior at mid-far range.
        else if (profile.Style == AiStyle.LotusZoner)
        {
            int roll = (int)(NextRng(ref rngState) % 1000);
            if (!self.IsGrounded && roll < 750)
            {
                ai.DesiredMoveX = toward;
                ai.DesiredHeldButtons = InputButtons.Attack; // Falling Blossom air_atk_1
                ai.ActionHoldFrames = 2;
            }
            else if (self.Qi >= 20 && roll < profile.SkillUsageRatePermille)
            {
                ai.DesiredMoveX = toward;
                ai.DesiredHeldButtons = InputButtons.Skill1; // Spinning Lotus Fan harass
                ai.ActionHoldFrames = 2;
            }
            else if (self.IsGrounded && roll < profile.SkillUsageRatePermille + 220)
            {
                ai.DesiredMoveX = absX > profile.SpacingMax ? toward : away;
                ai.DesiredHeldButtons = InputButtons.Jump; // Jump up for diagonal petal zoning
                ai.ActionHoldFrames = 2;
            }
            else
            {
                ai.DesiredMoveX = absX < profile.SpacingMin ? away : (absX > profile.SpacingMax ? toward : (sbyte)0);
            }
            ai.DesiredMoveY = 0;
        }
        // Spear Midrange behavior: hold sweet-spot spacing and threaten lightning lunge skill_2.
        else if (profile.Style == AiStyle.SpearMidrange && absX <= profile.SpacingMax + FixedInt.FromInt(2))
        {
            int roll = (int)(NextRng(ref rngState) % 1000);
            if (self.Qi >= 25 && roll < profile.SkillUsageRatePermille / 2)
            {
                ai.DesiredMoveX = toward;
                ai.DesiredHeldButtons = InputButtons.Skill2;
                ai.ActionHoldFrames = 2;
            }
            else if (absX <= FixedInt.FromDecimal(3.4m) && roll < profile.AggressionPermille)
            {
                ai.DesiredMoveX = toward;
                ai.DesiredHeldButtons = InputButtons.Attack;
                ai.ActionHoldFrames = 2;
            }
            else
            {
                ai.DesiredMoveX = absX < profile.SpacingMin ? away : toward;
            }
            ai.DesiredMoveY = 0;
        }
        // Mid/long-range footsies, skill_1 projectile, or skill_2 gap-close.
        else if (absX > profile.SpacingMax)
        {
            int roll = (int)(NextRng(ref rngState) % 1000);
            if (self.Qi >= 25 && roll < profile.SkillUsageRatePermille / 2)
            {
                ai.DesiredMoveX = toward;
                ai.DesiredHeldButtons = InputButtons.Skill1;
                ai.ActionHoldFrames = 2;
            }
            else if (self.Qi >= 30 && roll < profile.SkillUsageRatePermille)
            {
                ai.DesiredMoveX = toward;
                ai.DesiredHeldButtons = InputButtons.Skill2;
                ai.ActionHoldFrames = 2;
            }
            else
            {
                ai.DesiredMoveX = toward;
                if (self.DashCooldown <= 0 && Roll(ref rngState, profile.AggressionPermille / 2))
                {
                    ai.DesiredHeldButtons = InputButtons.Dash;
                    ai.ActionHoldFrames = 2;
                }
            }
            ai.DesiredMoveY = 0;
        }
        else if (absX < profile.SpacingMin)
        {
            ai.DesiredMoveX = Roll(ref rngState, profile.AggressionPermille) ? toward : away;
            ai.DesiredMoveY = 0;
        }
        else
        {
            ai.DesiredMoveX = Roll(ref rngState, 500) ? toward : (sbyte)0;
            ai.DesiredMoveY = 0;
        }

        moveX = ai.DesiredMoveX;
        moveY = ai.DesiredMoveY;
        desired = ai.DesiredHeldButtons;
    }

    private static bool DetectPillarDanger(in FighterState self, in ProjectilePool projectiles, ProjectileCatalogData catalog, out sbyte evadeDir)
    {
        evadeDir = 1;
        for (int i = 0; i < ProjectilePool.Capacity; i++)
        {
            ref readonly var p = ref projectiles.Items[i];
            if (!p.Active || p.OwnerIndex == self.PlayerIndex) continue;
            if (!catalog.TryGet(p.ProjectileId, out var def) || def is null || def.Behavior != ProjectileBehavior.StationaryAoe) continue;

            var dangerHalfW = def.Hitbox.Width / 2 + PillarEvadeMargin;
            var dx = self.Position.X - p.Position.X;
            if (FixedInt.Abs(dx) <= dangerHalfW)
            {
                evadeDir = dx >= FixedInt.Zero ? (sbyte)1 : (sbyte)-1;
                return true;
            }
        }
        return false;
    }

    private static bool DetectIncomingThreat(in FighterState self, in FighterState opp, in ProjectilePool projectiles, ProjectileCatalogData catalog, FixedInt absX, out bool isProjectile)
    {
        isProjectile = false;
        for (int i = 0; i < ProjectilePool.Capacity; i++)
        {
            ref readonly var p = ref projectiles.Items[i];
            if (!p.Active || p.OwnerIndex == self.PlayerIndex) continue;
            if (!catalog.TryGet(p.ProjectileId, out var def) || def is null || def.Behavior != ProjectileBehavior.Linear) continue;

            var dx = self.Position.X - p.Position.X;
            bool movingToward = (dx >= FixedInt.Zero && p.Velocity.X > FixedInt.Zero) || (dx < FixedInt.Zero && p.Velocity.X < FixedInt.Zero);
            var dist = FixedInt.Abs(dx);
            if (movingToward && dist <= ProjectileGuardRange && dist >= FixedInt.Zero)
            {
                isProjectile = true;
                return true;
            }
            if (movingToward && dist <= ProjectileParryRange)
            {
                isProjectile = true;
                return true;
            }
        }

        if (opp.State == FighterStateId.Move && absX <= CloseDangerRange)
            return true;

        return false;
    }

    private static bool Roll(ref uint rngState, int permille)
        => permille > 0 && (permille >= 1000 || (int)(NextRng(ref rngState) % 1000) < permille);

    private static uint NextRng(ref uint rngState)
    {
        uint x = rngState;
        x ^= x << 13;
        x ^= x >> 17;
        x ^= x << 5;
        rngState = x == 0 ? BattleSimulation.DefaultRngSeed : x;
        return rngState;
    }
}
