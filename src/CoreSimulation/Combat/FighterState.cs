using System.Runtime.CompilerServices;
using CoreSimulation.Input;
using CoreSimulation.Math;

namespace CoreSimulation.Combat;

public enum FighterStateId : byte
{
    Idle = 0,
    Run = 1,
    JumpUp = 2,
    Fall = 3,
    Dash = 4,
    Move = 5,
    Hitstun = 6
}

[Flags]
public enum MoveContactFlags : byte
{
    None = 0,
    Hit = 1 << 0,
    Blocked = 1 << 1
}

public struct HitRecord
{
    public int MoveInstanceId;
    public int HitId;
}

[InlineArray(HitRecordBuffer.Capacity)]
public struct HitRecordArray
{
    private HitRecord _element0;
}

public struct HitRecordBuffer
{
    public const int Capacity = 16;
    private HitRecordArray _items;
    private int _writeIndex;
    private int _count;

    public readonly bool Contains(int moveInstanceId, int hitId)
    {
        for (int i = 0; i < _count; i++)
        {
            ref readonly var item = ref _items[i];
            if (item.MoveInstanceId == moveInstanceId && item.HitId == hitId)
                return true;
        }
        return false;
    }

    public void Add(int moveInstanceId, int hitId)
    {
        _items[_writeIndex] = new HitRecord { MoveInstanceId = moveInstanceId, HitId = hitId };
        _writeIndex = (_writeIndex + 1) % Capacity;
        if (_count < Capacity) _count++;
    }

    public void Clear()
    {
        for (int i = 0; i < Capacity; i++)
            _items[i] = default;
        _writeIndex = 0;
        _count = 0;
    }
}

public struct FighterState
{
    public int PlayerIndex;
    public FixedVec2 Position;
    public FixedVec2 Velocity;
    public sbyte Facing;
    public bool IsGrounded;
    public int CoyoteTimer;
    public int JumpsUsed;

    public int Hp;
    public int MaxHp;
    public int Qi;
    public int ComboCount;

    public FighterStateId State;
    public int StateFrame;
    public int HitstopFrames;
    public int HitstunFrames;
    public int BufferTick;
    public int DashTimer;
    public int DashCooldown;

    public ushort CurrentMoveId;
    public int MoveInstanceId;
    public MoveContactFlags ContactFlags;
    public bool OverrideGravity;
    public bool IgnorePushbox;
    public bool IsInvulnerable;

    public InputBuffer Buffer;
    public HitRecordBuffer RecentHits;

    public readonly bool HasBeenHitBy(int moveInstanceId, int hitId)
        => RecentHits.Contains(moveInstanceId, hitId);

    public void RecordHit(int moveInstanceId, int hitId)
        => RecentHits.Add(moveInstanceId, hitId);
}
