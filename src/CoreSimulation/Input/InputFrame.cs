namespace CoreSimulation.Input;

/// <summary>
/// Fixed-size value type capturing one tick of player/AI/network input.
/// MoveX and MoveY are quantized to {-1, 0, 1}.
/// </summary>
public readonly struct InputFrame
{
    public readonly int Tick;
    public readonly sbyte MoveX;
    public readonly sbyte MoveY;
    public readonly InputButtons Pressed;
    public readonly InputButtons Held;
    public readonly InputButtons Released;

    public InputFrame(
        int tick,
        sbyte moveX,
        sbyte moveY,
        InputButtons pressed,
        InputButtons held,
        InputButtons released)
    {
        Tick = tick;
        MoveX = Quantize(moveX);
        MoveY = Quantize(moveY);
        Pressed = pressed;
        Held = held;
        Released = released;
    }

    public static InputFrame FromPrevious(
        int tick,
        sbyte moveX,
        sbyte moveY,
        InputButtons currentHeld,
        InputButtons previousHeld)
    {
        var pressed = (InputButtons)((ushort)currentHeld & ~(ushort)previousHeld);
        var released = (InputButtons)((ushort)previousHeld & ~(ushort)currentHeld);
        return new InputFrame(tick, moveX, moveY, pressed, currentHeld, released);
    }

    public static sbyte Quantize(sbyte value) => value switch
    {
        > 0 => 1,
        < 0 => -1,
        _ => 0
    };

    public static sbyte QuantizeAxis(float value, float deadzone = 0.25f)
    {
        if (value > deadzone) return 1;
        if (value < -deadzone) return -1;
        return 0;
    }

    public bool IsPressed(InputButtons button) => (Pressed & button) != 0;
    public bool IsHeld(InputButtons button) => (Held & button) != 0;
    public bool IsReleased(InputButtons button) => (Released & button) != 0;
}
