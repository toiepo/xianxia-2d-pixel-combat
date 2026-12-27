using CoreSimulation.Math;
using Xunit;

namespace CoreSimulation.Tests.Math;

public class FixedIntTests
{
    [Fact]
    public void AddSub_AreExact()
    {
        var a = FixedInt.FromDouble(6.5);
        var b = FixedInt.FromDouble(1.25);

        Assert.Equal(7750, (a + b).Raw);
        Assert.Equal(5250, (a - b).Raw);
    }

    [Fact]
    public void Mul_UsesInt64Intermediate_NoOverflow()
    {
        // 50,000 * 50,000 = 2,500,000,000 (would overflow int32 Raw*Raw = 2.5e15 >> int.MaxValue).
        var a = FixedInt.FromInt(50_000);
        var b = FixedInt.FromInt(40);
        var result = a * b;

        Assert.Equal(FixedInt.FromInt(2_000_000), result);
    }

    [Fact]
    public void Div_UsesInt64Intermediate_NoOverflow()
    {
        // Raw = 1,000,000 * 1000 = 1,000,000,000; Raw * Scale = 1e12 (> int.MaxValue).
        var a = FixedInt.FromInt(1_000_000);
        var b = FixedInt.FromInt(2);
        var result = a / b;

        Assert.Equal(FixedInt.FromInt(500_000), result);
    }

    [Fact]
    public void MulDiv_TruncatesTowardZeroForNegatives()
    {
        var neg = FixedInt.FromRaw(-1501);
        var half = FixedInt.FromRaw(500);
        // -1501 * 500 = -750500; / 1000 = -750 (truncated toward zero, not -751).
        Assert.Equal(-750, (neg * half).Raw);

        // -1 * 1000 / 3 = -333 (truncated toward zero).
        var negOne = FixedInt.FromInt(-1);
        var three = FixedInt.FromInt(3);
        Assert.Equal(-333, (negOne / three).Raw);
    }

    [Fact]
    public void DivByZero_Throws()
    {
        Assert.Throws<DivideByZeroException>(() => FixedInt.One / FixedInt.Zero);
    }
}
