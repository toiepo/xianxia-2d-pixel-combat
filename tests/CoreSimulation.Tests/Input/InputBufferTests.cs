using CoreSimulation.Input;
using Xunit;

namespace CoreSimulation.Tests.Input;

public class InputBufferTests
{
    [Fact]
    public void QuantizeAxis_MapsToMinusOneZeroOne()
    {
        Assert.Equal(-1, InputFrame.QuantizeAxis(-0.8f));
        Assert.Equal(0, InputFrame.QuantizeAxis(-0.2f));
        Assert.Equal(0, InputFrame.QuantizeAxis(0.2f));
        Assert.Equal(1, InputFrame.QuantizeAxis(0.5f));
    }

    [Fact]
    public void FromPrevious_SeparatesPressedHeldReleased()
    {
        var prev = InputButtons.Guard | InputButtons.Jump;
        var curr = InputButtons.Guard | InputButtons.Attack;
        var frame = InputFrame.FromPrevious(10, 1, 0, curr, prev);

        Assert.True(frame.IsPressed(InputButtons.Attack));
        Assert.False(frame.IsPressed(InputButtons.Guard));
        Assert.True(frame.IsHeld(InputButtons.Guard));
        Assert.True(frame.IsReleased(InputButtons.Jump));
    }

    [Fact]
    public void Buffer_ExpiresAfterFiveFrames()
    {
        var buffer = new InputBuffer();
        buffer.Push(new InputFrame(10, 0, 0, InputButtons.Attack, InputButtons.Attack, InputButtons.None));

        Assert.True(buffer.TryPeekBest(14, InputButtons.Attack, out _));  // age = 4 (still valid)
        Assert.False(buffer.TryPeekBest(15, InputButtons.Attack, out _)); // age = 5 (expired)
    }

    [Fact]
    public void Buffer_RespectsExactPriorityOrder()
    {
        var buffer = new InputBuffer();
        var all = InputButtons.Jump | InputButtons.Attack | InputButtons.Skill1 |
                  InputButtons.Skill2 | InputButtons.Dash | InputButtons.Guard | InputButtons.Ultimate;
        buffer.Push(new InputFrame(1, 0, 0, all, all, InputButtons.None));

        InputButtons[] expected =
        {
            InputButtons.Ultimate,
            InputButtons.Guard,
            InputButtons.Dash,
            InputButtons.Skill2,
            InputButtons.Skill1,
            InputButtons.Attack,
            InputButtons.Jump
        };

        foreach (var exp in expected)
        {
            Assert.True(buffer.TryConsumeBest(2, all, out var got));
            Assert.Equal(exp, got);
        }

        Assert.False(buffer.TryConsumeBest(2, all, out _));
    }

    [Fact]
    public void Buffer_ExpiresStrictlyAfterFiveBufferTicks_EvenWithEmptyFramesInBetween()
    {
        var buffer = new InputBuffer();
        buffer.Push(new InputFrame(10, 0, 0, InputButtons.Attack, InputButtons.Attack, InputButtons.None));

        // Push 10 empty frames (which Push skips).
        for (int t = 11; t <= 20; t++)
            buffer.Push(new InputFrame(t, 0, 0, InputButtons.None, InputButtons.None, InputButtons.None));

        // Still valid at BufferTick 14 (age = 4), strictly expired at 15 (age = 5).
        Assert.True(buffer.TryPeekBest(14, InputButtons.Attack, out _));
        Assert.False(buffer.TryPeekBest(15, InputButtons.Attack, out _));
    }
}
