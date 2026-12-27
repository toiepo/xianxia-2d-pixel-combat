using CoreSimulation.Combat;
using CoreSimulation.Input;

namespace CoreSimulation.Simulation;

/// <summary>
/// Explicit field-by-field FNV-1a 64-bit hasher for GameStateSnapshot.
/// Never hashes raw struct bytes so uninitialized padding bytes can never cause divergence.
/// </summary>
public static class StateHasher
{
    private const ulong OffsetBasis = 14695981039346656037UL;
    private const ulong Prime = 1099511628211UL;

    public static ulong Compute(in GameStateSnapshot s)
    {
        ulong h = OffsetBasis;
        HashInt(ref h, s.SimulationTick);
        HashInt(ref h, s.RoundTimerFrames);
        HashInt(ref h, s.SuperFreezeFrames);
        HashUInt(ref h, s.RngState);
        HashInt(ref h, s.MoveInstanceCounter);
        HashInt(ref h, s.ProjectileInstanceCounter);

        HashFighter(ref h, in s.P1);
        HashFighter(ref h, in s.P2);

        for (int i = 0; i < ProjectilePool.Capacity; i++)
            HashProjectile(ref h, in s.Projectiles.Items[i]);

        return h;
    }

    private static void HashFighter(ref ulong h, in FighterState f)
    {
        HashInt(ref h, f.PlayerIndex);
        HashInt(ref h, f.Position.X.Raw);
        HashInt(ref h, f.Position.Y.Raw);
        HashInt(ref h, f.Velocity.X.Raw);
        HashInt(ref h, f.Velocity.Y.Raw);
        HashByte(ref h, (byte)f.Facing);
        HashBool(ref h, f.IsGrounded);
        HashInt(ref h, f.CoyoteTimer);
        HashInt(ref h, f.JumpsUsed);

        HashInt(ref h, f.Hp);
        HashInt(ref h, f.MaxHp);
        HashInt(ref h, f.Qi);
        HashInt(ref h, f.MaxQi);
        HashInt(ref h, f.GuardHp.Raw);
        HashInt(ref h, f.MaxGuard);
        HashInt(ref h, f.ComboCount);
        HashInt(ref h, f.JuggleHits);

        HashByte(ref h, (byte)f.State);
        HashInt(ref h, f.StateFrame);
        HashInt(ref h, f.HitstopFrames);
        HashInt(ref h, f.HitstunFrames);
        HashInt(ref h, f.BlockstunFrames);
        HashInt(ref h, f.ParryTimer);
        HashInt(ref h, f.GuardBreakFrames);
        HashInt(ref h, f.ClashFrames);
        HashInt(ref h, f.KnockdownFrames);
        HashInt(ref h, f.GetupFrames);
        HashInt(ref h, f.WakeupInvulnFrames);
        HashInt(ref h, f.BufferTick);
        HashInt(ref h, f.DashTimer);
        HashInt(ref h, f.DashCooldown);

        HashUShort(ref h, f.CurrentMoveId);
        HashInt(ref h, f.MoveInstanceId);
        HashBool(ref h, f.SuperFreezeTriggered);
        HashByte(ref h, (byte)f.ContactFlags);
        HashBool(ref h, f.OverrideGravity);
        HashBool(ref h, f.IgnorePushbox);
        HashBool(ref h, f.IsInvulnerable);

        HashInt(ref h, f.Buffer.WriteIndex);
        for (int i = 0; i < InputBuffer.Capacity; i++)
        {
            var e = f.Buffer.GetEntry(i);
            HashBool(ref h, e.Valid);
            if (e.Valid)
            {
                HashInt(ref h, e.Tick);
                HashUShort(ref h, (ushort)e.Pressed);
            }
        }

        HashInt(ref h, f.RecentHits.WriteIndex);
        HashInt(ref h, f.RecentHits.Count);
        for (int i = 0; i < HitRecordBuffer.Capacity; i++)
        {
            var rec = f.RecentHits.GetItem(i);
            HashInt(ref h, rec.MoveInstanceId);
            HashInt(ref h, rec.HitId);
        }

        for (int i = 0; i < CooldownTable.Capacity; i++)
        {
            var cd = f.Cooldowns.GetEntry(i);
            HashUShort(ref h, cd.MoveId);
            HashInt(ref h, cd.RemainingFrames);
        }
    }

    private static void HashProjectile(ref ulong h, in ProjectileState p)
    {
        HashBool(ref h, p.Active);
        if (!p.Active) return;

        HashInt(ref h, p.InstanceId);
        HashUShort(ref h, p.ProjectileId);
        HashInt(ref h, p.OwnerIndex);
        HashByte(ref h, (byte)p.Facing);
        HashInt(ref h, p.Position.X.Raw);
        HashInt(ref h, p.Position.Y.Raw);
        HashInt(ref h, p.Velocity.X.Raw);
        HashInt(ref h, p.Velocity.Y.Raw);
        HashInt(ref h, p.AgeFrames);
        HashInt(ref h, p.LifetimeRemaining);
        HashInt(ref h, p.PierceRemaining);
        HashBool(ref h, p.HasHitP1);
        HashBool(ref h, p.HasHitP2);
        HashInt(ref h, p.HitCooldownP1);
        HashInt(ref h, p.HitCooldownP2);
    }

    private static void HashByte(ref ulong h, byte b)
    {
        h ^= b;
        h *= Prime;
    }

    private static void HashBool(ref ulong h, bool v) => HashByte(ref h, v ? (byte)1 : (byte)0);

    private static void HashUShort(ref ulong h, ushort v)
    {
        HashByte(ref h, (byte)(v & 0xFF));
        HashByte(ref h, (byte)(v >> 8));
    }

    private static void HashUInt(ref ulong h, uint v)
    {
        HashByte(ref h, (byte)(v & 0xFF));
        HashByte(ref h, (byte)((v >> 8) & 0xFF));
        HashByte(ref h, (byte)((v >> 16) & 0xFF));
        HashByte(ref h, (byte)((v >> 24) & 0xFF));
    }

    private static void HashInt(ref ulong h, int v) => HashUInt(ref h, unchecked((uint)v));
}
