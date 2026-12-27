using System.Runtime.CompilerServices;
using CoreSimulation.Math;

namespace CoreSimulation.Combat;

/// <summary>
/// Zero-allocation projectile state stored in a fixed-size pool (max 32 active).
/// Timing contract:
///   - AgeFrames &lt; startup_frames: telegraph phase (renders warning, deals NO damage, LifetimeRemaining paused).
///   - AgeFrames &gt;= startup_frames: active phase (checks collision, decrements LifetimeRemaining each tick).
///   - Expires when LifetimeRemaining &lt;= 0. Total duration = startup_frames + lifetime_frames.
/// </summary>
public struct ProjectileState
{
    public bool Active;
    public int InstanceId;
    public ushort ProjectileId;
    public int OwnerIndex;
    public sbyte Facing;
    public FixedVec2 Position;
    public FixedVec2 Velocity;
    public int AgeFrames;
    public int LifetimeRemaining;
    public int PierceRemaining;
    public bool HasHitP1;
    public bool HasHitP2;
    public int HitCooldownP1;
    public int HitCooldownP2;
}

[InlineArray(ProjectilePool.Capacity)]
public struct ProjectileArray
{
    private ProjectileState _element0;
}

public struct ProjectilePool
{
    public const int Capacity = 32;
    public ProjectileArray Items;

    public int AllocateSlot()
    {
        for (int i = 0; i < Capacity; i++)
        {
            if (!Items[i].Active)
                return i;
        }
        return -1;
    }

    public void Clear()
    {
        for (int i = 0; i < Capacity; i++)
            Items[i] = default;
    }
}
