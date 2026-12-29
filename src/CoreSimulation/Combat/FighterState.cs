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
    Guard = 6,
    Blockstun = 7,
    ParryWindow = 8,
    ParryWhiff = 9,
    ParrySuccess = 10,
    GuardBreak = 11,
    Clash = 12,
    Hitstun = 13,
    AirHitstun = 14,
    Knockdown = 15,
    Getup = 16,
    Victory = 17,
    Defeat = 18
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

    public readonly int WriteIndex => _writeIndex;
    public readonly int Count => _count;
    public readonly HitRecord GetItem(int index) => _items[index];

    public void Clear()
    {
        for (int i = 0; i < Capacity; i++)
            _items[i] = default;
        _writeIndex = 0;
        _count = 0;
    }
}

public struct CooldownEntry
{
    public ushort MoveId;
    public int RemainingFrames;
}

[InlineArray(CooldownTable.Capacity)]
public struct CooldownArray
{
    private CooldownEntry _element0;
}

/// <summary>
/// Dynamic zero-allocation cooldown table storing up to 8 active (MoveId, RemainingFrames > 0) pairs.
/// </summary>
public struct CooldownTable
{
    public const int Capacity = 8;
    private CooldownArray _entries;

    public readonly int GetRemaining(ushort moveId)
    {
        for (int i = 0; i < Capacity; i++)
        {
            if (_entries[i].MoveId == moveId && _entries[i].RemainingFrames > 0)
                return _entries[i].RemainingFrames;
        }
        return 0;
    }

    public void Set(ushort moveId, int frames)
    {
        if (moveId == 0 || frames <= 0) return;

        int emptySlot = -1;
        for (int i = 0; i < Capacity; i++)
        {
            if (_entries[i].MoveId == moveId)
            {
                _entries[i].RemainingFrames = frames;
                return;
            }
            if (emptySlot < 0 && _entries[i].RemainingFrames <= 0)
                emptySlot = i;
        }

        if (emptySlot >= 0)
            _entries[emptySlot] = new CooldownEntry { MoveId = moveId, RemainingFrames = frames };
    }

    public void TickAll()
    {
        for (int i = 0; i < Capacity; i++)
        {
            if (_entries[i].RemainingFrames > 0)
            {
                _entries[i].RemainingFrames--;
                if (_entries[i].RemainingFrames == 0)
                    _entries[i].MoveId = 0;
            }
        }
    }

    public readonly CooldownEntry GetEntry(int index) => _entries[index];

    public void Clear()
    {
        for (int i = 0; i < Capacity; i++)
            _entries[i] = default;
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
    public int MaxQi;
    public FixedInt GuardHp;
    public int MaxGuard;
    public int ComboCount;
    public int JuggleHits;

    public FighterStateId State;
    public int StateFrame;
    public int HitstopFrames;
    public int HitstunFrames;
    public int BlockstunFrames;
    public int ParryTimer;
    public int GuardBreakFrames;
    public int ClashFrames;
    public int KnockdownFrames;
    public int GetupFrames;
    public int WakeupInvulnFrames;
    public int BufferTick;
    public int DashTimer;
    public int DashCooldown;

    public ushort CurrentMoveId;
    public int MoveInstanceId;
    public bool SuperFreezeTriggered;
    public int ArmorHitsRemaining;
    public bool RecoilApplied;
    public MoveContactFlags ContactFlags;
    public bool OverrideGravity;
    public bool IgnorePushbox;
    public bool IsInvulnerable;

    public InputBuffer Buffer;
    public HitRecordBuffer RecentHits;
    public CooldownTable Cooldowns;

    public readonly bool HasBeenHitBy(int moveInstanceId, int hitId)
        => RecentHits.Contains(moveInstanceId, hitId);

    public void RecordHit(int moveInstanceId, int hitId)
        => RecentHits.Add(moveInstanceId, hitId);
}
