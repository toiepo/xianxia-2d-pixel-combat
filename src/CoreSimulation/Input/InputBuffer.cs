using System.Runtime.CompilerServices;

namespace CoreSimulation.Input;

public struct BufferedInputEntry
{
    public int Tick;
    public InputButtons Pressed;
    public bool Valid;
}

[InlineArray(InputBuffer.Capacity)]
public struct BufferedInputArray
{
    private BufferedInputEntry _element0;
}

/// <summary>
/// Zero-allocation 5-frame input buffer using C# 12 InlineArray.
/// Priority: Ultimate > Guard > Dash > Skill2 > Skill1 > Attack > Jump.
/// </summary>
public struct InputBuffer
{
    public const int Capacity = 5;

    private static readonly InputButtons[] PriorityOrder =
    {
        InputButtons.Ultimate,
        InputButtons.Guard,
        InputButtons.Dash,
        InputButtons.Skill2,
        InputButtons.Skill1,
        InputButtons.Attack,
        InputButtons.Jump
    };

    private BufferedInputArray _entries;
    private int _writeIndex;

    public void Push(in InputFrame frame)
    {
        if (frame.Pressed == InputButtons.None)
            return;

        _entries[_writeIndex] = new BufferedInputEntry
        {
            Tick = frame.Tick,
            Pressed = frame.Pressed,
            Valid = true
        };
        _writeIndex = (_writeIndex + 1) % Capacity;
    }

    public void Clear()
    {
        for (int i = 0; i < Capacity; i++)
            _entries[i] = default;
        _writeIndex = 0;
    }

    public readonly bool TryPeekBest(int currentTick, InputButtons allowedMask, out InputButtons button)
    {
        InputButtons combined = InputButtons.None;
        for (int i = 0; i < Capacity; i++)
        {
            ref readonly var entry = ref _entries[i];
            if (!entry.Valid) continue;
            int age = currentTick - entry.Tick;
            if (age < 0 || age >= Capacity) continue;
            combined |= entry.Pressed;
        }

        combined &= allowedMask;
        foreach (var candidate in PriorityOrder)
        {
            if ((combined & candidate) != 0)
            {
                button = candidate;
                return true;
            }
        }

        button = InputButtons.None;
        return false;
    }

    public bool TryConsumeBest(int currentTick, InputButtons allowedMask, out InputButtons button)
    {
        if (!TryPeekBest(currentTick, allowedMask, out button))
            return false;

        ConsumeButton(button);
        return true;
    }

    public void ConsumeButton(InputButtons button)
    {
        var clearMask = (InputButtons)~(ushort)button;
        for (int i = 0; i < Capacity; i++)
        {
            if (_entries[i].Valid)
                _entries[i].Pressed &= clearMask;
        }
    }

    public readonly int WriteIndex => _writeIndex;

    public readonly BufferedInputEntry GetEntry(int index) => _entries[index];
}
